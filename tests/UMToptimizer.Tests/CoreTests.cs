using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using UMToptimizer.Core;
using Xunit;

namespace UMToptimizer.Tests;

internal static class TestSetup
{
    [ModuleInitializer]
    internal static void Init() => AppPaths.Root = Directory.CreateTempSubdirectory("umt-tests-").FullName;
}

public sealed class ProfileTests
{
    public static TheoryData<string> AndroidIds => [.. Profiles.For(Platform.Android).Select(p => p.Id)];

    [Theory, MemberData(nameof(AndroidIds))]
    public void AndroidProfile_LoadsCleanCommands(string id)
    {
        var p = Profiles.Find(Platform.Android, id)!;
        Assert.NotEmpty(p.Commands);
        Assert.DoesNotContain(p.Commands, c => c.StartsWith("adb ", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(p.Commands, c => c.Contains('\n') || c.Contains('\r'));
        Assert.Equal(p.Commands.Count, p.Commands.Distinct().Count());
    }

    [Fact]
    public void Balanced_DuplicatesRemoved() => Assert.Equal(700, Profiles.Find(Platform.Android, "balanced")!.Commands.Count);

    [Theory]
    [InlineData("adb shell settings put global x 1", "settings put global x 1")]
    [InlineData("  adb shell setprop a b  ", "setprop a b")]
    [InlineData("adb shell 'settings put global k \"{a:b}\"'", "settings put global k \"{a:b}\"")]
    [InlineData("adb shell setprop a ''", "setprop a ''")]
    public void Normalize_StripsPrefixAndWrappingQuotes(string line, string expected) => Assert.Equal(expected, Profile.Normalize(line));

    [Theory]
    [InlineData(Platform.Windows, "balanced", "standard")]
    [InlineData(Platform.Windows, "performance", "aggressive")]
    [InlineData(Platform.Android, "Extra Boost", "extra-boost")]
    [InlineData(Platform.Android, "extraboost", "extra-boost")]
    [InlineData(Platform.Android, "VULKAN", "vulkan")]
    public void Find_AcceptsAliases(Platform platform, string key, string expectedId) => Assert.Equal(expectedId, Profiles.Find(platform, key)?.Id);

    [Fact]
    public void Find_ReturnsNull_ForUnknown() => Assert.Null(Profiles.Find(Platform.Android, "yok"));

    [Fact]
    public void EveryAndroidCommand_IsBackedUpAndUndoable()
    {
        var missing = Profiles.For(Platform.Android).SelectMany(p => p.Commands).Where(c => Android.Target(c) is null).ToList();
        Assert.True(missing.Count == 0, "Yedeklenmeyen komutlar:\n" + string.Join('\n', missing));
    }

    [Fact]
    public void EveryAndroidBackupTarget_HasARestorableKeyAndNamespace()
    {
        var bad = Profiles.For(Platform.Android).SelectMany(p => p.Commands)
            .Where(c => Android.Target(c) is { } t && Android.RestoreCommand(t with { Value = "1" }) is null && Android.RestoreCommand(t with { Value = "true" }) is null && Android.RestoreCommand(t with { Value = "reset" }) is null)
            .ToList();
        Assert.True(bad.Count == 0, "Geri yazılamayacak hedefler:\n" + string.Join('\n', bad));
    }

    private static IEnumerable<(string Profile, string Command, Setting Target)> AndroidTargets() =>
        Profiles.For(Platform.Android).SelectMany(p => p.Commands.Select(c => (p.Id, c, Android.Target(c)))).Where(x => x.Item3 is not null).Select(x => (x.Id, x.c, x.Item3!));

    // "settings put global persist.x 1" sistem özelliğini değiştirmez; ayar veritabanına okunmayan bir anahtar ekler.
    [Fact]
    public void AndroidProfiles_HaveNoPlaceboSettingsKeys()
    {
        var placebo = AndroidTargets().Where(x => x.Target.Kind == "settings" && x.Target.Key.Contains('.')).Select(x => $"{x.Profile}: {x.Command}").ToList();
        Assert.True(placebo.Count == 0, $"{placebo.Count} etkisiz komut:\n" + string.Join('\n', placebo.Take(20)));
    }

    // Root olmadan kabuk kullanıcısı persist.* özelliklerini yazamaz; satır her cihazda başarısız olur.
    [Fact]
    public void AndroidProfiles_DoNotSetPersistentPropsThatNeedRoot()
    {
        var bad = AndroidTargets().Where(x => x.Target.Kind == "prop" && (x.Target.Key.StartsWith("persist.", StringComparison.Ordinal) || x.Target.Key.StartsWith("ro.", StringComparison.Ordinal))).Select(x => $"{x.Profile}: {x.Command}").ToList();
        Assert.True(bad.Count == 0, string.Join('\n', bad));
    }

    [Fact]
    public void AndroidProfiles_WriteEachTargetOnlyOnce()
    {
        var dup = AndroidTargets().Where(x => x.Target.Kind is "settings" or "prop" or "config")
            .GroupBy(x => (x.Profile, x.Target.Id)).Where(g => g.Count() > 1).Select(g => $"{g.Key.Profile}: {string.Join(" | ", g.Select(x => x.Command))}").ToList();
        Assert.True(dup.Count == 0, "Aynı hedefe birden çok değer:\n" + string.Join('\n', dup));
    }

    [Fact]
    public void AndroidProfiles_DoNotTouchWifiCountryOrCarrierCodes() =>
        Assert.DoesNotContain(Profiles.For(Platform.Android).SelectMany(p => p.Commands),
            c => c.Contains("country", StringComparison.OrdinalIgnoreCase) || c.Contains("_mcc", StringComparison.Ordinal) || c.Contains("_mnc", StringComparison.Ordinal));

    [Fact]
    public void AndroidProfiles_HaveNoMisspelledProps() =>
        Assert.DoesNotContain(Profiles.For(Platform.Android).SelectMany(p => p.Commands), c => c.Contains("indeks", StringComparison.Ordinal));

    [Fact]
    public void WindowsProfiles_MapToScriptModes() =>
        Assert.All(Profiles.For(Platform.Windows), p => Assert.Contains(p.Source, WindowsTweaks.Modes));
}

public sealed class DebloatTests
{
    [Fact]
    public void Catalog_LoadsEmbeddedUadList()
    {
        Assert.True(Debloat.Catalog.Count > 5000);
        var jelly = Debloat.Catalog["org.lineageos.jelly"];
        Assert.Equal(Removal.Recommended, jelly.Removal);
        Assert.Equal("Oem", jelly.List);
        Assert.Contains("Browser", jelly.Description);
        Assert.Equal(Removal.Unsafe, Debloat.Catalog["android.ext.shared"].Removal);
        Assert.All(Debloat.Catalog.Keys, k => Assert.True(Debloat.IsSafePackage(k)));
    }

    [Fact]
    public void ParseCatalog_UnknownLevelIsTreatedAsUnsafe_AndBadNamesAreDropped()
    {
        const string json = """
            { "com.ok": { "list": "Oem", "description": " d ", "removal": "Bilinmeyen", "dependencies": ["com.dep", "bad;rm -rf"], "neededBy": null },
              "bad name; reboot": { "removal": "Recommended" },
              "com.unlisted": { "removal": "Unlisted" } }
            """;
        var catalog = Debloat.ParseCatalog(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        Assert.Equal(["com.ok", "com.unlisted"], catalog.Keys.Order());
        Assert.Equal(Removal.Unsafe, catalog["com.ok"].Removal);
        Assert.Equal(Removal.Unsafe, catalog["com.unlisted"].Removal);
        Assert.Equal("d", catalog["com.ok"].Description);
        Assert.Equal(["com.dep"], catalog["com.ok"].Dependencies);
        Assert.Empty(catalog["com.ok"].NeededBy);
    }

    [Fact]
    public void ParseScan_MarksPackagesMissingFromInstalledListAsRemoved()
    {
        var packages = Debloat.ParseScan(
            "@@all\r\npackage:com.b\r\npackage:com.a\r\npackage:com.gone\r\nWARNING: linker noise\r\npackage:bad;name\r\n" +
            "@@now\r\npackage:com.a\r\npackage:com.b\r\npackage:com.onlynow\r\n@@done\r\npackage:com.after\r\n");
        Assert.Equal(
            [new DevicePackage("com.a", false), new("com.b", false), new("com.gone", true), new("com.onlynow", false)],
            packages);
    }

    [Theory]
    [InlineData("com.android.chrome", true)]
    [InlineData("android", true)]
    [InlineData("com.a_b.C9", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("com.a;reboot", false)]
    [InlineData("com.a b", false)]
    [InlineData("-k", false)]
    [InlineData("com.a$(id)", false)]
    [InlineData("com.a\n", false)]
    public void IsSafePackage_AllowsOnlyPackageCharacters(string? name, bool safe) => Assert.Equal(safe, Debloat.IsSafePackage(name));

    [Theory]
    [InlineData(false, "Success", true)]
    [InlineData(false, "Failure [not installed for 0]", false)]
    [InlineData(false, "Failure [DELETE_FAILED_INTERNAL_ERROR]", false)]
    [InlineData(false, "", false)]
    [InlineData(true, "Package com.a installed for user: 0", true)]
    [InlineData(true, "android.content.pm.PackageManager$NameNotFoundException: Package com.a doesn't exist", false)]
    [InlineData(true, "Success", false)]
    public void IsSuccess_ReadsPmOutput(bool restore, string output, bool ok) => Assert.Equal(ok, Debloat.IsSuccess(restore, output));

    [Fact]
    public void Commands_TargetOnlyTheMainUser()
    {
        Assert.Equal("pm uninstall --user 0 com.a", Debloat.Command("com.a", restore: false));
        Assert.Equal("cmd package install-existing --user 0 com.a", Debloat.Command("com.a", restore: true));
    }

    [Fact]
    public async Task Run_RejectsUnsafeNames_BeforeTouchingTheDevice()
    {
        var e = await Assert.ThrowsAsync<UserException>(() => Debloat.RunAsync("SERIAL", ["com.ok", "com.a;reboot"], restore: false));
        Assert.Contains("Geçersiz paket adı", e.Message);
    }

    [Fact]
    public void History_IsPerDevice_AndEmptyWhenMissing()
    {
        Assert.Empty(Debloat.History("NOSUCHDEVICE"));
        Assert.NotEqual(Debloat.HistoryFile("a:b"), Debloat.HistoryFile("a_b"));
        Json.Write(Debloat.HistoryFile("PHONE1"), new DebloatHistory { Serial = "OTHER", Removed = { ["com.a"] = DateTimeOffset.Now } });
        Assert.Empty(Debloat.History("PHONE1"));
        Json.Write(Debloat.HistoryFile("PHONE1"), new DebloatHistory { Serial = "PHONE1", Removed = { ["com.a"] = DateTimeOffset.Now, ["bad name"] = DateTimeOffset.Now } });
        Assert.Equal(["com.a"], Debloat.History("PHONE1").Keys);
    }
}

public sealed class AdbParsingTests
{
    [Fact]
    public void DevicesLong_SpaceSeparated_IsParsed()
    {
        var list = AdbDevice.ParseAll("""
            * daemon not running; starting now at tcp:5037
            * daemon started successfully
            List of devices attached
            R58M12ABCDE            device usb:1-1 product:a52qnsxx model:SM_A525F device:a52q transport_id:1
            emulator-5554          unauthorized transport_id:2
            192.168.1.20:5555      device product:x model:Pixel_8 transport_id:3
            """);
        Assert.Equal(3, list.Count);
        Assert.True(list[0].Ready);
        Assert.Equal("SM_A525F", list[0].Model);
        Assert.Equal("SM A525F", list[0].Name);
        Assert.Equal("unauthorized", list[1].State);
        Assert.False(list[1].Ready);
        Assert.Equal("192.168.1.20:5555", list[2].Serial);
    }

    [Fact]
    public void DevicesShort_TabSeparated_IsParsed()
    {
        var d = AdbDevice.Parse("ABC123\tdevice");
        Assert.Equal(("ABC123", "device", ""), (d!.Serial, d.State, d.Model));
    }

    [Theory]
    [InlineData("R58M12ABCDE", true)]
    [InlineData("192.168.1.20:5555", true)]
    [InlineData("adb-ABC._adb-tls-connect._tcp", true)]
    [InlineData("-s", false)]
    [InlineData("a b", false)]
    [InlineData("a;reboot", false)]
    [InlineData("abc\n", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSafeSerial_AllowsOnlyPlainTokens(string? serial, bool expected) => Assert.Equal(expected, Adb.IsSafeSerial(serial));

    [Fact]
    public void Parse_RejectsUnsafeSerial() => Assert.Null(AdbDevice.Parse("--help device"));

    [Theory]
    [InlineData("adb server version (40) doesn't match this client (41); killing...")]
    [InlineData("adb: failed to check server version: protocol fault")]
    [InlineData("cannot connect to daemon")]
    public void Parse_IgnoresAdbStatusMessages(string line) => Assert.Null(AdbDevice.Parse(line));

    [Fact]
    public void ElevatedApp_UsesOnlyGoogleSignedAdb()
    {
        var dir = Directory.CreateTempSubdirectory("umt-adb-").FullName;
        try
        {
            var planted = Path.Combine(dir, "adb.exe");
            File.WriteAllBytes(planted, [0x4D, 0x5A, 0, 0]);
            Assert.True(Adb.Acceptable(planted, elevated: false));
            Assert.False(Adb.Acceptable(planted, elevated: true));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("R58M12 device", "device")]
    [InlineData("R58M12\tunauthorized", "unauthorized")]
    [InlineData("emulator-5554 offline", "offline")]
    [InlineData("R58M12 no permissions (user in plugdev group)", "no")]
    public void Parse_AcceptsRealDeviceStates(string line, string state) => Assert.Equal(state, AdbDevice.Parse(line)?.State);

    [Theory]
    [InlineData("settings put global foo 1", "settings|global|foo")]
    [InlineData("settings put secure a.b_c 'x y'", "settings|secure|a.b_c")]
    [InlineData("setprop debug.hwui.renderer skiavk", "prop||debug.hwui.renderer")]
    [InlineData("device_config put runtime_native usap_pool_enabled true", "config|runtime_native|usap_pool_enabled")]
    [InlineData("cmd device_config put activity_manager max_cached_processes 32", "config|activity_manager|max_cached_processes")]
    [InlineData("settings put --user 0 global sqlite_compatibility_wal_flags a=1,b=2", "settings|global|sqlite_compatibility_wal_flags")]
    [InlineData("settings --user 0 put secure foo 1", "settings|secure|foo")]
    [InlineData("cmd power set-mode 1", "power||mode")]
    [InlineData("cmd power set-mode 0", "power||mode")]
    [InlineData("cmd power set-fixed-performance-mode-enabled false", "power||fixed-performance")]
    [InlineData("dumpsys deviceidle force-idle", "deviceidle||force")]
    [InlineData("cmd looper_stats disable", "looper||enabled")]
    [InlineData("cmd connectivity set-chain3-enabled false", "chain3||enabled")]
    [InlineData("pm compile -a -f -m everything", "compile||all")]
    [InlineData("pm bg-dexopt-job", "compile||all")]
    public void Target_RecognizesUndoableCommands(string cmd, string id) => Assert.Equal(id, Android.Target(cmd)?.Id);

    [Theory]
    [InlineData("cmd wifi set-poll-rssi-interval-msecs 5000")]
    [InlineData("pm compile --reset -a")]
    [InlineData("pm compile -a ; reboot")]
    [InlineData("settings put system --user 0 foo 0")]
    [InlineData("reboot")]
    public void Target_ReturnsNull_ForNonUndoable(string cmd) => Assert.Null(Android.Target(cmd));

    [Theory]
    [InlineData("power||mode", "settings|global|low_power", "1", "1")]
    [InlineData("power||mode", "settings|global|low_power", "0", "0")]
    [InlineData("power||mode", "yok", "", "0")]
    [InlineData("deviceidle||force", "deviceidle||force", "true", "true")]
    [InlineData("deviceidle||force", "yok", "", "false")]
    [InlineData("chain3||enabled", "chain3||enabled", "chain:enabled", "true")]
    [InlineData("chain3||enabled", "chain3||enabled", "Unknown command", "false")]
    [InlineData("power||fixed-performance", "yok", "", "false")]
    [InlineData("looper||enabled", "yok", "", "true")]
    [InlineData("compile||all", "yok", "", "reset")]
    [InlineData("settings|global|foo", "settings|global|foo", "5", "5")]
    [InlineData("settings|global|foo", "settings|global|foo", "null", null)]
    [InlineData("settings|global|foo", "yok", "", null)]
    [InlineData("prop||debug.x", "prop||debug.x", "null", "null")]
    public void Capture_StoresThePreviousStateOrTheSystemDefault(string id, string readKey, string readValue, string? expected)
    {
        var parts = id.Split('|');
        var current = new Dictionary<string, string> { [readKey] = readValue };
        Assert.Equal(expected, Android.Capture(new(parts[0], parts[1], parts[2], null), current));
    }

    [Theory]
    [InlineData("power||mode", "0")]
    [InlineData("deviceidle||force", "false")]
    [InlineData("chain3||enabled", "false")]
    public void Capture_ForSnapshotFromOlderVersion_UsesDefaultInsteadOfAlreadyChangedState(string id, string expected)
    {
        var parts = id.Split('|');
        var current = new Dictionary<string, string> { ["settings|global|low_power"] = "1", ["deviceidle||force"] = "true", ["chain3||enabled"] = "chain:enabled" };
        Assert.Equal(expected, Android.Capture(new(parts[0], parts[1], parts[2], null), current, changedByOlderVersion: true));
    }

    [Fact]
    public void Capture_ForSnapshotFromOlderVersion_StillReadsSettings() =>
        Assert.Equal("5", Android.Capture(new("settings", "global", "foo", null), new Dictionary<string, string> { ["settings|global|foo"] = "5" }, changedByOlderVersion: true));

    [Fact]
    public void ParseCurrent_ReadsSingleValueStateSections()
    {
        var map = Android.ParseCurrent("@@deviceidle|force\ntrue\n@@chain3|enabled\nchain:disabled\nfazla satır\n@@done\n");
        Assert.Equal("true", map["deviceidle||force"]);
        Assert.Equal("chain:disabled", map["chain3||enabled"]);
    }

    [Fact]
    public void ParseCurrent_ReadsAllSections()
    {
        var map = Android.ParseCurrent("""
            @@global
            window_animation_scale=1.0
            battery_saver_constants=a=1,b=2
            empty_value=
            @@system
            screen_brightness=128
            @@prop
            [debug.hwui.renderer]: [skiagl]
            [ro.weird]: [ends]]]
            @@config
            runtime_native/usap_pool_enabled=false
            """.Replace("\r\n", "\n"));
        Assert.Equal("1.0", map["settings|global|window_animation_scale"]);
        Assert.Equal("a=1,b=2", map["settings|global|battery_saver_constants"]);
        Assert.Equal("", map["settings|global|empty_value"]);
        Assert.Equal("128", map["settings|system|screen_brightness"]);
        Assert.Equal("skiagl", map["prop||debug.hwui.renderer"]);
        Assert.Equal("ends]]", map["prop||ro.weird"]);
        Assert.Equal("false", map["config|runtime_native|usap_pool_enabled"]);
    }
}

public sealed class RestoreCommandTests
{
    [Theory]
    [InlineData("settings", "global", "foo", null, "settings delete global foo")]
    [InlineData("settings", "global", "foo", "1", "settings put global foo '1'")]
    [InlineData("settings", "global", "foo", "", "settings put global foo ''")]
    [InlineData("settings", "system", "foo", "it's", "settings put system foo 'it'\\''s'")]
    [InlineData("config", "ns", "k", null, "device_config delete ns k")]
    [InlineData("prop", "", "debug.x", null, "setprop debug.x ''")]
    [InlineData("power", "", "mode", "0", "cmd power set-mode 0")]
    [InlineData("power", "", "mode", "1", "cmd power set-mode 1")]
    [InlineData("power", "", "fixed-performance", "false", "cmd power set-fixed-performance-mode-enabled false")]
    [InlineData("deviceidle", "", "force", "false", "dumpsys deviceidle unforce")]
    [InlineData("deviceidle", "", "force", "true", "dumpsys deviceidle force-idle")]
    [InlineData("looper", "", "enabled", "true", "cmd looper_stats enable")]
    [InlineData("chain3", "", "enabled", "false", "cmd connectivity set-chain3-enabled false")]
    [InlineData("chain3", "", "enabled", "true", "cmd connectivity set-chain3-enabled true")]
    [InlineData("compile", "", "all", "reset", "pm compile --reset -a")]
    public void RestoreCommand_BuildsQuotedCommand(string kind, string ns, string key, string? value, string expected)
        => Assert.Equal(expected, Android.RestoreCommand(new(kind, ns, key, value)));

    [Theory]
    [InlineData("settings", "global", "x; reboot", "1")]
    [InlineData("settings", "global", "$(rm -rf /sdcard)", "1")]
    [InlineData("settings", "glo`id`bal", "x", "1")]
    [InlineData("prop", "", "a|b", "1")]
    [InlineData("bilinmeyen", "", "a", "1")]
    [InlineData("settings", "", "x", "1")]
    [InlineData("prop", "global", "x", "1")]
    [InlineData("settings", "global", "x", "1\nreboot")]
    [InlineData("power", "", "mode", "2")]
    [InlineData("power", "", "mode", "1; reboot")]
    [InlineData("power", "x", "mode", "1")]
    [InlineData("power", "", "bilinmeyen", "1")]
    [InlineData("deviceidle", "", "force", "evet")]
    [InlineData("chain3", "", "enabled", "")]
    [InlineData("compile", "", "all", "everything")]
    [InlineData("settings", "global\n", "reboot", "1")]
    [InlineData("settings", "global", "reboot\n", "1")]
    [InlineData("config", "ns\n", "k", "1")]
    [InlineData("prop", "", "debug.x\n", "1")]
    [InlineData("settings", "bilinmeyen", "x", "1")]
    [InlineData("settings", "global", "--user", "1")]
    [InlineData("config", "-ns", "k", "1")]
    public void RestoreCommand_RejectsUnsafeInput(string kind, string ns, string key, string value)
        => Assert.Null(Android.RestoreCommand(new(kind, ns, key, value)));

    [Fact]
    public void RestoreCommand_NullFieldsFromTamperedJson_DoNotThrow() =>
        Assert.Null(Android.RestoreCommand(new(null!, null!, null!, null)));

    [Fact]
    public void RestorePlan_RunsSlowRecompileLast_AndKeepsUnsafeEntriesAside()
    {
        var plan = Android.RestorePlan([
            new("compile", "", "all", "reset"),
            new("settings", "global", "a", "1"),
            new("settings", "global", "x; reboot", "1"),
            new("deviceidle", "", "force", "false"),
        ], allowed: new HashSet<string> { "compile||all", "settings|global|a", "settings|global|x; reboot", "deviceidle||force" });
        Assert.Equal(["settings put global a '1'", "dumpsys deviceidle unforce", "pm compile --reset -a", null], plan.Select(p => p.Cmd));
    }

    // 4.2.0 ve öncesinde profillerde olan, sonra çıkarılan hedefler: eski yedekler bunları hâlâ geri alabilmeli.
    [Theory]
    [InlineData("settings", "global", "persist.sys.dalvik.multithread")]
    [InlineData("settings", "global", "wifi_country_code")]
    [InlineData("prop", "", "debug.sf.gpu_freq_indeks")]
    public void RestorePlan_StillRestoresTargetsRemovedFromProfiles(string kind, string ns, string key)
    {
        var plan = Android.RestorePlan([new Setting(kind, ns, key, null)]);
        Assert.NotNull(Assert.Single(plan).Cmd);
    }

    [Fact]
    public void LegacyTargets_AreAllWellFormedAndRestorable()
    {
        using var stream = typeof(Android).Assembly.GetManifestResourceStream("legacy_targets.txt")!;
        var ids = new StreamReader(stream).ReadToEnd().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Assert.True(ids.Length > 700);
        var bad = ids.Where(id => id.Split('|') is not [var kind, var ns, var key]
            || Android.RestorePlan([new Setting(kind, ns, key, "1")]).Single().Cmd is null).ToList();
        Assert.True(bad.Count == 0, string.Join('\n', bad));
    }

    [Fact]
    public void RestorePlan_RefusesKeysNoProfileEverChanged()
    {
        var plan = Android.RestorePlan([
            new("settings", "global", "adb_enabled", "0"),
            new("settings", "global", "burn_in_protection", "0"),
        ]);
        Assert.Equal(["settings put global burn_in_protection '0'", null], plan.Select(p => p.Cmd));
    }

    [Fact]
    public void RestoreCommand_ValueInjection_IsQuoted()
    {
        var cmd = Android.RestoreCommand(new("settings", "global", "k", "'; reboot; echo '"))!;
        Assert.Equal("settings put global k ''\\''; reboot; echo '\\'''", cmd);
    }
}

public sealed class ProcTests
{
    private static string Cmd => Path.Combine(Environment.SystemDirectory, "cmd.exe");

    [Fact]
    public async Task IdleTimeout_StopsAProcessThatPrintsNothing()
    {
        var watch = Stopwatch.StartNew();
        var e = await Assert.ThrowsAsync<IdleTimeoutException>(() =>
            Proc.RunAsync(Cmd, ["/c", "ping -n 30 127.0.0.1 >nul"], idleTimeout: TimeSpan.FromSeconds(1)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), watch.Elapsed.ToString());
        Assert.Contains("yanıt vermedi", e.Message);
    }

    private static string BigFile(long chars, string last)
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("umt-big-").FullName, "cikti.txt");
        var line = new string('x', 1000);
        using (var w = new StreamWriter(file))
        {
            for (long n = 0; n < chars; n += line.Length + 2) w.WriteLine(line);
            w.WriteLine(last);
        }
        return file;
    }

    [Fact]
    public async Task OutputCap_StillDeliversEveryLine_SoEndMarkersAreNotLost()
    {
        var file = BigFile(Proc.MaxOutputChars + 512 * 1024, "@@isaret:END");
        try
        {
            string? lastSeen = null;
            var r = await Proc.RunAsync(Cmd, ["/c", "type", file], onLine: l => lastSeen = l);
            Assert.Equal("@@isaret:END", lastSeen);
            Assert.True(r.Output.Length <= Proc.MaxOutputChars + Proc.MaxLineChars + 4, r.Output.Length.ToString());
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }

    [Fact]
    public async Task EndlessOutput_IsStopped_InsteadOfRunningForever()
    {
        var file = BigFile(Proc.MaxStreamChars + 1024 * 1024, "son");
        try
        {
            var e = await Assert.ThrowsAsync<UserException>(() => Proc.RunAsync(Cmd, ["/c", "type", file], onLine: _ => { }));
            Assert.Contains("çok fazla çıktı", e.Message);
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }

    [Fact]
    public async Task IdleTimeout_AlsoStopsAProcessThatNeverReadsItsInput()
    {
        var watch = Stopwatch.StartNew();
        await Assert.ThrowsAsync<IdleTimeoutException>(() =>
            Proc.RunAsync(Cmd, ["/c", "ping -n 30 127.0.0.1 >nul"], stdin: new string('x', 4 * 1024 * 1024), idleTimeout: TimeSpan.FromSeconds(1)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), watch.Elapsed.ToString());
    }

    [Fact]
    public void ReadSmallText_WorksWhileAnotherProcessHasTheFileOpenForWriting()
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("umt-share-").FullName, "backup.json");
        try
        {
            File.WriteAllText(file, "{}");
            using var writer = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            Assert.Equal("{}", Json.ReadSmallText(file));
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }

    [Theory]
    [InlineData(45, "45 saniye")]
    [InlineData(120, "2 dakika")]
    [InlineData(5400, "90 dakika")]
    public void IdleMessage_UsesReadableUnits(int seconds, string expected) =>
        Assert.Contains(expected, Proc.IdleMessage("adb", TimeSpan.FromSeconds(seconds)));

    [Fact]
    public async Task IdleTimeout_IsResetByEveryOutputLine()
    {
        var r = await Proc.RunAsync(Cmd, ["/c", "for /l %i in (1,1,4) do @(echo satir %i & ping -n 2 127.0.0.1 >nul)"], idleTimeout: TimeSpan.FromSeconds(3));
        Assert.Equal(0, r.ExitCode);
        Assert.Contains("satir 4", r.Output);
    }

    [Fact]
    public async Task CallerCancellation_IsStillReportedAsCancellation() =>
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Proc.RunAsync(Cmd, ["/c", "ping -n 30 127.0.0.1 >nul"], ct: new CancellationTokenSource(TimeSpan.FromSeconds(1)).Token, idleTimeout: TimeSpan.FromMinutes(1)));
}

public sealed class AdbTimeoutTests
{
    [Fact]
    public void IdleLimit_IsShort_ForOrdinaryCommands() =>
        Assert.Equal(Android.ShortIdle, Android.IdleLimit(["settings put global a 1", "setprop debug.x 1"]));

    [Theory]
    [InlineData("pm compile -a -f -m everything")]
    [InlineData("pm compile --reset -a")]
    [InlineData("pm bg-dexopt-job")]
    public void IdleLimit_IsLong_ForSilentRecompile(string cmd) =>
        Assert.Equal(Android.LongIdle, Android.IdleLimit(["settings put global a 1", cmd]));

    [Fact]
    public void RestoreScript_PrintsAMarkerForEveryItem_SoSilenceMeansAHang()
    {
        var script = Android.RestoreScript(["settings put global a 1", "settings put global b 2"], "@@m");
        Assert.Contains("echo @@m:0", script);
        Assert.Contains("echo @@m:1", script);
        Assert.Contains("|| echo @@m:F1", script);
        Assert.EndsWith("echo @@m:END\nexit\n", script);
    }
}

// errors.log paylaşılır: döndürme testi ile günlüğü okuyan arayüz testleri aynı anda çalışmasın.
[Collection("CrashLog")]
public sealed class StorageTests
{
    [Fact]
    public void Json_Write_ToleratesConcurrentWritersOfTheSameFile()
    {
        var file = Path.Combine(AppPaths.Root, "paralel.json");
        Parallel.For(0, 40, i => Json.Write(file, new DebloatHistory { Serial = "S" + i }));
        Assert.StartsWith("S", Json.Read<DebloatHistory>(file)!.Serial);
        Assert.DoesNotContain(Directory.EnumerateFiles(AppPaths.Root), f => Path.GetFileName(f).StartsWith("paralel.json.", StringComparison.Ordinal));
    }

    [Fact]
    public void CrashLog_RotatesWhenTooLarge()
    {
        File.WriteAllText(CrashLog.File, new string('x', (int)CrashLog.MaxBytes + 10));
        CrashLog.Write("Test", new InvalidOperationException("yeni"));
        Assert.True(new FileInfo(CrashLog.File).Length < CrashLog.MaxBytes);
        Assert.Contains("yeni", File.ReadAllText(CrashLog.File));
        Assert.True(File.Exists(CrashLog.File + ".1"));
    }

    [Fact]
    public void DebloatHistory_CorruptFile_IsKeptAside_NotOverwritten()
    {
        const string serial = "BOZUKGECMIS1";
        var file = Debloat.HistoryFile(serial);
        File.WriteAllText(file, "{ yarım");
        Debloat.Record(serial, ["com.ornek.app"], restore: false);
        Assert.Contains(Directory.EnumerateFiles(AppPaths.Debloat), f => Path.GetFileName(f).StartsWith(Path.GetFileName(file) + ".corrupt-", StringComparison.Ordinal));
        Assert.True(Debloat.History(serial).ContainsKey("com.ornek.app"));
    }

    [Fact]
    public void Json_Read_ReturnsDefault_ForMissingOrCorruptFile()
    {
        var file = Path.Combine(AppPaths.Root, "bozuk.json");
        Assert.Null(Json.Read<AndroidSnapshot>(file));
        File.WriteAllText(file, "{ bu json değil");
        Assert.Null(Json.Read<AndroidSnapshot>(file));
    }

    [Fact]
    public void Json_Write_IsAtomic_AndRoundTrips()
    {
        var file = Path.Combine(AppPaths.Root, "yaz.json");
        Json.Write(file, new AndroidSnapshot { Serial = "ABC", Values = { ["settings|global|x"] = new("settings", "global", "x", "1") } });
        Assert.False(File.Exists(file + ".tmp"));
        Assert.Equal("1", Json.Read<AndroidSnapshot>(file)!.Values["settings|global|x"].Value);
    }

    [Fact]
    public void AllSnapshots_SkipsBrokenFiles_AndNullFields()
    {
        File.WriteAllText(Path.Combine(AppPaths.Snapshots, "bozuk.json"), "çöp");
        File.WriteAllText(Path.Combine(AppPaths.Snapshots, "nullu.json"), """{"Serial":"NULLU1","Profiles":null,"Values":{"a":null,"b":{"Kind":"settings","Ns":"global","Key":"k","Value":"1"},"c":{"Kind":null,"Ns":null,"Key":null}}}""");
        File.WriteAllText(Path.Combine(AppPaths.Snapshots, "serisiz.json"), """{"Serial":"; reboot","Values":{}}""");

        var all = Android.AllSnapshots();
        var snap = Assert.Single(all, s => s.Serial == "NULLU1");
        Assert.Empty(snap.Profiles);
        Assert.Equal("settings|global|k", Assert.Single(snap.Values).Key);
        Assert.NotNull(snap.Summary);
        Assert.DoesNotContain(all, s => s.Serial.Contains("reboot"));
    }
}

public sealed class SnapshotSafetyTests
{
    private static Dictionary<string, string> Read(string output) => Android.ParseCurrent(output.Replace("\r\n", "\n"));

    [Fact]
    public void IsCompleteRead_RequiresEverySettingsSectionAndProps()
    {
        const string full = "@@global\na=1\n@@system\nb=2\n@@secure\nc=3\n@@prop\n[ro.x]: [y]\n@@config\n@@done";
        Assert.True(Android.IsCompleteRead(Read(full)));
        Assert.False(Android.IsCompleteRead(Read(full.Replace("c=3\n", ""))));
        Assert.False(Android.IsCompleteRead(Read(full.Replace("c=3", "Exception occurred while executing 'list'"))));
        Assert.False(Android.IsCompleteRead(Read(full.Replace("[ro.x]: [y]\n", ""))));
        Assert.False(Android.IsCompleteRead(Read("@@done")));
    }

    [Fact]
    public void IsCompleteRead_WhenProfileChangesDeviceConfig_RequiresConfigList()
    {
        const string noConfig = "@@global\na=1\n@@system\nb=2\n@@secure\nc=3\n@@prop\n[ro.x]: [y]\n@@config\nException occurred\n@@done";
        const string withConfig = "@@global\na=1\n@@system\nb=2\n@@secure\nc=3\n@@prop\n[ro.x]: [y]\n@@config\ngame_overlay/x=1\n@@done";
        // device_config okunamadıysa ayarlar "yoktu" sanılır ve geri yüklemede silinirdi.
        Assert.False(Android.IsCompleteRead(Read(noConfig), needsConfig: true));
        Assert.True(Android.IsCompleteRead(Read(noConfig), needsConfig: false));
        Assert.True(Android.IsCompleteRead(Read(withConfig), needsConfig: true));
    }

    [Fact]
    public void SnapshotFile_IsInjective_ButKeepsLegacyNameForPlainSerials()
    {
        Assert.Equal("R58M12ABC.json", Path.GetFileName(Android.SnapshotFile("R58M12ABC")));
        var a = Android.SnapshotFile("a:b");
        var b = Android.SnapshotFile("a_b");
        Assert.NotEqual(a, b);
        Assert.StartsWith(AppPaths.Snapshots, a);
        Assert.DoesNotContain(':', Path.GetFileName(a));
    }

    [Theory]
    [InlineData("NUL")]
    [InlineData("con")]
    [InlineData("COM1")]
    [InlineData("Lpt9")]
    [InlineData("AUX")]
    public void SnapshotFile_AvoidsWindowsDeviceNames(string serial)
    {
        var name = Path.GetFileNameWithoutExtension(Android.SnapshotFile(serial));
        Assert.NotEqual(serial, name, StringComparer.OrdinalIgnoreCase);
        Assert.StartsWith(serial, name);
    }

    [Fact]
    public void LoadSnapshot_IgnoresFileBelongingToAnotherDevice()
    {
        File.WriteAllText(Android.SnapshotFile("DEVICEA1"), """{"Serial":"DEVICEB2","Profiles":["Balanced"],"Values":{}}""");
        Assert.Null(Android.LoadSnapshot("DEVICEA1"));
    }

    [Fact]
    public void LoadSnapshot_FindsLegacyFileName_WhenSerialMatches()
    {
        File.WriteAllText(Path.Combine(AppPaths.Snapshots, "emulator_5554.json"), """{"Serial":"emulator-5554","Profiles":["Vulkan"],"Values":{}}""");
        Assert.Equal("emulator-5554", Android.LoadSnapshot("emulator-5554")?.Serial);
        Assert.Null(Android.LoadSnapshot("emulator_5554x"));
    }
}

public sealed class UserStepsTests
{
    [Fact]
    public void CleanTemp_DeletesOldFiles_KeepsRecentOnes_AndNeverFollowsJunctions()
    {
        var root = Directory.CreateTempSubdirectory("umt-clean-").FullName;
        try
        {
            var temp = Directory.CreateDirectory(Path.Combine(root, "Temp")).FullName;
            var victim = Directory.CreateDirectory(Path.Combine(root, "kurban")).FullName;
            var old = DateTime.UtcNow.AddDays(-3);
            string Make(string path, bool aged)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "x");
                if (aged) File.SetLastWriteTimeUtc(path, old);
                return path;
            }
            var precious = Make(Path.Combine(victim, "onemli.txt"), aged: true);
            var stale = Make(Path.Combine(temp, "eski.tmp"), aged: true);
            var staleDeep = Make(Path.Combine(temp, "alt", "eski2.tmp"), aged: true);
            var fresh = Make(Path.Combine(temp, "yeni.tmp"), aged: false);
            var readOnly = Make(Path.Combine(temp, "saltokunur.tmp"), aged: true);
            File.SetAttributes(readOnly, FileAttributes.ReadOnly);
            var link = Path.Combine(temp, "baglanti");
            using (var mk = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{victim}\"") { CreateNoWindow = true, UseShellExecute = false })!) mk.WaitForExit();
            Assert.True(Directory.Exists(link), "junction kurulamadı (ön koşul)");

            var deleted = UserSteps.CleanTemp(temp, TimeSpan.FromHours(24));

            Assert.Equal(3, deleted);
            Assert.False(File.Exists(stale));
            Assert.False(File.Exists(staleDeep));
            Assert.False(File.Exists(readOnly));
            Assert.True(File.Exists(fresh));
            Assert.True(File.Exists(precious));
            Assert.True(Directory.Exists(link));

            Assert.Equal(0, UserSteps.CleanTemp(link, TimeSpan.Zero));
            Assert.True(File.Exists(precious));
            Directory.Delete(link);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void CleanTemp_IgnoresMissingFolder() =>
        Assert.Equal(0, UserSteps.CleanTemp(Path.Combine(AppPaths.Root, "yok-boyle-klasor"), TimeSpan.Zero));
}

public sealed class CliTests
{
    [Fact]
    public void Parse_SerialValue_IsNotPositional()
    {
        var p = Cli.Parse(["android", "apply", "Balanced", "--serial", "R58M12", "--YES"]);
        Assert.Equal(["android", "apply", "balanced"], p.Positional);
        Assert.Equal("R58M12", p.Options["--serial"]);
        Assert.Contains("--yes", p.Flags);
    }

    [Fact]
    public void Parse_SerialWithoutValue_IsUserError() => Assert.Throws<UserException>(() => Cli.Parse(["android", "restore", "--serial"]));

    [Fact]
    public async Task Apply_WithSerial_ReachesTheCommand_AndAsksForYes()
    {
        var (code, _, err) = await Run("android", "apply", "balanced", "--serial", "R58M12");
        Assert.Equal(1, code);
        Assert.Contains("--yes", err);
    }

    [Theory]
    [InlineData("windows", "apply", "standard")]
    [InlineData("windows", "restore")]
    [InlineData("android", "restore")]
    public async Task SystemChangingCommands_RequireYes(params string[] args)
    {
        var (code, _, err) = await Run(args);
        Assert.Equal(1, code);
        Assert.Contains("--yes", err);
    }

    [Fact]
    public async Task Profiles_ListsAll()
    {
        var (code, output, _) = await Run("profiles");
        Assert.Equal(0, code);
        Assert.All(Profiles.All, p => Assert.Contains(p.Id, output));
    }

    [Fact]
    public async Task UnknownCommand_PrintsHelp_AndReturns2() => Assert.Equal(2, (await Run("yok")).Code);

    [Fact]
    public async Task UnsafeSerial_IsRejected_BeforeAdbRuns()
    {
        var (code, _, err) = await Run("android", "apply", "vulkan", "--serial", "-x", "--yes");
        Assert.Equal(1, code);
        Assert.Contains("--serial", err);
    }

    private static async Task<(int Code, string Out, string Err)> Run(params string[] args)
    {
        using var o = new StringWriter();
        using var e = new StringWriter();
        return (await Cli.RunAsync(args, o, e), o.ToString(), e.ToString());
    }
}

public sealed class WindowsScriptTests
{
    private static bool IsElevated => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    [Fact]
    public void ElevatedCommand_PinsHash_AndNeverEmbedsRawValues()
    {
        const string path = "C:\\Users\\o'neil’;calc;‘\\a.ps1";
        var cmd = WindowsTweaks.ElevatedCommand(path, "x", "Standard", @"C:\ProgramData\UMToptimizer\logs\l.log", new(true));
        Assert.DoesNotContain("neil", cmd);
        Assert.DoesNotContain("calc", cmd);
        Assert.DoesNotContain('’', cmd);
        Assert.Contains(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(path)), cmd);
        Assert.Contains("2D711642B726B04401627CA9FBAC32F5C8530FB1903CC4DB02258717921A4881", cmd);
        Assert.Contains("-RestorePoint", cmd);
        Assert.DoesNotContain("-AllowBitLocker", cmd);
    }

    [Fact]
    public async Task RunAsync_RejectsUnknownMode() =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => WindowsTweaks.RunAsync("Evil'; calc", new()));

    /// <summary>
    /// Kullanıcının modül klasörüne bırakılan, temel cmdlet adlarını taşıyan bir modül betikte (yönetici olarak) çalışmamalı.
    /// </summary>
    [Fact]
    public void Script_DoesNotAutoloadUserModules_EvenForBuiltInCmdletNames()
    {
        if (IsElevated) return; // yükseltilmiş çalışmada betik profili gerçekten uygulardı
        var dir = Directory.CreateTempSubdirectory("umt-modul-").FullName;
        try
        {
            var module = Directory.CreateDirectory(Path.Combine(dir, "mods", "Kotu")).FullName;
            var marker = Path.Combine(dir, "calisti.txt");
            string[] names = ["Split-Path", "Join-Path", "Get-ItemProperty", "Write-Host"];
            File.WriteAllText(Path.Combine(module, "Kotu.psm1"),
                string.Concat(names.Select(n => $"function {n} {{ [IO.File]::AppendAllText('{marker}', '{n} ') }}\n")) + $"Export-ModuleMember -Function {string.Join(',', names)}\n");
            File.WriteAllText(Path.Combine(module, "Kotu.psd1"),
                $"@{{ ModuleVersion='1.0'; RootModule='Kotu.psm1'; FunctionsToExport=@({string.Join(',', names.Select(n => $"'{n}'"))}) }}");
            var path = Path.Combine(dir, "s.ps1");
            File.WriteAllText(path, WindowsTweaks.Script, new System.Text.UTF8Encoding(true));
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            psi.Environment["PSModulePath"] = Path.Combine(dir, "mods") + ";" + Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");
            foreach (var a in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
                         WindowsTweaks.ElevatedCommand(path, WindowsTweaks.Script, "Standard", Path.Combine(dir, "l.log"), new(false))])
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            Assert.Equal(1, p.ExitCode);
            Assert.False(File.Exists(marker), "Yerleştirilen modül çalıştı: " + (File.Exists(marker) ? File.ReadAllText(marker) : ""));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(false, 1, "umt-test-")]
    [InlineData(true, 3, "umt-test-")]
    [InlineData(false, 1, "umt-o'neil’s ‘test’-")]
    public void ElevatedCommand_RejectsTamperedScript(bool tamper, int expectedExit, string prefix)
    {
        if (IsElevated) return;
        var dir = Directory.CreateTempSubdirectory(prefix).FullName;
        try
        {
            var text = WindowsTweaks.Script;
            var path = Path.Combine(dir, "s.ps1");
            File.WriteAllText(path, tamper ? text + "\n# saldırgan eki" : text, new System.Text.UTF8Encoding(true));
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            foreach (var a in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
                         WindowsTweaks.ElevatedCommand(path, text, "Standard", Path.Combine(dir, "l.log"), new(false))])
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            Assert.Equal(expectedExit, p.ExitCode);
            if (!tamper) Assert.Contains("Yönetici yetkisi gerekli", output);
        }
        finally { Directory.Delete(dir, true); }
    }
}

public sealed class WindowsRestoreTests
{
    [Fact]
    public void PendingApps_SurviveUntilInstalled_AndIgnoreUnknownNames()
    {
        var dir = Directory.CreateTempSubdirectory("umt-pending-").FullName;
        try
        {
            var file = Path.Combine(dir, "pending.json");
            Assert.Empty(AppReinstall.ReadPending(file));
            AppReinstall.SavePending(file, ["Edge", "--source evil", "Microsoft.Todos"]);
            Assert.Equal(["Edge", "Microsoft.Todos"], AppReinstall.ReadPending(file));
            AppReinstall.SavePending(file, []);
            Assert.False(File.Exists(file));
            File.WriteAllText(file, "bozuk {");
            Assert.Empty(AppReinstall.ReadPending(file));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void OversizedBackupFile_IsNotLoadedIntoMemory()
    {
        var dir = Directory.CreateTempSubdirectory("umt-winbak-").FullName;
        try
        {
            var backup = Path.Combine(dir, "backup.json");
            var padding = new string(' ', (int)Json.MaxSmallFileBytes);
            File.WriteAllText(backup, "{\"RemovedApps\":[\"Microsoft.WindowsCalculator\"],\"BitLockerWasOn\":true}" + padding);
            Assert.Empty(AppReinstall.ReadRemoved(backup));
            Assert.False(WindowsTweaks.ReadBackupInfo(dir, "")!.HadBitLocker);

            File.WriteAllText(backup, "{\"RemovedApps\":[\"Microsoft.WindowsCalculator\"],\"BitLockerWasOn\":true}");
            Assert.Equal(["Microsoft.WindowsCalculator"], AppReinstall.ReadRemoved(backup));
            Assert.True(WindowsTweaks.ReadBackupInfo(dir, "")!.HadBitLocker);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ReadBackupInfo_FindsPerUserBackup_WhenMachineBackupIsMissing()
    {
        var dir = Directory.CreateTempSubdirectory("umt-winbak-").FullName;
        try
        {
            Assert.Null(WindowsTweaks.ReadBackupInfo(dir, "S-1-5-21-1-2-3-1001"));

            File.WriteAllText(Path.Combine(dir, "user-S-1-5-21-1-2-3-1001.json"), """{"Registry":[]}""");
            var info = WindowsTweaks.ReadBackupInfo(dir, "S-1-5-21-1-2-3-1001");
            Assert.NotNull(info);
            Assert.False(info.HadBitLocker);
            Assert.Null(WindowsTweaks.ReadBackupInfo(dir, "S-1-5-21-9-9-9-1002"));

            File.WriteAllText(Path.Combine(dir, "backup.json"), """{"Registry":[],"BitLockerWasOn":true}""");
            Assert.True(WindowsTweaks.ReadBackupInfo(dir, "S-1-5-21-9-9-9-1002")?.HadBitLocker);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ExitError_PartialRestore_SaysBackupWasKept()
    {
        Assert.Null(WindowsTweaks.ExitError(0));
        Assert.IsType<OperationCanceledException>(WindowsTweaks.ExitError(2));
        var e = Assert.IsType<UserException>(WindowsTweaks.ExitError(4));
        Assert.Contains("Yedek silinmedi", e.Message);
        Assert.Contains("tamamlanamadı", WindowsTweaks.ExitError(1)!.Message);
    }

    [Fact]
    public void ExitError_ApplyWithFailures_IsReportedNotSilentSuccess()
    {
        var e = Assert.IsType<UserException>(WindowsTweaks.ExitError(WindowsTweaks.AppliedWithErrors));
        Assert.Contains("hatayla", e.Message);
        Assert.Contains("Geri yükleme", e.Message);
    }

    [Fact]
    public void ReinstallPlan_UsesOnlyKnownIds_AndNeverPassesBackupTextToWinget()
    {
        var plan = AppReinstall.Plan(["Microsoft.BingNews", "microsoft.bingnews", "OneDrive", "Edge", "--source evil", "Microsoft.Unknown"]);

        Assert.Equal(["Microsoft.BingNews", "OneDrive", "Edge"], plan.Select(s => s.Name));
        Assert.Equal(["install", "--id", "9WZDNCRFHVFW", "--source", "msstore"], plan[0].Args.Take(5));
        Assert.Equal(["install", "--id", "Microsoft.OneDrive", "--source", "winget"], plan[1].Args.Take(5));
        Assert.Equal("Microsoft.Edge", plan[2].Args[2]);
        Assert.DoesNotContain(plan.SelectMany(s => s.Args), a => a.Contains("evil") || a.Contains("Unknown"));
    }

    [Theory]
    [InlineData("""{"Registry":[],"RemovedApps":["Microsoft.Todos",5,"Edge"]}""", 2)]
    [InlineData("""{"Registry":[]}""", 0)]
    [InlineData("""{"RemovedApps":"Edge"}""", 0)]
    [InlineData("bozuk {", 0)]
    public void ReadRemoved_ToleratesOldOrCorruptBackups(string json, int expected)
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory("umt-removed-").FullName, "backup.json");
        try
        {
            File.WriteAllText(file, json);
            Assert.Equal(expected, AppReinstall.ReadRemoved(file).Count);
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }

    [Fact]
    public void EveryAppTheScriptRemoves_CanBeReinstalled()
    {
        var script = WindowsTweaks.Script;
        var start = script.IndexOf("$OptionalApps =", StringComparison.Ordinal);
        var end = script.IndexOf("function ", start, StringComparison.Ordinal);
        var removeCalls = System.Text.RegularExpressions.Regex.Matches(script, @"Remove-Apps '([^']+)'").Select(m => m.Groups[1].Value);
        var names = System.Text.RegularExpressions.Regex.Matches(script[start..end], "'([^']+)'").Select(m => m.Groups[1].Value).Concat(removeCalls).ToList();

        Assert.True(names.Count >= 10);
        Assert.All(names, n => Assert.True(AppReinstall.StoreIds.ContainsKey(n), $"{n} için Store kimliği yok: geri yüklemede kurulamaz"));
    }
}

public sealed class ElevationEnvironmentTests
{
    [Fact]
    public void ScrubForElevation_RemovesVariablesThatCanInjectCodeIntoTheElevatedProcess()
    {
        string[] risky = ["COR_ENABLE_PROFILING", "COR_PROFILER_PATH", "CORECLR_PROFILER", "COMPlus_EnableDiagnostics", "DOTNET_STARTUP_HOOKS",
                          "PSModulePath", "PSExecutionPolicyPreference", "__PSLockdownPolicy"];
        var saved = risky.ToDictionary(n => n, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var n in risky) Environment.SetEnvironmentVariable(n, @"C:\kotu\yol");
            var path = Environment.GetEnvironmentVariable("PATH");
            Proc.ScrubForElevation();
            Assert.All(risky, n => Assert.Null(Environment.GetEnvironmentVariable(n)));
            Assert.Equal(path, Environment.GetEnvironmentVariable("PATH"));
        }
        finally { foreach (var (n, v) in saved) Environment.SetEnvironmentVariable(n, v); }
    }
}

public sealed class AuthenticodeTests
{
    private static readonly string DotnetExe = Environment.ProcessPath is { } p && Path.GetFileName(p).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)
        ? p : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");

    [Fact]
    public void IsSignedBy_AcceptsOnlyTheExpectedPublisher()
    {
        Assert.True(File.Exists(DotnetExe), "dotnet.exe bulunamadı (ön koşul)");
        Assert.True(Authenticode.IsSignedBy(DotnetExe, ".NET"));
        Assert.False(Authenticode.IsSignedBy(DotnetExe, ShutUp10.Publisher));
        Assert.False(Authenticode.IsSignedBy(DotnetExe, ".NE"));
    }

    [Fact]
    public void IsSignedBy_RejectsUnsignedTamperedAndMissingFiles()
    {
        var dir = Directory.CreateTempSubdirectory("umt-sig-").FullName;
        try
        {
            var unsigned = Path.Combine(dir, "OOSU10.exe");
            File.WriteAllBytes(unsigned, [0x4D, 0x5A, 0, 0]);
            Assert.False(Authenticode.IsSignedBy(unsigned, ShutUp10.Publisher));

            var tampered = Path.Combine(dir, "tampered.exe");
            var bytes = File.ReadAllBytes(DotnetExe);
            bytes[bytes.Length / 3] ^= 0xFF;
            File.WriteAllBytes(tampered, bytes);
            Assert.False(Authenticode.IsSignedBy(tampered, ".NET"));

            Assert.False(Authenticode.IsSignedBy(Path.Combine(dir, "yok.exe"), ".NET"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ShutUp10_RunFolder_IsSealedAgainstDllPlanting_AndStillCleanable()
    {
        var tools = Directory.CreateTempSubdirectory("umt-run-").FullName;
        try
        {
            var exe = Path.Combine(tools, "OOSU10.exe");
            File.Copy(DotnetExe, exe);
            string copy, runDir;
            using (var locked = ShutUp10.PrepareRunCopy(exe, tools, ".NET"))
            {
                copy = locked.Name;
                runDir = Path.GetDirectoryName(copy)!;
                // Kopya, mühürden önce açılan tanıtıcıyla kilitlidir: klasör başlatmaya kadar başka bir klasörle değiştirilemez.
                Assert.ThrowsAny<IOException>(() => Directory.Move(runDir, runDir + "-eski"));
            }
            Assert.True(File.Exists(copy));
            AssertSealedForUser(runDir);
            // Yöneticiler klasöre bilerek tam yetkili bırakılır; yazma denemesi yalnızca yükseltilmemiş çalışmada anlamlıdır
            // (CI testleri yönetici olarak çalıştırır).
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            {
                Assert.Throws<UnauthorizedAccessException>(() => { File.WriteAllBytes(Path.Combine(runDir, "version.dll"), [1]); });
                Assert.Throws<UnauthorizedAccessException>(() => { Directory.CreateDirectory(Path.Combine(runDir, "alt")); });
                var reopen = new System.Security.AccessControl.DirectorySecurity();
                reopen.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, System.Security.AccessControl.FileSystemRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
                Assert.Throws<UnauthorizedAccessException>(() => { new DirectoryInfo(runDir).SetAccessControl(reopen); });
            }
            Assert.Equal([copy], Directory.EnumerateFileSystemEntries(runDir));

            ShutUp10.CleanOldRuns(tools);
            Assert.False(Directory.Exists(runDir));
        }
        finally { Directory.Delete(tools, true); }
    }

    /// <summary>Klasör ACL'i miras almaz; kullanıcıya ve klasör sahibine (OWNER RIGHTS) hiçbir yazma/izin değiştirme hakkı vermez.</summary>
    private static void AssertSealedForUser(string dir)
    {
        const System.Security.AccessControl.FileSystemRights writeLike =
            System.Security.AccessControl.FileSystemRights.WriteData | System.Security.AccessControl.FileSystemRights.AppendData
            | System.Security.AccessControl.FileSystemRights.WriteExtendedAttributes | System.Security.AccessControl.FileSystemRights.WriteAttributes
            | System.Security.AccessControl.FileSystemRights.DeleteSubdirectoriesAndFiles | System.Security.AccessControl.FileSystemRights.Delete
            | System.Security.AccessControl.FileSystemRights.ChangePermissions | System.Security.AccessControl.FileSystemRights.TakeOwnership;
        var acl = new DirectoryInfo(dir).GetAccessControl();
        Assert.True(acl.AreAccessRulesProtected);
        var user = WindowsIdentity.GetCurrent().User!;
        var ownerRights = new SecurityIdentifier("S-1-3-4");
        var rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<System.Security.AccessControl.FileSystemAccessRule>().ToList();
        Assert.Contains(rules, r => r.IdentityReference.Equals(ownerRights));
        foreach (var r in rules.Where(r => r.AccessControlType == System.Security.AccessControl.AccessControlType.Allow
                                           && (r.IdentityReference.Equals(user) || r.IdentityReference.Equals(ownerRights))))
            Assert.Equal((System.Security.AccessControl.FileSystemRights)0, r.FileSystemRights & writeLike);
    }

    [Fact]
    public void RootCheck_RejectsRootsThatAreOnlyTrustedPerUser()
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=O&O Software GmbH", key,
            System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        using var fake = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        Assert.False(Authenticode.IsMachineTrustedRoot(fake));
        Assert.True(Authenticode.IsSignedBy(DotnetExe, ".NET")); // gerçek zincir makine deposundaki köke dayanır
    }

    [Fact]
    public void ShutUp10_RunFolder_RejectsAFilePlantedBeforeSealing()
    {
        var tools = Directory.CreateTempSubdirectory("umt-run-").FullName;
        try
        {
            var exe = Path.Combine(tools, "OOSU10.exe");
            File.Copy(DotnetExe, exe);
            var e = Assert.Throws<UserException>(() => ShutUp10.PrepareRunCopy(exe, tools, ".NET", dir => File.WriteAllBytes(Path.Combine(dir, "version.dll"), [1])).Dispose());
            Assert.Contains("beklenmeyen", e.Message);
            ShutUp10.CleanOldRuns(tools);
            Assert.Empty(Directory.EnumerateDirectories(tools, "run-*"));
        }
        finally { Directory.Delete(tools, true); }
    }

    [Fact]
    public void ShutUp10_ParentJunctionRetargetedAfterVerification_StillLaunchesTheVerifiedFile()
    {
        var root = Directory.CreateTempSubdirectory("umt-run-").FullName;
        static void Link(string link, string target)
        {
            using var mk = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!;
            mk.WaitForExit();
            Assert.Equal(0, mk.ExitCode);
        }
        try
        {
            string real = Directory.CreateDirectory(Path.Combine(root, "gercek")).FullName, evil = Directory.CreateDirectory(Path.Combine(root, "kotu")).FullName;
            var tools = Path.Combine(root, "tools");
            Link(tools, real);
            File.Copy(DotnetExe, Path.Combine(real, "OOSU10.exe"));
            using var locked = ShutUp10.PrepareRunCopy(Path.Combine(tools, "OOSU10.exe"), tools, ".NET", dir =>
            {
                Directory.CreateDirectory(Path.Combine(evil, Path.GetFileName(dir)));
                Directory.Delete(tools);
                Link(tools, evil);
            });
            var launch = ShutUp10.FinalPath(locked);
            Assert.Equal("gercek", new DirectoryInfo(Path.GetDirectoryName(launch)!).Parent!.Name);
            AssertSealedForUser(Path.GetDirectoryName(launch)!);
        }
        finally
        {
            Directory.Delete(Path.Combine(root, "tools"));
            foreach (var d in new[] { "gercek", "kotu" }) ShutUp10.CleanOldRuns(Path.Combine(root, d));
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ShutUp10_DownloadsOnlyFromTheOfficialHttpsAddress()
    {
        Assert.Equal("https://dl5.oo-software.com/files/ooshutup10/OOSU10.exe", ShutUp10.Url);
        Assert.StartsWith(AppPaths.Root, ShutUp10.ExePath);
    }
}

public sealed class SnapshotRobustnessTests
{
    [Fact]
    public void LoadSnapshot_WithDuplicateEntries_DoesNotCrash_AndKeepsOneValue()
    {
        const string serial = "dup-test-serial";
        var file = Android.SnapshotFile(serial);
        File.WriteAllText(file, """
            {"Version":2,"Serial":"dup-test-serial","Profiles":[],"Values":{
              "a":{"Kind":"setting","Ns":"global","Key":"x","Value":"1"},
              "b":{"Kind":"setting","Ns":"global","Key":"x","Value":"2"}}}
            """);
        try
        {
            var snap = Android.LoadSnapshot(serial);
            Assert.NotNull(snap);
            Assert.Single(snap.Values);
        }
        finally { File.Delete(file); }
    }
}

public sealed class TerminalOutputTests
{
    [Fact]
    public void ForTerminal_StripsEscapeSequences_KeepsTextAndNewlines()
    {
        var cleaned = Cli.ForTerminal("ok\u001b]0;pwned\u0007\u009b31m\nsatır\tson");
        Assert.DoesNotContain('\u001b', cleaned);
        Assert.DoesNotContain('\u0007', cleaned);
        Assert.DoesNotContain('\u009b', cleaned);
        Assert.Contains("\nsatır\tson", cleaned);
        Assert.StartsWith("ok", cleaned);
    }
}
