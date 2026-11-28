using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace UMToptimizer.Core;

public sealed record WindowsOptions(bool RestorePoint = true, bool AllowBitLocker = false, bool ReenableBitLocker = false);

public sealed record WindowsBackupInfo(DateTime Date, bool HadBitLocker);

public static class WindowsTweaks
{
    public static readonly IReadOnlyList<string> Modes = ["Standard", "Aggressive", "Restore"];

    private static readonly Lazy<string> ScriptText = new(() =>
    {
        using var res = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("UMToptimizer-Windows.ps1")
            ?? throw new InvalidOperationException("Gömülü Windows betiği bulunamadı."));
        return res.ReadToEnd();
    });

    public static string Script => ScriptText.Value;

    public static WindowsBackupInfo? ReadBackupInfo()
    {
        try
        {
            var file = new FileInfo(AppPaths.WindowsBackup);
            if (!file.Exists) return null;
            var hadBitLocker = false;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file.FullName));
                hadBitLocker = doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("BitLockerWasOn", out var b) && b.ValueKind == JsonValueKind.True;
            }
            catch (JsonException) { }
            return new(file.LastWriteTime, hadBitLocker);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    public static async Task RunAsync(string mode, WindowsOptions o, Action<string>? log = null, CancellationToken ct = default)
    {
        if (!Modes.Contains(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        var powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        if (!File.Exists(powershell)) throw new UserException("Windows PowerShell bulunamadı; Windows profilleri bu bilgisayarda çalıştırılamıyor.");

        string dir;
        try { dir = Directory.CreateTempSubdirectory("umt-").FullName; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UserException("Geçici klasör oluşturulamadı.", e); }
        var script = Path.Combine(dir, "UMToptimizer-Windows.ps1");
        var logFile = Path.Combine(AppPaths.WindowsData, "logs", $"windows-{mode.ToLowerInvariant()}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        try
        {
            var text = Script;
            await File.WriteAllTextAsync(script, text, new UTF8Encoding(true), ct).ConfigureAwait(false);

            var psi = new ProcessStartInfo(powershell)
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Environment.SystemDirectory,
            };
            foreach (var a in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", ElevatedCommand(script, text, mode, logFile, o)])
                psi.ArgumentList.Add(a);

            Process p;
            try
            {
                p = await Task.Run(() => Process.Start(psi), ct).ConfigureAwait(false) ?? throw new UserException("PowerShell başlatılamadı.");
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                throw new OperationCanceledException("Yönetici izni verilmedi; hiçbir değişiklik yapılmadı.", ex);
            }
            catch (Win32Exception ex)
            {
                throw new UserException("Yönetici olarak çalıştırma başlatılamadı; hiçbir değişiklik yapılmadı.", ex);
            }

            const string unknown = "Windows profilinin sonucu okunamadı. Ayrıntılar günlük klasöründe; yapılan değişiklikleri Geri yükleme'den geri alabilirsin.";
            int exit;
            using (p)
            {
                try
                {
                    await TailAsync(logFile, p, log, ct).ConfigureAwait(false);
                    exit = p.ExitCode;
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { throw new UserException(unknown, e); }
            }
            switch (exit)
            {
                case 0: break;
                case 2: throw new OperationCanceledException("İşlem iptal edildi.");
                case 3: throw new UserException("Güvenlik denetimi: betik dosyası çalıştırılmadan önce değiştirilmiş. Hiçbir değişiklik yapılmadı; tekrar dene.");
                default: throw new UserException("Windows profili tamamlanamadı. Ayrıntılar günlük klasöründe; yapılan değişiklikleri Geri yükleme'den geri alabilirsin.");
            }
            if (mode != "Restore") await UserSteps.RunAsync(log, ct).ConfigureAwait(false);
        }
        finally
        {
            try { Directory.Delete(dir, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    public static string ElevatedCommand(string scriptPath, string text, string mode, string logFile, WindowsOptions o)
    {
        static string B(string s) => $"([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{Convert.ToBase64String(Encoding.UTF8.GetBytes(s))}')))";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var args = $"-Mode {B(mode)} -Yes -LogPath {B(logFile)} -UserSid {B(WindowsIdentity.GetCurrent().User?.Value ?? "")}"
            + (o.RestorePoint ? " -RestorePoint" : "") + (o.AllowBitLocker ? " -AllowBitLocker" : "") + (o.ReenableBitLocker ? " -ReenableBitLocker" : "");
        return $"$c=[IO.File]::ReadAllText({B(scriptPath)});" +
               "$h=[BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($c))).Replace('-','');" +
               $"if($h -ne '{hash}'){{exit 3}};& ([scriptblock]::Create($c)) {args};exit $LASTEXITCODE";
    }

    private static async Task TailAsync(string file, Process p, Action<string>? log, CancellationToken ct)
    {
        long pos = 0;
        var decoder = Encoding.UTF8.GetDecoder();
        var pending = new StringBuilder();
        var exit = p.WaitForExitAsync(ct);
        while (true)
        {
            var exited = exit.IsCompleted;
            try
            {
                if (File.Exists(file))
                {
                    await using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (fs.Length > pos)
                    {
                        fs.Seek(pos, SeekOrigin.Begin);
                        var bytes = new byte[fs.Length - pos];
                        var read = await fs.ReadAsync(bytes, ct).ConfigureAwait(false);
                        pos += read;
                        var chars = new char[decoder.GetCharCount(bytes, 0, read)];
                        decoder.GetChars(bytes, 0, read, chars, 0);
                        pending.Append(chars).Replace("﻿", "").Replace("\r", "");
                        var text = pending.ToString();
                        var cut = text.LastIndexOf('\n');
                        if (cut >= 0)
                        {
                            foreach (var line in text[..cut].Split('\n')) log?.Invoke(line);
                            pending.Remove(0, cut + 1);
                        }
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (exited) break;
            await Task.WhenAny(exit, Task.Delay(250, ct)).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
        }
        await exit.ConfigureAwait(false);
        if (pending.Length > 0) log?.Invoke(pending.ToString());
    }
}

public static class UserSteps
{
    public static async Task RunAsync(Action<string>? log, CancellationToken ct)
    {
        try
        {
            var n = CleanTemp(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"), TimeSpan.FromHours(24), ct);
            log?.Invoke($"✓ Geçici dosyalar temizlendi ({n:N0} dosya; son 24 saatte değişenler korunur)");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { CrashLog.Write("UserSteps.CleanTemp", e); }

        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var storeDb = Path.Combine(local, @"Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalState\store.db");
            var icacls = Path.Combine(Environment.SystemDirectory, "icacls.exe");
            if (File.Exists(storeDb) && File.Exists(icacls))
            {
                var r = await Proc.RunAsync(icacls, [storeDb, "/deny", "*S-1-1-0:F"], ct: ct).ConfigureAwait(false);
                if (r.ExitCode == 0) log?.Invoke("✓ Mağaza önerilen arama veritabanı engellendi");
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { CrashLog.Write("UserSteps.StoreDb", e); }
    }

    internal static int CleanTemp(string root, TimeSpan olderThan, CancellationToken ct = default)
    {
        var info = new DirectoryInfo(root);
        if (!info.Exists || info.Parent is null || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return 0;
        return Clean(info, DateTime.UtcNow - olderThan, ct);
    }

    private static int Clean(DirectoryInfo dir, DateTime cutoffUtc, CancellationToken ct)
    {
        var deleted = 0;
        FileSystemInfo[] entries;
        try { entries = dir.GetFileSystemInfos(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                if (entry is DirectoryInfo sub)
                {
                    deleted += Clean(sub, cutoffUtc, ct);
                    if (sub.LastWriteTimeUtc < cutoffUtc) sub.Delete();
                }
                else if (entry.LastWriteTimeUtc < cutoffUtc)
                {
                    if (entry.Attributes.HasFlag(FileAttributes.ReadOnly)) entry.Attributes = FileAttributes.Normal;
                    entry.Delete();
                    deleted++;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return deleted;
    }
}
