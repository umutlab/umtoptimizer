using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;

namespace UMToptimizer.Core;

/// <summary>O&amp;O ShutUp10++'ı resmî adresinden sessizce indirir, imzasını doğrular ve başlatır.</summary>
public static class ShutUp10
{
    public const string Url = "https://dl5.oo-software.com/files/ooshutup10/OOSU10.exe";
    public const string Publisher = "O&O Software GmbH";
    private const long MaxBytes = 32L * 1024 * 1024;

    public static string ExePath => Path.Combine(AppPaths.Root, "tools", "OOSU10.exe");

    public static async Task RunAsync(IProgress<double>? progress, Action<string>? log, CancellationToken ct)
    {
        var exe = await DownloadAsync(progress, log, ct).ConfigureAwait(false);
        Launch(exe, log);
        log?.Invoke("✓ O&O ShutUp10++ açıldı");
    }

    /// <summary>En yeni sürümü indirir; indirme başarısızsa daha önce doğrulanmış kopya kullanılır.</summary>
    public static async Task<string> DownloadAsync(IProgress<double>? progress, Action<string>? log, CancellationToken ct)
    {
        var dir = Directory.CreateDirectory(Path.GetDirectoryName(ExePath)!).FullName;
        var part = Path.Combine(dir, $".OOSU10-{Guid.NewGuid():N}.exe");
        try
        {
            log?.Invoke($"İndiriliyor: {Url}");
            try { await DownloadToAsync(part, progress, ct).ConfigureAwait(false); }
            catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException
                                      || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                if (Authenticode.IsSignedBy(ExePath, Publisher))
                {
                    log?.Invoke("İndirilemedi; daha önce indirilmiş (imzası doğrulanmış) kopya kullanılıyor.");
                    return ExePath;
                }
                throw new UserException("O&O ShutUp10++ indirilemedi. İnternet bağlantını kontrol edip tekrar dene.", e);
            }

            if (!Authenticode.IsSignedBy(part, Publisher))
                throw new UserException("İndirilen dosyanın imzası doğrulanamadı (O&O Software GmbH değil); güvenlik için çalıştırılmadı.");
            log?.Invoke("✓ İmza doğrulandı: O&O Software GmbH");

            try { File.Move(part, ExePath, overwrite: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Önceki kopya açıksa üzerine yazılamaz; o kopya da doğrulanmışsa onunla devam edilir.
                if (Authenticode.IsSignedBy(ExePath, Publisher)) { log?.Invoke("Önceki (imzası doğrulanmış) kopya kullanılıyor."); return ExePath; }
                throw new UserException("O&O ShutUp10++ zaten açık olabilir; kapatıp tekrar dene.", e);
            }
            return ExePath;
        }
        finally
        {
            try { File.Delete(part); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static async Task DownloadToAsync(string file, IProgress<double>? progress, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var response = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps) throw new HttpRequestException("HTTPS dışı yönlendirme");
        var total = response.Content.Headers.ContentLength ?? 0;
        if (total > MaxBytes) throw new InvalidDataException("Dosya beklenenden büyük.");
        await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var output = File.Create(file);
        var buffer = new byte[81920];
        long done = 0;
        for (int n; (n = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0;)
        {
            if ((done += n) > MaxBytes) throw new InvalidDataException("Dosya beklenenden büyük.");
            await output.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            if (total > 0) progress?.Report(Math.Min(1, done / (double)total));
        }
    }

    // Program yönetici izniyle çalışır. Yanına DLL bırakılarak (DLL sideloading) yükseltilmiş koda dönüştürülmesin diye
    // her seferinde tahmin edilemez, boş bir klasöre kopyalanır; imza kopyanın kilitli tanıtıcısı üzerinden yeniden
    // doğrulanır ve program başlayana kadar dosya değiştirilemez durumda tutulur.
    private static void Launch(string exe, Action<string>? log)
    {
        var tools = Path.GetDirectoryName(exe)!;
        CleanOldRuns(tools);
        var runDir = Directory.CreateDirectory(Path.Combine(tools, "run-" + Guid.NewGuid().ToString("N"))).FullName;
        var copy = Path.Combine(runDir, "OOSU10.exe");
        try { File.Copy(exe, copy); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UserException("O&O ShutUp10++ hazırlanamadı.", e); }

        using var locked = Authenticode.OpenIfSignedBy(copy, Publisher)
            ?? throw new UserException("O&O ShutUp10++ imzası başlatmadan hemen önce doğrulanamadı; güvenlik için çalıştırılmadı.");
        // Kabuk üzerinden başlatılır: program yönetici isterse Windows kendi izin penceresini gösterir.
        var psi = new ProcessStartInfo(copy) { UseShellExecute = true, WorkingDirectory = runDir };
        try { Process.Start(psi)?.Dispose(); }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { throw new OperationCanceledException("Yönetici izni verilmedi; O&O ShutUp10++ açılmadı.", e); }
        catch (Win32Exception e) { throw new UserException("O&O ShutUp10++ başlatılamadı.", e); }
        log?.Invoke("✓ İmza başlatmadan hemen önce yeniden doğrulandı");
    }

    private static void CleanOldRuns(string tools)
    {
        foreach (var dir in Directory.EnumerateDirectories(tools, "run-*"))
        {
            try
            {
                if (new DirectoryInfo(dir).Attributes.HasFlag(FileAttributes.ReparsePoint)) { Directory.Delete(dir); continue; }
                Directory.Delete(dir, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // hâlâ açık olan kopya
        }
    }
}
