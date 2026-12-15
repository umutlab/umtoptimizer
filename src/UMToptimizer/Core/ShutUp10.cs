using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.AccessControl;
using System.Security.Principal;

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
        using var locked = PrepareRunCopy(exe, tools);
        var copy = locked.Name;

        // Kabuk üzerinden başlatılır: program yönetici isterse Windows kendi izin penceresini gösterir.
        var psi = new ProcessStartInfo(copy) { UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory };
        Proc.ScrubForElevation();
        try { Process.Start(psi)?.Dispose(); }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { throw new OperationCanceledException("Yönetici izni verilmedi; O&O ShutUp10++ açılmadı.", e); }
        catch (Win32Exception e) { throw new UserException("O&O ShutUp10++ başlatılamadı.", e); }
        log?.Invoke("✓ İmza başlatmadan hemen önce yeniden doğrulandı");
    }

    /// <summary>
    /// Programın kopyasını yeni bir çalışma klasörüne koyar ve klasörü mühürler. Program yönetici izniyle çalıştığı için
    /// klasörüne DLL bırakılabilseydi (DLL sideloading) aynı kullanıcıdaki zararlı yazılım yönetici hakkı kazanırdı.
    /// Mühürden sonra kullanıcının bu klasörde yalnızca okuma/çalıştırma hakkı kalır; OWNER RIGHTS kuralı sahibin
    /// izinleri geri açmasını da engeller. Mühürden önce klasöre giren her şey fark edilir ve program başlatılmaz.
    /// Kalan risk: Windows izni tanıtıcı açılırken denetler; mühürden önceki birkaç milisaniyede klasöre yazma
    /// tanıtıcısı açmayı başaran aynı kullanıcıdaki zararlı bunu sonra da kullanabilir. Bunu tamamen kapatmak, kopyayı
    /// yalnızca yöneticinin yazabildiği bir yere koymayı (yani önce yükseltmeyi) gerektirir.
    /// </summary>
    internal static FileStream PrepareRunCopy(string exe, string tools, string publisher = Publisher, Action<string>? beforeSeal = null)
    {
        var user = WindowsIdentity.GetCurrent().User ?? throw new UserException("Kullanıcı kimliği okunamadı.");
        var dir = new DirectoryInfo(Path.Combine(tools, "run-" + Guid.NewGuid().ToString("N")));
        var copy = Path.Combine(dir.FullName, "OOSU10.exe");
        FileStream? locked = null;
        try
        {
            dir.Create(Acl(user, FileSystemRights.FullControl));
            File.Copy(exe, copy);
            // Kopya hemen kilitlenip imzası bu tanıtıcı üzerinden doğrulanır; tanıtıcı açıkken dosya ve klasör yeniden
            // adlandırılamaz, yani mühürden sonra klasör başka bir (DLL içeren) klasörle değiştirilemez.
            locked = Authenticode.OpenIfSignedBy(copy, publisher)
                ?? throw new UserException("O&O ShutUp10++ imzası başlatmadan hemen önce doğrulanamadı; güvenlik için çalıştırılmadı.");
            beforeSeal?.Invoke(dir.FullName);
            dir.SetAccessControl(Acl(user, FileSystemRights.ReadAndExecute));
            if (!Directory.EnumerateFileSystemEntries(dir.FullName).SequenceEqual([copy], StringComparer.OrdinalIgnoreCase))
                throw new UserException("O&O ShutUp10++ klasöründe beklenmeyen bir dosya bulundu; güvenlik için çalıştırılmadı.");
            var result = locked;
            locked = null;
            return result;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UserException("O&O ShutUp10++ hazırlanamadı.", e); }
        finally { locked?.Dispose(); }
    }

    // Kurallar yalnızca klasörün kendisine uygulanır (alt öğelere geçmez): kopyalanan dosya kullanıcının olarak kalır
    // ve sonraki açılışta silinebilir; klasöre yeni öğe eklenemez.
    private static DirectorySecurity Acl(SecurityIdentifier user, FileSystemRights userRights)
    {
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        void Allow(IdentityReference who, FileSystemRights rights) => acl.AddAccessRule(new FileSystemAccessRule(who, rights, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
        Allow(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl);
        Allow(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl);
        Allow(user, userRights);
        Allow(new SecurityIdentifier("S-1-3-4"), userRights); // OWNER RIGHTS: sahibin örtük WRITE_DAC hakkını kaldırır
        return acl;
    }

    internal static void CleanOldRuns(string tools)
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
