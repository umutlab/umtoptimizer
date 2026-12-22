using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Shell;
using System.Windows.Threading;
using UMToptimizer.Core;
using UMToptimizer.UI;
using Xunit;

namespace UMToptimizer.Tests;

internal class FakeBackend : Backend
{
    public string? AdbPath = @"C:\fake\adb.exe";
    public List<AdbDevice> DeviceList = [];
    public List<AndroidSnapshot> SnapshotList = [];
    public WindowsBackupInfo? Backup;
    public Func<Task> Windows = () => Task.CompletedTask;
    public Func<Action<int, int>, Action<string>, CancellationToken, Task<ApplyResult>> Apply = (_, _, _) => Task.FromResult(new ApplyResult(3, [], 3, "log"));
    public List<string> Calls = [];

    public override string? LocateAdb() => AdbPath;
    public override string? CurrentAdb() => AdbPath;
    public int Watches;
    public Action<IReadOnlyList<AdbDevice>>? Push;
    public override async Task WatchDevicesAsync(Action<IReadOnlyList<AdbDevice>> onChange, CancellationToken ct)
    {
        Interlocked.Increment(ref Watches);
        Push = onChange;
        onChange(DeviceList);
        await Task.Delay(Timeout.Infinite, ct);
    }
    public override List<AndroidSnapshot> Snapshots() => SnapshotList;
    public override WindowsBackupInfo? WindowsBackup() => Backup;
    public override Task RunWindowsAsync(string mode, WindowsOptions o, Action<string> log, CancellationToken ct) { Calls.Add("windows:" + mode); log("sahte günlük satırı"); return Windows(); }
    public override Task<ApplyResult> ApplyAndroidAsync(Profile p, string serial, Action<int, int> progress, Action<string> log, CancellationToken ct) { Calls.Add("apply:" + serial); return Apply(progress, log, ct); }
    public override Task<int> RestoreAndroidAsync(string serial, Action<string> log, CancellationToken ct) { Calls.Add("restore:" + serial); return Task.FromResult(0); }
    public override Task RebootAsync(string serial, CancellationToken ct) { Calls.Add("reboot:" + serial); return Task.CompletedTask; }
    public override Task InstallAdbAsync(IProgress<double> progress, CancellationToken ct) { Calls.Add("install"); return Task.CompletedTask; }
    public Func<Task> ShutUp = () => Task.CompletedTask;
    public override Task RunShutUp10Async(IProgress<double> progress, Action<string> log, CancellationToken ct) { Calls.Add("oosu10"); return ShutUp(); }
    public override void SaveAdbPath(string file) => Calls.Add("save:" + file);
    public override void OpenFolder(string path) => Calls.Add("open");

    public override Task<List<AdbDevice>> ReconnectAsync(Action<string> log, CancellationToken ct) { Calls.Add("reconnect"); return Task.FromResult(DeviceList.ToList()); }

    public List<DevicePackage> Packages = [];
    public Dictionary<string, UadEntry> Uad = [];
    public HashSet<string> Rejected = [];
    public override Task<List<DevicePackage>> ScanPackagesAsync(string serial, CancellationToken ct) => Task.FromResult(Packages.ToList());
    public override Task<DebloatResult> DebloatAsync(string serial, IReadOnlyList<string> packages, bool restore, Action<int, int> progress, Action<string> log, CancellationToken ct)
    {
        Calls.Add($"{(restore ? "bring-back" : "remove")}:{string.Join(',', packages)}");
        var done = packages.Where(p => !Rejected.Contains(p)).ToList();
        Packages = Packages.Select(p => done.Contains(p.Name) ? p with { Removed = !restore } : p).ToList();
        return Task.FromResult(new DebloatResult(packages.Count, done, packages.Where(Rejected.Contains).ToList(), ""));
    }
    public override IReadOnlyDictionary<string, DateTimeOffset> DebloatHistory(string serial) => new Dictionary<string, DateTimeOffset>();
    public override UadEntry? DescribePackage(string package) => Uad.GetValueOrDefault(package);

    public AppSettings Settings = new() { AutoCheckUpdates = false };
    public Func<Task<ReleaseInfo?>> Latest = () => Task.FromResult<ReleaseInfo?>(null);
    public Version Version = new(4, 2, 0);
    public List<Uri> Opened = [];
    public override AppSettings LoadSettings() => Settings;
    public override void SaveSettings(AppSettings s) { Calls.Add($"settings:{s.AutoCheckUpdates}:{s.SkippedVersion}"); Settings = s; }
    public override Version AppVersion => Version;
    public override Task<ReleaseInfo?> LatestReleaseAsync(CancellationToken ct) { Calls.Add("check"); return Latest(); }
    public override void OpenPage(Uri page) => Opened.Add(page);
}

[Collection("CrashLog")]
public sealed class ViewModelTests
{
    private static readonly AdbDevice Phone = new("R58M12", "device", "SM_A525F");

    private static async Task Until(Func<bool> condition, string what)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "Zaman aşımı: " + what);
            await Task.Delay(10);
        }
    }

    private static async Task Answer(MainViewModel vm, bool yes)
    {
        await Until(() => vm.Confirm is not null, "onay katmanı");
        (yes ? vm.ConfirmYesCommand : vm.ConfirmNoCommand).Execute(null);
    }

    private static async Task<MainViewModel> Started(FakeBackend backend)
    {
        var vm = new MainViewModel(backend);
        vm.Start();
        await Until(() => vm.Devices.Count == backend.DeviceList.Count && vm.Snapshots.Count == backend.SnapshotList.Count && vm.AdbMissing == (backend.AdbPath is null), "ilk durum");
        await Task.Delay(50);
        return vm;
    }

    [Fact]
    public async Task ShutUp10Button_DownloadsAndRuns_WithoutAnyConfirmation()
    {
        var backend = new FakeBackend();
        using var vm = await Started(backend);

        vm.RunShutUp10Command.Execute(null);
        await Until(() => vm.Notice is not null, "bildirim");

        Assert.Contains("oosu10", backend.Calls);
        Assert.Equal(NoticeKind.Success, vm.Notice!.Kind);
        Assert.Null(vm.Confirm);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task ShutUp10Button_ShowsSignatureFailure_AsWarning()
    {
        var backend = new FakeBackend { ShutUp = () => throw new UserException("İndirilen dosyanın imzası doğrulanamadı") };
        using var vm = await Started(backend);

        vm.RunShutUp10Command.Execute(null);
        await Until(() => vm.Notice is not null, "bildirim");

        Assert.Contains("imzası", vm.Notice!.Text);
        Assert.NotEqual(NoticeKind.Success, vm.Notice.Kind);
    }

    [Fact]
    public async Task UnexpectedException_BecomesCalmNotice_AndUnlocksButtons()
    {
        var backend = new FakeBackend { Windows = () => throw new NullReferenceException("Object reference not set to an instance of an object.") };
        using var vm = await Started(backend);

        vm.ApplyWindowsCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.Notice is not null, "bildirim");

        Assert.Equal(NoticeKind.Error, vm.Notice!.Kind);
        Assert.DoesNotContain("Object reference", vm.Notice.Text);
        Assert.False(vm.IsBusy);
        Assert.True(vm.CanApplyWindows);
        Assert.Equal(TaskbarItemProgressState.None, vm.TaskbarState);
        Assert.Contains("NullReferenceException", File.ReadAllText(CrashLog.File));
    }

    [Fact]
    public async Task UserException_IsShownAsWarning_WithItsOwnMessage()
    {
        var backend = new FakeBackend { Windows = () => throw new UserException("Windows PowerShell bulunamadı.") };
        using var vm = await Started(backend);

        vm.ApplyWindowsCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.Notice is not null, "bildirim");

        Assert.Equal(new Notice(NoticeKind.Warning, "Windows PowerShell bulunamadı."), vm.Notice);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task AndroidApply_MostlyRejected_IsAWarning_AndDoesNotOfferReboot()
    {
        var backend = new FakeBackend { DeviceList = [Phone], Apply = (_, _, _) => Task.FromResult(new ApplyResult(2, ["a", "b"], 0, "log")) };
        using var vm = await Started(backend);
        await Until(() => vm.CanApplyAndroid, "cihaz");

        vm.ApplyAndroidCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.Notice is not null && !vm.IsBusy, "bildirim");
        await Task.Delay(100);

        Assert.Equal(NoticeKind.Warning, vm.Notice!.Kind);
        Assert.Contains("0/2", vm.Notice.Text);
        Assert.Null(vm.Confirm);
    }

    [Fact]
    public async Task PendingAppsOnly_KeepsRestoreAvailable_AndSaysOnlyAppsAreLeft()
    {
        var backend = new FakeBackend { Backup = new(DateTime.Now, false) { PendingAppsOnly = 2 } };
        using var vm = await Started(backend);
        await Until(() => vm.CanRestoreWindows, "geri yükleme");
        Assert.Contains("2 uygulama", vm.RestoreWindowsText);

        vm.RestoreWindowsCommand.Execute(null);
        await Until(() => vm.Confirm is not null, "onay");
        Assert.Contains("Kalan uygulamalar", vm.Confirm!.Title);
        await Answer(vm, yes: true);
        await Until(() => backend.Calls.Contains("windows:Restore"), "geri yükleme çağrısı");
    }

    [Fact]
    public async Task DeclinedUac_IsInformation_NotAnError()
    {
        var backend = new FakeBackend { Windows = () => throw new OperationCanceledException("Yönetici izni verilmedi; hiçbir değişiklik yapılmadı.") };
        using var vm = await Started(backend);

        vm.ApplyWindowsCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.Notice is not null, "bildirim");

        Assert.Equal(new Notice(NoticeKind.Info, "Yönetici izni verilmedi; hiçbir değişiklik yapılmadı."), vm.Notice);
    }

    [Fact]
    public async Task Success_ShowsSuccessNotice_AndPassesOptions()
    {
        var backend = new FakeBackend();
        using var vm = await Started(backend);
        vm.WindowsProfile = vm.WindowsProfiles.Single(p => p.Id == "aggressive");

        vm.ApplyWindowsCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.Notice is not null, "bildirim");

        Assert.Equal(NoticeKind.Success, vm.Notice!.Kind);
        Assert.Equal(["windows:Aggressive"], backend.Calls);
        Assert.Equal(1, vm.Progress);
    }

    [Fact]
    public async Task DecliningConfirmation_ChangesNothing()
    {
        var backend = new FakeBackend();
        using var vm = await Started(backend);

        vm.ApplyWindowsCommand.Execute(null);
        await Answer(vm, yes: false);
        await Task.Delay(50);

        Assert.Empty(backend.Calls);
        Assert.Null(vm.Notice);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task AndroidApply_IsDisabledWithReason_UntilDeviceIsReady()
    {
        using (var noAdb = await Started(new FakeBackend { AdbPath = null }))
        {
            Assert.False(noAdb.CanApplyAndroid);
            Assert.Equal("Önce ADB'yi indir.", noAdb.ApplyAndroidWhy);
            Assert.Equal(AdbState.Missing, noAdb.AdbState);
            noAdb.ApplyAndroidCommand.Execute(null);
            Assert.Null(noAdb.Confirm);
        }
        using (var waiting = await Started(new FakeBackend { DeviceList = [new("X1", "unauthorized", "")] }))
        {
            Assert.False(waiting.CanApplyAndroid);
            Assert.Equal(AdbState.Unauthorized, waiting.AdbState);
            Assert.NotNull(waiting.ApplyAndroidWhy);
        }
        using (var ready = await Started(new FakeBackend { DeviceList = [Phone] }))
        {
            Assert.True(ready.CanApplyAndroid);
            Assert.Null(ready.ApplyAndroidWhy);
            Assert.Equal(AdbState.Connected, ready.AdbState);
        }
    }

    [Fact]
    public async Task AndroidApply_BatchesLogAndProgress_ThenOffersReboot()
    {
        var release = new TaskCompletionSource();
        var logged = new TaskCompletionSource();
        var backend = new FakeBackend
        {
            DeviceList = [Phone],
            Apply = async (progress, log, _) =>
            {
                for (var i = 1; i <= 500; i++) { log("satır " + i); progress(i, 1000); }
                logged.SetResult();
                await release.Task;
                return new ApplyResult(1000, ["cmd power set-mode 1"], 990, "log");
            },
        };
        using var vm = await Started(backend);
        var chunks = new List<string>();
        vm.LogAppended += chunks.Add;

        vm.ApplyAndroidCommand.Execute(null);
        await Answer(vm, yes: true);
        // Calls.Add döngüden önce çalışır: sayıyı değil, 500 satırın gerçekten yazılmasını bekle.
        await logged.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(vm.IsBusy);
        Assert.True(vm.CanCancel);
        Assert.False(vm.CanApplyWindows);

        vm.Tick();
        Assert.Single(chunks);
        Assert.Equal(0.5, vm.Progress);
        Assert.Equal(TaskbarItemProgressState.Normal, vm.TaskbarState);

        release.SetResult();
        await Answer(vm, yes: true);
        await Until(() => backend.Calls.Contains("reboot:R58M12") && !vm.IsBusy, "yeniden başlatma");
        Assert.Equal(NoticeKind.Success, vm.Notice!.Kind);
    }

    // Root olmadan setprop ile yazılan debug.* özellikleri yeniden başlatmada silinir.
    [Fact]
    public async Task AndroidApply_RebootPrompt_WarnsThatTemporarySettingsAreLost()
    {
        var backend = new FakeBackend { DeviceList = [Phone] };
        using var vm = await Started(backend);
        Assert.Contains(vm.AndroidProfile!.Commands, c => c.StartsWith("setprop ", StringComparison.Ordinal));

        vm.ApplyAndroidCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.Confirm is { Yes: "Yeniden başlat" }, "yeniden başlatma sorusu");
        Assert.Contains("sıfırlanır", vm.Confirm!.Text);
        await Answer(vm, yes: false);
    }

    [Fact]
    public async Task Close_WhileIdle_IsAllowedImmediately()
    {
        using var vm = await Started(new FakeBackend());
        Assert.True(vm.TryClose(() => throw new InvalidOperationException("çağrılmamalı")));
        Assert.Null(vm.Confirm);
    }

    [Fact]
    public async Task Close_WhileBusy_AsksFirst_AndKeepsWorkingOnNo()
    {
        var backend = new FakeBackend { DeviceList = [Phone], Apply = async (_, _, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; } };
        using var vm = await Started(backend);
        vm.ApplyAndroidCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.IsBusy, "çalışıyor");

        var closed = false;
        Assert.False(vm.TryClose(() => closed = true));
        await Until(() => vm.Confirm is not null, "kapatma sorusu");
        Assert.Contains("yarıda", vm.Confirm!.Text);
        await Answer(vm, yes: false);
        await Task.Delay(50);
        Assert.False(closed);
        Assert.True(vm.IsBusy);
    }

    [Fact]
    public async Task Close_WhileDownloadingAdb_DoesNotTalkAboutRestore()
    {
        var gate = new TaskCompletionSource();
        var backend = new BlockingInstallBackend(gate.Task);
        using var vm = await Started(backend);
        vm.InstallAdbCommand.Execute(null);
        await Until(() => vm.IsBusy, "indiriliyor");

        Assert.False(vm.TryClose(() => { }));
        await Until(() => vm.Confirm is not null, "kapatma sorusu");
        Assert.DoesNotContain("Geri yükleme", vm.Confirm!.Text);
        Assert.DoesNotContain("Windows profili", vm.Confirm.Text);
        await Answer(vm, yes: false);
        gate.SetResult();
    }

    private sealed class BlockingInstallBackend(Task gate) : FakeBackend
    {
        public override async Task InstallAdbAsync(IProgress<double> progress, CancellationToken ct) => await gate.WaitAsync(ct);
    }

    [Fact]
    public async Task Close_WhileBusy_Yes_CancelsTheOperation_ThenCloses()
    {
        var backend = new FakeBackend { DeviceList = [Phone], Apply = async (_, _, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; } };
        using var vm = await Started(backend);
        vm.ApplyAndroidCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.IsBusy, "çalışıyor");

        var closed = false;
        Assert.False(vm.TryClose(() => closed = true));
        await Answer(vm, yes: true);
        await Until(() => closed, "kapandı");
        Assert.False(vm.IsBusy);
        Assert.True(vm.TryClose(() => throw new InvalidOperationException("ikinci kez sorulmamalı")));
    }

    [Fact]
    public async Task Cancel_StopsOperation_AndReportsInfo()
    {
        var backend = new FakeBackend
        {
            DeviceList = [Phone],
            Apply = async (_, _, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; },
        };
        using var vm = await Started(backend);

        vm.ApplyAndroidCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.IsBusy, "çalışıyor");
        vm.CancelCommand.Execute(null);
        await Until(() => vm.Notice is not null, "bildirim");

        Assert.Equal(NoticeKind.Info, vm.Notice!.Kind);
        Assert.False(vm.IsBusy);
        Assert.Null(vm.Confirm);
    }

    [Fact]
    public async Task Restore_RequiresBackup_AndMatchingDevice()
    {
        var snapshot = new AndroidSnapshot { Serial = "R58M12", Profiles = ["Balanced"] };
        using (var empty = await Started(new FakeBackend()))
        {
            Assert.False(empty.CanRestoreWindows);
            Assert.False(empty.CanRestoreAndroid);
            Assert.False(empty.HasSnapshots);
        }
        using (var unplugged = await Started(new FakeBackend { SnapshotList = [snapshot], Backup = new(DateTime.Now, false) }))
        {
            Assert.True(unplugged.CanRestoreWindows);
            Assert.False(unplugged.CanRestoreAndroid);
            Assert.Contains("R58M12", unplugged.RestoreAndroidWhy);
        }
        var backend = new FakeBackend { SnapshotList = [snapshot], DeviceList = [Phone] };
        using var vm = await Started(backend);
        Assert.True(vm.CanRestoreAndroid);
        vm.RestoreAndroidCommand.Execute(null);
        await Answer(vm, yes: true);
        await Until(() => vm.Notice is not null, "bildirim");
        Assert.Equal(["restore:R58M12"], backend.Calls);
    }

    [Fact]
    public async Task ConnectDevice_FindsPhoneTheWatcherMissed()
    {
        var backend = new FakeBackend();
        using var vm = await Started(backend);
        Assert.False(vm.CanApplyAndroid);

        vm.ConnectDeviceCommand.Execute(null);
        await Until(() => vm.Notice is not null && !vm.IsBusy, "cihaz yok bildirimi");
        Assert.Equal(NoticeKind.Warning, vm.Notice!.Kind);
        Assert.Contains("USB hata ayıklama", vm.Notice.Text);

        backend.DeviceList = [new("R58M12", "unauthorized", "")];
        vm.ConnectDeviceCommand.Execute(null);
        await Until(() => vm.AdbState == AdbState.Unauthorized && !vm.IsBusy, "izin bekleniyor");
        Assert.Contains("izin", vm.Notice!.Text);

        backend.DeviceList = [Phone];
        vm.ConnectDeviceCommand.Execute(null);
        await Until(() => vm.AdbState == AdbState.Connected && !vm.IsBusy, "cihaz bağlandı");
        Assert.Equal(new Notice(NoticeKind.Success, "SM A525F bağlandı."), vm.Notice);
        Assert.Equal(Phone, vm.Device);
        Assert.True(vm.CanApplyAndroid);
        Assert.Equal(["reconnect", "reconnect", "reconnect"], backend.Calls);
    }

    [Fact]
    public void GoCommand_ClampsPage()
    {
        using var vm = new MainViewModel(new FakeBackend());
        vm.GoCommand.Execute("2");
        Assert.Equal(2, vm.Page);
        vm.GoCommand.Execute("99");
        Assert.Equal(4, vm.Page);
        vm.GoCommand.Execute("çöp");
        Assert.Equal(4, vm.Page);
    }
    [Fact]
    public async Task Start_Twice_WatchesDevicesOnlyOnce()
    {
        var backend = new FakeBackend();
        using var vm = await Started(backend);
        vm.Start();
        await Task.Delay(100);
        Assert.Equal(1, backend.Watches);
    }

    [Fact]
    public async Task FailureWhileStartingAnOperation_DoesNotLeaveTheAppBusy()
    {
        var backend = new FakeBackend();
        using var vm = await Started(backend);
        var fail = true;
        vm.LogCleared += () => { if (fail) throw new InvalidOperationException("görünüm hatası"); };
        vm.Page = 1;
        vm.ApplyWindowsCommand.Execute(null);
        await Answer(vm, true);
        await Until(() => vm.Notice is not null, "hata bildirimi");
        Assert.False(vm.IsBusy);
        fail = false;
        vm.ApplyWindowsCommand.Execute(null);
        await Answer(vm, true);
        await Until(() => backend.Calls.Contains("windows:Standard"), "ikinci deneme çalışır");
    }

    [Fact]
    public async Task CancelledScan_DoesNotPromiseBackups()
    {
        var backend = new SlowScanBackend { DeviceList = [Phone] };
        using var vm = await Started(backend);
        vm.Page = 4;
        vm.ScanPackagesCommand.Execute(null);
        await Until(() => vm.IsBusy, "tarama başladı");
        vm.CancelCommand.Execute(null);
        await Until(() => !vm.IsBusy && vm.Notice is not null, "iptal");
        Assert.Equal("İşlem iptal edildi.", vm.Notice!.Text);
    }

    private sealed class SlowScanBackend : FakeBackend
    {
        public override async Task<List<DevicePackage>> ScanPackagesAsync(string serial, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return [];
        }
    }

    private static readonly ReleaseInfo NewRelease = new(new Version(4, 3, 0), new Uri("https://github.com/umutlab/umtoptimizer/releases/tag/v4.3.0"));

    [Fact]
    public async Task Startup_WithAutoCheckOn_ShowsBannerForNewerVersion()
    {
        var backend = new FakeBackend { Settings = new() { AutoCheckUpdates = true }, Latest = () => Task.FromResult<ReleaseInfo?>(NewRelease) };
        using var vm = await Started(backend);
        await Until(() => vm.Update is not null, "güncelleme şeridi");
        Assert.Contains("4.3.0", vm.UpdateText);
        Assert.Contains("4.2.0", vm.UpdateText);
        Assert.Equal("Sürüm 4.2.0", vm.VersionText);
    }

    [Fact]
    public async Task Startup_WithAutoCheckOff_DoesNotTouchTheNetwork()
    {
        var backend = new FakeBackend { Latest = () => Task.FromResult<ReleaseInfo?>(NewRelease) };
        using var vm = await Started(backend);
        await Task.Delay(100);
        Assert.DoesNotContain("check", backend.Calls);
        Assert.Null(vm.Update);
    }

    [Fact]
    public async Task Startup_CheckFailure_StaysSilent()
    {
        var backend = new FakeBackend { Settings = new() { AutoCheckUpdates = true }, Latest = () => throw new UserException("bağlantı yok") };
        using var vm = await Started(backend);
        await Until(() => backend.Calls.Contains("check"), "denetim");
        await Task.Delay(50);
        Assert.Null(vm.Notice);
        Assert.Null(vm.Update);
    }

    [Fact]
    public async Task Startup_SkippedVersion_IsNotOfferedAgain()
    {
        var backend = new FakeBackend { Settings = new() { AutoCheckUpdates = true, SkippedVersion = "4.3.0" }, Latest = () => Task.FromResult<ReleaseInfo?>(NewRelease) };
        using var vm = await Started(backend);
        await Until(() => backend.Calls.Contains("check"), "denetim");
        await Task.Delay(50);
        Assert.Null(vm.Update);
    }

    [Fact]
    public async Task ManualCheck_ReportsUpToDate_AndShowsSkippedVersionsToo()
    {
        var backend = new FakeBackend();
        using var vm = await Started(backend);
        vm.CheckUpdatesCommand.Execute(null);
        await Until(() => !vm.UpdateChecking && vm.UpdateStatus is not null, "denetim sonucu");
        Assert.Contains("En son sürüm", vm.UpdateStatus);

        backend.Settings = new() { SkippedVersion = "4.3.0" };
        backend.Latest = () => Task.FromResult<ReleaseInfo?>(NewRelease);
        vm.CheckUpdatesCommand.Execute(null);
        await Until(() => vm.Update is not null, "elle denetimde atlanan sürüm de gösterilir");
    }

    [Fact]
    public async Task ManualCheck_Failure_IsShownAsStatus_NotAsCrash()
    {
        var backend = new FakeBackend { Latest = () => throw new UserException("Güncellemeler denetlenemedi.") };
        using var vm = await Started(backend);
        vm.CheckUpdatesCommand.Execute(null);
        await Until(() => !vm.UpdateChecking && vm.UpdateStatus is not null, "hata durumu");
        Assert.Equal("Güncellemeler denetlenemedi.", vm.UpdateStatus);
        Assert.Null(vm.Notice);
    }

    [Fact]
    public async Task Banner_Open_LaunchesReleasePage_Skip_RemembersVersion()
    {
        var backend = new FakeBackend { Settings = new() { AutoCheckUpdates = true }, Latest = () => Task.FromResult<ReleaseInfo?>(NewRelease) };
        using var vm = await Started(backend);
        await Until(() => vm.Update is not null, "şerit");
        vm.OpenUpdateCommand.Execute(null);
        Assert.Equal([NewRelease.Page], backend.Opened);

        vm.SkipUpdateCommand.Execute(null);
        Assert.Null(vm.Update);
        Assert.Contains("settings:True:4.3.0", backend.Calls);
    }

    [Fact]
    public async Task Banner_Dismiss_HidesWithoutSkipping()
    {
        var backend = new FakeBackend { Settings = new() { AutoCheckUpdates = true }, Latest = () => Task.FromResult<ReleaseInfo?>(NewRelease) };
        using var vm = await Started(backend);
        await Until(() => vm.Update is not null, "şerit");
        vm.DismissUpdateCommand.Execute(null);
        Assert.Null(vm.Update);
        Assert.DoesNotContain(backend.Calls, c => c.StartsWith("settings:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ManualCheck_DuringStartupCheck_ReportsThatCheck()
    {
        var pending = new TaskCompletionSource<ReleaseInfo?>();
        var backend = new FakeBackend { Settings = new() { AutoCheckUpdates = true }, Latest = () => pending.Task };
        using var vm = await Started(backend);
        await Until(() => vm.UpdateChecking, "açılış denetimi sürüyor");
        vm.CheckUpdatesCommand.Execute(null);
        Assert.Equal("Denetleniyor…", vm.UpdateStatus);
        pending.SetResult(null);
        await Until(() => vm.UpdateStatus?.Contains("En son sürüm") == true, "sonuç gösterilir");
    }

    [Fact]
    public async Task UnexpectedUpdateFailure_IsSilentOnStartup_AndShownOnManualCheck()
    {
        var backend = new FakeBackend { Settings = new() { AutoCheckUpdates = true }, Latest = () => throw new IOException("bağlantı koptu") };
        using var vm = await Started(backend);
        await Until(() => backend.Calls.Contains("check") && !vm.UpdateChecking, "açılış denetimi");
        Assert.Null(vm.Notice);
        vm.CheckUpdatesCommand.Execute(null);
        await Until(() => !vm.UpdateChecking && vm.UpdateStatus is not null && vm.UpdateStatus != "Denetleniyor…", "elle denetim");
        Assert.Contains("denetlenemedi", vm.UpdateStatus);
        Assert.Null(vm.Notice);
    }

    [Fact]
    public async Task AutoCheckToggle_IsSaved()
    {
        var backend = new FakeBackend();
        using var vm = await Started(backend);
        Assert.False(vm.AutoCheckUpdates);
        vm.AutoCheckUpdates = true;
        Assert.Contains("settings:True:", backend.Calls);
    }
}

public sealed class DebloatViewModelTests
{
    private static readonly AdbDevice Phone = new("R58M12", "device", "SM_A525F");

    private static UadEntry Entry(Removal level, params string[] neededBy) => new("Oem", "Test açıklaması.\nİkinci satır.", level, [], neededBy);

    private static FakeBackend Device() => new()
    {
        DeviceList = [Phone],
        Packages = [new("com.oem.bloat", false), new("com.oem.core", false), new("com.oem.gone", true), new("com.oem.mystery", false), new("com.oem.tips", false)],
        Uad = new()
        {
            ["com.oem.bloat"] = Entry(Removal.Recommended),
            ["com.oem.tips"] = Entry(Removal.Recommended),
            ["com.oem.core"] = Entry(Removal.Unsafe),
            ["com.oem.gone"] = Entry(Removal.Advanced),
        },
    };

    private static async Task Until(Func<bool> condition, string what)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "Zaman aşımı: " + what);
            await Task.Delay(10);
        }
    }

    private static async Task<MainViewModel> Scanned(FakeBackend backend)
    {
        var vm = new MainViewModel(backend);
        vm.Start();
        await Until(() => vm.CanScan, "cihaz hazır");
        vm.ScanPackagesCommand.Execute(null);
        await Until(() => vm.DebloatScanned && !vm.IsBusy, "tarama");
        return vm;
    }

    private static async Task Confirm(MainViewModel vm, bool yes)
    {
        await Until(() => vm.Confirm is not null, "onay katmanı");
        (yes ? vm.ConfirmYesCommand : vm.ConfirmNoCommand).Execute(null);
    }

    [Fact]
    public async Task ScannedList_Survives_TheComboBoxBrieflyClearingTheDevice()
    {
        using var vm = await Scanned(Device());
        vm.DebloatRows[0].IsSelected = true;
        vm.Device = null; // WPF, cihaz listesi yenilenirken seçimi bir anlığına null yapar
        Assert.True(vm.DebloatScanned);
        Assert.Contains(vm.DebloatRows, r => r.IsSelected);
    }

    [Fact]
    public async Task ChoosingAnotherPhone_ClearsTheScannedList()
    {
        var backend = Device();
        var other = new AdbDevice("XYZ999", "device", "Pixel");
        backend.DeviceList = [Phone, other];
        using var vm = await Scanned(backend);
        vm.Device = other;
        Assert.False(vm.DebloatScanned);
    }

    [Fact]
    public async Task ChangingTheLevelFilter_DropsSelectionsThatBecomeHidden()
    {
        using var vm = await Scanned(Device());
        vm.DebloatLevel = vm.DebloatLevels.Single(l => l.Level == Removal.Unsafe);
        vm.DebloatRows.Single(r => r.Name == "com.oem.core").IsSelected = true;
        vm.DebloatLevel = vm.DebloatLevels[0];
        vm.DebloatRows.Single(r => r.Name == "com.oem.bloat").IsSelected = true;
        Assert.Equal("Seçilenleri kaldır (1)", vm.DebloatAction);
    }

    [Fact]
    public async Task Search_KeepsSelectionsAcrossQueries()
    {
        using var vm = await Scanned(Device());
        vm.DebloatSearch = "bloat";
        vm.DebloatRows.Single().IsSelected = true;
        vm.DebloatSearch = "tips";
        vm.DebloatRows.Single().IsSelected = true;
        Assert.Equal("Seçilenleri kaldır (2)", vm.DebloatAction);
    }

    [Fact]
    public async Task CancellingRemoval_DoesNotStartAnotherFullScan()
    {
        var backend = new SlowDebloatBackend
        {
            DeviceList = [Phone],
            Packages = [new("com.oem.bloat", false)],
            Uad = new() { ["com.oem.bloat"] = Entry(Removal.Recommended) },
        };
        using var vm = await Scanned(backend);
        vm.DebloatRows[0].IsSelected = true;
        vm.DebloatCommand.Execute(null);
        await Confirm(vm, true);
        await Until(() => vm.IsBusy, "kaldırma başladı");
        var scans = backend.Scans;
        vm.CancelCommand.Execute(null);
        await Until(() => !vm.IsBusy, "iptal");
        Assert.Equal(scans, backend.Scans);
    }

    private sealed class SlowDebloatBackend : FakeBackend
    {
        public int Scans;
        public override Task<List<DevicePackage>> ScanPackagesAsync(string serial, CancellationToken ct) { Interlocked.Increment(ref Scans); return base.ScanPackagesAsync(serial, ct); }
        public override async Task<DebloatResult> DebloatAsync(string serial, IReadOnlyList<string> packages, bool restore, Action<int, int> progress, Action<string> log, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new(0, [], [], "");
        }
    }

    [Fact]
    public async Task Scan_DefaultsToRecommended_AndSeparatesRemoved()
    {
        using var vm = await Scanned(Device());

        Assert.Equal(["com.oem.bloat", "com.oem.tips"], vm.DebloatRows.Select(r => r.Name));
        Assert.Equal("Test açıklaması.", vm.DebloatRows[0].Short);
        Assert.False(vm.CanDebloat);
        Assert.NotNull(vm.DebloatWhy);

        vm.DebloatLevel = vm.DebloatLevels.Single(l => l.Level is null);
        Assert.Equal(4, vm.DebloatRows.Count);
        Assert.Equal(Removal.Unlisted, vm.DebloatRows.Single(r => r.Name == "com.oem.mystery").Level);

        vm.DebloatView = 1;
        Assert.Equal(["com.oem.gone"], vm.DebloatRows.Select(r => r.Name));

        vm.DebloatView = 0;
        vm.DebloatSearch = "TIPS";
        Assert.Equal(["com.oem.tips"], vm.DebloatRows.Select(r => r.Name));
    }

    [Fact]
    public async Task SelectVisible_NeverPicksUnsafeOrUnlisted()
    {
        using var vm = await Scanned(Device());
        vm.DebloatLevel = vm.DebloatLevels.Single(l => l.Level is null);

        vm.SelectVisibleCommand.Execute(null);

        Assert.Equal(["com.oem.bloat", "com.oem.tips"], vm.DebloatRows.Where(r => r.IsSelected).Select(r => r.Name));
        Assert.True(vm.CanDebloat);
        vm.ClearSelectionCommand.Execute(null);
        Assert.False(vm.CanDebloat);
    }

    [Fact]
    public async Task Remove_ThenRestore_RoundTrips()
    {
        var backend = Device();
        using var vm = await Scanned(backend);

        vm.DebloatRows.Single(r => r.Name == "com.oem.bloat").IsSelected = true;
        vm.DebloatCommand.Execute(null);
        await Until(() => vm.Confirm is not null, "onay katmanı");
        Assert.DoesNotContain("Dikkat", vm.Confirm!.Text);
        await Confirm(vm, yes: true);
        await Until(() => vm.Notice is not null && vm.DebloatRows.Count == 1, "kaldırma");

        Assert.Equal(["remove:com.oem.bloat"], backend.Calls);
        Assert.Equal(NoticeKind.Success, vm.Notice!.Kind);
        Assert.Equal(["com.oem.tips"], vm.DebloatRows.Select(r => r.Name));

        vm.DebloatView = 1;
        Assert.Contains(vm.DebloatRows, r => r.Name == "com.oem.bloat");
        vm.DebloatRows.Single(r => r.Name == "com.oem.bloat").IsSelected = true;
        vm.DebloatCommand.Execute(null);
        await Confirm(vm, yes: true);
        await Until(() => backend.Calls.Count == 2 && vm.DebloatRows.All(r => r.Name != "com.oem.bloat"), "geri getirme");

        Assert.Equal("bring-back:com.oem.bloat", backend.Calls[1]);
        Assert.DoesNotContain(vm.DebloatRows, r => r.Name == "com.oem.bloat");
    }

    [Fact]
    public async Task RiskyRemoval_WarnsLoudly_AndDecliningChangesNothing()
    {
        var backend = Device();
        using var vm = await Scanned(backend);
        vm.DebloatLevel = vm.DebloatLevels.Single(l => l.Level == Removal.Unsafe);
        vm.DebloatRows.Single().IsSelected = true;

        vm.DebloatCommand.Execute(null);
        await Until(() => vm.Confirm is not null, "onay katmanı");
        Assert.Contains("Dikkat", vm.Confirm!.Text);
        Assert.Contains("Güvensiz", vm.Confirm.Text);
        await Confirm(vm, yes: false);
        await Task.Delay(50);

        Assert.Empty(backend.Calls);
    }

    [Fact]
    public async Task RejectedPackages_AreReportedAsWarning()
    {
        var backend = Device();
        backend.Rejected.Add("com.oem.tips");
        using var vm = await Scanned(backend);
        vm.SelectVisibleCommand.Execute(null);

        vm.DebloatCommand.Execute(null);
        await Confirm(vm, yes: true);
        await Until(() => vm.Notice is not null && vm.DebloatRows.Count == 1, "kaldırma");

        Assert.Equal(NoticeKind.Warning, vm.Notice!.Kind);
        Assert.Contains("1/2", vm.Notice.Text);
        Assert.Equal(["com.oem.tips"], vm.DebloatRows.Select(r => r.Name));
    }

    [Fact]
    public async Task UnpluggingDevice_ClearsStaleList()
    {
        var backend = Device();
        using var vm = await Scanned(backend);
        backend.Push!([]);
        await Until(() => !vm.DebloatScanned, "cihaz çıkarılınca liste temizlenir");
        Assert.Empty(vm.DebloatRows);
        Assert.False(vm.CanScan);
    }
}

public sealed class WindowSmokeTests
{
    [Fact]
    public void MainWindow_Opens_WithTaskbarInfo_AndNoDispatcherErrors()
    {
        Exception? failure = null;
        var errors = new List<Exception>();
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App();
                app.InitializeComponent();
                app.DispatcherUnhandledException += (_, e) => { errors.Add(e.Exception); e.Handled = true; };
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                var backend = new FakeBackend
                {
                    Windows = () => Task.Delay(400),
                    Settings = new() { AutoCheckUpdates = true },
                    Latest = () => Task.FromResult<ReleaseInfo?>(new(new Version(4, 3, 0), new Uri("https://github.com/umutlab/umtoptimizer/releases/tag/v4.3.0"))),
                    DeviceList = [new("R58M12", "device", "SM_A525F")],
                    Packages = [new("com.oem.bloat", false), new("com.oem.core", false), new("com.oem.gone", true)],
                    Uad = new()
                    {
                        ["com.oem.bloat"] = new("Oem", "Açıklama.", Removal.Recommended, ["com.oem.core"], []),
                        ["com.oem.core"] = new("Aosp", "Çekirdek.", Removal.Recommended, [], ["com.oem.bloat"]),
                    },
                };
                var window = new MainWindow(new MainViewModel(backend));
                window.Show();
                Assert.NotNull(window.TaskbarItemInfo);
                string[] keys =
                [
                    "CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush", "TextFillColorPrimaryBrush", "TextFillColorSecondaryBrush",
                    "SubtleFillColorSecondaryBrush", "AccentFillColorDefaultBrush", "AccentTextFillColorPrimaryBrush", "AccentButtonStyle",
                    "SystemFillColorSuccessBrush", "SystemFillColorCautionBrush", "SystemFillColorCriticalBrush", "SystemFillColorAttentionBrush",
                    "SystemFillColorSuccessBackgroundBrush", "SystemFillColorCautionBackgroundBrush", "SystemFillColorCriticalBackgroundBrush",
                    "SystemFillColorAttentionBackgroundBrush", "TextFillColorTertiaryBrush", "SolidBackgroundFillColorBaseBrush", "SmokeFillColorDefaultBrush", "SurfaceStrokeColorDefaultBrush",
                ];
                Assert.DoesNotContain(keys, k => window.TryFindResource(k) is null);
                var vm = Assert.IsType<MainViewModel>(window.DataContext);
                PumpUntil(() => window.UpdateBanner.IsVisible, "güncelleme şeridi");
                vm.DismissUpdateCommand.Execute(null);
                Pump();
                Assert.False(window.UpdateBanner.IsVisible);
                for (var page = 0; page <= 4; page++) { vm.Page = page; Pump(); }
                Assert.Equal(TaskbarItemProgressState.None, window.TaskbarItemInfo.ProgressState);

                vm.Page = 1;
                vm.ApplyWindowsCommand.Execute(null);
                PumpUntil(() => vm.Confirm is not null, "onay katmanı");
                vm.ConfirmYesCommand.Execute(null);
                PumpUntil(() => vm.IsBusy, "işlem başladı");
                Assert.Equal(TaskbarItemProgressState.Indeterminate, window.TaskbarItemInfo.ProgressState);
                PumpUntil(() => vm.Notice is not null, "işlem bitti");
                Assert.Equal(NoticeKind.Success, vm.Notice!.Kind);
                Assert.Equal(["windows:Standard"], backend.Calls.Where(c => c != "check"));
                Assert.Contains("sahte günlük satırı", window.LogBox.Text);
                Assert.Equal(TaskbarItemProgressState.None, window.TaskbarItemInfo.ProgressState);
                Assert.True(vm.CanApplyWindows);

                vm.Page = 4;
                PumpUntil(() => vm.CanScan, "cihaz hazır");
                vm.ScanPackagesCommand.Execute(null);
                PumpUntil(() => vm.DebloatScanned && !vm.IsBusy, "tarama");
                Assert.Equal(2, vm.DebloatRows.Count);
                vm.DebloatFocus = vm.DebloatRows[0];
                vm.DebloatRows[0].IsSelected = true;
                Pump();
                vm.DebloatView = 1;
                Pump();
                Assert.Single(vm.DebloatRows);

                window.Close();
                Pump();
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "Pencere testi zaman aşımına uğradı.");
        Assert.Null(failure);
        Assert.Empty(errors);
    }

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void PumpUntil(Func<bool> condition, string what)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "Zaman aşımı: " + what);
            Pump();
            Thread.Sleep(5);
        }
    }
}
