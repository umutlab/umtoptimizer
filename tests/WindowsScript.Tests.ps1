$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot '..\src\UMToptimizer\Resources\Windows\UMToptimizer-Windows.ps1'
$tmp = Join-Path $env:TEMP ("umt-pstest-" + [guid]::NewGuid().ToString('N'))
$K = 'HKCU:\Software\UMToptimizerTest'
$fail = 0
function Check($name, $cond) { if ($cond) { Write-Host "  ✓ $name" -ForegroundColor Green } else { Write-Host "  ✗ $name" -ForegroundColor Red; $script:fail++ } }

try {
    . $script -DataRoot $tmp
    $ErrorActionPreference = 'Stop'
    New-Item -ItemType Directory -Force -Path $tmp, (Join-Path $tmp 'logs') | Out-Null
    $LogPath = Join-Path $tmp 'logs\test.log'

    Remove-Item $K -Recurse -Force -ErrorAction SilentlyContinue
    New-Item $K -Force | Out-Null
    New-ItemProperty $K -Name Existing -Value 7 -PropertyType DWord | Out-Null
    New-ItemProperty $K -Name Bin -Value ([byte[]](1, 2, 3)) -PropertyType Binary | Out-Null
    $Registry = @(
        , @('S', $K, 'Existing', 0)
        , @('S', $K, 'Bin', [byte[]](9, 9))
        , @('S', $K, 'Missing', 'yeni')
        , @('A', "$K\NewKey", 'Val', 1)
    )
    $Services = @{ S = [ordered]@{}; A = [ordered]@{} }
    # Gerçek klasör görünümü veritabanına dokunmamak için test anahtarları kullanılır.
    $BagKeys = "$K\Bags", "$K\BagMRU"
    New-Item "$K\Bags\1\Shell" -Force | Out-Null
    New-ItemProperty "$K\Bags\1\Shell" -Name Mode -Value 4 -PropertyType DWord | Out-Null
    $IsAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

    Write-Host '1) Yedek'
    Save-Backup
    $m = Get-Content $Backup -Raw | ConvertFrom-Json
    $b = Get-Content $UserBackup -Raw | ConvertFrom-Json
    Check 'backup.json oluştu (sürüm 2)' ((Test-Path $Backup) -and $m.Version -eq 2)
    Check 'kişisel (HKCU) değerler kullanıcıya özel dosyada' ((Test-Path $UserBackup) -and $b.Sid -eq $TargetSid -and @($m.Registry).Count -eq 0)
    Check 'klasör görünümü .reg olarak yedeklendi' (@($b.Bags).Count -eq 1 -and (Test-Path (Join-Path $tmp $b.Bags[0].File)))
    Check 'mevcut değer yedeklendi (7)' (($b.Registry | Where-Object Name -EQ Existing).Value -eq 7)
    Check 'olmayan değer Exists=false' (-not ($b.Registry | Where-Object Name -EQ Missing).Exists)
    Check 'olmayan anahtar KeyExisted=false' (-not ($b.Registry | Where-Object Name -EQ Val).KeyExisted)
    Check 'IPv6 bağlamaları yedeğe yazıldı' ($null -ne $m.PSObject.Properties['IPv6'])

    Write-Host '2) Uygula (tablodaki değerler)'
    foreach ($r in $Registry) { Set-Reg $r[1] $r[2] $r[3] }
    Check 'Existing=0' ((Get-ItemProperty $K).Existing -eq 0)
    Check 'Missing oluştu' ((Get-ItemProperty $K).Missing -eq 'yeni')
    Check 'NewKey oluştu' (Test-Path "$K\NewKey")

    Write-Host '3) İkinci uygulama yedeği EZMEZ'
    Save-Backup
    Check 'yedekte hâlâ orijinal 7 var' (((Get-Content $UserBackup -Raw | ConvertFrom-Json).Registry | Where-Object Name -EQ Existing).Value -eq 7)
    foreach ($bagKey in $BagKeys) { Remove-Item $bagKey -Recurse -Force -ErrorAction SilentlyContinue }

    Write-Host '4) Güvenlik: kurcalanmış yedek (saldırgan girdisi eklenir)'
    $evil = Get-Content $UserBackup -Raw | ConvertFrom-Json
    $evil.Registry += [pscustomobject]@{ Path = "$K\Evil"; Name = 'ImagePath'; KeyExisted = $true; Exists = $true; Kind = 'String'; Value = 'C:\kotu.exe' }
    $evil | ConvertTo-Json -Depth 6 | Set-Content $UserBackup -Encoding UTF8
    $evilM = Get-Content $Backup -Raw | ConvertFrom-Json
    $evilM.Services += [pscustomobject]@{ Name = 'Spooler'; StartMode = 'Disabled'; Delayed = $false }
    $evilM | ConvertTo-Json -Depth 6 | Set-Content $Backup -Encoding UTF8

    Write-Host '5) Geri yükle'
    $ErrorActionPreference = 'Continue'
    $script:Failures = 0
    $ok = Restore-All 6>$null
    Check 'geri yükleme başarılı döndü' ($ok -eq $true)
    Check 'klasör görünümü .reg içe aktarıldı' ((Get-ItemProperty "$K\Bags\1\Shell" -ErrorAction SilentlyContinue).Mode -eq 4)
    $p = Get-ItemProperty $K
    Check 'Existing eski değerine döndü (7)' ($p.Existing -eq 7)
    Check 'Binary eski değerine döndü (1,2,3)' ((@($p.Bin) -join ',') -eq '1,2,3')
    Check 'önceden olmayan değer silindi' ($null -eq $p.PSObject.Properties['Missing'])
    Check 'bizim oluşturduğumuz boş anahtar silindi' (-not (Test-Path "$K\NewKey"))
    Check 'tablo dışı (saldırgan) anahtar YAZILMADI' (-not (Test-Path "$K\Evil"))
    Check 'yedekler arşivlendi' ((-not (Test-Path $Backup)) -and (-not (Test-Path $UserBackup)) -and [bool](Get-ChildItem $tmp -Filter 'backup-restored-*.json'))
    Check '.reg yedeği temizlendi' (-not (Get-ChildItem $tmp -Filter 'bags-*.reg'))
    Check 'günlükte atlama kaydı var' ((Get-Content $LogPath -Raw) -match 'izin verilmeyen girdi atlandı')

    Write-Host '6) Hosts filtresi'
    $lines = Select-BlockLines "# yorum`n0.0.0.0 adobe.com`n127.0.0.1 lm.licenses.adobe.com`n1.2.3.4 banka.com`n0.0.0.0 adobe.com; rm`n0.0.0.0 adobe.com`n0.0.0.0 github.com`n0.0.0.0 cc-api-data.adobe.io"
    Check 'yalnızca 3 geçerli engelleme satırı (tekrar ayıklandı)' ($lines.Count -eq 3)
    Check 'yönlendirme satırı (1.2.3.4) reddedildi' (-not ($lines -match 'banka'))
    Check 'Adobe dışı alan adı (github.com) reddedildi' (-not ($lines -match 'github'))
    Check 'komut eklenmiş satır reddedildi' (-not ($lines -match 'rm'))

    Write-Host '7) LogPath doğrulaması'
    $r = & powershell.exe -NoProfile -Command ". '$script' -DataRoot '$tmp' -LogPath 'C:\Windows\evil.log'; `$LogPath"
    Check 'veri klasörü dışındaki günlük yolu reddedildi' ($r -eq "$tmp\logs\windows.log")
    $r = & powershell.exe -NoProfile -Command ". '$script' -DataRoot '$tmp' -LogPath '$tmp\logs\..\..\x.log'; `$LogPath"
    Check '.. ile dışarı çıkma reddedildi' ($r -eq "$tmp\logs\windows.log")

    Write-Host '8) HKCU yönlendirme (başka kullanıcı SID''i)'
    Check 'kendi oturumumuzda HKCU: kalır' ((Resolve-Key 'HKCU:\Software\X') -eq 'HKCU:\Software\X')
    $Hkcu = 'Registry::HKEY_USERS\S-1-5-21-1-2-3-1001'; $HkcuClasses = 'Registry::HKEY_USERS\S-1-5-21-1-2-3-1001_Classes'
    Check 'HKCU → HKEY_USERS\<sid>' ((Resolve-Key 'HKCU:\Control Panel\Desktop') -eq 'Registry::HKEY_USERS\S-1-5-21-1-2-3-1001\Control Panel\Desktop')
    Check 'Classes → <sid>_Classes' ((Resolve-Key 'HKCU:\Software\Classes\CLSID\{x}') -eq 'Registry::HKEY_USERS\S-1-5-21-1-2-3-1001_Classes\CLSID\{x}')
    Check 'HKLM değişmez' ((Resolve-Key 'HKLM:\SOFTWARE\X') -eq 'HKLM:\SOFTWARE\X')
    $Hkcu = 'HKCU:'; $HkcuClasses = 'HKCU:\Software\Classes'

    Write-Host '9) Güvenlik: Remove-Links bağlantıları takip etmez, yalnızca bağlantıyı kaldırır'
    $victim = Join-Path $tmp 'kurban'; $tree = Join-Path $tmp 'veri-benzeri'
    New-Item -ItemType Directory -Force -Path $victim, "$tree\alt" | Out-Null
    Set-Content "$victim\onemli.txt" 'silinmemeli'
    Set-Content "$tree\alt\backup.json" '{}'
    cmd.exe /c mklink /J "$tree\baglanti" "$victim" | Out-Null
    cmd.exe /c mklink /J "$tree\alt\baglanti2" "$victim" | Out-Null
    Check 'junction kuruldu (ön koşul)' (Test-Link "$tree\baglanti")
    Remove-Links $tree
    Check 'junction hedefindeki dosya DURUYOR' (Test-Path "$victim\onemli.txt")
    Check 'üst düzey bağlantı kaldırıldı' (-not (Test-Path "$tree\baglanti"))
    Check 'alt klasördeki bağlantı kaldırıldı' (-not (Test-Path "$tree\alt\baglanti2"))
    Check 'normal dosyaya dokunulmadı' (Test-Path "$tree\alt\backup.json")
    Check 'betikte özyinelemeli silme fonksiyonu kalmadı' (-not (Get-Command Clear-Tree -ErrorAction SilentlyContinue))

    Write-Host '10) Güvenlik: yabancıya yazma izni veren ACL güvenilir sayılmaz'
    $acl = Join-Path $tmp 'dacl'
    # Yönetici olarak betiğin kendi korumalı klasör oluşturma yolu kullanılır; düz New-Item klasörü TEMP'in izinlerini
    # (çalıştıran kullanıcıya tam denetim) devralır ve haklı olarak güvenilmez sayılır.
    if ($IsAdmin) { New-ProtectedDir $acl } else { New-Item -ItemType Directory -Force -Path $acl | Out-Null }
    if ($IsAdmin) { Check 'başlangıçta güvenilir (yalnızca bize ve sisteme ait kurallar)' (Test-TrustedAcl $acl) }
    else { Write-Host '  - başlangıç ACL denetimi atlandı (yönetici değil)' }
    icacls.exe $acl /grant '*S-1-1-0:(OI)(CI)M' /Q | Out-Null
    Check 'yabancı yazma kuralı güvenilmez sayılır' (-not (Test-TrustedAcl $acl))
    Check 'olmayan yol güvenilir sayılmaz' (-not (Test-TrustedAcl "$tmp\yok-boyle-bir-sey"))

    Write-Host '11) Yedek atomik yazılır; yazılamazsa mevcut yedek bozulmaz'
    Write-Backup ([ordered]@{ Registry = @(1); Aggressive = $false })
    Check 'yedek yazıldı, geçici dosya kalmadı' ((Test-Path $Backup) -and -not (Test-Path "$Backup.tmp"))
    $threw = $false; try { Write-Backup ([ordered]@{ Baska = 1 }) } catch { $threw = $true }
    Check 'geçersiz yedek reddedildi (hata fırlatıldı)' $threw
    Check 'mevcut yedek olduğu gibi duruyor' ((Get-Content $Backup -Raw | ConvertFrom-Json).Registry[0] -eq 1)

    Write-Host '12) Bozuk mevcut yedek "orijinal" sayılmaz: hiçbir şey değiştirilmeden durulur'
    Set-Content -LiteralPath $Backup -Value '{ yarım kalmış' -Encoding UTF8
    $threw = $false; try { Save-Backup } catch { $threw = $_.Exception.Message -match 'okunamadı' }
    Check 'bozuk yedekte Save-Backup hata fırlattı' $threw
    Check 'bozuk yedeğin üzerine yeni (değişmiş) değerler yazılmadı' ((Get-Content $Backup -Raw) -match 'yarım kalmış')
    Remove-Item $Backup -Force

    Write-Host '13) Sahiplik denetimi'
    # Test 12 bozuk yedeği siler; sahiplik denetimi için yönetici olarak yeni bir yedek yazılır.
    if ($IsAdmin) { Write-Backup ([ordered]@{ Version = 2; Registry = @() }); Check 'yönetici olarak yazdığımız dosya güvenilir sayılır' (Test-TrustedOwner $Backup) }
    Check 'çağıran kullanıcının kendi SID''i güvenilir sayılmaz' ((Get-TrustedSids) -notcontains [Security.Principal.WindowsIdentity]::GetCurrent().User.Value)
    Check 'olmayan yol güvenilir sayılmaz' (-not (Test-TrustedOwner "$tmp\yok-boyle-bir-sey"))

    Write-Host '14) Dış programlar süre sınırıyla çalışır (takılan adım profili kilitlemez)'
    $ps = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    Check 'biten programın çıkış kodu döner' ((Invoke-Timed $ps '-NoProfile -Command exit 7' 60) -eq 7)
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $code = Invoke-Timed $ps '-NoProfile -Command "Start-Process ping.exe ''-n 30 127.0.0.1'' -WindowStyle Hidden; exit 0"' 60
    Check 'arka planda süreç bırakan program beklenmez' ($code -eq 0 -and $sw.Elapsed.TotalSeconds -lt 20)
    $sw.Restart(); $threw = $false
    try { Invoke-Timed $ps '-NoProfile -Command Start-Sleep 120' 3 | Out-Null } catch { $threw = $true }
    Check 'takılan program süre dolunca durdurulur ve hata bildirilir' ($threw -and $sw.Elapsed.TotalSeconds -lt 30)
    Step 'takılan adım' { Invoke-Timed $ps '-NoProfile -Command Start-Sleep 120' 2 } 6>$null
    Check 'takılan adım günlüğe ✗ olarak yazılır, betik devam eder' ((Get-Content $LogPath -Raw) -match '✗ takılan adım')

    Write-Host '15) WinUtil <RemoveEntry>: $null değer uygulamada silinir, geri yüklemede geri gelir'
    New-ItemProperty $K -Name Period -Value 5 -PropertyType DWord -Force | Out-Null
    $before = Read-Reg $K 'Period'
    Set-Reg $K 'Period' $null
    Check 'değer silindi' ($null -eq (Get-ItemProperty $K).PSObject.Properties['Period'])
    $script:Failures = 0
    Restore-Registry @([pscustomobject]$before) @{ "$K|Period" = $true } | Out-Null
    Check 'geri yüklemede eski değer (5) döndü' ((Get-ItemProperty $K).Period -eq 5)

    Write-Host '16) Windows\Temp temizliği bağlantıları izlemez, yeni dosyalara dokunmaz'
    $wt = Join-Path $tmp 'wintemp'; $kurban2 = Join-Path $tmp 'kurban2'
    New-Item -ItemType Directory -Force -Path $wt, $kurban2 | Out-Null
    Set-Content "$wt\eski.tmp" 'x'; Set-Content "$wt\yeni.tmp" 'x'; Set-Content "$kurban2\sistem.dll" 'x'
    foreach ($f in "$wt\eski.tmp", "$kurban2\sistem.dll") { (Get-Item $f).LastWriteTime = (Get-Date).AddDays(-5) }
    cmd.exe /c mklink /J "$wt\tuzak" "$kurban2" | Out-Null
    $n = Remove-OldTempFiles $wt (Get-Date).AddDays(-1)
    Check 'eski dosya silindi' (-not (Test-Path "$wt\eski.tmp"))
    Check 'yeni dosya korundu' (Test-Path "$wt\yeni.tmp")
    Check 'junction hedefindeki dosya DURUYOR' (Test-Path "$kurban2\sistem.dll")
    New-Item -ItemType Directory -Force -Path "$wt\dolu" | Out-Null; Set-Content "$wt\dolu\eski-ic.tmp" 'x'
    (Get-Item "$wt\dolu\eski-ic.tmp").LastWriteTime = (Get-Date).AddDays(-5); (Get-Item "$wt\dolu").LastWriteTime = (Get-Date).AddDays(-5)
    $null = Remove-OldTempFiles $wt (Get-Date).AddDays(-1)
    Check 'alt klasörlere girilmez (içerideki eski dosya duruyor)' (Test-Path "$wt\dolu\eski-ic.tmp")
    Remove-Link "$wt\tuzak"

    Write-Host '17) Geri yükleme bir adımda bile başarısızsa yedek korunur (tekrar denenebilir)'
    Write-Backup ([ordered]@{ Version = 2; Sid = $TargetSid; Registry = @(); Bags = @(@{ Key = $BagKeys[0]; File = 'bags-yok-0.reg' }) }) $UserBackup
    Remove-Item $Backup -Force -ErrorAction SilentlyContinue
    $script:Failures = 0
    $ok = Restore-All 6>$null
    Check 'başarısız döndü' ($ok -eq $false)
    Check 'kişisel yedek yerinde duruyor' (Test-Path $UserBackup)

    Write-Host '18) Kurcalanmış .reg başka anahtara yazamaz'
    $evilReg = Join-Path $tmp 'bags-kotu-0.reg'
    Set-Content $evilReg -Encoding Unicode -Value "Windows Registry Editor Version 5.00`r`n`r`n[HKEY_CURRENT_USER\Software\UMToptimizerTest\Bags]`r`n`r`n[HKEY_CURRENT_USER\Software\UMToptimizerTest\Evil2]`r`n""x""=dword:00000001"
    $script:Failures = 0
    Restore-Bags @([pscustomobject]@{ Key = $BagKeys[0]; File = 'bags-kotu-0.reg'; Hash = Get-Sha256 $evilReg }) 6>$null
    Check 'yabancı anahtar içeren .reg içe aktarılmadı' ((-not (Test-Path "$K\Evil2")) -and $script:Failures -eq 1)
    # Özeti doğru olsa bile ANSI (REGEDIT4) dosyası ya da boşlukla gizlenmiş başlık reddedilir.
    $ansi = Join-Path $tmp 'bags-ansi-0.reg'
    Set-Content $ansi -Encoding Ascii -Value "REGEDIT4`r`n`r`n[HKEY_CURRENT_USER\Software\UMToptimizerTest\Evil3]`r`n""x""=dword:00000001"
    $hidden = Join-Path $tmp 'bags-gizli-0.reg'
    Set-Content $hidden -Encoding Unicode -Value "Windows Registry Editor Version 5.00`r`n`r`n[HKEY_CURRENT_USER\Software\UMToptimizerTest\Bags]`r`n  [HKEY_CURRENT_USER\Software\UMToptimizerTest\Evil4]`r`n""x""=dword:00000001"
    $script:Failures = 0
    Restore-Bags @(
        [pscustomobject]@{ Key = $BagKeys[0]; File = 'bags-ansi-0.reg'; Hash = Get-Sha256 $ansi },
        [pscustomobject]@{ Key = $BagKeys[0]; File = 'bags-gizli-0.reg'; Hash = Get-Sha256 $hidden }) 6>$null
    Check 'ANSI/REGEDIT4 ve gizli başlıklı .reg reddedildi' ((-not (Test-Path "$K\Evil3")) -and (-not (Test-Path "$K\Evil4")) -and $script:Failures -eq 2)

    Write-Host '21) Eski sürüm yedeği: tabloya yeni eklenen satırlar mevcut (orijinal) değerleriyle yedeğe eklenir'
    Remove-Item $Backup, $UserBackup -Force -ErrorAction SilentlyContinue
    New-Item $K -Force | Out-Null
    New-ItemProperty $K -Name Existing -Value 7 -PropertyType DWord -Force | Out-Null
    New-ItemProperty $K -Name Yeni -Value 3 -PropertyType DWord -Force | Out-Null
    Write-Backup ([ordered]@{ Version = 2; Registry = @(); Services = @() })
    Write-Backup ([ordered]@{ Version = 2; Sid = $TargetSid; Registry = @([ordered]@{ Path = $K; Name = 'Existing'; KeyExisted = $true; Exists = $true; Kind = 'DWord'; Value = 1 }); Bags = @() }) $UserBackup
    $Registry = @(, @('S', $K, 'Existing', 0)) + @(, @('S', $K, 'Yeni', 0))
    Save-Backup 6>$null
    $u21 = Get-Content $UserBackup -Raw | ConvertFrom-Json
    Check 'yeni satır yedeğe eklendi (3)' (($u21.Registry | Where-Object Name -EQ Yeni).Value -eq 3)
    Check 'eski satırın orijinal değeri değişmedi (1)' (($u21.Registry | Where-Object Name -EQ Existing).Value -eq 1)
    Check 'kişisel yedek varken klasör görünümleri temizlenebilir' ($script:BagsSaved -eq $true)
    Write-Backup ([ordered]@{ Version = 0; Registry = @([ordered]@{ Path = $K; Name = 'Existing'; KeyExisted = $true; Exists = $true; Kind = 'DWord'; Value = 1 }); Services = @() })
    Remove-Item $UserBackup -Force
    Save-Backup 6>$null
    Check 'eski (sürüm 1) yedekte klasör görünümleri SİLİNMEZ (yedekleri yok)' ($script:BagsSaved -eq $false)
    Check 'eski (sürüm 1) yedeğe de yeni satır eklendi' (((Get-Content $Backup -Raw | ConvertFrom-Json).Registry | Where-Object Name -EQ Yeni).Value -eq 3)

    Write-Host '22) Okunamayan kayıt defteri anahtarı "yoktu" sayılmaz'
    $locked = "$K\Kilitli"
    New-Item $locked -Force | Out-Null
    $acl22 = Get-Acl $locked
    $rule22 = [Security.AccessControl.RegistryAccessRule]::new([Security.Principal.WindowsIdentity]::GetCurrent().User, 'ReadKey', 'Deny')
    $acl22.AddAccessRule($rule22); Set-Acl $locked $acl22
    $threw = $false; try { Read-Reg $locked 'X' | Out-Null } catch { $threw = $true }
    Check 'erişim reddedilen anahtarda Read-Reg hata fırlattı' $threw
    # Okuma reddedildiği için Get-Acl kullanılamaz; sahip olarak yalnızca izin değiştirme hakkıyla açılıp kilit kaldırılır.
    $h22 = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\UMToptimizerTest\Kilitli', [Microsoft.Win32.RegistryKeyPermissionCheck]::ReadWriteSubTree, [Security.AccessControl.RegistryRights]::ChangePermissions)
    $acl22 = $h22.GetAccessControl([Security.AccessControl.AccessControlSections]::Access); $acl22.RemoveAccessRule($rule22) | Out-Null
    $h22.SetAccessControl($acl22); $h22.Close()
    Check 'kilit kaldırıldı (anahtar yeniden okunabiliyor)' ((Read-Reg $locked 'X').KeyExisted)
    Check 'olmayan anahtar hâlâ KeyExisted=false döner' (-not (Read-Reg "$K\YokBoyle" 'X').KeyExisted)

    Write-Host '24) (default) değeri: geri yüklemede silinir, bizim açtığımız anahtar kaldırılır'
    $dk = "$K\Varsayilan"
    $before24 = Read-Reg $dk '(default)'
    Set-Reg $dk '(default)' ''
    Check 'ön koşul: (default) yazıldı' ((Get-Item $dk).GetValueNames() -contains '')
    $script:Failures = 0
    Restore-Registry @([pscustomobject]$before24) @{ "$dk|(default)" = $true } | Out-Null
    Check '(default) silindi ve boş anahtar kaldırıldı' ((-not (Test-Path $dk)) -and $script:Failures -eq 0)

    Write-Host '23) Kaldırılacak uygulamalar yedeğe birleştirilerek yazılır'
    Write-Backup ([ordered]@{ Version = 2; Registry = @(); RemovedApps = @('A') })
    Add-RemovedApps 'B', 'A'
    Check 'liste birleşti, tekrar yok' (((Get-Content $Backup -Raw | ConvertFrom-Json).RemovedApps -join ',') -eq 'A,B')

    Write-Host '19) Profil tablosu WinUtil Standard ön ayarını içerir'
    . $script -DataRoot $tmp
    $names = @($Registry | Where-Object { $_[0] -eq 'S' } | ForEach-Object { $_[2] })
    foreach ($n in 'EnableActivityFeed', 'DisableWindowsConsumerFeatures', 'DisableWpbtExecution', 'SensorPermissionState', 'AllowTelemetry',
        'HarvestContacts', 'PeriodInNanoSeconds', 'POWERSHELL_TELEMETRY_OPTOUT', 'DODownloadMode', 'TaskbarEndTask', 'SystemRestorePointCreationFrequency', 'FolderType') {
        Check "Standart: $n" ($names -contains $n)
    }
    foreach ($n in 'HibernateEnabled', 'EnabledState', 'PreventDeviceMetadataFromNetwork') { Check "Standart'ta değil (Agresif): $n" ($names -notcontains $n) }
    foreach ($svc in 'CscService', 'DiagTrack', 'MapsBroker', 'StorSvc', 'SharedAccess', 'WerSvc', 'lfsvc') { Check "Standart hizmet: $svc" ($Services.S.Contains($svc)) }
    Check 'hosts listesi sabit commit''e bağlı' ($HostsListUrl -match '/[0-9a-f]{40}/hosts$')

    Write-Host '20) Veri klasörü: korumalı ara klasörde denetlenir (sahip denetimi test için taklit edilir)'
    $root20 = Join-Path $tmp 'pd'; New-Item -ItemType Directory -Force -Path $root20 | Out-Null
    $Data = Join-Path $root20 'UMToptimizer'; $Logs = Join-Path $Data 'logs'; $Backup = Join-Path $Data 'backup.json'; $UserBackup = Join-Path $Data 'user-x.json'
    $script:untrusted = @()
    # Yönetici olmadan çalışabilsin diye bu testte geçerli kullanıcı da güvenilir sayılır ve klasör ACL'sine eklenir.
    $me = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $DataSddl = "D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;$me)"
    function Get-TrustedSids { 'S-1-5-32-544', 'S-1-5-18', $me }
    function Test-TrustedOwner([string]$Path) { $script:untrusted -notcontains (Split-Path -Leaf $Path) -and (Test-Path -LiteralPath $Path) }
    Protect-DataDir
    Check 'yeni klasör korumalı oluşturuldu' ((Test-Path $Logs) -and (Test-TrustedAcl $Data) -and -not (Test-Reparse $Data))
    Set-Content $Backup '{"Registry":[]}'
    Protect-DataDir
    Check 'güvenilir klasör ve yedek yerinde kaldı' ((Test-Path $Backup) -and -not (Get-ChildItem $root20 -Filter '*.check-*'))
    Remove-Item $Data -Recurse -Force
    $victim20 = Join-Path $tmp 'kurban20'; New-Item -ItemType Directory -Force -Path $victim20 | Out-Null; Set-Content "$victim20\x.txt" 'x'
    cmd.exe /c mklink /J "$Data" "$victim20" | Out-Null
    Protect-DataDir
    Check 'bağlantı kaldırıldı, hedefine dokunulmadı' ((Test-Path "$victim20\x.txt") -and -not (Test-Reparse $Data) -and (Test-TrustedAcl $Data))
    Check 'bağlantı hedefinin ACL''si değişmedi' ((Get-Acl $victim20).Sddl -notmatch 'D:PAI')
    Set-Content $Backup '{"Registry":[]}'
    $script:untrusted = @('d')
    Protect-DataDir
    Check 'güvenilmeyen klasör kenara alındı, yenisi boş' ((-not (Test-Path $Backup)) -and [bool](Get-ChildItem $root20 -Filter 'UMToptimizer.untrusted-*'))
    # Önceki çalıştırma ara klasördeyken kesildiyse yedek oradan geri alınır.
    $script:untrusted = @()
    Remove-Item $Data -Recurse -Force
    $stage20 = "$Data.check-yarim"; New-ProtectedDir $stage20; New-ProtectedDir "$stage20\d"; Set-Content "$stage20\d\backup.json" '{"Registry":[]}'
    Protect-DataDir 6>$null
    Check 'yarıda kalan ara klasördeki yedek geri alındı' ((Test-Path $Backup) -and -not (Test-Path $stage20))
}
catch {
    # Beklenmeyen bir hata kalan testleri atlatır; sessizce "hepsi geçti" denmemeli.
    Write-Host "  ✗ BEKLENMEYEN HATA: $($_.Exception.Message) ($($_.InvocationInfo.PositionMessage))" -ForegroundColor Red
    $fail++
}
finally {
    Remove-Item $K -Recurse -Force -ErrorAction SilentlyContinue
    icacls.exe $tmp /reset /T /C /Q 2>$null | Out-Null
    if (Get-Command Remove-Links -ErrorAction SilentlyContinue) { Remove-Links $tmp }
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host ("Sonuç: {0}" -f $(if ($fail) { "$fail BAŞARISIZ" } else { 'hepsi geçti' }))
exit $fail
