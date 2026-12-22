using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace UMToptimizer.Core;

public class UserException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Süreç belirlenen süre boyunca hiç çıktı vermedi ve durduruldu.</summary>
public sealed class IdleTimeoutException(string message, Exception? inner = null) : UserException(message, inner);

public static class AppPaths
{
    public static string Root { get; internal set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UMToptimizer");

    public static string Logs => Dir(Root, "logs");
    public static string Snapshots => Dir(Root, "android");
    public static string Debloat => Dir(Root, "debloat");
    public static string AdbPathFile => Path.Combine(Dir(Root), "adb-path.txt");
    public static string AdbDir => Path.Combine(Root, "platform-tools");
    public static string Settings => Path.Combine(Dir(Root), "settings.json");

    public static string PendingApps => Path.Combine(Dir(Root), "pending-reinstall.json");

    public static string WindowsData { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "UMToptimizer");
    public static string WindowsBackup => Path.Combine(WindowsData, "backup.json");

    public static string NewLog(string name) => Path.Combine(Logs, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.log");

    private static string Dir(params string[] parts) => Directory.CreateDirectory(Path.Combine(parts)).FullName;
}

public static class Json
{
    internal const long MaxSmallFileBytes = 4 * 1024 * 1024;

    /// <summary>
    /// Küçük bir ayar/yedek dosyasını okur; dosya yoksa ya da beklenmedik ölçüde büyükse null döner. Başka bir kullanıcının
    /// önceden oluşturabileceği klasörlerdeki dosyalar (ProgramData) belleği doldurmak için kullanılamasın.
    /// </summary>
    public static string? ReadSmallText(string path)
    {
        // Yükseltilmiş betik dosyayı yazarken de okunabilsin (yalnızca okuma; yazanı engellemez).
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (fs.Length > MaxSmallFileBytes) return null;
        using var reader = new StreamReader(fs);
        return reader.ReadToEnd();
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static T? Read<T>(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : default; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return default; }
    }

    /// <summary>
    /// Önce benzersiz geçici dosyaya yazar ve diske boşaltır (elektrik kesilirse 0 baytlık yedek kalmasın), sonra yerine taşır.
    /// Aynı dosyaya eşzamanlı yazanlar birbirinin geçici dosyasını ezmez.
    /// </summary>
    public static void Write<T>(string path, T value)
    {
        var tmp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(fs, value, Options);
                fs.Flush(flushToDisk: true);
            }
            for (var attempt = 1; ; attempt++)
            {
                try { File.Move(tmp, path, overwrite: true); return; }
                catch (Exception e) when (attempt < 10 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(20 * attempt); }
            }
        }
        finally
        {
            try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}

public static class CrashLog
{
    private static readonly object Gate = new();
    internal const long MaxBytes = 1024 * 1024;
    public static string File => Path.Combine(AppPaths.Logs, "errors.log");

    public static void Write(string where, Exception ex)
    {
        try
        {
            lock (Gate)
            {
                var file = File;
                if (new FileInfo(file) is { Exists: true, Length: >= MaxBytes }) System.IO.File.Move(file, file + ".1", overwrite: true);
                System.IO.File.AppendAllText(file, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {where}\n{ex}\n\n");
            }
        }
        catch { }
    }
}

public sealed record ProcResult(int ExitCode, string Output);

public static class Proc
{
    private static readonly string[] ElevationRiskyPrefixes = ["COR_", "CORECLR_", "COMPlus_", "DOTNET_"];
    private static readonly string[] ElevationRiskyNames = ["PSModulePath", "PSExecutionPolicyPreference", "PSModuleAnalysisCachePath", "__PSLockdownPolicy"];

    /// <summary>
    /// Yönetici izniyle başlatılan süreç bu sürecin ortam değişkenlerini devralır. Profiler/başlangıç kancası (COR_*,
    /// DOTNET_STARTUP_HOOKS…) ve PowerShell modül yolu gibi, yükseltilmiş sürece kod yükletebilen değişkenleri siler.
    /// Uygulama zaten başlamış olduğundan kendi davranışı değişmez.
    /// </summary>
    public static void ScrubForElevation()
    {
        foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>().ToList())
            if (ElevationRiskyPrefixes.Any(x => name.StartsWith(x, StringComparison.OrdinalIgnoreCase))
                || ElevationRiskyNames.Any(x => name.Equals(x, StringComparison.OrdinalIgnoreCase)))
                Environment.SetEnvironmentVariable(name, null);
    }

    // Kötü niyetli ya da takılan bir cihaz sınırsız çıktı üreterek belleği/günlükleri dolduramasın.
    internal const int MaxOutputChars = 4 * 1024 * 1024, MaxLineChars = 8 * 1024;
    internal const long MaxStreamChars = 32L * 1024 * 1024;
    private static readonly TimeSpan KillWait = TimeSpan.FromSeconds(10);

    internal static string IdleMessage(string name, TimeSpan limit) =>
        $"{name} {(limit >= TimeSpan.FromMinutes(2) ? $"{limit.TotalMinutes:N0} dakikadır" : $"{limit.TotalSeconds:N0} saniyedir")} yanıt vermedi; işlem durduruldu. Kabloyu ve telefon ekranını kontrol edip tekrar dene.";

    public static async Task<ProcResult> RunAsync(string file, IEnumerable<string> args, string? stdin = null,
        Action<string>? onLine = null, CancellationToken ct = default, TimeSpan? idleTimeout = null)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var p = new Process { StartInfo = psi };
        // Sessizlik süresi: her çıktı satırında sıfırlanır; takılan bir cihaz/süreç sonsuza dek beklenmez.
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void Alive()
        {
            if (idleTimeout is not { } t) return;
            try { idle.CancelAfter(t); } catch (ObjectDisposedException) { }
        }
        var output = new StringBuilder();
        long streamed = 0;
        var flooded = false;
        void Line(string? l)
        {
            if (l is null) return;
            if (l.Length > MaxLineChars) l = l[..MaxLineChars] + "…";
            lock (output)
            {
                if (flooded) return;
                // Durmadan çıktı veren bir süreç/cihaz sessizlik sayacını hep sıfırlar; toplam çıktı sınırı onu da durdurur.
                if ((streamed += l.Length + 1) > MaxStreamChars)
                {
                    flooded = true;
                    try { idle.Cancel(); } catch (ObjectDisposedException) { }
                    return;
                }
                // Bellekte tutulan çıktı sınırlıdır; satırlar yine de onLine'a iletilir (ilerleme/bitiş işaretleri kaybolmasın).
                if (output.Length <= MaxOutputChars) output.AppendLine(l);
            }
            Alive();
            onLine?.Invoke(l);
        }
        p.OutputDataReceived += (_, e) => Line(e.Data);
        p.ErrorDataReceived += (_, e) => Line(e.Data);

        try { p.Start(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new UserException($"{Path.GetFileName(file)} başlatılamadı.", e);
        }
        Alive();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try
        {
            try
            {
                await using var w = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)) { NewLine = "\n" };
                if (stdin is not null) await w.WriteAsync(stdin.AsMemory(), idle.Token).ConfigureAwait(false);
            }
            catch (IOException) { }

            await p.WaitForExitAsync(idle.Token).ConfigureAwait(false);
            // Süreç çıktıktan sonra eşzamansız okunan çıktının sonu henüz işlenmemiş olabilir; yalnızca parametresiz
            // WaitForExit yönlendirilmiş akışların sonuna kadar okunmasını garanti eder (son satırlar ve taşma denetimi).
            p.WaitForExit();
        }
        catch (OperationCanceledException e)
        {
            try
            {
                p.Kill(entireProcessTree: true);
                // Kill beklemeden döner: süreç bir süre daha açık dosya/cihaz tutabilir. Sonraki işlem onunla çakışmasın
                // (ör. aynı dosyayı silme, adb'yi yeniden çağırma) diye sınırlı süre çıkması beklenir.
                p.WaitForExit(KillWait);
            }
            catch (Exception k) when (k is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            if (ct.IsCancellationRequested) throw;
            if (Volatile.Read(ref flooded)) throw new UserException($"{Path.GetFileNameWithoutExtension(file)} çok fazla çıktı üretti; işlem durduruldu.", e);
            if (idleTimeout is not { } t) throw;
            throw new IdleTimeoutException(IdleMessage(Path.GetFileNameWithoutExtension(file), t), e);
        }
        lock (output)
        {
            if (flooded) throw new UserException($"{Path.GetFileNameWithoutExtension(file)} çok fazla çıktı üretti; işlem durduruldu.");
            return new ProcResult(p.ExitCode, output.ToString());
        }
    }
}
