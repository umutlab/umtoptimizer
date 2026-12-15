using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UMToptimizer.Core;

public enum Removal { Recommended, Advanced, Expert, Unsafe, Unlisted }

public sealed record UadEntry(string List, string Description, Removal Removal, IReadOnlyList<string> Dependencies, IReadOnlyList<string> NeededBy);

public sealed record DevicePackage(string Name, bool Removed);

public sealed record DebloatResult(int Total, IReadOnlyList<string> Done, IReadOnlyList<string> Failed, string LogPath);

public sealed class DebloatHistory
{
    public string Serial { get; set; } = "";
    public Dictionary<string, DateTimeOffset> Removed { get; set; } = [];
}

public static partial class Debloat
{
    [GeneratedRegex(@"^[A-Za-z0-9_.]{1,255}\z")] private static partial Regex PackageRx();

    public static bool IsSafePackage(string? name) => name is not null && PackageRx().IsMatch(name);

    private static readonly Lazy<IReadOnlyDictionary<string, UadEntry>> LazyCatalog = new(() =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("uad_lists.json")
            ?? throw new InvalidOperationException("Gömülü UAD listesi bulunamadı.");
        return ParseCatalog(stream);
    });

    public static IReadOnlyDictionary<string, UadEntry> Catalog => LazyCatalog.Value;

    internal static Dictionary<string, UadEntry> ParseCatalog(Stream json)
    {
        static string Text(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        static string[] Names(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(IsSafePackage).ToArray()
                : [];

        using var doc = JsonDocument.Parse(json);
        var catalog = new Dictionary<string, UadEntry>(StringComparer.Ordinal);
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            if (!IsSafePackage(p.Name) || p.Value.ValueKind != JsonValueKind.Object) continue;
            var removal = Enum.TryParse<Removal>(Text(p.Value, "removal"), ignoreCase: true, out var r) && r != Removal.Unlisted ? r : Removal.Unsafe;
            catalog[p.Name] = new(Text(p.Value, "list"), Text(p.Value, "description").Trim(), removal, Names(p.Value, "dependencies"), Names(p.Value, "neededBy"));
        }
        return catalog;
    }

    public static async Task<List<DevicePackage>> ScanAsync(string serial, CancellationToken ct = default)
    {
        var r = await Adb.ShellAsync(serial,
            "echo @@all; pm list packages -s -u --user 0 </dev/null\necho @@now; pm list packages -s --user 0 </dev/null\necho @@done\nexit\n", ct: ct);
        if (!r.Output.Contains("@@done", StringComparison.Ordinal))
            throw new UserException("Cihazdaki paketler okunamadı. Kabloyu ve telefondaki USB hata ayıklama iznini kontrol et.");
        var packages = ParseScan(r.Output);
        if (!packages.Any(p => !p.Removed))
            throw new UserException("Cihazdaki paket listesi tam okunamadı. Kabloyu çıkarıp takıp tekrar dene.");
        return packages;
    }

    internal static List<DevicePackage> ParseScan(string output)
    {
        var all = new HashSet<string>(StringComparer.Ordinal);
        var now = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string>? section = null;
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("@@", StringComparison.Ordinal)) { section = line switch { "@@all" => all, "@@now" => now, _ => null }; continue; }
            if (section is null || !line.StartsWith("package:", StringComparison.Ordinal)) continue;
            var name = line[8..].Trim();
            if (IsSafePackage(name)) section.Add(name);
        }
        all.UnionWith(now);
        return all.OrderBy(n => n, StringComparer.Ordinal).Select(n => new DevicePackage(n, !now.Contains(n))).ToList();
    }

    internal static string Command(string package, bool restore) =>
        restore ? $"cmd package install-existing --user 0 {package}" : $"pm uninstall --user 0 {package}";

    internal static bool IsSuccess(bool restore, string output) =>
        restore ? output.Contains("installed for user", StringComparison.OrdinalIgnoreCase) : output.Contains("Success", StringComparison.Ordinal);

    public static async Task<DebloatResult> RunAsync(string serial, IReadOnlyList<string> packages, bool restore,
        Action<int, int>? progress = null, Action<string>? log = null, CancellationToken ct = default)
    {
        var list = packages.Distinct(StringComparer.Ordinal).ToList();
        if (list.Count == 0) throw new UserException("Hiç paket seçilmedi.");
        if (!list.All(IsSafePackage)) throw new UserException("Geçersiz paket adı; hiçbir değişiklik yapılmadı.");

        var mark = Adb.NewMarker();
        var script = new StringBuilder();
        for (var i = 0; i < list.Count; i++)
            script.Append($"r=$({Command(list[i], restore)} </dev/null 2>&1 | tr '\\n' ' '); echo \"{mark}:{i}:$r\"\n");
        script.Append($"echo {mark}:END\nexit\n");

        var done = new List<string>();
        var failed = new List<string>();
        var finished = false;
        ProcResult result;
        try
        {
            result = await Adb.ShellAsync(serial, script.ToString(), line =>
            {
                if (!line.StartsWith(mark, StringComparison.Ordinal)) return;
                var tag = line[(mark.Length + 1)..];
                if (tag == "END") { finished = true; return; }
                var colon = tag.IndexOf(':');
                if (colon <= 0 || !int.TryParse(tag.AsSpan(0, colon), out var i) || (uint)i >= (uint)list.Count) return;
                var message = tag[(colon + 1)..].Trim();
                if (IsSuccess(restore, message)) { lock (done) done.Add(list[i]); log?.Invoke("✓ " + list[i]); }
                else { lock (done) failed.Add(list[i]); log?.Invoke($"✗ {list[i]}  —  {(message.Length > 0 ? message : "yanıt yok")}"); }
                progress?.Invoke(i + 1, list.Count);
            }, ct, Android.ShortIdle);
        }
        catch (IdleTimeoutException e)
        {
            throw new UserException("Telefon yanıt vermeyi kesti; işlem yarıda kaldı. O ana kadar yapılanlar kayda geçti; paketleri yeniden tarayıp kalanları tekrar dene.", e);
        }
        finally
        {
            List<string> snapshot;
            lock (done) snapshot = [.. done];
            Record(serial, snapshot, restore);
        }

        var logPath = "";
        try
        {
            logPath = AppPaths.NewLog(restore ? "debloat-restore" : "debloat-remove");
            await File.WriteAllTextAsync(logPath,
                $"İşlem: {(restore ? "geri getirme" : "kaldırma")}\nCihaz: {serial}\nBaşarılı: {done.Count}/{list.Count}\n\n" +
                $"{string.Join('\n', done.Select(p => "OK: " + p))}\n{string.Join('\n', failed.Select(p => "FAILED: " + p))}\n\n--- ÇIKTI ---\n{result.Output}", CancellationToken.None); // iptal edilse de günlük yazılır
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        if (!finished)
            throw new UserException("Cihazla bağlantı yarıda kesildi (kablo çıkmış olabilir). Paketleri yeniden tarayıp kalanları tekrar dene.");
        return new(list.Count, done, failed, logPath);
    }

    internal static string HistoryFile(string serial)
    {
        var safe = string.Concat(serial.Select(ch => char.IsAsciiLetterOrDigit(ch) ? ch : '_'));
        return Path.Combine(AppPaths.Debloat, $"{safe}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serial)), 0, 4).ToLowerInvariant()}.json");
    }

    public static IReadOnlyDictionary<string, DateTimeOffset> History(string serial) =>
        Json.Read<DebloatHistory>(HistoryFile(serial)) is { Removed: { } removed } h && h.Serial == serial
            ? removed.Where(kv => IsSafePackage(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value)
            : new Dictionary<string, DateTimeOffset>();

    // Yalnızca içeriği gerçekten bozuk dosya kenara alınır; geçici olarak kilitli dosya (IOException) bozuk sayılmaz.
    private static bool IsCorrupt(string file)
    {
        if (!File.Exists(file)) return false;
        try { return JsonSerializer.Deserialize<DebloatHistory>(File.ReadAllText(file)) is not { Removed: not null }; }
        catch (JsonException) { return true; }
    }

    internal static void Record(string serial, List<string> packages, bool restore)
    {
        if (packages.Count == 0) return;
        try
        {
            // Bozuk geçmiş dosyası sessizce ezilmez: kaldırılan paketlerin tek kaydı olabilir, kenara alınır.
            var file = HistoryFile(serial);
            if (IsCorrupt(file)) File.Move(file, $"{file}.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);
            var removed = new Dictionary<string, DateTimeOffset>(History(serial), StringComparer.Ordinal);
            foreach (var p in packages)
                if (restore) removed.Remove(p); else removed[p] = DateTimeOffset.Now;
            Json.Write(HistoryFile(serial), new DebloatHistory { Serial = serial, Removed = removed });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            CrashLog.Write("Debloat.Record", e);
        }
    }
}
