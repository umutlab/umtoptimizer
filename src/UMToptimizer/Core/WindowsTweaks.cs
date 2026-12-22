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

public sealed record WindowsBackupInfo(DateTime Date, bool HadBitLocker)
{
    /// <summary>0'dan büyükse ayar yedeği yoktur (geri yüklenmiştir); yalnızca bu kadar uygulama yeniden kurulmayı bekliyordur.</summary>
    public int PendingAppsOnly { get; init; }
}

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

    public static WindowsBackupInfo? ReadBackupInfo() =>
        ReadSettingsBackup() ?? (AppReinstall.ReadPending(AppPaths.PendingApps) is { Count: > 0 } pending
            ? new(File.GetLastWriteTime(AppPaths.PendingApps), false) { PendingAppsOnly = pending.Count } : null);

    private static WindowsBackupInfo? ReadSettingsBackup() =>
        ReadBackupInfo(AppPaths.WindowsData, WindowsIdentity.GetCurrent().User?.Value ?? "");

    // Sistem ayarları backup.json'da, kişisel (HKCU) ayarlar kullanıcıya özel user-<SID>.json'da tutulur;
    // ikisinden biri varsa geri yüklenecek bir şey vardır.
    internal static WindowsBackupInfo? ReadBackupInfo(string dataDir, string userSid)
    {
        try
        {
            var machine = new FileInfo(Path.Combine(dataDir, "backup.json"));
            FileInfo[] candidates = string.IsNullOrEmpty(userSid) ? [machine] : [machine, new FileInfo(Path.Combine(dataDir, $"user-{userSid}.json"))];
            var files = candidates.Where(f => f.Exists).ToArray();
            if (files.Length == 0) return null;
            var hadBitLocker = false;
            if (machine.Exists)
            {
                try
                {
                    using var doc = JsonDocument.Parse(Json.ReadSmallText(machine.FullName) ?? "null");
                    hadBitLocker = doc.RootElement.ValueKind == JsonValueKind.Object
                        && doc.RootElement.TryGetProperty("BitLockerWasOn", out var b) && b.ValueKind == JsonValueKind.True;
                }
                catch (JsonException) { }
            }
            return new(files.Max(f => f.LastWriteTime), hadBitLocker);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    public static async Task RunAsync(string mode, WindowsOptions o, Action<string>? log = null, CancellationToken ct = default)
    {
        if (!Modes.Contains(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        IReadOnlyList<string> removedApps = [];
        if (mode == "Restore")
        {
            var pending = AppReinstall.ReadPending(AppPaths.PendingApps);
            if (pending.Count > 0 && ReadSettingsBackup() is null)
            {
                log?.Invoke("Ayarlar daha önce geri yüklendi; yalnızca kalan uygulamalar kuruluyor.");
                await UserSteps.RestoreAsync(pending, log, ct).ConfigureAwait(false);
                return;
            }
            // Başarılı geri yükleme yedeği arşivler; yeniden kurulacak uygulamaların listesi önceden okunur ve saklanır.
            removedApps = [.. pending.Union(AppReinstall.ReadRemoved(AppPaths.WindowsBackup), StringComparer.OrdinalIgnoreCase)];
        }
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
                Proc.ScrubForElevation();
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

            if (mode == "Restore") AppReinstall.SavePending(AppPaths.PendingApps, removedApps);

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
            // 5: profil uygulandı ama bazı adımlar başarısız; kullanıcı adımları yine çalışır, sonunda uyarı gösterilir.
            var error = ExitError(exit);
            if (error is not null && exit != AppliedWithErrors) throw error;
            if (mode == "Restore") await UserSteps.RestoreAsync(removedApps, log, ct).ConfigureAwait(false);
            else await UserSteps.RunAsync(mode == "Aggressive", log, ct).ConfigureAwait(false);
            if (error is not null) throw error;
        }
        finally
        {
            try { Directory.Delete(dir, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Betik çıkış kodu: profil uygulandı ama en az bir adım başarısız oldu (günlükte ✗ ile).</summary>
    internal const int AppliedWithErrors = 5;

    internal static Exception? ExitError(int exit) => exit switch
    {
        0 => null,
        2 => new OperationCanceledException("İşlem iptal edildi."),
        3 => new UserException("Güvenlik denetimi: betik dosyası çalıştırılmadan önce değiştirilmiş. Hiçbir değişiklik yapılmadı; tekrar dene."),
        AppliedWithErrors => new UserException("Profil uygulandı ancak bazı adımlar hatayla sonuçlandı (günlükte ✗ ile işaretli). Uygulanan değişiklikleri Geri yükleme'den geri alabilirsin."),
        4 => new UserException("Bazı ayarlar geri yüklenemedi. Yedek silinmedi; ayrıntılar günlük klasöründe. Geri yükleme'yi tekrar deneyebilirsin."),
        _ => new UserException("Windows profili tamamlanamadı. Ayrıntılar günlük klasöründe; yapılan değişiklikleri Geri yükleme'den geri alabilirsin."),
    };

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
    private static string StoreDb => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        @"Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalState\store.db");
    private static string Icacls => Path.Combine(Environment.SystemDirectory, "icacls.exe");

    // Agresif ile eklenen "Herkes: reddet" kuralı kaldırılır ve kaldırılan uygulamalar yeniden kurulur.
    public static async Task RestoreAsync(IReadOnlyList<string> removedApps, Action<string>? log, CancellationToken ct)
    {
        try
        {
            if (File.Exists(StoreDb) && File.Exists(Icacls))
            {
                var r = await Proc.RunAsync(Icacls, [StoreDb, "/remove:d", "*S-1-1-0"], ct: ct).ConfigureAwait(false);
                if (r.ExitCode == 0) log?.Invoke("✓ Mağaza arama veritabanı engeli kaldırıldı");
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { CrashLog.Write("UserSteps.StoreDbRestore", e); }

        var left = AppReinstall.Plan(removedApps).Select(s => s.Name).ToList();
        AppReinstall.SavePending(AppPaths.PendingApps, left);
        var failed = await AppReinstall.RunAsync(removedApps, log, ct, installed: name =>
        {
            left.Remove(name);
            AppReinstall.SavePending(AppPaths.PendingApps, left);
        }).ConfigureAwait(false);
        if (failed.Count > 0)
            throw new UserException($"Ayarlar geri yüklendi, ancak şu uygulamalar yeniden kurulamadı: {string.Join(", ", failed)}. Geri yükleme'yi tekrar deneyebilir ya da Microsoft Store'dan elle kurabilirsin.");
    }

    public static async Task RunAsync(bool aggressive, Action<string>? log, CancellationToken ct)
    {
        try
        {
            var n = CleanTemp(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"), TimeSpan.FromHours(24), ct);
            log?.Invoke($"✓ Geçici dosyalar temizlendi ({n:N0} dosya; son 24 saatte değişenler korunur)");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { CrashLog.Write("UserSteps.CleanTemp", e); }

        // WinUtil "Disable Microsoft Store search results" yalnızca Advanced ön ayarında → yalnızca Agresif.
        if (!aggressive) return;
        try
        {
            if (File.Exists(StoreDb) && File.Exists(Icacls))
            {
                var r = await Proc.RunAsync(Icacls, [StoreDb, "/deny", "*S-1-1-0:F"], ct: ct).ConfigureAwait(false);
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
