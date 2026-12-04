using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace UMToptimizer.Core;

public sealed class UserException(string message, Exception? inner = null) : Exception(message, inner);

public static class AppPaths
{
    public static string Root { get; internal set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UMToptimizer");

    public static string Logs => Dir(Root, "logs");
    public static string Snapshots => Dir(Root, "android");
    public static string Debloat => Dir(Root, "debloat");
    public static string AdbPathFile => Path.Combine(Dir(Root), "adb-path.txt");
    public static string AdbDir => Path.Combine(Root, "platform-tools");

    public static string WindowsData { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "UMToptimizer");
    public static string WindowsBackup => Path.Combine(WindowsData, "backup.json");

    public static string NewLog(string name) => Path.Combine(Logs, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.log");

    private static string Dir(params string[] parts) => Directory.CreateDirectory(Path.Combine(parts)).FullName;
}

public static class Json
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static T? Read<T>(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : default; }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return default; }
    }

    public static void Write<T>(string path, T value)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        File.Move(tmp, path, overwrite: true);
    }
}

public static class CrashLog
{
    private static readonly object Gate = new();
    public static string File => Path.Combine(AppPaths.Logs, "errors.log");

    public static void Write(string where, Exception ex)
    {
        try
        {
            lock (Gate) System.IO.File.AppendAllText(File, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {where}\n{ex}\n\n");
        }
        catch { }
    }
}

public sealed record ProcResult(int ExitCode, string Output);

public static class Proc
{
    // Kötü niyetli ya da takılan bir cihaz sınırsız çıktı üreterek belleği/günlükleri dolduramasın.
    internal const int MaxOutputChars = 4 * 1024 * 1024, MaxLineChars = 8 * 1024;

    public static async Task<ProcResult> RunAsync(string file, IEnumerable<string> args, string? stdin = null,
        Action<string>? onLine = null, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var p = new Process { StartInfo = psi };
        var output = new StringBuilder();
        void Line(string? l)
        {
            if (l is null) return;
            if (l.Length > MaxLineChars) l = l[..MaxLineChars] + "…";
            lock (output)
            {
                if (output.Length > MaxOutputChars) return;
                output.AppendLine(l);
            }
            onLine?.Invoke(l);
        }
        p.OutputDataReceived += (_, e) => Line(e.Data);
        p.ErrorDataReceived += (_, e) => Line(e.Data);

        try { p.Start(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new UserException($"{Path.GetFileName(file)} başlatılamadı.", e);
        }
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try
        {
            try
            {
                await using var w = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false)) { NewLine = "\n" };
                if (stdin is not null) await w.WriteAsync(stdin.AsMemory(), ct).ConfigureAwait(false);
            }
            catch (IOException) { }

            await p.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            throw;
        }
        lock (output) return new ProcResult(p.ExitCode, output.ToString());
    }
}
