using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace UMToptimizer.Core;

public sealed record Setting(string Kind, string Ns, string Key, string? Value)
{
    [JsonIgnore] public string Id => $"{Kind}|{Ns}|{Key}";
}

public sealed class AndroidSnapshot
{
    /// <summary>Yedeği oluşturan biçim sürümü. 2: power/deviceidle/chain3 gibi durum komutları da yedekleniyor. Eski dosyalarda 0 okunur.</summary>
    public const int CurrentVersion = 2;
    public int Version { get; set; }
    public string Serial { get; set; } = "";
    public DateTimeOffset Created { get; set; } = DateTimeOffset.Now;
    public List<string> Profiles { get; set; } = [];
    public Dictionary<string, Setting> Values { get; set; } = [];

    [JsonIgnore]
    public string Summary => $"{string.Join(", ", Profiles)}  ·  {Values.Count:N0} ayar yedekli  ·  {Created.LocalDateTime:g}";
}

public sealed record ApplyResult(int Total, IReadOnlyList<string> Failed, int Undoable, string LogPath);

public static partial class Android
{
    [GeneratedRegex(@"^settings (?:--user \d+ )?put (?:--user \d+ )?(global|system|secure) ([^\s\-]\S*)")] private static partial Regex SettingRx();
    [GeneratedRegex(@"^setprop (\S+)")] private static partial Regex PropRx();
    [GeneratedRegex(@"^(?:cmd )?device_config put (\S+) (\S+)")] private static partial Regex ConfigRx();
    // \z: .NET'te $ sondaki \n'den önce de eşleşir; kurcalanmış yedekte "global\n" ikinci komut çalıştırabilirdi.
    [GeneratedRegex(@"^[A-Za-z0-9_.:/][A-Za-z0-9_.:/\-]*\z")] private static partial Regex SafeToken();
    [GeneratedRegex(@"^cmd power set-mode [01]$")] private static partial Regex PowerModeRx();
    [GeneratedRegex(@"^cmd power set-fixed-performance-mode-enabled (?:true|false|0|1)$")] private static partial Regex FixedPerfRx();
    [GeneratedRegex(@"^dumpsys deviceidle force-idle(?: deep| light)?$")] private static partial Regex ForceIdleRx();
    [GeneratedRegex(@"^cmd looper_stats (?:enable|disable)$")] private static partial Regex LooperRx();
    [GeneratedRegex(@"^cmd connectivity set-chain3-enabled (?:true|false)$")] private static partial Regex Chain3Rx();
    [GeneratedRegex(@"^(?:pm|cmd package) (?:compile(?! .*--reset)(?: [A-Za-z0-9_.\-]+)+|bg-dexopt-job)\z")] private static partial Regex CompileRx();

    // settings/prop/config dışındaki durum komutları: (eşleşme, tür, anahtar). Ns her zaman boş.
    private static readonly (Func<Regex> Rx, string Kind, string Key)[] StateCommands =
    [
        (PowerModeRx, "power", "mode"),
        (FixedPerfRx, "power", "fixed-performance"),
        (ForceIdleRx, "deviceidle", "force"),
        (LooperRx, "looper", "enabled"),
        (Chain3Rx, "chain3", "enabled"),
        (CompileRx, "compile", "all"),
    ];

    // Cihazdan okunan tek satırlık durumlar: SnapshotAsync bunları "@@tür|anahtar" bölümü olarak okur.
    private const string StateReads =
        "echo @@deviceidle\\|force; dumpsys deviceidle get force </dev/null 2>&1\n" +
        "echo @@chain3\\|enabled; cmd connectivity get-chain3-enabled </dev/null 2>&1\n";

    internal static Setting? Target(string cmd) =>
        SettingRx().Match(cmd) is { Success: true } s ? new("settings", s.Groups[1].Value, s.Groups[2].Value, null) :
        PropRx().Match(cmd) is { Success: true } p ? new("prop", "", p.Groups[1].Value, null) :
        ConfigRx().Match(cmd) is { Success: true } c ? new("config", c.Groups[1].Value, c.Groups[2].Value, null) :
        StateCommands.FirstOrDefault(x => x.Rx().IsMatch(cmd)) is { Kind: not null } st ? new(st.Kind, "", st.Key, null) : null;

    /// <summary>
    /// Komut çalışmadan önceki durumu yedeğe yazılacak değere çevirir. Okunamayan durumlar
    /// (fixed-performance, looper_stats) AOSP varsayılanına döner; null "ayar yoktu, sil" demektir.
    /// </summary>
    /// <param name="changedByOlderVersion">
    /// Yedek, durum komutlarını yedeklemeyen eski bir sürümle profil uygulanmış cihaza ait: cihazdaki
    /// güç/idle/chain3 durumu zaten değiştirilmiş olabilir, bu yüzden okunan değer yerine varsayılan yazılır.
    /// </param>
    internal static string? Capture(Setting t, IReadOnlyDictionary<string, string> current, bool changedByOlderVersion = false)
    {
        if (changedByOlderVersion && StateCommands.Any(x => x.Kind == t.Kind))
            return Capture(t, new Dictionary<string, string>());
        var read = current.GetValueOrDefault(t.Id);
        return (t.Kind, t.Key) switch
        {
            ("power", "mode") => current.GetValueOrDefault("settings|global|low_power") == "1" ? "1" : "0",
            ("power", "fixed-performance") => "false",
            ("deviceidle", "force") => read == "true" ? "true" : "false",
            ("looper", "enabled") => "true",
            ("chain3", "enabled") => read == "chain:enabled" ? "true" : "false",
            ("compile", "all") => "reset",
            ("prop", _) => read,
            _ => read == "null" ? null : read,
        };
    }

    private static bool IsDeviceName(string name) =>
        name.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
        || (name.Length == 4 && (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && name[3] is >= '0' and <= '9');

    internal static string SnapshotFile(string serial)
    {
        var safe = string.Concat(serial.Select(ch => char.IsAsciiLetterOrDigit(ch) ? ch : '_'));
        // Windows aygıt adları (NUL, CON, COM1…) dosya adı olamaz; kötü niyetli bir cihaz böyle bir seri bildirirse yedek
        // yazılamaz. Böyle adlara da ayırt edici bir ek konur.
        if (safe != serial || IsDeviceName(safe)) safe += "-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serial)), 0, 4).ToLowerInvariant();
        return Path.Combine(AppPaths.Snapshots, safe + ".json");
    }

    private static string LegacyFile(string serial) =>
        Path.Combine(AppPaths.Snapshots, string.Concat(serial.Select(ch => char.IsAsciiLetterOrDigit(ch) ? ch : '_')) + ".json");

    private static string FindFile(string serial)
    {
        var file = SnapshotFile(serial);
        var legacy = LegacyFile(serial);
        return !File.Exists(file) && legacy != file && Clean(Json.Read<AndroidSnapshot>(legacy))?.Serial == serial ? legacy : file;
    }

    public static AndroidSnapshot? LoadSnapshot(string serial) =>
        Clean(Json.Read<AndroidSnapshot>(FindFile(serial))) is { } s && s.Serial == serial ? s : null;

    public static List<AndroidSnapshot> AllSnapshots()
    {
        try
        {
            return Directory.EnumerateFiles(AppPaths.Snapshots, "*.json")
                .Select(f => Clean(Json.Read<AndroidSnapshot>(f))).OfType<AndroidSnapshot>()
                .OrderBy(s => s.Serial, StringComparer.Ordinal).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private static AndroidSnapshot? Clean(AndroidSnapshot? s)
    {
        if (s is null || !Adb.IsSafeSerial(s.Serial)) return null;
        s.Profiles = (s.Profiles ?? []).Where(p => p is not null).ToList();
        // Elle düzenlenmiş dosyada aynı ayar iki kez geçebilir; ilk kayıt tutulur, uygulama çökmez.
        var values = new Dictionary<string, Setting>();
        foreach (var kv in s.Values ?? [])
            if (kv.Value is { Kind: not null, Ns: not null, Key: not null } v) values.TryAdd(v.Id, v);
        s.Values = values;
        return s;
    }

    private static void Save(AndroidSnapshot snap)
    {
        try
        {
            var legacy = FindFile(snap.Serial);
            Json.Write(SnapshotFile(snap.Serial), snap);
            if (legacy != SnapshotFile(snap.Serial)) File.Delete(legacy);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UserException("Yedek dosyası yazılamadı (disk dolu veya dosya kilitli olabilir).", e); }
    }

    public static async Task<ApplyResult> ApplyAsync(Profile profile, string serial, Action<int, int>? progress = null,
        Action<string>? log = null, CancellationToken ct = default)
    {
        var cmds = profile.Commands;
        if (cmds.Count == 0) throw new UserException("Bu profilde çalıştırılacak komut yok.");
        var (undoable, added) = await SnapshotAsync(serial, profile, cmds, ct);

        var mark = Adb.NewMarker();
        var script = new StringBuilder();
        for (var i = 0; i < cmds.Count; i++)
            script.Append($"echo {mark}:{i}\n{cmds[i]} </dev/null 2>&1 || echo {mark}:F{i}\n");
        script.Append($"echo {mark}:END\nexit\n");

        var failed = new List<string>();
        var finished = false;
        var gate = new object();
        ProcResult r;
        try
        {
            r = await Adb.ShellAsync(serial, script.ToString(), line =>
            {
                if (!line.StartsWith(mark, StringComparison.Ordinal)) { if (line.Length > 0) log?.Invoke("  " + line); return; }
                var tag = line.AsSpan(mark.Length + 1);
                if (tag is "END") finished = true;
                else if (tag.StartsWith("F") && int.TryParse(tag[1..], out var f) && (uint)f < (uint)cmds.Count)
                {
                    lock (gate) failed.Add(cmds[f]);
                    log?.Invoke("✗ " + cmds[f]);
                }
                else if (int.TryParse(tag, out var i)) progress?.Invoke(i + 1, cmds.Count);
            }, ct, IdleLimit(cmds));
        }
        catch (IdleTimeoutException e)
        {
            throw new UserException("Telefon yanıt vermeyi kesti; profil yarıda kaldı. O ana kadar değişen ayarların yedeği duruyor; Geri yükleme'den dönebilirsin.", e);
        }

        var logPath = "";
        try
        {
            logPath = AppPaths.NewLog($"android-{profile.Id}");
            await File.WriteAllTextAsync(logPath,
                $"Profil: {profile.Name}\nCihaz: {serial}\nÇıkış kodu: {r.ExitCode}\nBaşarısız: {failed.Count}/{cmds.Count}\n\n" +
                $"{string.Join('\n', failed.Select(f => "FAILED: " + f))}\n\n--- ÇIKTI ---\n{r.Output}", ct);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        if (!finished)
            throw new UserException("Cihazla bağlantı yarıda kesildi (kablo çıkmış olabilir). O ana kadarki ayarların yedeği duruyor; Geri yükleme'den dönebilirsin.");

        var failedSet = failed.ToHashSet(StringComparer.Ordinal);
        var succeededIds = cmds.Where(c => !failedSet.Contains(c)).Select(Target).OfType<Setting>().Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var rejected = failed.Select(Target).OfType<Setting>().Select(t => t.Id).Where(id => added.Contains(id) && !succeededIds.Contains(id)).ToHashSet();
        if (rejected.Count > 0 && LoadSnapshot(serial) is { } snap)
        {
            foreach (var id in rejected) snap.Values.Remove(id);
            Save(snap);
        }
        return new(cmds.Count, failed, undoable - rejected.Count, logPath);
    }

    internal static Dictionary<string, string> ParseCurrent(string output)
    {
        var current = new Dictionary<string, string>(StringComparer.Ordinal);
        var section = "";
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("@@", StringComparison.Ordinal)) { section = line[2..]; continue; }
            if (section == "prop" && line.StartsWith('[') && line.EndsWith(']') && line.IndexOf("]: [", StringComparison.Ordinal) is var k and > 0)
                current[$"prop||{line[1..k]}"] = line[(k + 4)..^1];
            else if (section == "config" && line.IndexOf('/') is var s and > 0 && line.IndexOf('=') is var e and > 0 && e > s)
                current[$"config|{line[..s]}|{line[(s + 1)..e]}"] = line[(e + 1)..];
            else if (section is "global" or "system" or "secure" && line.IndexOf('=') is var eq and > 0)
                current[$"settings|{section}|{line[..eq]}"] = line[(eq + 1)..];
            else if (section.IndexOf('|') is var bar and > 0 && line.Trim().Length > 0)
                current.TryAdd($"{section[..bar]}||{section[(bar + 1)..]}", line.Trim());
        }
        return current;
    }

    /// <param name="needsConfig">Profil device_config değiştiriyorsa liste de okunmuş olmalı; yoksa ayarlar "yoktu" sanılıp geri yüklemede silinirdi.</param>
    internal static bool IsCompleteRead(Dictionary<string, string> current, bool needsConfig = false) =>
        (!needsConfig || current.Keys.Any(k => k.StartsWith("config|", StringComparison.Ordinal))) &&
        current.Keys.Any(k => k.StartsWith("settings|global|", StringComparison.Ordinal)) &&
        current.Keys.Any(k => k.StartsWith("settings|system|", StringComparison.Ordinal)) &&
        current.Keys.Any(k => k.StartsWith("settings|secure|", StringComparison.Ordinal)) &&
        current.Keys.Any(k => k.StartsWith("prop||", StringComparison.Ordinal));

    private static async Task<(int Undoable, HashSet<string> Added)> SnapshotAsync(string serial, Profile profile, IReadOnlyList<string> cmds, CancellationToken ct)
    {
        var snap = LoadSnapshot(serial);
        if (snap is null)
        {
            var file = FindFile(serial);
            if (File.Exists(file))
            {
                try { File.Move(file, $"{file}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}"); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw new UserException("Bu cihazın yedek dosyası şu an okunamıyor (başka bir program kullanıyor olabilir). Hiçbir değişiklik yapılmadı; biraz sonra tekrar dene.", e);
                }
            }
            snap = new AndroidSnapshot { Serial = serial };
        }
        var targets = cmds.Select(Target).OfType<Setting>().ToList();
        var r = await Adb.ShellAsync(serial,
            "echo @@global; settings list global\necho @@system; settings list system\necho @@secure; settings list secure\n" +
            "echo @@prop; getprop\necho @@config; device_config list\n" + StateReads + "echo @@done\nexit\n", ct: ct);
        if (!r.Output.Contains("@@done", StringComparison.Ordinal))
            throw new UserException("Cihaz ayarları okunamadı; hiçbir değişiklik yapılmadı. Kabloyu ve telefondaki USB hata ayıklama iznini kontrol et.");

        var current = ParseCurrent(r.Output);
        if (!IsCompleteRead(current, needsConfig: targets.Any(t => t.Kind == "config")))
            throw new UserException("Cihazın mevcut ayarları tam okunamadı; yedek alınamayacağı için hiçbir değişiklik yapılmadı. Kabloyu çıkarıp takıp tekrar dene.");
        var added = new HashSet<string>(StringComparer.Ordinal);
        var olderVersion = snap.Version < AndroidSnapshot.CurrentVersion && snap.Profiles.Count > 0;
        foreach (var t in targets)
            if (!snap.Values.ContainsKey(t.Id) && added.Add(t.Id))
                snap.Values[t.Id] = t with { Value = Capture(t, current, olderVersion) };
        snap.Version = AndroidSnapshot.CurrentVersion;
        if (!snap.Profiles.Contains(profile.Name)) snap.Profiles.Add(profile.Name);
        Save(snap);
        return (targets.Count, added);
    }

    public static string? RestoreCommand(Setting v)
    {
        if (v.Kind is null || v.Ns is null || v.Key is null) return null;
        if (StateCommands.Any(x => x.Kind == v.Kind))
            return v.Ns.Length > 0 ? null : (v.Kind, v.Key, v.Value) switch
            {
                ("power", "mode", "0" or "1") => $"cmd power set-mode {v.Value}",
                ("power", "fixed-performance", "true" or "false") => $"cmd power set-fixed-performance-mode-enabled {v.Value}",
                ("deviceidle", "force", "false") => "dumpsys deviceidle unforce",
                ("deviceidle", "force", "true") => "dumpsys deviceidle force-idle",
                ("looper", "enabled", "true") => "cmd looper_stats enable",
                ("looper", "enabled", "false") => "cmd looper_stats disable",
                ("chain3", "enabled", "true" or "false") => $"cmd connectivity set-chain3-enabled {v.Value}",
                ("compile", "all", "reset") => "pm compile --reset -a",
                _ => null,
            };
        if (!SafeToken().IsMatch(v.Key) || (v.Ns.Length > 0 && !SafeToken().IsMatch(v.Ns))) return null;
        if (v.Kind == "settings" && v.Ns is not ("global" or "system" or "secure")) return null;
        if ((v.Kind == "prop") != (v.Ns.Length == 0)) return null;
        if (v.Value is { } value && value.AsSpan().IndexOfAny('\n', '\r', '\0') >= 0) return null;
        static string Q(string s) => "'" + s.Replace("'", "'\\''") + "'";
        return (v.Kind, v.Value) switch
        {
            ("settings", null) => $"settings delete {v.Ns} {v.Key}",
            ("settings", _) => $"settings put {v.Ns} {v.Key} {Q(v.Value!)}",
            ("config", null) => $"device_config delete {v.Ns} {v.Key}",
            ("config", _) => $"device_config put {v.Ns} {v.Key} {Q(v.Value!)}",
            ("prop", _) => $"setprop {v.Key} {Q(v.Value ?? "")}",
            _ => null,
        };
    }

    /// <summary>Geri yükleme sırası: hızlı ayarlar önce, dakikalar süren yeniden derleme en sonda; güvensiz girdiler (Cmd null) en sonda.</summary>
    /// <remarks>
    /// Yalnızca bir profilin gerçekten değiştirdiği hedefler geri yazılır: kurcalanmış bir yedek, profilde hiç
    /// geçmeyen ayarları (ör. adb_enabled) telefona yazdıramaz.
    /// </remarks>
    internal static List<(Setting Setting, string? Cmd)> RestorePlan(IEnumerable<Setting> values, IReadOnlySet<string>? allowed = null)
    {
        allowed ??= KnownTargets.Value;
        return values.Select(v => (Setting: v, Cmd: allowed.Contains(v.Id) ? RestoreCommand(v) : null))
            .OrderBy(x => x.Cmd is null ? 2 : x.Setting.Kind == "compile" ? 1 : 0)
            .ToList();
    }

    // Profillerin bugün değiştirdiği hedefler + eski sürümlerin değiştirip sonradan profillerden çıkarılan hedefler
    // (legacy_targets.txt): eski bir yedek, artık profilde olmayan bir ayarı da ilk değerine döndürebilmeli.
    private static readonly Lazy<HashSet<string>> KnownTargets = new(() =>
    {
        var known = Profiles.For(Platform.Android).SelectMany(p => p.Commands).Select(Target).OfType<Setting>().Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        using var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("legacy_targets.txt")
            ?? throw new InvalidOperationException("Gömülü eski hedef listesi bulunamadı.");
        using var reader = new StreamReader(stream);
        known.UnionWith(reader.ReadToEnd().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return known;
    });

    internal static readonly TimeSpan ShortIdle = TimeSpan.FromMinutes(2), LongIdle = TimeSpan.FromMinutes(90);
    /// <summary>Kabuk ne kadar süre sessiz kalabilir: yeniden derleme dakikalarca çıktı vermez, diğer komutlar saniyeler sürer.</summary>
    internal static TimeSpan IdleLimit(IEnumerable<string> cmds) =>
        cmds.Any(c => CompileRx().IsMatch(c) || c.StartsWith("pm compile --reset", StringComparison.Ordinal)) ? LongIdle : ShortIdle;

    /// <summary>Her adım bir işaret basar: sessizlik süresi yalnızca gerçekten takılan bir komutta dolar.</summary>
    internal static string RestoreScript(IReadOnlyList<string> cmds, string mark) =>
        string.Concat(cmds.Select((c, i) => $"echo {mark}:{i}\n{c} </dev/null >/dev/null 2>&1 || echo {mark}:F{i}\n")) + $"echo {mark}:END\nexit\n";

    public static async Task<int> RestoreAsync(string serial, Action<string>? log = null, CancellationToken ct = default)
    {
        var snap = LoadSnapshot(serial) ?? throw new UserException("Bu cihaz için kayıtlı yedek yok.");
        var all = RestorePlan(snap.Values.Values);
        var items = all.Where(x => x.Cmd is not null).ToList();
        var skipped = all.Where(x => x.Cmd is null).Select(x => x.Setting).ToList();
        // İzin listesine uymayan girdi (kurcalanmış ya da eski sürümün ürettiği) hiçbir zaman geri yazılamaz: günlüğe
        // yazılır ve yedekten çıkarılır, yoksa her geri yüklemede yeniden "atlandı" denir. İzinli ama değeri güvenle
        // komuta dönüştürülemeyen girdi ise ilk değerin tek kaydıdır; yedekte saklanır.
        foreach (var s in skipped) log?.Invoke($"✗ Güvenli biçimde geri yazılamayan yedek girdisi atlandı: {s.Id}");
        var kept = skipped.Where(s => KnownTargets.Value.Contains(s.Id)).ToList();

        var mark = Adb.NewMarker();
        var failed = new HashSet<int>();
        var finished = false;
        var cmds = items.Select(x => x.Cmd!).ToList();
        try
        {
            await Adb.ShellAsync(serial, RestoreScript(cmds, mark), line =>
            {
                if (!line.StartsWith(mark, StringComparison.Ordinal)) return;
                var tag = line.AsSpan(mark.Length + 1);
                if (tag is "END") finished = true;
                else if (tag.StartsWith("F") && int.TryParse(tag[1..], out var i)) lock (failed) failed.Add(i);
            }, ct, IdleLimit(cmds));
        }
        catch (IdleTimeoutException e)
        {
            throw new UserException("Telefon yanıt vermeyi kesti; geri yükleme yarıda kaldı. Yedek korunuyor, cihazı yeniden bağlayıp tekrar deneyebilirsin.", e);
        }

        if (!finished) throw new UserException("Cihazla bağlantı yarıda kesildi; yedek korunuyor, tekrar deneyebilirsin.");
        log?.Invoke($"{items.Count - failed.Count:N0}/{items.Count:N0} ayar geri yüklendi.");
        if (failed.Count == 0 && kept.Count == 0)
        {
            try { File.Delete(FindFile(serial)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        else
        {
            snap.Values = items.Where((_, i) => failed.Contains(i)).Select(x => x.Setting).Concat(kept).ToDictionary(s => s.Id);
            Save(snap);
        }
        return failed.Count + skipped.Count;
    }
}
