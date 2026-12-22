using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.AccessControl;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace UMToptimizer.Core;

/// <summary>O&amp;O ShutUp10++'ı resmî adresinden sessizce indirir, imzasını doğrular ve başlatır.</summary>
public static partial class ShutUp10
{
    public const string Url = "https://dl5.oo-software.com/files/ooshutup10/OOSU10.exe";
    public const string Publisher = "O&O Software GmbH";
    // Güvenlik sınırı: gerçek dosya 75,8 MB (Aralık 2026) ve sürümlerle büyüyor; sınır ona bol pay bırakır.
    internal const long MaxBytes = 256L * 1024 * 1024;
    // Bu süre boyunca hiç veri gelmezse indirme bırakılır (yavaş ama ilerleyen indirme kesilmez).
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    public static string ExePath => Path.Combine(AppPaths.Root, "tools", "OOSU10.exe");

    public static async Task RunAsync(IProgress<double>? progress, Action<string>? log, CancellationToken ct)
    {
        var exe = await DownloadAsync(progress, log, ct).ConfigureAwait(false);
        Launch(exe, log);
        log?.Invoke("✓ O&O ShutUp10++ açıldı");
    }

    /// <summary>En yeni sürümü indirir; indirme başarısızsa daha önce doğrulanmış kopya kullanılır.</summary>
    public static Task<string> DownloadAsync(IProgress<double>? progress, Action<string>? log, CancellationToken ct) =>
        DownloadAsync(progress, log, ct, null, ExePath);

    internal static async Task<string> DownloadAsync(IProgress<double>? progress, Action<string>? log, CancellationToken ct,
        HttpMessageHandler? handler, string exePath, TimeSpan? stallTimeout = null)
    {
        var dir = Directory.CreateDirectory(Path.GetDirectoryName(exePath)!).FullName;
        var part = Path.Combine(dir, $".OOSU10-{Guid.NewGuid():N}.exe");
        try
        {
            log?.Invoke($"İndiriliyor: {Url}");
            try { await DownloadToAsync(part, progress, ct, handler, stallTimeout).ConfigureAwait(false); }
            catch (TooLargeException e)
            {
                // Bağlantı sorunu değildir: dosya güvenlik sınırını aştı. Önceki doğrulanmış kopya varsa onunla devam edilir.
                if (Authenticode.IsSignedBy(exePath, Publisher))
                {
                    log?.Invoke("İndirilen dosya beklenenden büyük; daha önce indirilmiş (imzası doğrulanmış) kopya kullanılıyor.");
                    return exePath;
                }
                throw new UserException($"O&O ShutUp10++ dosyası beklenenden büyük ({e.Bytes / (1024 * 1024)} MB'tan fazla); güvenlik için indirilmedi.", e);
            }
            catch (Exception e) when (e is HttpRequestException or IOException
                                      || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                if (Authenticode.IsSignedBy(exePath, Publisher))
                {
                    log?.Invoke("İndirilemedi; daha önce indirilmiş (imzası doğrulanmış) kopya kullanılıyor.");
                    return exePath;
                }
                throw new UserException("O&O ShutUp10++ indirilemedi. İnternet bağlantını kontrol edip tekrar dene.", e);
            }

            if (!Authenticode.IsSignedBy(part, Publisher))
                throw new UserException("İndirilen dosyanın imzası doğrulanamadı (O&O Software GmbH değil); güvenlik için çalıştırılmadı.");
            log?.Invoke("✓ İmza doğrulandı: O&O Software GmbH");

            try { File.Move(part, exePath, overwrite: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Önceki kopya açıksa üzerine yazılamaz; o kopya da doğrulanmışsa onunla devam edilir.
                if (Authenticode.IsSignedBy(exePath, Publisher)) { log?.Invoke("Önceki (imzası doğrulanmış) kopya kullanılıyor."); return exePath; }
                throw new UserException("O&O ShutUp10++ zaten açık olabilir; kapatıp tekrar dene.", e);
            }
            return exePath;
        }
        finally
        {
            try { File.Delete(part); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>İndirilen dosya güvenlik sınırını aştı (bağlantı hatasıyla karıştırılmasın diye ayrı tür).</summary>
    private sealed class TooLargeException(long bytes) : Exception("Dosya beklenenden büyük.")
    {
        public long Bytes { get; } = bytes;
    }

    internal static async Task DownloadToAsync(string file, IProgress<double>? progress, CancellationToken ct,
        HttpMessageHandler? handler = null, TimeSpan? stallTimeout = null)
    {
        // ResponseHeadersRead ile HttpClient.Timeout yalnızca başlıklara kadar geçerlidir; gövde okuması kapsanmaz.
        // Bunun yerine sessizlik süresi kullanılır: her gelen veride sıfırlanır, takılan sunucu sonsuza dek beklenmez.
        var stall = stallTimeout ?? StallTimeout;
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        idle.CancelAfter(stall);
        using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = Timeout.InfiniteTimeSpan;
        using var response = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, idle.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps) throw new HttpRequestException("HTTPS dışı yönlendirme");
        var total = response.Content.Headers.ContentLength ?? 0;
        if (total > MaxBytes) throw new TooLargeException(MaxBytes);
        await using var input = await response.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false);
        await using var output = File.Create(file);
        var buffer = new byte[81920];
        long done = 0;
        for (int n; (n = await input.ReadAsync(buffer, idle.Token).ConfigureAwait(false)) > 0;)
        {
            idle.CancelAfter(stall);
            if ((done += n) > MaxBytes) throw new TooLargeException(MaxBytes);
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
        // Üst klasörlerden biri bağlantıysa (junction) hedefi doğrulamadan sonra değiştirilebilir; kilitli dosyanın gerçek yolu başlatılır.
        var copy = FinalPath(locked);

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
            var real = FinalPath(locked);
            var realDir = Path.GetDirectoryName(real)!;
            new DirectoryInfo(realDir).SetAccessControl(Acl(user, FileSystemRights.ReadAndExecute));
            if (!Directory.EnumerateFileSystemEntries(realDir).SequenceEqual([real], StringComparer.OrdinalIgnoreCase))
                throw new UserException("O&O ShutUp10++ klasöründe beklenmeyen bir dosya bulundu; güvenlik için çalıştırılmadı.");
            var result = locked;
            locked = null;
            return result;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UserException("O&O ShutUp10++ hazırlanamadı.", e); }
        finally { locked?.Dispose(); }
    }

    /// <summary>Açık dosyanın bağlantılar çözülmüş gerçek yolu. Dosya açık kaldıkça bu yoldaki klasörler yeniden adlandırılamaz.</summary>
    internal static string FinalPath(FileStream file)
    {
        var buffer = new char[32768];
        var n = GetFinalPathNameByHandle(file.SafeFileHandle, buffer, (uint)buffer.Length, 0);
        if (n == 0 || n >= buffer.Length) throw new IOException("Dosyanın gerçek yolu okunamadı.", Marshal.GetHRForLastWin32Error());
        var path = new string(buffer, 0, (int)n);
        return path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + path[8..]
            : path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, [Out] char[] path, uint length, uint flags);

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
