[CmdletBinding()]
param(
    [ValidateSet('Standard', 'Aggressive', 'Restore')][string]$Mode,
    [switch]$Yes,
    [switch]$RestorePoint,
    [switch]$AllowBitLocker,
    [switch]$ReenableBitLocker,
    [string]$LogPath,
    [string]$UserSid,
    [string]$DataRoot
)

# İLK deyim olmalı: Split-Path/Join-Path gibi temel cmdlet'ler de modülden otomatik yüklenir ve varsayılan arama yolunda
# kullanıcının Belgeler\WindowsPowerShell\Modules klasörü öndedir. Oraya bırakılmış aynı adlı bir modül yönetici olarak
# çalışırdı. Bu satırdan önce hiçbir cmdlet çağrılmamalı.
$env:PSModulePath = [Environment]::SystemDirectory + '\WindowsPowerShell\v1.0\Modules'

# Yükseltilmiş süreç ortam değişkenlerini çağırandan devralır; yükseltilmemiş bir program WINDIR/ProgramData/PSModulePath'i
# değiştirerek yönetici olarak çalışacak programları kendi dosyalarına yönlendirebilirdi. Yollar API'den/HKLM'den alınır.
$Sys32 = [Environment]::SystemDirectory
$WinDir = Split-Path -Parent $Sys32
$SysDrive = $WinDir.Substring(0, 2)
if (-not $DataRoot) {
    $pd = try { (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList' -ErrorAction Stop).ProgramData } catch { $null }
    $pd = if ($pd) { $pd -ireplace '%SystemDrive%', $SysDrive } else { "$SysDrive\ProgramData" }
    if ($pd -match '%' -or -not [IO.Path]::IsPathRooted($pd)) { $pd = "$SysDrive\ProgramData" }
    $DataRoot = Join-Path $pd 'UMToptimizer'
}

$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
$Data = $DataRoot
$Backup = Join-Path $Data 'backup.json'
$Logs = Join-Path $Data 'logs'
$HostsFile = Join-Path $Sys32 'drivers\etc\hosts'
$Dism = Join-Path $Sys32 'Dism.exe'
# Yönetici betiğinde PATH üzerinden program aranmaz (PATH'e yazılabilir klasör eklenmiş olabilir).
$Icacls = Join-Path $Sys32 'icacls.exe'; $ScExe = Join-Path $Sys32 'sc.exe'; $Powercfg = Join-Path $Sys32 'powercfg.exe'
$Netsh = Join-Path $Sys32 'netsh.exe'; $Ipconfig = Join-Path $Sys32 'ipconfig.exe'; $RegExe = Join-Path $Sys32 'reg.exe'
$script:Failures = 0
$HostsBegin = '# >>> UMToptimizer Adobe block list'
$HostsEnd = '# <<< UMToptimizer'
$HostsListUrl = 'https://raw.githubusercontent.com/Ruddernation-Designs/Adobe-URL-Block-List/3512d922db8106b3e704c60fe45f09e353162c20/hosts'
$ValidKinds = 'String', 'ExpandString', 'Binary', 'DWord', 'QWord', 'MultiString'

$full = if ($LogPath) { [IO.Path]::GetFullPath($LogPath) } else { '' }
if (-not $full.StartsWith($Logs + '\', [StringComparison]::OrdinalIgnoreCase) -or $full.Contains('..')) { $LogPath = Join-Path $Logs 'windows.log' }

function Log([string]$Message) {
    $line = '[{0:HH:mm:ss}] {1}' -f (Get-Date), $Message
    Write-Host $line
    try { Add-Content -LiteralPath $LogPath -Value $line -Encoding UTF8 -ErrorAction Stop } catch { }
}

function Test-Link([string]$Path) {
    try { [bool]([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) } catch { $false }
}

function Remove-Link([string]$Path) {
    try {
        if ([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::Directory) { [IO.Directory]::Delete($Path) } else { [IO.File]::Delete($Path) }
    } catch { }
}

function Remove-Links([string]$Path) {
    try { $entries = @([IO.Directory]::EnumerateFileSystemEntries($Path)) } catch { return }
    foreach ($e in $entries) {
        try {
            $a = [IO.File]::GetAttributes($e)
            if ($a -band [IO.FileAttributes]::ReparsePoint) { Remove-Link $e }
            elseif ($a -band [IO.FileAttributes]::Directory) { Remove-Links $e }
        } catch { }
    }
}

# Yalnızca Yöneticiler, SYSTEM ve TrustedInstaller. Çağıran kullanıcının kendi SID'i güvenilir sayılmaz: bölünmüş
# belirteçli bir yöneticide yükseltilmemiş (orta bütünlük) işlem de aynı SID'e sahiptir ve yedeği önceden yerleştirebilirdi.
function Get-TrustedSids { 'S-1-5-32-544', 'S-1-5-18', 'S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464' }

function Test-TrustedOwner([string]$Path) {
    try {
        (Get-Acl -LiteralPath $Path -ErrorAction Stop).GetOwner([Security.Principal.SecurityIdentifier]).Value -in (Get-TrustedSids)
    } catch { $false }
}

function Test-TrustedAcl([string]$Path) {
    try {
        $write = [Security.AccessControl.FileSystemRights]'Write, Delete, DeleteSubdirectoriesAndFiles, ChangePermissions, TakeOwnership'
        $trusted = Get-TrustedSids
        foreach ($r in (Get-Acl -LiteralPath $Path -ErrorAction Stop).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier])) {
            $bits = [int]$r.FileSystemRights
            if ($r.AccessControlType -eq 'Allow' -and (($bits -band [int]$write) -or ($bits -band 0x50000000)) -and $r.IdentityReference.Value -notin $trusted) { return $false }
        }
        $true
    } catch { $false }
}

# SYSTEM ve Yöneticiler: tam; Kullanıcılar: yalnızca okuma (uygulama yedek tarihini gösterebilsin).
$DataSddl = 'D:PAI(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)'


function Test-Reparse([string]$Path) { [bool]([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint) }

# Klasör, korumalı güvenlik tanımlayıcısıyla TEK adımda oluşturulur (önce oluşturup sonra ACL vermek yarış penceresi açar).
# Aynı anda biri aynı adla klasör açtıysa CreateDirectory onu döndürür; sahip/ACL denetimi bunu yakalar ve işlem durur.
function New-ProtectedDir([string]$Path) {
    $sd = New-Object Security.AccessControl.DirectorySecurity
    $sd.SetSecurityDescriptorSddlForm($DataSddl, [Security.AccessControl.AccessControlSections]::Access)
    [void][IO.Directory]::CreateDirectory($Path, $sd)
    if ((Test-Reparse $Path) -or -not ((Test-TrustedOwner $Path) -and (Test-TrustedAcl $Path))) { throw "Korumalı klasör oluşturulamadı: $Path" }
}

function Protect-DataDir {
    # Önceki çalıştırma ara klasördeyken kesildiyse yedekler orada kalmış olabilir: ara klasör bizim korumalı
    # klasörümüzse (güvenilir sahip/ACL, bağlantı değil) içerik yerine alınır; içerik aşağıda yeniden denetlenir.
    if (-not (Test-Path -LiteralPath $Data)) {
        $left = Get-ChildItem -LiteralPath (Split-Path -Parent $Data) -Directory -Filter "$(Split-Path -Leaf $Data).check-*" -ErrorAction SilentlyContinue |
            Where-Object { -not (Test-Link $_.FullName) -and (Test-TrustedOwner $_.FullName) -and (Test-TrustedAcl $_.FullName) -and (Test-Path -LiteralPath (Join-Path $_.FullName 'd')) } |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($left) {
            [IO.Directory]::Move((Join-Path $left.FullName 'd'), $Data)
            try { [IO.Directory]::Delete($left.FullName) } catch { Log "Boş ara klasör silinemedi: $($left.FullName)" }
            Log "Yarıda kalmış önceki denetimden veri klasörü geri alındı: $($left.FullName)"
        }
    }
    if (Test-Path -LiteralPath $Data) {
        # Var olan klasör önce bizim korumalı ara klasörümüze taşınır (bağlantıysa bağlantının kendisi taşınır). Orada
        # kimse onu başka bir şeyle değiştiremez; denetim ile karar arasında yarış penceresi kalmaz.
        $stage = '{0}.check-{1}' -f $Data, [guid]::NewGuid().ToString('N')
        New-ProtectedDir $stage
        $inner = Join-Path $stage 'd'
        try { [IO.Directory]::Move($Data, $inner) }
        catch {
            [IO.Directory]::Delete($stage)
            throw "Veri klasörü şu an kullanımda (açık bir günlük dosyası ya da virüs tarayıcısı olabilir); hiçbir değişiklik yapılmadı. Biraz sonra tekrar dene. ($($_.Exception.Message))"
        }
        if (Test-Reparse $inner) {
            [IO.Directory]::Delete($inner); [IO.Directory]::Delete($stage)
            Log 'Veri klasörü yerinde bir bağlantı (junction/symlink) vardı; bağlantı kaldırıldı, hedefine dokunulmadı.'
        } elseif ((Test-TrustedOwner $inner) -and (Test-TrustedAcl $inner)) {
            try { [IO.Directory]::Move($inner, $Data) }
            catch { throw "Veri klasörü yerine geri taşınamadı (aynı adla yeni bir klasör açılmış olabilir). Yedekler burada korunuyor: $inner" }
            [IO.Directory]::Delete($stage)
        } else {
            $aside = '{0}.untrusted-{1:yyyyMMdd-HHmmss}' -f $Data, (Get-Date)
            [IO.Directory]::Move($stage, $aside)
            Log "Veri klasörü güvenilir bir hesaba ait değildi; içindekiler kullanılmadı ve $aside klasörüne taşındı."
        }
    }
    if (Test-Path -LiteralPath $Data) {
        if ((Test-Reparse $Data) -or -not ((Test-TrustedOwner $Data) -and (Test-TrustedAcl $Data))) { throw 'Veri klasörü korunamadı; hiçbir değişiklik yapılmadı.' }
    } else { New-ProtectedDir $Data }
    Remove-Links $Data
    New-Item -ItemType Directory -Force -Path $Logs | Out-Null
    foreach ($f in @($Backup, $UserBackup)) {
        if ((Test-Path -LiteralPath $f) -and ((Test-Link $f) -or -not (Test-TrustedOwner $f))) {
            Move-Item -LiteralPath $f -Destination ('{0}.untrusted-{1:yyyyMMdd-HHmmss}' -f $f, (Get-Date)) -Force
            Log "Güvenilmeyen yedek kullanılmadı ve ayrı bir dosyaya taşındı: $f"
        }
    }
}

function Write-Backup($Object, [string]$Path = $Backup) {
    $tmp = "$Path.tmp"
    $Object | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $tmp -Encoding UTF8 -ErrorAction Stop
    $check = Get-Content -LiteralPath $tmp -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
    if ($null -eq $check.Registry) { throw 'Yedek doğrulanamadı.' }
    Move-Item -LiteralPath $tmp -Destination $Path -Force -ErrorAction Stop
}

function Read-Backup([string]$Path) {
    try { $b = Get-Content -LiteralPath $Path -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop } catch { return $null }
    if ($null -eq $b.Registry) { return $null }
    $b
}

# Kişisel (HKCU) ayarlar kullanıcıya göre ayrı dosyada yedeklenir: ortak backup.json'a yazılsaydı ikinci kullanıcının
# orijinal değerleri hiç kaydedilmez, geri yüklemede birinin değerleri ötekinin kayıt defterine yazılırdı.
$Hkcu = 'HKCU:'; $HkcuClasses = 'HKCU:\Software\Classes'
$TargetSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
if ($UserSid -match '^S-1-(5-21|12-1)(-\d+){1,8}$' -and $UserSid -ne $TargetSid -and (Test-Path "Registry::HKEY_USERS\$UserSid")) {
    $Hkcu = "Registry::HKEY_USERS\$UserSid"
    $HkcuClasses = "Registry::HKEY_USERS\${UserSid}_Classes"
    $TargetSid = $UserSid
}
$UserBackup = Join-Path $Data "user-$TargetSid.json"
$BagKeys = 'HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags', 'HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\BagMRU'

function Test-UserKey([string]$Path) { $Path -like 'HKCU:*' }

# PowerShell yolunu reg.exe yoluna çevirir (HKCU: → HKCU, Registry::HKEY_USERS\x → HKU\x).
function ConvertTo-RegExePath([string]$Path) {
    $p = Resolve-Key $Path
    if ($p -like 'Registry::HKEY_USERS\*') { return 'HKU\' + $p.Substring(21) }
    if ($p -like 'HKCU:\*') { return 'HKCU\' + $p.Substring(6) }
    throw "Beklenmeyen kayıt defteri yolu: $p"
}
function Resolve-Key([string]$Path) {
    if ($Path -like 'HKCU:\Software\Classes*') { return $HkcuClasses + $Path.Substring(22) }
    if ($Path -like 'HKCU:*') { return $Hkcu + $Path.Substring(5) }
    $Path
}

function Step([string]$What, [scriptblock]$Do) {
    try { & $Do | Out-Null; Log "✓ $What" } catch { $script:Failures++; Log "✗ ${What}: $($_.Exception.Message)" }
}

function Invoke-Timed([string]$File, [string]$Arguments, [int]$TimeoutSec = 300) {
    $p = Start-Process -FilePath $File -ArgumentList $Arguments -PassThru -WindowStyle Hidden -ErrorAction Stop
    $null = $p.Handle
    if (-not $p.WaitForExit($TimeoutSec * 1000)) {
        & (Join-Path $Sys32 'taskkill.exe') /PID $p.Id /T /F 2>&1 | Out-Null
        throw "$TimeoutSec saniyede bitmedi; durduruldu, sonraki adıma geçiliyor."
    }
    $p.ExitCode
}

$P = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows'
$LM = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion'
$CU = 'HKCU:\Software\Microsoft\Windows\CurrentVersion'
$Adv = "$CU\Explorer\Advanced"
$Desk = 'HKCU:\Control Panel\Desktop'
$Edge = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge'
$Brave = 'HKLM:\SOFTWARE\Policies\BraveSoftware\Brave'

# Tablo: @(düzey, yol, ad, değer). S = Standart (WinUtil "Standard" ön ayarında işaretli olanlar), A = yalnızca Agresif.
# Değer $null ise uygulamada değer SİLİNİR (WinUtil <RemoveEntry>). Her girdinin ilk hâli yedeklenir ve geri yüklenir.
$Registry = @(
    # Activity History - Disable
    , @('S', "$P\System", 'EnableActivityFeed', 0)
    , @('S', "$P\System", 'PublishUserActivities', 0)
    , @('S', "$P\System", 'UploadUserActivities', 0)
    # WPBT - Disable
    , @('S', 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager', 'DisableWpbtExecution', 1)
    # ConsumerFeatures - Disable
    , @('S', "$P\CloudContent", 'DisableWindowsConsumerFeatures', 1)
    # Location Tracking - Disable (+ lfsvc hizmeti)
    , @('S', "$LM\CapabilityAccessManager\ConsentStore\location", 'Value', 'Deny')
    , @('S', 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}', 'SensorPermissionState', 0)
    , @('S', 'HKLM:\SYSTEM\Maps', 'AutoUpdateEnabled', 0)
    # End Task With Right Click - Enable
    , @('S', "$Adv\TaskbarDeveloperSettings", 'TaskbarEndTask', 1)
    # Telemetry - Disable (+ DiagTrack/WerSvc hizmetleri, Defender örnek gönderimi)
    , @('S', "$P\DataCollection", 'AllowTelemetry', 0)
    , @('S', "$LM\Policies\DataCollection", 'AllowTelemetry', 0)
    , @('S', $Adv, 'Start_TrackProgs', 0)
    , @('S', "$CU\AdvertisingInfo", 'Enabled', 0)
    , @('S', "$CU\Privacy", 'TailoredExperiencesWithDiagnosticDataEnabled', 0)
    , @('S', 'HKCU:\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy', 'HasAccepted', 0)
    , @('S', 'HKCU:\Software\Microsoft\Input\TIPC', 'Enabled', 0)
    , @('S', 'HKCU:\Software\Microsoft\InputPersonalization', 'RestrictImplicitInkCollection', 1)
    , @('S', 'HKCU:\Software\Microsoft\InputPersonalization', 'RestrictImplicitTextCollection', 1)
    , @('S', 'HKCU:\Software\Microsoft\InputPersonalization\TrainedDataStore', 'HarvestContacts', 0)
    , @('S', 'HKCU:\Software\Microsoft\Personalization\Settings', 'AcceptedPrivacyPolicy', 0)
    , @('S', 'HKCU:\Software\Microsoft\Siuf\Rules', 'NumberOfSIUFInPeriod', 0)
    , @('S', 'HKCU:\Software\Microsoft\Siuf\Rules', 'PeriodInNanoSeconds', $null)
    , @('S', 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment', 'POWERSHELL_TELEMETRY_OPTOUT', '1')
    # Delivery Optimization - Disable
    , @('S', "$P\DeliveryOptimization", 'DODownloadMode', 0)
    # Restore Point - Create
    , @('S', 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore', 'SystemRestorePointCreationFrequency', 0)
    # File Explorer Automatic Folder Discovery - Disable (Bags/BagMRU ayrıca .reg olarak yedeklenir)
    , @('S', 'HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell', 'FolderType', 'NotSpecified')
    # --- Agresif: WinUtil "Advanced" ön ayarı ve "Advanced Tweaks - CAUTION" ---
    , @('A', "$P\Device Metadata", 'PreventDeviceMetadataFromNetwork', 1)
    , @('A', 'HKLM:\SYSTEM\CurrentControlSet\Control\FeatureManagement\Overrides\8\3036241548', 'EnabledState', 1)
    , @('A', "$LM\Explorer\FlyoutMenuSettings", 'ShowHibernateOption', 0)
    , @('A', 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power', 'HibernateEnabled', 0)
    , @('A', "$P\Windows Search", 'AllowSearchToUseLocation', 0)
    , @('A', "$P\Windows Search", 'DisableWebSearch', 1)
    , @('A', "$P\Explorer", 'DisableNotificationCenter', 1)
    , @('A', 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh', 'AllowNewsAndInterests', 0)
    , @('A', "$P\WindowsCopilot", 'TurnOffWindowsCopilot', 1)
    , @('A', "$CU\BackgroundAccessApplications", 'GlobalUserDisabled', 1)
    , @('A', 'HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters', 'DisabledComponents', 255)
    , @('A', "$CU\StorageSense\Parameters\StoragePolicy", '01', 0)
    , @('A', 'HKCU:\Software\Policies\Microsoft\Windows\Explorer', 'DisableNotificationCenter', 1)
    , @('A', "$CU\PushNotifications", 'ToastEnabled', 0)
    , @('A', 'HKCU:\Software\Classes\CLSID\{f874310e-b6b7-47dc-bc84-b9e6b38f5903}', 'System.IsPinnedToNameSpaceTree', 0)
    , @('A', 'HKCU:\Software\Classes\CLSID\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}', 'System.IsPinnedToNameSpaceTree', 0)
    , @('A', $Adv, 'LaunchTo', 1)
    , @('A', $Adv, 'TaskbarAnimations', 0)
    , @('A', $Adv, 'ListviewShadow', 0)
    , @('A', $Adv, 'ListviewAlphaSelect', 0)
    , @('A', $Adv, 'TaskbarMn', 0)
    , @('A', 'HKCU:\Software\Microsoft\Windows\DWM', 'EnableAeroPeek', 0)
    , @('A', "$CU\Explorer\VisualEffects", 'VisualFXSetting', 3)
    , @('A', $Desk, 'DragFullWindows', '0')
    , @('A', $Desk, 'MenuShowDelay', '200')
    , @('A', $Desk, 'UserPreferencesMask', [byte[]](144, 18, 3, 128, 16, 0, 0, 0))
    , @('A', "$Desk\WindowMetrics", 'MinAnimate', '0')
    , @('A', 'HKCU:\Control Panel\Keyboard', 'KeyboardDelay', '0')
    , @('A', 'HKCU:\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32', '(default)', '')
    , @('A', "$Edge\ExtensionInstallBlocklist", '1', 'ofefcgjbeghpigppfmkologfjadafddi')
    , @('A', 'HKLM:\SOFTWARE\Policies\Microsoft\EdgeUpdate', 'CreateDesktopShortcutDefault', 0)
    , @('A', "$LM\Policies\Explorer", 'SettingsPageVisibility', 'hide:aicomponents')
    , @('A', 'HKLM:\SOFTWARE\Policies\WindowsNotepad', 'DisableAIFeatures', 1)
    , @('A', "$LM\DriverSearching", 'SearchOrderConfig', 0)
    , @('A', "$LM\Device Installer", 'DisableCoInstallers', 1)
)
$Registry += 'PersonalizationReportingEnabled', 'ShowRecommendationsEnabled', 'UserFeedbackAllowed', 'AlternateErrorPagesEnabled',
    'EdgeCollectionsEnabled', 'EdgeShoppingAssistantEnabled', 'MicrosoftEdgeInsiderPromotionEnabled', 'ShowMicrosoftRewards',
    'WebWidgetAllowed', 'DiagnosticData', 'EdgeAssetDeliveryServiceEnabled', 'WalletDonationEnabled', 'DefaultBrowserSettingsCampaignEnabled' |
    ForEach-Object { , @('A', $Edge, $_, 0) }
$Registry += @(@('A', $Edge, 'HideFirstRunExperience', 1), @('A', $Edge, 'ConfigureDoNotTrack', 1))
$Registry += 'BraveRewardsDisabled', 'BraveWalletDisabled', 'BraveVPNDisabled', 'BraveNewsDisabled', 'BraveTalkDisabled', 'TorDisabled' |
    ForEach-Object { , @('A', $Brave, $_, 1) }
$Registry += 'BraveAIChatEnabled', 'BraveStatsPingEnabled', 'BraveP3AEnabled', 'UrlKeyedAnonymizedDataCollectionEnabled',
    'SafeBrowsingExtendedReportingEnabled', 'MetricsReportingEnabled' | ForEach-Object { , @('A', $Brave, $_, 0) }

$Services = @{
    S = [ordered]@{ CscService = 'disabled'; DiagTrack = 'disabled'; MapsBroker = 'demand'; StorSvc = 'demand'; SharedAccess = 'disabled'; WerSvc = 'disabled'; lfsvc = 'disabled' }
    A = [ordered]@{ RetailDemo = 'disabled'; SysMain = 'disabled'; WSearch = 'disabled'; DoSvc = 'demand'; OneSyncSvc = 'disabled'; WSAIFabricSvc = 'disabled' }
}

# Yalnızca Microsoft Store kimliği doğrulanmış uygulamalar kaldırılır: geri yükleme her birini yeniden kurabilmeli
# (eşleme: Core/AppReinstall.cs → StoreIds).
$OptionalApps = 'Microsoft.BingNews', 'Microsoft.BingWeather', 'Microsoft.GetHelp', 'Microsoft.MicrosoftOfficeHub',
    'Microsoft.Todos', 'Microsoft.WindowsFeedbackHub', 'Microsoft.YourPhone', 'Microsoft.ZuneMusic', 'Microsoft.ZuneVideo',
    'MicrosoftCorporationII.QuickAssist', 'Microsoft.Windows.DevHome', 'Microsoft.Copilot'

function Set-Reg($Path, $Name, $Value, $Kind) {
    $Path = Resolve-Key $Path
    if ($null -eq $Value) {
        # GetValueNames() varsayılan değeri '' olarak verir; tablo onu '(default)' diye adlandırır.
        $n = if ($Name -eq '(default)') { '' } else { $Name }
        $key = Get-Item -LiteralPath $Path -ErrorAction SilentlyContinue
        if ($key -and ($key.GetValueNames() -contains $n)) {
            # Remove-ItemProperty (PS 5.1) '(default)' değerini silemez; değer yazılabilir .NET anahtarı üzerinden silinir.
            $hive, $sub = $key.Name -split '\\', 2
            $base = [Microsoft.Win32.RegistryKey]::OpenBaseKey(@{ HKEY_LOCAL_MACHINE = 'LocalMachine'; HKEY_CURRENT_USER = 'CurrentUser'; HKEY_USERS = 'Users'; HKEY_CLASSES_ROOT = 'ClassesRoot' }[$hive], 'Default')
            $w = $base.OpenSubKey($sub, $true)
            if (-not $w) { throw "Kayıt defteri anahtarı yazmak için açılamadı: $Path" }
            try { $w.DeleteValue($n) } finally { $w.Close(); $base.Close() }
        }
        return
    }
    if (-not $Kind) { $Kind = if ($Value -is [byte[]]) { 'Binary' } elseif ($Value -is [int]) { 'DWord' } else { 'String' } }
    if (-not (Test-Path -LiteralPath $Path)) { New-Item -Path $Path -Force -ErrorAction Stop | Out-Null }
    New-ItemProperty -LiteralPath $Path -Name $Name -Value $Value -PropertyType $Kind -Force -ErrorAction Stop | Out-Null
}

# Anahtar yoksa "yoktu" kaydedilir; okunamıyorsa (erişim reddi vb.) hata fırlatılır: okunamayan değer "yoktu" sayılıp
# geri yüklemede silinmemeli.
function Read-Reg($Path, $Name) {
    $key = try { Get-Item -LiteralPath (Resolve-Key $Path) -ErrorAction Stop }
    catch [Management.Automation.ItemNotFoundException] { $null }
    catch { throw "Kayıt defteri okunamadı: $Path ($($_.Exception.Message))" }
    $n = if ($Name -eq '(default)') { '' } else { $Name }
    $item = [ordered]@{ Path = $Path; Name = $Name; KeyExisted = [bool]$key; Exists = $false }
    if ($key -and ($key.GetValueNames() -contains $n)) {
        $item.Exists = $true
        $item.Kind = $key.GetValueKind($n).ToString()
        $item.Value = $key.GetValue($n, $null, 'DoNotExpandEnvironmentNames')
    }
    $item
}

function Set-ServiceStart($Name, $Start) {
    if (-not (Get-Service -Name $Name -ErrorAction SilentlyContinue)) { return }
    $out = & $ScExe config $Name start= $Start 2>&1
    $ok = $LASTEXITCODE -eq 0
    if (-not $ok) {
        $want = @{ disabled = 'Disabled'; demand = 'Manual'; auto = 'Auto'; 'delayed-auto' = 'Auto' }[$Start]
        $ok = (Get-CimInstance Win32_Service -Filter "Name='$Name'" -ErrorAction SilentlyContinue).StartMode -eq $want
    }
    if ($ok) { Log "✓ Hizmet $Name → $Start" } else { $script:Failures++; Log "✗ Hizmet ${Name}: $out" }
}

function Remove-Apps([string[]]$Names) {
    try {
        $provisioned = @(Get-AppxProvisionedPackage -Online -ErrorAction Stop)
        $installed = @(Get-AppxPackage -AllUsers -ErrorAction Stop)
    } catch { $script:Failures++; Log "✗ Uygulama listesi okunamadı; uygulamalar kaldırılmadı: $($_.Exception.Message)"; return }
    $present = @($Names | Where-Object { $n = $_; ($installed | Where-Object Name -EQ $n) -or ($provisioned | Where-Object DisplayName -EQ $n) })
    if ($present.Count -eq 0) { return }
    try { Add-RemovedApps $present }
    catch { $script:Failures++; Log "✗ Kaldırılacak uygulamalar yedeğe yazılamadı; uygulamalar kaldırılmadı: $($_.Exception.Message)"; return }
    foreach ($n in $present) {
        foreach ($pkg in @($installed | Where-Object Name -EQ $n)) {
            try { Remove-AppxPackage -Package $pkg.PackageFullName -AllUsers -ErrorAction Stop; Log "✓ Uygulama kaldırıldı: $($pkg.Name)" }
            catch { $script:Failures++; Log "✗ Uygulama kaldırılamadı: $($pkg.Name): $($_.Exception.Message)" }
        }
        foreach ($pkg in @($provisioned | Where-Object DisplayName -EQ $n)) {
            try { Remove-AppxProvisionedPackage -Online -PackageName $pkg.PackageName -ErrorAction Stop | Out-Null; Log "✓ Hazır paket kaldırıldı: $n" }
            catch { $script:Failures++; Log "✗ Hazır paket kaldırılamadı: ${n}: $($_.Exception.Message)" }
        }
    }
}

function Test-BitLockerOn {
    try { $v = Get-BitLockerVolume -MountPoint $SysDrive -ErrorAction Stop; $v.ProtectionStatus -eq 'On' -or $v.VolumeStatus -eq 'FullyEncrypted' } catch { $false }
}

function Test-HostsBlock { (Get-Content -LiteralPath $HostsFile -Raw -ErrorAction SilentlyContinue) -match [regex]::Escape($HostsBegin) }

function Select-BlockLines([string]$Text) {
    @($Text -split '\r?\n' | ForEach-Object { $_.Trim() } |
        Where-Object { $_ -match '^(0\.0\.0\.0|127\.0\.0\.1)\s+(?=[A-Za-z0-9.-]*adobe)[A-Za-z0-9][A-Za-z0-9.-]{0,252}$' } |
        Select-Object -Unique -First 5000)
}

# Windows\Temp temizliği (WinUtil "Temporary Files - Remove"). Yönetici olarak çalıştığımız ve klasöre herkes yazabildiği
# için alt klasörlere HİÇ girilmez: yalnızca üst düzeydeki eski dosyalar ve boş klasörler silinir. Yol denetimi ile silme
# arasında bir klasörün bağlantıya çevrilmesi (yarış) böylece sistem dosyalarını sildiremez. Son 24 saattekiler korunur.
function Remove-OldTempFiles([string]$Dir, [datetime]$Cutoff) {
    $n = 0
    try { $entries = @([IO.Directory]::EnumerateFileSystemEntries($Dir)) } catch { return 0 }
    foreach ($e in $entries) {
        try {
            $a = [IO.File]::GetAttributes($e)
            if ($a -band ([IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::ReadOnly -bor [IO.FileAttributes]::System)) { continue }
            if ($a -band [IO.FileAttributes]::Directory) {
                # Özyinelemesiz silme: klasör boş değilse hata verir, bağlantıya dönüştürülmüşse yalnızca bağlantıyı kaldırır.
                if ([IO.Directory]::GetLastWriteTime($e) -lt $Cutoff) { [IO.Directory]::Delete($e) }
            } elseif ([IO.File]::GetLastWriteTime($e) -lt $Cutoff) {
                [IO.File]::Delete($e); $n++
            }
        } catch { }
    }
    $n
}

# Gezgin klasör görünümü veritabanı (Bags/BagMRU) WinUtil'de geri dönüşsüz silinir; burada önce .reg olarak dışa aktarılır.
function Export-Bags {
    $tag = $TargetSid -replace '[^A-Za-z0-9-]', ''
    for ($i = 0; $i -lt $BagKeys.Count; $i++) {
        if (-not (Test-Path -LiteralPath (Resolve-Key $BagKeys[$i]))) { continue }
        $name = "bags-$tag-$i.reg"
        & $RegExe export (ConvertTo-RegExePath $BagKeys[$i]) (Join-Path $Data $name) /y 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Klasör görünümü yedeği alınamadı: $($BagKeys[$i])" }
        [ordered]@{ Key = $BagKeys[$i]; File = $name; Hash = Get-Sha256 (Join-Path $Data $name) }
    }
}

function Get-Sha256([string]$Path) {
    $h = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($h.ComputeHash([IO.File]::ReadAllBytes($Path))).Replace('-', '') } finally { $h.Dispose() }
}

# reg import her yere yazabildiği için .reg dosyası üç kez denetlenir: dışa aktarımdaki SHA-256 özeti, UTF-16 biçimi
# (REGEDIT4/ANSI dosyası satır denetimini atlatamasın) ve her [anahtar] satırının yedeklenen anahtarın altında olması.
function Test-BagFile([string]$File, [string]$Hash, [string]$Root) {
    $bytes = [IO.File]::ReadAllBytes($File)
    if (-not $Hash -or (Get-Sha256 $File) -ne $Hash) { return 'özet tutmuyor' }
    if ($bytes.Length -lt 2 -or $bytes[0] -ne 0xFF -or $bytes[1] -ne 0xFE) { return 'UTF-16 değil' }
    $lines = [Text.Encoding]::Unicode.GetString($bytes, 2, $bytes.Length - 2) -split "`r?`n"
    if ($lines[0].Trim() -ne 'Windows Registry Editor Version 5.00') { return 'başlık geçersiz' }
    foreach ($l in $lines) {
        $t = $l.Trim()
        if (-not $t.StartsWith('[')) { continue }
        $h = $t.TrimStart('[').TrimStart('-').TrimEnd(']')
        if (-not ($h -eq $Root -or $h.StartsWith("$Root\", [StringComparison]::OrdinalIgnoreCase))) { return "başka anahtara yazıyor ($h)" }
    }
    $null
}

function Get-RegRoot([string]$Path) {
    $p = ConvertTo-RegExePath $Path
    if ($p -like 'HKU\*') { 'HKEY_USERS\' + $p.Substring(4) } else { 'HKEY_CURRENT_USER\' + $p.Substring(5) }
}

function Restore-Bags($Entries) {
    foreach ($k in $BagKeys) { Remove-Item -LiteralPath (Resolve-Key $k) -Recurse -Force -ErrorAction SilentlyContinue }
    foreach ($e in @($Entries)) {
        $file = Join-Path $Data "$($e.File)"
        if ($BagKeys -notcontains $e.Key -or "$($e.File)" -notmatch '^bags-[A-Za-z0-9-]+-\d\.reg$' -or -not (Test-Path -LiteralPath $file)) {
            $script:Failures++; Log "✗ Klasör görünümü yedeği geçersiz ya da eksik: $($e.File)"; continue
        }
        $why = Test-BagFile $file "$($e.Hash)" (Get-RegRoot $e.Key)
        if ($why) { $script:Failures++; Log "✗ Klasör görünümü yedeği içe aktarılmadı ($why): $($e.File)"; continue }
        Step "Klasör görünümü geri yüklendi: $($e.Key.Split('\')[-1])" {
            & $RegExe import $file 2>&1 | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "reg import çıkış kodu $LASTEXITCODE" }
        }
    }
}

function Get-RecallEnabled {
    try { (Get-WindowsOptionalFeature -Online -FeatureName Recall -ErrorAction Stop).State -eq 'Enabled' } catch { $null }
}

# Yedek dosyası var ama okunamıyorsa (bozuk/yarım) yeniden yedek ALINMAZ: cihaz zaten değiştirilmiş olabilir ve o
# değerler "orijinal" diye kaydedilirse geri yükleme hiçbir şeyi geri alamaz. Hiçbir şey değiştirilmeden durulur.
function Assert-Readable([string]$Path) {
    if (Test-Path -LiteralPath $Path) {
        throw "Önceki yedek okunamadı: $Path. Hiçbir ayar değiştirilmedi. Dosyayı kontrol edin; yedek gerçekten kullanılamazsa silip tekrar deneyin."
    }
}

function Get-ServiceState([string]$Name) {
    $s = Get-CimInstance Win32_Service -Filter "Name='$Name'" -ErrorAction Stop
    if ($s) { [ordered]@{ Name = $Name; StartMode = $s.StartMode; Delayed = [bool]$s.DelayedAutoStart } }
}

# IPv6/ayrılmış depolama/Defender durumu okunamazsa $null yazılır ve Apply-Profile o adımı DEĞİŞTİRMEZ
# (okunamayan durum geri yüklenemez).
function Get-IPv6State {
    try { , @(Get-NetAdapterBinding -ComponentID ms_tcpip6 -ErrorAction Stop | ForEach-Object { [ordered]@{ Name = $_.Name; Enabled = $_.Enabled } }) } catch { $null }
}

# Önceki sürümlerin yedeğinde olmayan tablo satırları/hizmetler eklenir. Bu değerlere önceki sürümler hiç dokunmadığı
# için şu anki değerleri hâlâ orijinaldir; eklenmezse yeni satırların değişikliği hiçbir zaman geri alınamazdı.
function Add-MissingEntries($Saved, [object[]]$Rows) {
    $have = @{}; foreach ($r in @($Saved.Registry)) { $have["$($r.Path)|$($r.Name)"] = $true }
    $new = @($Rows | Where-Object { -not $have["$($_[1])|$($_[2])"] } | ForEach-Object { Read-Reg $_[1] $_[2] })
    if ($new.Count -gt 0) { $Saved | Add-Member -NotePropertyName Registry -NotePropertyValue (@($Saved.Registry) + $new) -Force }
    $new.Count
}

function Save-Backup([bool]$Aggressive = $false) {
    $names = @($Services.S.Keys) + @($Services.A.Keys)
    $machineRows = @($Registry | Where-Object { -not (Test-UserKey $_[1]) })
    $machine = Read-Backup $Backup
    if ($machine) {
        Log 'Önceki yedek korunuyor (ilk uygulamadan önceki orijinal değerler).'
        $added = Add-MissingEntries $machine $machineRows
        $haveSvc = @($machine.Services | ForEach-Object { "$($_.Name)" })
        $svc = @(foreach ($n in $names) { if ($haveSvc -notcontains $n) { Get-ServiceState $n } })
        if ($svc.Count -gt 0) { $machine | Add-Member -NotePropertyName Services -NotePropertyValue (@($machine.Services) + $svc) -Force }
        if ($added + $svc.Count -gt 0) { Write-Backup $machine; Log "✓ Yedeğe bu sürümle gelen $added ayar ve $($svc.Count) hizmet eklendi" }
    }
    else {
        Assert-Readable $Backup
        $reserved = try { "$((Get-WindowsReservedStorageState -ErrorAction Stop).ReservedStorageState)" } catch { '' }
        $defender = try { (Get-MpPreference -ErrorAction Stop).SubmitSamplesConsent } catch { $null }
        $machine = [pscustomobject][ordered]@{
            Version         = 2
            Created         = (Get-Date).ToString('o')
            Registry        = @($machineRows | ForEach-Object { Read-Reg $_[1] $_[2] })
            Services        = @(foreach ($n in $names) { Get-ServiceState $n })
            IPv6            = Get-IPv6State
            ReservedStorage = $reserved
            Defender        = $defender
            BitLockerWasOn  = Test-BitLockerOn
            Aggressive      = $false
            RecallEnabled   = $null
            RemovedApps     = @()
        }
        Write-Backup $machine
        Log "✓ Yedek kaydedildi: $Backup ($(@($machine.Registry).Count) kayıt defteri değeri, $(@($machine.Services).Count) hizmet)"
    }

    # Eski (sürüm 1) yedek kişisel ayarları da ortak dosyada tutuyordu; o durumda ayrı dosya açılmaz, çünkü cihazdaki
    # HKCU değerleri zaten değiştirilmiş olur ve "orijinal" diye kaydedilmemelidir.
    # Eski yedekte klasör görünümleri (.reg) hiç dışa aktarılmadığından Apply-Profile onları SİLMEZ ($script:BagsSaved).
    $userRows = @($Registry | Where-Object { Test-UserKey $_[1] })
    $legacy = @($machine.Registry | Where-Object { Test-UserKey $_.Path }).Count -gt 0
    $script:BagsSaved = -not $legacy
    if ($legacy) {
        $added = Add-MissingEntries $machine $userRows
        if ($added -gt 0) { Write-Backup $machine; Log "✓ Eski yedeğe bu sürümle gelen $added kişisel ayar eklendi" }
        Log 'Eski sürüm yedeği: klasör görünümleri yedekte olmadığı için temizlenmeyecek.'
    }
    else {
        $user = Read-Backup $UserBackup
        if ($user) {
            Log 'Kişisel ayarların önceki yedeği korunuyor.'
            $added = Add-MissingEntries $user $userRows
            if ($added -gt 0) { Write-Backup $user $UserBackup; Log "✓ Kişisel yedeğe bu sürümle gelen $added ayar eklendi" }
        }
        else {
            Assert-Readable $UserBackup
            $user = [ordered]@{
                Version  = 2
                Sid      = $TargetSid
                Created  = (Get-Date).ToString('o')
                Registry = @($userRows | ForEach-Object { Read-Reg $_[1] $_[2] })
                Bags     = @(Export-Bags)
            }
            Write-Backup $user $UserBackup
            Log "✓ Kişisel ayar yedeği kaydedildi ($(@($user.Registry).Count) değer, $(@($user.Bags).Count) klasör görünümü dosyası)"
        }
    }
    $script:Saved = $machine

    # Agresif işareti değişiklikten ÖNCE yazılır; yazılamazsa hiçbir şey değiştirilmez (geri yükleme IPv6/Teredo/Recall'u bilmeli).
    if ($Aggressive -and -not $machine.Aggressive) {
        $machine | Add-Member -NotePropertyName Aggressive -NotePropertyValue $true -Force
        $machine | Add-Member -NotePropertyName RecallEnabled -NotePropertyValue (Get-RecallEnabled) -Force
        Write-Backup $machine
        Log '✓ Yedeğe Agresif işareti yazıldı'
    }
}

# Uygulama KALDIRILMADAN ÖNCE yedeğe yazılır: kaldırma sonrası yazım başarısız olsaydı geri yükleme o uygulamayı
# bilmezdi. Kaldırılamayan bir uygulamanın listede kalması zararsızdır (winget "zaten kurulu" der).
function Add-RemovedApps([string[]]$Names) {
    $machine = Read-Backup $Backup
    if (-not $machine) { throw 'Yedek okunamadı.' }
    $apps = [Collections.Generic.List[string]]::new()
    foreach ($a in @($machine.RemovedApps) + @($Names)) { if ($a -and -not $apps.Contains("$a")) { $apps.Add("$a") } }
    $machine | Add-Member -NotePropertyName RemovedApps -NotePropertyValue @($apps) -Force
    Write-Backup $machine
}

# Geri yükleme noktası için Sistem Koruması açılır ve oluşturma sıklığı sınırı kaldırılır; ikisinin de ilk hâli yedeğe
# yazılır. RPSessionInterval 0 = koruma hiçbir sürücüde açık değil; değer yoksa durum bilinmez ve geri yüklemede kapatılmaz.
$SrKey = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore'
function Save-RestoreState {
    $machine = $script:Saved
    if ($machine.PSObject.Properties['SystemRestore']) { return }
    $interval = (Read-Reg $SrKey 'RPSessionInterval')
    $state = [ordered]@{
        Frequency = Read-Reg $SrKey 'SystemRestorePointCreationFrequency'
        Enabled   = if ($interval.Exists) { [int]$interval.Value -ne 0 } else { $null }
    }
    $machine | Add-Member -NotePropertyName SystemRestore -NotePropertyValue ([pscustomobject]$state) -Force
    Write-Backup $machine
}

# Sistem Koruması ve geri yükleme noktası sıklığını yedekteki ilk hâline döndürür (geri yüklemede ve oluşturulamayan
# geri yükleme noktasından sonra).
function Restore-RestoreState($Sr) {
    if (-not $Sr) { return }
    if ($Sr.Frequency) { Restore-Registry @($Sr.Frequency) @{ "$SrKey|SystemRestorePointCreationFrequency" = $true } | Out-Null }
    if ($Sr.Enabled -eq $false) {
        Step 'Sistem Koruması ilk hâline (kapalı) döndü' { Disable-ComputerRestore -Drive "$SysDrive\" -ErrorAction Stop }
    }
}

function Get-LastRestorePoint {
    try { [int](@(Get-ComputerRestorePoint -ErrorAction Stop | ForEach-Object SequenceNumber) | Measure-Object -Maximum).Maximum } catch { 0 }
}

function Restore-Registry($Entries, [hashtable]$Allowed) {
    $done = 0
    foreach ($r in @($Entries)) {
        if (-not $Allowed["$($r.Path)|$($r.Name)"] -or ($r.Exists -and $ValidKinds -notcontains $r.Kind)) { Log "✗ Yedekte izin verilmeyen girdi atlandı: $($r.Path)\$($r.Name)"; continue }
        try {
            $path = Resolve-Key $r.Path
            if ($r.Exists) {
                $v = switch ($r.Kind) { 'Binary' { [byte[]]$r.Value } 'DWord' { [int]$r.Value } 'QWord' { [long]$r.Value } 'MultiString' { [string[]]$r.Value } default { [string]$r.Value } }
                Set-Reg $r.Path $r.Name $v $r.Kind
            } elseif (Test-Path -LiteralPath $path) {
                Set-Reg $r.Path $r.Name $null
                $k = Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
                if (-not $r.KeyExisted -and $k -and $k.ValueCount -eq 0 -and $k.SubKeyCount -eq 0) { Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue }
            }
            $done++
        } catch { $script:Failures++; Log "✗ $($r.Path)\$($r.Name): $($_.Exception.Message)" }
    }
    $done
}

function Restore-All {
    $b = Read-Backup $Backup
    $u = Read-Backup $UserBackup
    if (-not $b -and -not $u) { throw "Yedek bulunamadı: $Backup" }

    $allowedReg = @{}; foreach ($t in $Registry) { $allowedReg["$($t[1])|$($t[2])"] = $true }
    $allowedSvc = @($Services.S.Keys) + @($Services.A.Keys)

    if ($u) {
        if ("$($u.Sid)" -ne $TargetSid) { Log '✗ Kişisel yedek başka bir kullanıcıya ait; atlandı.'; $u = $null }
        else {
            Log "✓ $(Restore-Registry $u.Registry $allowedReg) kişisel ayar geri yüklendi"
            if (@($u.Bags).Count -gt 0) { Restore-Bags $u.Bags }
        }
    } elseif ($b -and -not @($b.Registry | Where-Object { Test-UserKey $_.Path }).Count) {
        Log 'Bu kullanıcı için kişisel ayar yedeği yok (profil başka bir kullanıcı oturumunda uygulanmış).'
    }

    if ($b) {
        Log "✓ $(Restore-Registry $b.Registry $allowedReg) sistem ayarı geri yüklendi"
        foreach ($s in @($b.Services)) {
            if ($allowedSvc -notcontains $s.Name) { continue }
            $start = switch ($s.StartMode) { 'Auto' { if ($s.Delayed) { 'delayed-auto' } else { 'auto' } } 'Manual' { 'demand' } 'Disabled' { 'disabled' } default { $null } }
            if ($start) { Set-ServiceStart $s.Name $start }
        }

        # Sürüm 1 yedeklerinde (Version yok) hazırda bekletme Standart'ta da kapatılıyordu.
        $aggressive = [bool]$b.Aggressive
        $h = @($b.Registry) | Where-Object { $_.Name -eq 'HibernateEnabled' } | Select-Object -First 1
        if (($aggressive -or -not $b.Version) -and $h) {
            # Değer önceden yoksa Windows HibernateEnabledDefault'a bakar (UMToptimizer ona dokunmaz).
            Step 'Hazırda bekletme ilk hâline döndü' {
                $d = Read-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\Power' 'HibernateEnabledDefault'
                $on = if ($h.Exists) { [int]$h.Value -eq 1 } elseif ($d.Exists) { [int]$d.Value -eq 1 } else { $null }
                if ($null -eq $on) { Log '  İlk durum bilinmiyor; hazırda bekletmeye dokunulmadı.'; return }
                & $Powercfg /hibernate $(if ($on) { 'on' } else { 'off' }); if ($LASTEXITCODE -ne 0) { throw "powercfg çıkış kodu $LASTEXITCODE" }
            }
        }
        Restore-RestoreState $b.SystemRestore
        if ($aggressive) {
            foreach ($i in @($b.IPv6)) {
                Step "IPv6 bağlaması geri yüklendi: $($i.Name)" {
                    if ($i.Enabled) { Enable-NetAdapterBinding -Name $i.Name -ComponentID ms_tcpip6 -ErrorAction Stop }
                    else { Disable-NetAdapterBinding -Name $i.Name -ComponentID ms_tcpip6 -ErrorAction Stop }
                }
            }
            Step 'Teredo varsayılana döndü' { & $Netsh interface teredo set state default | Out-Null; if ($LASTEXITCODE -ne 0) { throw "netsh çıkış kodu $LASTEXITCODE" } }
            if ($b.ReservedStorage -eq 'Enabled') { Step 'Ayrılmış depolama açıldı' { Set-WindowsReservedStorageState -State Enabled -ErrorAction Stop } }
            if ($b.RecallEnabled -eq $true) {
                Log 'Recall yeniden açılıyor (en çok 5 dakika)…'
                Step 'Recall yeniden açıldı' {
                    $code = Invoke-Timed $Dism '/Online /Enable-Feature /FeatureName:Recall /NoRestart /Quiet' 300
                    if ($code -notin 0, 3010) { throw ('DISM hata kodu 0x{0:X8}' -f $code) }
                }
            }
        }
        if ("$($b.Defender)" -match '^[0-3]$') {
            $now = try { (Get-MpPreference -ErrorAction Stop).SubmitSamplesConsent } catch { $null }
            if ("$now" -ne "$($b.Defender)") { Step 'Defender örnek gönderimi geri yüklendi' { Set-MpPreference -SubmitSamplesConsent ([int]$b.Defender) -ErrorAction Stop } }
        }

        if (Test-HostsBlock) {
            Step 'Hosts dosyasındaki UMToptimizer bloğu kaldırıldı' {
                $text = Get-Content -LiteralPath $HostsFile -Raw -ErrorAction Stop
                $clean = [regex]::Replace($text, "(?s)\s*$([regex]::Escape($HostsBegin)).*?$([regex]::Escape($HostsEnd))", '')
                Set-Content -LiteralPath $HostsFile -Value $clean.TrimEnd() -Encoding Default -ErrorAction Stop
                & $Ipconfig /flushdns | Out-Null
            }
        }
        if ($ReenableBitLocker -and $b.BitLockerWasOn -and (Test-BitLockerOn)) { Log 'BitLocker zaten açık; değiştirilmedi.' }
        elseif ($ReenableBitLocker -and $b.BitLockerWasOn) {
            Step 'BitLocker yeniden etkinleştirme istendi (TPM)' { Enable-BitLocker -MountPoint $SysDrive -TpmProtector -ErrorAction Stop }
            Step 'BitLocker kurtarma anahtarı eklendi' {
                $v = Add-BitLockerKeyProtector -MountPoint $SysDrive -RecoveryPasswordProtector -ErrorAction Stop
                $id = ($v.KeyProtector | Where-Object KeyProtectorType -eq 'RecoveryPassword' | Select-Object -Last 1).KeyProtectorId
                Log "Kurtarma anahtarı kimliği: $id. Anahtarı HEMEN yedekleyin: Ayarlar > Gizlilik ve güvenlik > Cihaz şifreleme > BitLocker > Kurtarma anahtarını yedekle."
            }
        }
    }

    # Bir adım bile başarısızsa yedek arşivlenmez: tekrar denenebilsin (hepsi tekrar çalıştırılabilir, değerler aynı).
    if ($script:Failures -gt 0) {
        Log "⚠ $($script:Failures) adım geri yüklenemedi. Yedek korunuyor; Geri yükleme'yi tekrar deneyebilirsin."
        return $false
    }
    $stamp = '{0:yyyyMMdd-HHmmss}' -f (Get-Date)
    if ($b) { Move-Item -LiteralPath $Backup -Destination (Join-Path $Data "backup-restored-$stamp.json") -Force }
    if ($u) {
        Move-Item -LiteralPath $UserBackup -Destination (Join-Path $Data "user-$TargetSid-restored-$stamp.json") -Force
        foreach ($e in @($u.Bags)) { Remove-Item -LiteralPath (Join-Path $Data "$($e.File)") -Force -ErrorAction SilentlyContinue }
    }
    Log "Geri yükleme tamamlandı. Windows'u yeniden başlatın."
    $true
}

function Apply-Profile([bool]$Aggressive) {
    $levels = if ($Aggressive) { 'S', 'A' } else { , 'S' }
    $saved = $script:Saved

    # File Explorer Automatic Folder Discovery - Disable: görünüm veritabanı (yedeği Save-Backup'ta alındı) temizlenir.
    if ($script:BagsSaved) { foreach ($k in $BagKeys) { Remove-Item -LiteralPath (Resolve-Key $k) -Recurse -Force -ErrorAction SilentlyContinue } }

    $set = 0
    foreach ($r in $Registry | Where-Object { $levels -contains $_[0] }) {
        try { Set-Reg $r[1] $r[2] $r[3]; $set++ } catch { $script:Failures++; Log "✗ $($r[1])\$($r[2]): $($_.Exception.Message)" }
    }
    Log "✓ $set kayıt defteri ayarı uygulandı"
    foreach ($l in $levels) { foreach ($s in $Services[$l].GetEnumerator()) { Set-ServiceStart $s.Key $s.Value } }

    # Önceki durumu okunamayan adımlar değiştirilmez: geri yüklemede neye döneceği bilinmez.
    if ($null -ne $saved.Defender) { Step 'Defender otomatik örnek gönderimi kapatıldı' { Set-MpPreference -SubmitSamplesConsent 2 -ErrorAction Stop } }
    else { Log 'Defender ayarı okunamadığı için değiştirilmedi.' }
    if (Test-BitLockerOn) {
        if ($AllowBitLocker) { Step 'BitLocker şifre çözme başlatıldı' { Disable-BitLocker -MountPoint $SysDrive -ErrorAction Stop } }
        else { Log 'BitLocker değiştirilmedi (izin verilmedi).' }
    }
    $winTemp = Join-Path $WinDir 'Temp'
    Step "Windows geçici dosyaları temizlendi ($winTemp)" { $n = Remove-OldTempFiles $winTemp (Get-Date).AddDays(-1); Log "  $n dosya silindi" }

    if ($Aggressive) {
        Step 'Hazırda bekletme kapatıldı' { & $Powercfg /hibernate off; if ($LASTEXITCODE -ne 0) { throw "powercfg çıkış kodu $LASTEXITCODE" } }
        Remove-Apps 'MicrosoftWindows.Client.WebExperience'
        if ($null -ne $saved.IPv6) { Step 'IPv6 bağdaştırıcı bağlamaları kapatıldı' { Get-NetAdapterBinding -ComponentID ms_tcpip6 -ErrorAction Stop | Disable-NetAdapterBinding -ComponentID ms_tcpip6 -ErrorAction Stop } }
        else { Log 'IPv6 bağlamaları okunamadığı için değiştirilmedi.' }
        Step 'Teredo kapatıldı' { & $Netsh interface teredo set state disabled | Out-Null; if ($LASTEXITCODE -ne 0) { throw "netsh çıkış kodu $LASTEXITCODE" } }
        if ("$($saved.ReservedStorage)") { Step 'Ayrılmış depolama kapatıldı' { Set-WindowsReservedStorageState -State Disabled -ErrorAction Stop } }
        else { Log 'Ayrılmış depolama durumu okunamadığı için değiştirilmedi.' }
        if ($null -ne $saved.RecallEnabled) {
            Log 'Recall kapatılıyor (en çok 5 dakika)…'
            Step 'Recall kapatıldı' {
                $code = Invoke-Timed $Dism '/Online /Disable-Feature /FeatureName:Recall /NoRestart /Quiet' 300
                if ($code -notin 0, 3010, 0x800F080C) { throw ('DISM hata kodu 0x{0:X8}' -f $code) }
            }
        } else { Log 'Recall bu sistemde yok ya da durumu okunamadı; değiştirilmedi.' }
        Log 'Hazır uygulamalar kaldırılıyor…'
        Remove-Apps $OptionalApps
        $oneDrive = Join-Path $Sys32 'OneDriveSetup.exe'
        if (Test-Path $oneDrive) {
            Log 'OneDrive kaldırılıyor (en çok 3 dakika)…'
            Step 'OneDrive kaldırıldı' {
                Add-RemovedApps 'OneDrive'
                $code = Invoke-Timed $oneDrive '/uninstall' 180
                if ($code -ne 0) { throw "OneDriveSetup çıkış kodu $code" }
            }
        }
        $edgeSetup = Get-ChildItem (Join-Path $(try { (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion' -ErrorAction Stop).'ProgramFilesDir (x86)' } catch { "$SysDrive\Program Files (x86)" }) 'Microsoft\Edge\Application\*\Installer\setup.exe') -ErrorAction SilentlyContinue | Select-Object -Last 1
        if ($edgeSetup) {
            Log 'Edge kaldırılıyor (en çok 5 dakika)…'
            # --delete-profile KULLANILMAZ: yer imleri/parolalar/geçmiş geri yüklenemezdi; Edge yeniden kurulunca profil geri gelir.
            Step 'Edge kaldırıldı' {
                Add-RemovedApps 'Edge'
                Invoke-Timed $edgeSetup.FullName '--uninstall --system-level --force-uninstall' 300 | Out-Null
                if (Test-Path -LiteralPath $edgeSetup.FullName) { throw 'Edge kaldırılamadı (kurulum dosyası hâlâ yerinde).' }
            }
        }
        Stop-Process -Name 'logi_download_assistant' -Force -ErrorAction SilentlyContinue
        if (-not (Test-HostsBlock)) {
            Step 'Adobe engelleme listesi hosts dosyasına eklendi' {
                [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
                # Sabit bir commit'e bağlı (dal yerine): liste sonradan değiştirilse bile indirilen içerik değişmez.
                $list = Select-BlockLines (Invoke-RestMethod $HostsListUrl -TimeoutSec 20)
                if ($list.Count -eq 0) { throw 'Listede geçerli engelleme satırı yok.' }
                Add-Content -LiteralPath $HostsFile -Value "`r`n$HostsBegin`r`n$($list -join "`r`n")`r`n$HostsEnd" -Encoding Default -ErrorAction Stop
                & $Ipconfig /flushdns | Out-Null
            }
        }
    }

    Step 'Disk Temizleme arka planda başlatıldı' { Start-Process (Join-Path $Sys32 'cleanmgr.exe') "/d $SysDrive /VERYLOWDISK" -WindowStyle Hidden -ErrorAction Stop }
    Log 'DISM bileşen temizliği çalışıyor (birkaç dakika sürebilir, en çok 30 dakika)…'
    # WinUtil /ResetBase da ekler; o, yüklü güncellemelerin kaldırılmasını imkânsız kıldığı için bilerek eklenmez.
    Step 'DISM bileşen temizliği' {
        $code = Invoke-Timed $Dism '/Online /Cleanup-Image /StartComponentCleanup /Quiet' 1800
        if ($code -notin 0, 3010) { throw ('DISM hata kodu 0x{0:X8}' -f $code) }
    }
    if ($script:Failures -gt 0) { Log "⚠ Profil $($script:Failures) hatayla tamamlandı (ayrıntılar yukarıda ✗ ile). Yedek: $Backup" }
    else { Log "Profil tamamlandı. Yedek: $Backup" }
}

if ($MyInvocation.InvocationName -eq '.') { return }

try {
    $admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $admin) { Write-Host 'Yönetici yetkisi gerekli. Hiçbir değişiklik yapılmadı.'; exit 1 }
    Protect-DataDir
    # Yükseltilmiş araçlar (DISM, cleanmgr) kullanıcının %TEMP% klasörünü kullanmasın: oraya aynı kullanıcıdaki bir program
    # yazabilir. Geçici dosyalar yalnızca yöneticilerin yazabildiği korumalı klasöre yönlendirilir; olmazsa varsayılan kalır.
    try {
        $safeTemp = Join-Path $Data 'temp'
        New-ProtectedDir $safeTemp
        $env:TEMP = $safeTemp; $env:TMP = $safeTemp
    } catch { Log "Uyarı: korumalı geçici klasör hazırlanamadı ($($_.Exception.Message)); varsayılan kullanılıyor." }

    if (-not $Mode) {
        $Mode = switch (Read-Host "1) Standart  2) Agresif  3) Geri yükle`nSeçim") { '1' { 'Standard' } '2' { 'Aggressive' } '3' { 'Restore' } default { exit 2 } }
    }
    if (-not $Yes -and $Mode -ne 'Restore') {
        if ($Mode -eq 'Aggressive' -and (Read-Host 'Edge/OneDrive/uygulamalar kaldırılacak. Onay için AGRESIF yaz') -cne 'AGRESIF') { exit 2 }
        $RestorePoint = (Read-Host 'Geri yükleme noktası oluşturulsun mu? (E/H)') -match '^[EeYy]'
        if (Test-BitLockerOn) { $AllowBitLocker = (Read-Host 'BitLocker kapatılsın mı? Kurtarma anahtarını yedeklediysen ANAHTAR yaz') -ceq 'ANAHTAR' }
    }

    Log "=== UMToptimizer · $Mode ==="
    if ($Mode -eq 'Restore') { if (Restore-All) { exit 0 } else { exit 4 } }

    Save-Backup ($Mode -eq 'Aggressive')
    if ($RestorePoint) {
        Save-RestoreState
        Set-Reg $SrKey 'SystemRestorePointCreationFrequency' 0
        Log 'Sistem geri yükleme noktası oluşturuluyor…'
        # İstenen geri yükleme noktası oluşmadıysa hiçbir ayar değiştirilmez (kullanıcı bu güvenceye dayanarak onay verdi).
        # Checkpoint-Computer bazı durumlarda (sıklık sınırı, ilke) yalnızca uyarı yazıp döner; yeni nokta numarası denetlenir.
        $last = Get-LastRestorePoint
        try {
            Enable-ComputerRestore -Drive "$SysDrive\" -ErrorAction Stop
            Checkpoint-Computer -Description 'UMToptimizer oncesi' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningAction SilentlyContinue
            if ((Get-LastRestorePoint) -le $last) { throw 'Windows yeni bir geri yükleme noktası oluşturmadı.' }
            Log '✓ Geri yükleme noktası oluşturuldu'
        } catch {
            $why = $_.Exception.Message
            Restore-RestoreState $script:Saved.SystemRestore
            throw "Geri yükleme noktası oluşturulamadı; profil uygulanmadı: $why"
        }
    }
    Apply-Profile ($Mode -eq 'Aggressive')
    if ($script:Failures -gt 0) { exit 5 }
    exit 0
} catch {
    Log "HATA: $($_.Exception.Message)"
    exit 1
}
