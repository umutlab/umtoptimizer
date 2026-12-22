using System.Diagnostics;
using System.Text;
using System.Windows.Shell;
using UMToptimizer.Core;

namespace UMToptimizer.UI;

public enum NoticeKind { Info, Success, Warning, Error }

public sealed record Notice(NoticeKind Kind, string Text);

public enum AdbState { Missing, Waiting, Unauthorized, Connected }

public sealed class ConfirmRequest(string title, string text, string yes)
{
    public string Title { get; } = title;
    public string Text { get; } = text;
    public string Yes { get; } = yes;
    internal TaskCompletionSource<bool> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}

public class Backend
{
    public virtual string? LocateAdb() => Adb.Refresh();
    public virtual string? CurrentAdb() => Adb.Path;
    public virtual Task WatchDevicesAsync(Action<IReadOnlyList<AdbDevice>> onChange, CancellationToken ct) => Adb.WatchAsync(onChange, ct);
    public virtual List<AndroidSnapshot> Snapshots() => Android.AllSnapshots();
    public virtual WindowsBackupInfo? WindowsBackup() => WindowsTweaks.ReadBackupInfo();
    public virtual Task RunWindowsAsync(string mode, WindowsOptions o, Action<string> log, CancellationToken ct) => WindowsTweaks.RunAsync(mode, o, log, ct);
    public virtual Task<ApplyResult> ApplyAndroidAsync(Profile p, string serial, Action<int, int> progress, Action<string> log, CancellationToken ct) => Android.ApplyAsync(p, serial, progress, log, ct);
    public virtual Task<int> RestoreAndroidAsync(string serial, Action<string> log, CancellationToken ct) => Android.RestoreAsync(serial, log, ct);
    public virtual Task RebootAsync(string serial, CancellationToken ct) => Adb.RebootAsync(serial, ct);
    public virtual Task<List<AdbDevice>> ReconnectAsync(Action<string> log, CancellationToken ct) => Adb.ReconnectAsync(log, ct);
    public virtual Task<List<DevicePackage>> ScanPackagesAsync(string serial, CancellationToken ct) => Debloat.ScanAsync(serial, ct);
    public virtual Task<DebloatResult> DebloatAsync(string serial, IReadOnlyList<string> packages, bool restore, Action<int, int> progress, Action<string> log, CancellationToken ct) => Debloat.RunAsync(serial, packages, restore, progress, log, ct);
    public virtual IReadOnlyDictionary<string, DateTimeOffset> DebloatHistory(string serial) => Debloat.History(serial);
    public virtual UadEntry? DescribePackage(string package) => Debloat.Catalog.GetValueOrDefault(package);
    public virtual Task InstallAdbAsync(IProgress<double> progress, CancellationToken ct) => Adb.InstallAsync(progress, ct);
    public virtual Task RunShutUp10Async(IProgress<double> progress, Action<string> log, CancellationToken ct) => ShutUp10.RunAsync(progress, log, ct);
    public virtual void SaveAdbPath(string file) => Adb.SavePath(file);
    public virtual void OpenFolder(string path) => Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { ArgumentList = { path } })?.Dispose();
    public virtual AppSettings LoadSettings() => AppSettings.Load(AppPaths.Settings);
    public virtual void SaveSettings(AppSettings settings) => AppSettings.Save(AppPaths.Settings, settings);
    public virtual Version AppVersion => Updates.Current;
    public virtual Task<ReleaseInfo?> LatestReleaseAsync(CancellationToken ct) => Updates.LatestAsync(ct: ct);
    /// <summary>Yalnızca <see cref="Updates.IsProjectReleasePage"/> denetiminden geçmiş GitHub sürüm sayfalarını açar.</summary>
    public virtual void OpenPage(Uri page)
    {
        if (!Updates.IsProjectReleasePage(page)) throw new UserException("Bu adres açılmadı: proje sürüm sayfası değil.");
        Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose();
    }
}

public sealed partial class MainViewModel : Observable, IDisposable
{
    private readonly Backend _backend;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly CancellationTokenSource _life = new();
    private CancellationTokenSource? _op;

    private readonly StringBuilder _pendingLog = new();
    private double _pendingProgress = -1;

    private string? _adbPath;
    private WindowsBackupInfo? _winBackup;

    public MainViewModel(Backend? backend = null)
    {
        _backend = backend ?? new Backend();
        WindowsProfiles = Profiles.For(Platform.Windows).ToList();
        AndroidProfiles = Profiles.For(Platform.Android).ToList();
        _windowsProfile = WindowsProfiles.FirstOrDefault();
        _androidProfile = AndroidProfiles.FirstOrDefault();

        GoCommand = new(p => { if (int.TryParse(Convert.ToString(p), out var page)) Page = page; });
        ApplyWindowsCommand = new(() => Safe(ApplyWindowsAsync));
        ApplyAndroidCommand = new(() => Safe(ApplyAndroidAsync));
        RebootCommand = new(() => Safe(RebootAsync));
        RestoreWindowsCommand = new(() => Safe(RestoreWindowsAsync));
        RestoreAndroidCommand = new(() => Safe(RestoreAndroidAsync));
        InstallAdbCommand = new(() => Safe(InstallAdbAsync));
        RunShutUp10Command = new(() => Safe(RunShutUp10Async));
        ConnectDeviceCommand = new(() => Safe(ConnectDeviceAsync));
        CancelCommand = new(() => { try { _op?.Cancel(); } catch (ObjectDisposedException) { } });
        OpenLogsCommand = new(() => Try(() => _backend.OpenFolder(AppPaths.Logs)));
        HideActivityCommand = new(() => ActivityVisible = false);
        DismissNoticeCommand = new(() => Notice = null);
        ConfirmYesCommand = new(() => Answer(true));
        ConfirmNoCommand = new(() => Answer(false));
        ScanPackagesCommand = new(() => Safe(ScanPackagesAsync));
        DebloatCommand = new(() => Safe(DebloatActAsync));
        SelectVisibleCommand = new(SelectVisible);
        ClearSelectionCommand = new(ClearSelection);
        InitUpdates();
        _debloatLevel = DebloatLevels[0];
        UpdateState();
    }

    public Command GoCommand { get; }
    public Command ApplyWindowsCommand { get; }
    public Command ApplyAndroidCommand { get; }
    public Command RebootCommand { get; }
    public Command RestoreWindowsCommand { get; }
    public Command RestoreAndroidCommand { get; }
    public Command InstallAdbCommand { get; }
    public Command RunShutUp10Command { get; }
    public Command ConnectDeviceCommand { get; }
    public Command CancelCommand { get; }
    public Command OpenLogsCommand { get; }
    public Command HideActivityCommand { get; }
    public Command DismissNoticeCommand { get; }
    public Command ConfirmYesCommand { get; }
    public Command ConfirmNoCommand { get; }

    private int _page;
    public int Page { get => _page; set => Set(ref _page, Math.Clamp(value, 0, 4)); }

    public IReadOnlyList<Profile> WindowsProfiles { get; }
    public IReadOnlyList<Profile> AndroidProfiles { get; }

    private Profile? _windowsProfile;
    public Profile? WindowsProfile { get => _windowsProfile; set { if (Set(ref _windowsProfile, value)) UpdateState(); } }

    private Profile? _androidProfile;
    public Profile? AndroidProfile { get => _androidProfile; set { if (Set(ref _androidProfile, value)) UpdateState(); } }

    private IReadOnlyList<AdbDevice> _devices = [];
    public IReadOnlyList<AdbDevice> Devices { get => _devices; private set => Set(ref _devices, value); }

    private AdbDevice? _device;
    public AdbDevice? Device { get => _device; set { if (Set(ref _device, value)) UpdateState(); } }

    private IReadOnlyList<AndroidSnapshot> _snapshots = [];
    public IReadOnlyList<AndroidSnapshot> Snapshots { get => _snapshots; private set => Set(ref _snapshots, value); }

    private AndroidSnapshot? _snapshot;
    public AndroidSnapshot? Snapshot { get => _snapshot; set { if (Set(ref _snapshot, value)) UpdateState(); } }

    private bool _restorePoint = true;
    public bool RestorePoint { get => _restorePoint; set => Set(ref _restorePoint, value); }

    private bool _allowBitLocker;
    public bool AllowBitLocker { get => _allowBitLocker; set => Set(ref _allowBitLocker, value); }

    private AdbState _adbState;
    public AdbState AdbState { get => _adbState; private set => Set(ref _adbState, value); }
    private string _adbTitle = "", _adbDetail = "", _deviceHint = "", _homeWindows = "", _homeAdb = "", _homeBackups = "", _restoreWindowsText = "";
    public string AdbTitle { get => _adbTitle; private set => Set(ref _adbTitle, value); }
    public string AdbDetail { get => _adbDetail; private set => Set(ref _adbDetail, value); }
    public string DeviceHint { get => _deviceHint; private set => Set(ref _deviceHint, value); }
    public string HomeWindows { get => _homeWindows; private set => Set(ref _homeWindows, value); }
    public string HomeAdb { get => _homeAdb; private set => Set(ref _homeAdb, value); }
    public string HomeBackups { get => _homeBackups; private set => Set(ref _homeBackups, value); }
    public string RestoreWindowsText { get => _restoreWindowsText; private set => Set(ref _restoreWindowsText, value); }

    private bool _adbMissing, _hasSnapshots, _canApplyWindows, _canApplyAndroid, _canRestoreWindows, _canRestoreAndroid, _idle = true;
    public bool AdbMissing { get => _adbMissing; private set => Set(ref _adbMissing, value); }
    public bool HasSnapshots { get => _hasSnapshots; private set => Set(ref _hasSnapshots, value); }
    public bool CanApplyWindows { get => _canApplyWindows; private set => Set(ref _canApplyWindows, value); }
    public bool CanApplyAndroid { get => _canApplyAndroid; private set => Set(ref _canApplyAndroid, value); }
    public bool CanRestoreWindows { get => _canRestoreWindows; private set => Set(ref _canRestoreWindows, value); }
    public bool CanRestoreAndroid { get => _canRestoreAndroid; private set => Set(ref _canRestoreAndroid, value); }
    public bool Idle { get => _idle; private set => Set(ref _idle, value); }

    private string? _applyAndroidWhy, _restoreWindowsWhy, _restoreAndroidWhy;
    public string? ApplyAndroidWhy { get => _applyAndroidWhy; private set => Set(ref _applyAndroidWhy, value); }
    public string? RestoreWindowsWhy { get => _restoreWindowsWhy; private set => Set(ref _restoreWindowsWhy, value); }
    public string? RestoreAndroidWhy { get => _restoreAndroidWhy; private set => Set(ref _restoreAndroidWhy, value); }

    private bool _isBusy, _activityVisible, _progressIndeterminate, _canCancel;
    public bool IsBusy { get => _isBusy; private set { if (Set(ref _isBusy, value)) Raise(nameof(TaskbarState)); } }
    public bool ActivityVisible { get => _activityVisible; set => Set(ref _activityVisible, value); }
    public bool ProgressIndeterminate { get => _progressIndeterminate; private set { if (Set(ref _progressIndeterminate, value)) Raise(nameof(TaskbarState)); } }
    public bool CanCancel { get => _canCancel; private set => Set(ref _canCancel, value); }

    private string _activityTitle = "";
    public string ActivityTitle { get => _activityTitle; private set => Set(ref _activityTitle, value); }

    private double _progress;
    public double Progress { get => _progress; private set => Set(ref _progress, value); }

    public TaskbarItemProgressState TaskbarState =>
        !IsBusy ? TaskbarItemProgressState.None : ProgressIndeterminate ? TaskbarItemProgressState.Indeterminate : TaskbarItemProgressState.Normal;

    private Notice? _notice;
    public Notice? Notice { get => _notice; private set => Set(ref _notice, value); }

    private ConfirmRequest? _confirm;
    public ConfirmRequest? Confirm { get => _confirm; private set => Set(ref _confirm, value); }

    public event Action<string>? LogAppended;
    public event Action? LogCleared;

    private bool _started;

    public void Start()
    {
        if (_started) return;
        _started = true;
        _ = ReloadAsync();
        StartUpdateCheck();
        _ = Task.Run(async () =>
        {
            try
            {
                await _backend.WatchDevicesAsync(list =>
                {
                    var adb = _backend.CurrentAdb();
                    Post(() => OnDevices(adb, list));
                }, _life.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { CrashLog.Write("WatchDevices", e); }
        });
    }

    private bool _closeApproved;

    /// <summary>
    /// Pencere kapanmadan önce çağrılır. İşlem sürüyorsa önce sorar ve false döner (kapanma ertelenir);
    /// onaylanırsa işlemi iptal eder, bitmesini kısa süre bekler ve <paramref name="close"/> ile pencereyi kapatır.
    /// </summary>
    public bool TryClose(Action close)
    {
        if (_closeApproved || !IsBusy || _life.IsCancellationRequested) return true;
        Safe(async () =>
        {
            var text = _closeWarning ?? (CanCancel ? "Çalışan işlem yarıda kesilecek." : "Çalışan işlem yarıda kalabilir.");
            if (!await ConfirmAsync("Uygulama kapatılsın mı?", text, "Kapat")) return;
            _closeApproved = true;
            if (CanCancel)
            {
                try { _op?.Cancel(); } catch (ObjectDisposedException) { }
                var clock = Stopwatch.StartNew();
                while (IsBusy && clock.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(50);
            }
            close();
        });
        return false;
    }


    public void Dispose()
    {
        if (_life.IsCancellationRequested) return;
        _life.Cancel();
        Answer(false);
    }

    public void Tick()
    {
        string? chunk = null;
        double progress;
        lock (_pendingLog)
        {
            if (_pendingLog.Length > 0) { chunk = _pendingLog.ToString(); _pendingLog.Clear(); }
            progress = _pendingProgress;
            _pendingProgress = -1;
        }
        if (chunk is not null) LogAppended?.Invoke(chunk);
        if (progress >= 0) { ProgressIndeterminate = false; Progress = Math.Clamp(progress, 0, 1); }
    }

    // Ekrandaki günlük zaten kırpılır; iki ekran yenilemesi arasında biriken metin de sınırlıdır (taşkın çıktıya karşı).
    private const int MaxPendingLogChars = 1024 * 1024;
    private void Log(string line)
    {
        lock (_pendingLog)
        {
            if (_pendingLog.Length > MaxPendingLogChars) _pendingLog.Remove(0, _pendingLog.Length / 2).Insert(0, "…\n");
            _pendingLog.Append(line).Append('\n');
        }
    }
    private void ReportProgress(double value) { lock (_pendingLog) _pendingProgress = value; }

    private void Post(Action action)
    {
        if (_life.IsCancellationRequested) return;
        if (_ui is null || SynchronizationContext.Current == _ui) action();
        else _ui.Post(_ => { if (!_life.IsCancellationRequested) Try(action); }, null);
    }

    private void OnDevices(string? adb, IReadOnlyList<AdbDevice> list)
    {
        if (adb == _adbPath && list.SequenceEqual(Devices)) return;
        _adbPath = adb;
        var keep = Device?.Serial;
        Devices = list;
        _device = list.FirstOrDefault(d => d.Serial == keep) ?? list.FirstOrDefault(d => d.Ready) ?? list.FirstOrDefault();
        Raise(nameof(Device));
        UpdateState();
    }

    private async Task ReloadAsync()
    {
        try
        {
            var (snaps, win, adb) = await Task.Run(() => (_backend.Snapshots(), _backend.WindowsBackup(), _backend.LocateAdb()));
            if (_life.IsCancellationRequested) return;
            _winBackup = win;
            _adbPath = adb;
            var keep = Snapshot?.Serial ?? Device?.Serial;
            Snapshots = snaps;
            _snapshot = snaps.FirstOrDefault(s => s.Serial == keep) ?? snaps.FirstOrDefault();
            Raise(nameof(Snapshot));
            UpdateState();
        }
        catch (Exception e) { CrashLog.Write("Reload", e); }
    }

    private void UpdateState()
    {
        var ready = Devices.Where(d => d.Ready).ToList();
        var waiting = Devices.FirstOrDefault(d => d.State == "unauthorized");
        var missing = _adbPath is null;

        (AdbState, AdbTitle, AdbDetail) =
            missing ? (AdbState.Missing, "ADB yok", "Android sayfasından tek tıkla indir.") :
            ready.Count > 0 ? (AdbState.Connected, "Cihaz bağlı", ready[0].Name) :
            waiting is not null ? (AdbState.Unauthorized, "İzin bekleniyor", "Telefondaki USB hata ayıklama iznini onayla.") :
            (AdbState.Waiting, "ADB hazır", "Cihaz bekleniyor (USB hata ayıklama açık olmalı).");
        AdbMissing = missing;

        DeviceHint =
            missing ? "ADB (Android Platform Tools) bulunamadı. \"ADB'yi indir\" resmi Google paketini uygulama klasörüne kurar." :
            Devices.Count == 0 ? "Cihaz yok. Veri aktarabilen bir USB kablosu kullan ve Geliştirici seçeneklerinden USB hata ayıklamayı aç." :
            Device is { Ready: false } d ? $"{d.Serial}: telefon ekranındaki \"USB hata ayıklamaya izin ver\" penceresini onayla." :
            $"ADB: {_adbPath}";

        HomeWindows = _winBackup is { PendingAppsOnly: > 0 and var left } ? $"Ayarlar geri yüklendi; {left:N0} uygulama yeniden kurulmayı bekliyor." : _winBackup is { } w ? $"Profil uygulanmış. Yedek: {w.Date:g}" : "Henüz profil uygulanmadı. Standart profil çoğu kullanıcı için önerilir.";
        HomeAdb = missing ? "ADB kurulu değil; tek tıkla indirilebilir." : ready.Count > 0 ? $"{ready.Count} cihaz hazır." : "ADB hazır, cihaz bekleniyor.";
        HomeBackups = $"Windows: {(_winBackup is null or { PendingAppsOnly: > 0 } ? "yok" : "var")}  ·  Android: {Snapshots.Count} cihaz";
        RestoreWindowsText = _winBackup is { PendingAppsOnly: > 0 and var apps }
            ? $"Ayarlar geri yüklendi, ancak {apps:N0} uygulama yeniden kurulamadı. Geri yükle düğmesi yalnızca kalan uygulamaları kurar (internet gerekir)."
            : _winBackup is { } b
            ? $"Yedek tarihi: {b.Date:g}. Kayıt defteri, hizmetler, IPv6, hosts ve güç ayarları geri yüklenir. Kaldırılan uygulamalar yeniden kurulur (internet gerekir); silinen dosyalar geri gelmez."
            : "Kayıtlı Windows yedeği yok. İlk profil uygulamasında otomatik oluşturulur.";
        HasSnapshots = Snapshots.Count > 0;

        const string busy = "Çalışan işlemin bitmesini bekle.";
        var idle = !IsBusy;
        Idle = idle;
        CanApplyWindows = idle && WindowsProfile is not null;

        ApplyAndroidWhy = !idle ? busy : missing ? "Önce ADB'yi indir." : Device is null ? "Bağlı cihaz yok." :
            !Device.Ready ? "Telefondaki USB hata ayıklama iznini onayla." : null;
        CanApplyAndroid = ApplyAndroidWhy is null && AndroidProfile is not null;

        RestoreWindowsWhy = !idle ? busy : _winBackup is null ? "Kayıtlı Windows yedeği yok." : null;
        CanRestoreWindows = RestoreWindowsWhy is null;

        RestoreAndroidWhy = !idle ? busy : Snapshot is null ? "Kayıtlı Android yedeği yok." :
            !Devices.Any(x => x.Ready && x.Serial == Snapshot.Serial) ? $"{Snapshot.Serial} bağlı ve yetkili olmalı." : null;
        CanRestoreAndroid = RestoreAndroidWhy is null;

        UpdateDebloatState();
    }

    private async Task ApplyWindowsAsync()
    {
        if (!CanApplyWindows || WindowsProfile is not { } p) return;
        if (!await ConfirmAsync($"{p.Name} profili uygulansın mı?", $"{p.Description}\n\nDikkat: {p.Risk}\n\nWindows yönetici izni isteyecek.", "Uygula")) return;
        var options = new WindowsOptions(RestorePoint, AllowBitLocker);
        await RunAsync($"Windows · {p.Name}", cancellable: false, async ct =>
        {
            await _backend.RunWindowsAsync(p.Source, options, Log, ct);
            return new(NoticeKind.Success, "Profil uygulandı. Bazı ayarların etkili olması için Windows'u yeniden başlat.");
        }, WindowsCloseWarning);
    }

    private async Task ApplyAndroidAsync()
    {
        if (!CanApplyAndroid || AndroidProfile is not { } p || Device is not { Ready: true } d) return;
        if (!await ConfirmAsync($"{p.Name} profili uygulansın mı?", $"Cihaz: {d.Name}\n{p.Commands.Count:N0} ADB komutu çalışacak; değişen ayarların ilk değerleri yedeklenir.\n\nDikkat: {p.Risk}", "Uygula")) return;
        var applied = 0;
        var ok = await RunAsync($"Android · {p.Name} → {d.Name}", cancellable: true, async ct =>
        {
            var r = await _backend.ApplyAndroidAsync(p, d.Serial, (i, n) => ReportProgress(n > 0 ? i / (double)n : 1), Log, ct);
            Log($"Günlük: {r.LogPath}");
            var done = applied = r.Total - r.Failed.Count;
            // Birkaç desteklenmeyen komut olağandır; çoğunun reddedilmesi ise profilin uygulanmadığı anlamına gelir.
            if (r.Failed.Count > done)
                return new(NoticeKind.Warning, $"Telefon komutların çoğunu reddetti: yalnızca {done:N0}/{r.Total:N0} komut uygulandı. Xiaomi/Redmi/POCO gibi telefonlarda Geliştirici seçenekleri > \"USB hata ayıklama (Güvenlik ayarları)\" da açık olmalı. Ayrıntılar işlem günlüğünde.");
            return r.Failed.Count == 0
                ? new(NoticeKind.Success, $"{r.Total:N0} komutun tamamı uygulandı; {r.Undoable:N0} ayar yedeklendi.")
                : new(NoticeKind.Success, $"{done:N0}/{r.Total:N0} komut uygulandı; {r.Undoable:N0} ayar yedeklendi. {r.Failed.Count:N0} komutu bu cihaz desteklemiyor, bu normaldir.");
        }, AndroidCloseWarning);
        var temporary = p.Commands.Count(c => c.StartsWith("setprop ", StringComparison.Ordinal));
        if (ok && applied > 0 && await ConfirmAsync("Cihaz yeniden başlatılsın mı?", "Bazı ayarlar ancak yeniden başlatmadan sonra etkili olur." + (temporary == 0 ? "" :
                $"\n\nDikkat: bu profildeki {temporary:N0} geçici ayar (setprop) yeniden başlatmada sıfırlanır. Onları korumak istiyorsan yeniden başlatma ya da başlattıktan sonra profili tekrar uygula."),
                "Yeniden başlat"))
            await RunRebootAsync(d);
    }

    private async Task RebootAsync()
    {
        if (!CanApplyAndroid || Device is not { Ready: true } d) return;
        if (await ConfirmAsync("Cihaz yeniden başlatılsın mı?", d.Name, "Yeniden başlat")) await RunRebootAsync(d);
    }

    private Task<bool> RunRebootAsync(AdbDevice d) => RunAsync($"Yeniden başlatılıyor · {d.Name}", cancellable: false, async ct =>
    {
        await _backend.RebootAsync(d.Serial, ct);
        return new(NoticeKind.Success, "Yeniden başlatma komutu gönderildi.");
    });

    private async Task RestoreWindowsAsync()
    {
        if (!CanRestoreWindows || _winBackup is not { } backup) return;
        if (backup.PendingAppsOnly > 0)
        {
            if (!await ConfirmAsync("Kalan uygulamalar kurulsun mu?", $"{backup.PendingAppsOnly:N0} uygulama winget/Microsoft Store ile yeniden kurulacak. İnternet gerekir.", "Kur")) return;
        }
        else if (!await ConfirmAsync("Windows ayarları geri yüklensin mi?", "Ayarlar ilk profil uygulamasından önceki hâline döner. Agresif profilin kaldırdığı uygulamalar winget/Microsoft Store ile yeniden kurulur; silinen geçici dosyalar geri gelmez.\n\nWindows yönetici izni isteyecek.", "Geri yükle")) return;
        var bitLocker = backup.HadBitLocker &&
            await ConfirmAsync("BitLocker yeniden açılsın mı?", "Profil uygulanmadan önce BitLocker açıktı. Yeniden etkinleştirmek sürücüyü tekrar şifreler.", "Yeniden aç");
        await RunAsync("Windows · Geri yükleme", cancellable: false, async ct =>
        {
            await _backend.RunWindowsAsync("Restore", new(false, false, bitLocker), Log, ct);
            return new(NoticeKind.Success, "Geri yükleme tamamlandı. Windows'u yeniden başlat.");
        }, RestoreCloseWarning);
    }

    private async Task RestoreAndroidAsync()
    {
        if (!CanRestoreAndroid || Snapshot is not { } s) return;
        if (!await ConfirmAsync("Android ayarları geri yüklensin mi?", $"{s.Serial} cihazındaki {s.Values.Count:N0} ayar ilk değerlerine döner.", "Geri yükle")) return;
        await RunAsync($"Android · Geri yükleme → {s.Serial}", cancellable: true, async ct =>
        {
            var failed = await _backend.RestoreAndroidAsync(s.Serial, Log, ct);
            return failed == 0
                ? new(NoticeKind.Success, "Geri yükleme tamamlandı. Cihazı yeniden başlatman önerilir.")
                : new(NoticeKind.Warning, $"{failed:N0} ayar geri yüklenemedi; yedekte duruyorlar, tekrar deneyebilirsin.");
        }, "Geri yükleme yarıda kesilecek. Yedek korunur; daha sonra tekrar deneyebilirsin.");
    }

    private Task InstallAdbAsync() => RunAsync("ADB indiriliyor (Google Platform Tools)", cancellable: true, async ct =>
    {
        await _backend.InstallAdbAsync(new InlineProgress(ReportProgress), ct);
        return new(NoticeKind.Success, "ADB kuruldu. Telefonu USB ile bağlayabilirsin.");
    });

    private Task RunShutUp10Async() => RunAsync("O&O ShutUp10++ indiriliyor", cancellable: true, async ct =>
    {
        await _backend.RunShutUp10Async(new InlineProgress(ReportProgress), Log, ct);
        return new(NoticeKind.Success, "O&O ShutUp10++ açıldı. Ayarları onun penceresinden seçebilirsin.");
    });

    private async Task ConnectDeviceAsync()
    {
        if (IsBusy || AdbMissing) return;
        List<AdbDevice>? found = null;
        await RunAsync("Cihaz aranıyor", cancellable: true, async ct =>
        {
            found = await _backend.ReconnectAsync(Log, ct);
            return found.FirstOrDefault(d => d.Ready) is { } ready ? new(NoticeKind.Success, $"{ready.Name} bağlandı.")
                : found.Count > 0 ? new Notice(NoticeKind.Warning, "Telefon bulundu ama izin bekliyor. Telefonun ekranını aç ve \"USB hata ayıklamaya izin ver\" penceresini onayla, sonra tekrar dene.")
                : new(NoticeKind.Warning, "Cihaz bulunamadı. Telefonda Geliştirici seçenekleri > USB hata ayıklama açık olmalı; veri aktarabilen bir kablo kullan ve USB modunu \"Dosya aktarımı\" yap.");
        });
        if (found is null || _life.IsCancellationRequested) return;
        OnDevices(_backend.CurrentAdb(), found);
        if (found.Any(d => d.Ready)) ActivityVisible = false;
    }

    public void UseAdb(string file) => Safe(async () =>
    {
        try
        {
            _backend.SaveAdbPath(file);
            Notice = new(NoticeKind.Success, "ADB konumu kaydedildi.");
        }
        catch (UserException e) { Notice = new(NoticeKind.Warning, e.Message); }
        await ReloadAsync();
    });

    private const string AndroidCloseWarning = "Telefondaki işlem yarıda kesilecek. O ana kadar yapılan değişikliklerin yedeği durur; Geri yükleme'den dönebilirsin.";
    private const string WindowsCloseWarning = "Windows profili yönetici olarak arka planda çalışmayı sürdürür; sonucu günlük klasöründe görebilirsin.";

    private const string RestoreCloseWarning = "Ayarların geri yüklenmesi yönetici olarak arka planda sürer, ancak uygulamaların yeniden kurulumu durur. Kalan uygulamaları daha sonra Geri yükleme'den kurabilirsin.";

    /// <summary>İşlem sürerken pencere kapatılırsa gösterilecek, o işleme özgü uyarı.</summary>
    private string? _closeWarning;

    private async Task<bool> RunAsync(string title, bool cancellable, Func<CancellationToken, Task<Notice>> work, string? closeWarning = null)
    {
        if (IsBusy || _life.IsCancellationRequested) return false;
        _closeWarning = closeWarning;
        using var op = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
        _op = op;
        IsBusy = true;
        CanCancel = cancellable;

        Notice result;
        var ok = false;
        try
        {
            // Hazırlık da try içinde: görünümdeki bir hata uygulamayı kalıcı olarak "meşgul" bırakmasın.
            ActivityVisible = true;
            ActivityTitle = title;
            Progress = 0;
            ProgressIndeterminate = true;
            Notice = null;
            LogCleared?.Invoke();
            UpdateState();
            result = await Task.Run(() => work(op.Token), op.Token);
            ok = true;
            ActivityTitle = title + " · tamamlandı";
        }
        catch (OperationCanceledException e)
        {
            // Yalnızca sistemi değiştiren işlemler (kapatma uyarısı verenler) yedek alır; tarama/indirme gibi işlemler için
            // "değişiklikler yedekli" demek yanıltıcı olur.
            result = new(NoticeKind.Info, !op.IsCancellationRequested ? e.Message
                : _closeWarning is null ? "İşlem iptal edildi." : "İşlem iptal edildi. O ana kadar yapılan değişiklikler yedekli.");
            ActivityTitle = title + " · iptal edildi";
        }
        catch (UserException e)
        {
            Log(e.Message);
            result = new(NoticeKind.Warning, e.Message);
            ActivityTitle = title + " · tamamlanamadı";
        }
        catch (Exception e)
        {
            CrashLog.Write(title, e);
            result = new(NoticeKind.Error, "Beklenmeyen bir sorun oluştu ve işlem tamamlanamadı. Ayrıntı günlük klasörüne kaydedildi.");
            ActivityTitle = title + " · tamamlanamadı";
        }
        finally
        {
            _op = null;
            _closeWarning = null;
            IsBusy = false;
            CanCancel = false;
            ProgressIndeterminate = false;
            if (ok) Progress = 1;
            UpdateState();
            try { Tick(); } catch (Exception e) { CrashLog.Write("Tick", e); }
        }
        if (_life.IsCancellationRequested) return false;
        Notice = result;
        UpdateState();
        await ReloadAsync();
        return ok;
    }

    private Task<bool> ConfirmAsync(string title, string text, string yes)
    {
        if (_life.IsCancellationRequested) return Task.FromResult(false);
        Answer(false);
        var request = new ConfirmRequest(title, text, yes);
        Confirm = request;
        return request.Done.Task;
    }

    private void Answer(bool value)
    {
        var request = Confirm;
        if (request is null) return;
        Confirm = null;
        request.Done.TrySetResult(value);
    }

    private async void Safe(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) { Report(e); }
    }

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception e) { Report(e); }
    }

    public void Report(Exception e)
    {
        CrashLog.Write("UI", e);
        if (!_life.IsCancellationRequested)
            Notice = new(NoticeKind.Error, "Beklenmeyen bir sorun oluştu. Uygulama çalışmaya devam ediyor; ayrıntı günlük klasörüne kaydedildi.");
    }

    private sealed class InlineProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
