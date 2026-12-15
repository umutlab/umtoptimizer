# Uçtan uca: gerçek profili uygular, geri yükler ve tablodaki her kayıt defteri değeri ile hizmetin ilk hâline
# döndüğünü doğrular. SİSTEMİ GERÇEKTEN DEĞİŞTİRİR: yalnızca geçici CI makinesinde (yönetici) çalıştırın.
param(
    # Ad bilerek $Mode değil: ürün betiği nokta ile yüklenince kendi param() bloğu $Mode'u boş değerle ezer.
    [ValidateSet('Standard', 'Aggressive')][string]$ProfileMode = 'Standard',
    [switch]$IUnderstandThisChangesTheSystem
)
$ErrorActionPreference = 'Stop'
if (-not $IUnderstandThisChangesTheSystem) { Write-Host 'Bu test sistemi değiştirir; yalnızca CI içinde -IUnderstandThisChangesTheSystem ile çalıştırın.'; exit 2 }
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Host 'Yönetici yetkisi gerekli.'; exit 2 }

$script = (Resolve-Path (Join-Path $PSScriptRoot '..\src\UMToptimizer\Resources\Windows\UMToptimizer-Windows.ps1')).Path
$scratch = Join-Path $env:TEMP ('umt-e2e-' + [guid]::NewGuid().ToString('N'))

# Tabloları ve okuma işlevlerini almak için betik nokta ile yüklenir (bu kipte hiçbir şey değiştirmez).
. $script -DataRoot $scratch
$ErrorActionPreference = 'Stop'
if (-not $ProfileMode) { throw 'Profil kipi nokta ile yüklemede ezildi.' }

function Get-State {
    $reg = @{}
    foreach ($r in $Registry) {
        $v = Read-Reg $r[1] $r[2]
        $value = if ($v.Value -is [byte[]]) { [BitConverter]::ToString($v.Value) } else { "$($v.Value)" }
        $reg["$($r[1])|$($r[2])"] = "$($v.Exists)|$($v.Kind)|$value"
    }
    $svc = @{}
    foreach ($name in @($Services.S.Keys) + @($Services.A.Keys)) {
        $s = Get-CimInstance Win32_Service -Filter "Name='$name'" -ErrorAction SilentlyContinue
        if ($s) { $svc[$name] = $s.StartMode }
    }
    @{ Registry = $reg; Services = $svc }
}

function Invoke-Script([string]$Run) {
    $log = Join-Path $env:ProgramData "UMToptimizer\logs\e2e-$($Run.ToLowerInvariant()).log"
    # Start-Process -PassThru, tanıtıcı önceden okunmazsa Windows PowerShell 5.1'de boş ExitCode döndürür;
    # betik doğrudan çağrılır ve çıkış kodu $LASTEXITCODE'dan okunur. Çıktı fonksiyonun dönüş değerine karışmasın.
    $ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    & $ps -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $script -Mode $Run -Yes -LogPath $log | Out-Host
    $code = $LASTEXITCODE
    Write-Host "--- $Run günlüğü (çıkış kodu $code) ---"
    if (Test-Path $log) { Get-Content $log -Encoding UTF8 | Write-Host }
    $code
}

$before = Get-State
Write-Host "Ölçülen: $($before.Registry.Count) kayıt defteri değeri, $($before.Services.Count) hizmet"

$applied = Invoke-Script $ProfileMode
# 5: uygulandı ama bazı adımlar başarısız (ör. CI makinesinde olmayan bir bileşen); geri yükleme yine tam olmalı.
if ($applied -notin 0, 5) { Write-Host "✗ $ProfileMode çıkış kodu $applied"; exit 1 }

$changed = Get-State
$touched = @($before.Registry.Keys | Where-Object { $before.Registry[$_] -ne $changed.Registry[$_] }).Count
Write-Host "Profil $touched kayıt defteri değerini değiştirdi"
if ($touched -eq 0) { Write-Host '✗ Profil hiçbir şeyi değiştirmedi; test anlamsız.'; exit 1 }

$restored = Invoke-Script 'Restore'
if ($restored -ne 0) { Write-Host "✗ Geri yükleme çıkış kodu $restored"; exit 1 }

$after = Get-State
$diff = @()
foreach ($k in $before.Registry.Keys) {
    if ($before.Registry[$k] -ne $after.Registry[$k]) { $diff += "Kayıt defteri $k : önce [$($before.Registry[$k])] sonra [$($after.Registry[$k])]" }
}
foreach ($k in $before.Services.Keys) {
    if ($before.Services[$k] -ne $after.Services[$k]) { $diff += "Hizmet $k : önce $($before.Services[$k]) sonra $($after.Services[$k])" }
}
Remove-Item $scratch -Recurse -Force -ErrorAction SilentlyContinue
if ($diff.Count -gt 0) {
    Write-Host "✗ Geri yükleme $($diff.Count) farkla bitti:"
    $diff | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "✓ $ProfileMode → Geri yükleme: $($before.Registry.Count) değer ve $($before.Services.Count) hizmet ilk hâlinde"
exit 0
