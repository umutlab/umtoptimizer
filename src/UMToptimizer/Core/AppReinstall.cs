using System.IO;
using System.Text.Json;

namespace UMToptimizer.Core;

public sealed record ReinstallStep(string Name, IReadOnlyList<string> Args);

/// <summary>
/// Agresif profilin kaldırdığı uygulamaları Geri yükleme'de winget ile yeniden kurar. Yalnızca bilinen adlar kurulur:
/// yedekteki serbest metin hiçbir zaman winget'e kimlik olarak geçmez.
/// </summary>
public static class AppReinstall
{
    // Betikteki $OptionalApps + Pencere öğeleri ile birebir eşleşmeli (Microsoft Store kimlikleri doğrulandı).
    public static readonly IReadOnlyDictionary<string, string> StoreIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Microsoft.BingNews"] = "9WZDNCRFHVFW",
        ["Microsoft.BingWeather"] = "9WZDNCRFJ3Q2",
        ["Microsoft.GetHelp"] = "9PKDZBMV1H3T",
        ["Microsoft.MicrosoftOfficeHub"] = "9WZDNCRD29V9",
        ["Microsoft.Todos"] = "9NBLGGH5R558",
        ["Microsoft.WindowsFeedbackHub"] = "9NBLGGH4R32N",
        ["Microsoft.YourPhone"] = "9NMPJ99VJBWV",
        ["Microsoft.ZuneMusic"] = "9WZDNCRFJ3PT",
        ["Microsoft.ZuneVideo"] = "9WZDNCRFJ3P2",
        ["MicrosoftCorporationII.QuickAssist"] = "9P7BP5VNWKX5",
        ["Microsoft.Windows.DevHome"] = "9N8MHTPHNGVV",
        ["Microsoft.Copilot"] = "9NHT9RB2F4HD",
        ["MicrosoftWindows.Client.WebExperience"] = "9MSSGKG348SP",
    };

    private static readonly IReadOnlyDictionary<string, string> WingetIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["OneDrive"] = "Microsoft.OneDrive",
        ["Edge"] = "Microsoft.Edge",
    };

    private static readonly string[] Quiet = ["--exact", "--silent", "--disable-interactivity", "--accept-package-agreements", "--accept-source-agreements"];

    // winget (doc/windows/package-manager/winget/returnCodes.md): 0 = kuruldu; 0x8A15002B UPDATE_NOT_APPLICABLE;
    // 0x8A150061 PACKAGE_ALREADY_INSTALLED; 0x8A15010D INSTALL_ALREADY_INSTALLED (başka sürümü kurulu).
    private static readonly int[] OkCodes = [0, unchecked((int)0x8A15002B), unchecked((int)0x8A150061), unchecked((int)0x8A15010D)];
    private static readonly TimeSpan PerAppTimeout = TimeSpan.FromMinutes(10);

    public static IReadOnlyList<string> ReadRemoved(string backupPath)
    {
        try
        {
            if (!File.Exists(backupPath)) return [];
            using var doc = JsonDocument.Parse(Json.ReadSmallText(backupPath) ?? "null");
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("RemovedApps", out var apps) || apps.ValueKind != JsonValueKind.Array) return [];
            return [.. apps.EnumerateArray().Where(a => a.ValueKind == JsonValueKind.String).Select(a => a.GetString()!)];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }

    // Betik, ayarlar geri yüklenince yedeği arşivler; uygulamalar ondan SONRA kurulur. Kurulum yarıda kesilir (pencere
    // kapanır) ya da başarısız olursa (internet yok) liste kaybolmasın diye kalanlar bu dosyada tutulur.
    public static IReadOnlyList<string> ReadPending(string file) =>
        [.. Plan((Json.Read<List<string>>(file) ?? []).Where(n => n is not null)).Select(s => s.Name)];

    public static void SavePending(string file, IReadOnlyCollection<string> apps)
    {
        try { if (apps.Count == 0) File.Delete(file); else Json.Write(file, apps); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { CrashLog.Write("AppReinstall.SavePending", e); }
    }

    public static IReadOnlyList<ReinstallStep> Plan(IEnumerable<string> removed)
    {
        var steps = new List<ReinstallStep>();
        foreach (var name in removed.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (StoreIds.TryGetValue(name, out var store))
                steps.Add(new(name, ["install", "--id", store, "--source", "msstore", .. Quiet]));
            else if (WingetIds.TryGetValue(name, out var id))
                steps.Add(new(name, ["install", "--id", id, "--source", "winget", .. Quiet]));
        }
        return steps;
    }

    /// <summary>Kurulamayan uygulamaların adlarını döndürür (boşsa hepsi kuruldu).</summary>
    public static async Task<IReadOnlyList<string>> RunAsync(IReadOnlyList<string> removed, Action<string>? log, CancellationToken ct, Action<string>? installed = null)
    {
        var steps = Plan(removed);
        if (steps.Count == 0) return [];
        var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        if (!File.Exists(winget))
        {
            log?.Invoke("✗ winget bulunamadı; uygulamalar otomatik kurulamadı.");
            return [.. steps.Select(s => s.Name)];
        }

        log?.Invoke($"Kaldırılan {steps.Count} uygulama yeniden kuruluyor (her biri en çok 10 dakika)…");
        var failed = new List<string>();
        foreach (var s in steps)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(PerAppTimeout);
            try
            {
                var r = await Proc.RunAsync(winget, s.Args, ct: timeout.Token).ConfigureAwait(false);
                if (OkCodes.Contains(r.ExitCode)) { log?.Invoke($"✓ Yeniden kuruldu: {s.Name}"); installed?.Invoke(s.Name); continue; }
                log?.Invoke($"✗ {s.Name} kurulamadı (winget 0x{r.ExitCode:X8})");
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { log?.Invoke($"✗ {s.Name} kurulumu zaman aşımına uğradı"); }
            catch (UserException e) { log?.Invoke($"✗ {s.Name}: {e.Message}"); }
            failed.Add(s.Name);
        }
        return failed;
    }
}
