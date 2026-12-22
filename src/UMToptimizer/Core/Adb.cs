using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using IOPath = System.IO.Path;

namespace UMToptimizer.Core;

public sealed record AdbDevice(string Serial, string State, string Model)
{
    public bool Ready => State == "device";
    public string Name => Model.Length > 0 ? Model.Replace('_', ' ') : Serial;
    public string Display => $"{Name}  ·  {State switch
    {
        "device" => "hazır",
        "unauthorized" => "telefonda USB hata ayıklama iznini onayla",
        "offline" => "çevrimdışı",
        _ => State,
    }}";

    internal static List<AdbDevice> ParseAll(string text) =>
        text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(Parse).OfType<AdbDevice>().ToList();

    // adb (system/core/adb/transport.cpp) bağlantı durumları; "no permissions" iki sözcüktür.
    private static readonly HashSet<string> KnownStates = new(StringComparer.Ordinal)
        { "device", "unauthorized", "offline", "recovery", "sideload", "bootloader", "host", "rescue", "authorizing", "connecting", "unknown", "no" };

    public static AdbDevice? Parse(string line)
    {
        var t = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (t.Length < 2 || line.StartsWith("List of", StringComparison.Ordinal) || line.StartsWith('*') || !Adb.IsSafeSerial(t[0])
            || !KnownStates.Contains(t[1])) return null; // adb'nin durum/uyarı satırları ("adb server version …") cihaz sayılmaz

        return new(t[0], t[1], t.Skip(2).FirstOrDefault(x => x.StartsWith("model:", StringComparison.Ordinal))?[6..] ?? "");
    }
}

public static partial class Adb
{
    public const string PlatformToolsUrl = "https://dl.google.com/android/repository/platform-tools-latest-windows.zip";
    private const long MaxDownloadBytes = 200L * 1024 * 1024;

    private static volatile string? _path;

    public static string? Path
    {
        get
        {
            var path = _path;
            if (path is not null && !File.Exists(path)) path = null;
            return _path = path ?? Locate();
        }
    }

    public static string? Refresh() => _path = Locate();

    private static string Exe => Path ?? throw new UserException("ADB bulunamadı. Android sayfasındaki \"ADB'yi indir\" düğmesini kullan.");

    [GeneratedRegex(@"^[A-Za-z0-9._:\[\]%\-]{1,128}\z")] private static partial Regex SerialRx();

    /// <summary>
    /// Cihaz çıktısındaki ilerleme işaretçisi: 128 bit rastgele; komutların kendi çıktısı (paket adı, ayar değeri) yanlışlıkla
    /// işaret satırına benzeyemez. Kimlik doğrulama değildir: betik cihaza gönderildiği için kötü niyetli bir cihaz işareti
    /// görüp taklit edebilir; sonuç yalnızca kayıt tutmak için kullanılır, güvenlik kararı için değil.
    /// </summary>
    internal static string NewMarker() => "@@" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public static bool IsSafeSerial(string? serial) => serial is { Length: > 0 } && serial[0] != '-' && SerialRx().IsMatch(serial);

    private static string Checked(string serial) =>
        IsSafeSerial(serial) ? serial : throw new UserException("Geçersiz cihaz seri numarası.");

    /// <summary>
    /// Uygulama yönetici olarak çalışıyorsa, kullanıcının yazabildiği yerlerden (UMTOPT_ADB, kaydedilmiş yol, PATH…) gelen
    /// adb.exe yalnızca Google imzalıysa kullanılır: yükseltilmemiş bir zararlı oraya kendi programını koyup yönetici
    /// hakkıyla çalıştıramasın. Normal (yükseltilmemiş) çalışmada bu bir ayrıcalık kazancı değildir; seçim serbesttir.
    /// </summary>
    internal static bool Acceptable(string file, bool elevated) => !elevated || Authenticode.IsSignedBy(file, "Google LLC");

    private static bool IsElevated()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    private static string? Locate()
    {
        static string Tools(string? root) => string.IsNullOrWhiteSpace(root) ? "" : IOPath.Combine(root, "platform-tools", "adb.exe");
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string saved;
            try { saved = File.Exists(AppPaths.AdbPathFile) ? File.ReadAllText(AppPaths.AdbPathFile).Trim() : ""; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { saved = ""; }

            string?[] candidates =
            [
                Environment.GetEnvironmentVariable("UMTOPT_ADB"),
                saved,
                IOPath.Combine(AppPaths.AdbDir, "adb.exe"),
                Tools(AppContext.BaseDirectory),
                Tools(Environment.GetEnvironmentVariable("ANDROID_HOME")),
                Tools(Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT")),
                Tools(IOPath.Combine(local, "Android", "Sdk")),
                .. (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(d => d.Trim().Trim('"'))
                    .Where(d => d.Length > 0 && d.IndexOfAny(IOPath.GetInvalidPathChars()) < 0)
                    .Select(d => IOPath.Combine(d, "adb.exe")),
            ];
            var elevated = IsElevated();
            return candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c) && IOPath.IsPathFullyQualified(c) && File.Exists(c) && Acceptable(c, elevated));
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    public static void SavePath(string file)
    {
        if (!File.Exists(file) || !IOPath.GetFileName(file).Equals("adb.exe", StringComparison.OrdinalIgnoreCase))
            throw new UserException("Seçilen dosya adb.exe değil.");
        var full = IOPath.GetFullPath(file);
        try { File.WriteAllText(AppPaths.AdbPathFile, full); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UserException("ADB konumu kaydedilemedi.", e); }
        _path = full;
    }

    // HttpClient.Timeout, ResponseHeadersRead ile gövde okumasını kapsamaz; bu süre hiç veri gelmezse indirme bırakılır.
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    internal static async Task DownloadAsync(string zip, IProgress<double>? progress, CancellationToken ct,
        HttpMessageHandler? handler = null, TimeSpan? stallTimeout = null)
    {
        var stall = stallTimeout ?? StallTimeout;
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        idle.CancelAfter(stall);
        try
        {
            using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            http.Timeout = Timeout.InfiniteTimeSpan;
            using var response = await http.GetAsync(PlatformToolsUrl, HttpCompletionOption.ResponseHeadersRead, idle.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps) throw new HttpRequestException("HTTPS dışı yönlendirme");
            var total = response.Content.Headers.ContentLength ?? 0;
            await using var input = await response.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false);
            await using var output = File.Create(zip);
            var buffer = new byte[81920];
            long done = 0;
            for (int n; (n = await input.ReadAsync(buffer, idle.Token).ConfigureAwait(false)) > 0;)
            {
                idle.CancelAfter(stall);
                if ((done += n) > MaxDownloadBytes) throw new UserException("ADB paketi beklenenden büyük; güvenlik için indirilmedi.");
                await output.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                if (total > 0) progress?.Report(Math.Min(1, done / (double)total));
            }
        }
        catch (Exception e) when (e is HttpRequestException or IOException
                                  || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new UserException("ADB indirilemedi. İnternet bağlantını kontrol edip tekrar dene.", e);
        }
    }

    public static async Task InstallAsync(IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var work = IOPath.Combine(AppPaths.Root, ".adb-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(work);
            var zip = IOPath.Combine(work, "platform-tools.zip");
            await DownloadAsync(zip, progress, ct);

            var fresh = IOPath.Combine(work, "platform-tools");
            try { ZipFile.ExtractToDirectory(zip, work); }
            catch (Exception e) when (e is InvalidDataException or IOException) { throw new UserException("İndirilen ADB paketi bozuk çıktı. Tekrar dene.", e); }
            if (!File.Exists(IOPath.Combine(fresh, "adb.exe"))) throw new UserException("İndirilen pakette adb.exe yok. Tekrar dene.");
            // adb.exe'nin yanında yüklenen DLL'ler ve diğer araçlar da aynı yayıncıyla imzalı olmalı.
            var unsigned = Directory.EnumerateFiles(fresh, "*", SearchOption.AllDirectories)
                .Where(f => IOPath.GetExtension(f).ToLowerInvariant() is ".exe" or ".dll")
                .FirstOrDefault(f => !Authenticode.IsSignedBy(f, "Google LLC"));
            if (unsigned is not null)
                throw new UserException($"İndirilen ADB paketindeki {IOPath.GetFileName(unsigned)} imzası doğrulanamadı (Google LLC değil); güvenlik için kurulmadı.");

            try
            {
                if (Directory.Exists(AppPaths.AdbDir))
                {
                    await StopServerAsync(IOPath.Combine(AppPaths.AdbDir, "adb.exe"));
                    var old = AppPaths.AdbDir + ".old-" + Guid.NewGuid().ToString("N");
                    Directory.Move(AppPaths.AdbDir, old);
                    try { Directory.Move(fresh, AppPaths.AdbDir); }
                    catch { Directory.Move(old, AppPaths.AdbDir); throw; }
                    TryDelete(old);
                }
                else Directory.Move(fresh, AppPaths.AdbDir);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new UserException("ADB güncellenemedi; adb.exe başka bir program tarafından kullanılıyor olabilir. Mevcut sürüm korunuyor.", e);
            }
            Refresh();
        }
        finally { TryDelete(work); }
    }

    private static async Task StopServerAsync(string adb)
    {
        if (!File.Exists(adb)) return;
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Proc.RunAsync(adb, ["kill-server"], ct: limit.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or UserException) { }
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Varsayılan sessizlik süresi: cihaz listesi, ayar okuma ve paket taraması saniyeler sürer.</summary>
    internal static readonly TimeSpan DefaultIdle = TimeSpan.FromSeconds(60);

    public static Task<ProcResult> RunAsync(IEnumerable<string> args, string? stdin = null, Action<string>? onLine = null, CancellationToken ct = default, TimeSpan? idleTimeout = null)
        => Proc.RunAsync(Exe, args, stdin, onLine, ct, idleTimeout ?? DefaultIdle);

    public static Task<ProcResult> ShellAsync(string serial, string script, Action<string>? onLine = null, CancellationToken ct = default, TimeSpan? idleTimeout = null)
        => RunAsync(["-s", Checked(serial), "shell"], script, onLine, ct, idleTimeout);

    public static async Task<List<AdbDevice>> DevicesAsync(CancellationToken ct = default)
    {
        var r = await RunAsync(["devices", "-l"], ct: ct);
        if (r.ExitCode != 0) throw new UserException("ADB cihaz listesi alınamadı. Kabloyu çıkarıp takmayı dene.");
        return AdbDevice.ParseAll(r.Output);
    }

    public static async Task<List<AdbDevice>> ReconnectAsync(Action<string>? log = null, CancellationToken ct = default)
    {
        var list = await DevicesAsync(ct);
        if (list.Any(d => d.Ready)) return list;

        log?.Invoke("Hazır cihaz bulunamadı; ADB sunucusu yeniden başlatılıyor…");
        await RunAsync(["kill-server"], ct: ct);
        await RunAsync(["start-server"], ct: ct);
        for (var attempt = 0; attempt < 6; attempt++)
        {
            list = await DevicesAsync(ct);
            if (list.Any(d => d.Ready)) break;
            log?.Invoke(list.Count == 0 ? "Cihaz bekleniyor…" : "Telefondaki USB hata ayıklama izni bekleniyor…");
            await Task.Delay(1000, ct);
        }
        return list;
    }

    public static async Task RebootAsync(string serial, CancellationToken ct = default)
    {
        var r = await RunAsync(["-s", Checked(serial), "reboot"], ct: ct);
        if (r.ExitCode != 0) throw new UserException("Cihaz yeniden başlatılamadı. Bağlantıyı kontrol et.");
    }

    public static async Task WatchAsync(Action<IReadOnlyList<AdbDevice>> onChange, CancellationToken ct)
    {
        // Tek bir geçici hata (ADB sunucusu yeniden başlarken vb.) cihaz listesini boşaltmaz: seçili cihaz, süren tarama ve
        // taranmış Debloat listesi kaybolmasın. Art arda ikinci hatada cihaz yok sayılır.
        var failures = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (Path is { } adb)
                {
                    using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        limit.CancelAfter(TimeSpan.FromSeconds(20));
                        try { onChange(await DevicesAsync(limit.Token).ConfigureAwait(false)); failures = 0; }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new UserException("ADB yanıt vermedi."); }
                    }
                    var psi = new ProcessStartInfo(adb) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                    psi.ArgumentList.Add("track-devices");
                    psi.ArgumentList.Add("-l");
                    using var p = Process.Start(psi);
                    if (p is not null)
                    {
                        await using var _ = ct.Register(() => Kill(p));
                        using var pollStop = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        var poll = PollAsync(onChange, pollStop.Token);
                        try
                        {
                            var stream = p.StandardOutput.BaseStream;
                            var head = new byte[4];
                            while (await ReadExactAsync(stream, head, ct))
                            {
                                if (!int.TryParse(Encoding.ASCII.GetString(head), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var length)) break;
                                var body = new byte[length];
                                if (!await ReadExactAsync(stream, body, ct)) break;
                                onChange(AdbDevice.ParseAll(Encoding.UTF8.GetString(body)));
                                failures = 0;
                            }
                        }
                        finally
                        {
                            Kill(p);
                            pollStop.Cancel();
                            await poll.ConfigureAwait(false);
                        }
                    }
                }
                else onChange([]);
                await Task.Delay(3000, ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                if (e is not UserException) CrashLog.Write("Adb.WatchAsync", e);
                try { Refresh(); if (++failures >= 2) onChange([]); } catch (Exception inner) { CrashLog.Write("Adb.WatchAsync.onChange", inner); }
                try { await Task.Delay(3000, ct); } catch (OperationCanceledException) { return; }
            }
        }
    }

    private static async Task PollAsync(Action<IReadOnlyList<AdbDevice>> onChange, CancellationToken ct)
    {
        while (true)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(20));
                onChange(await DevicesAsync(limit.Token).ConfigureAwait(false));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) when (e is UserException or OperationCanceledException) { }
            catch (Exception e) { CrashLog.Write("Adb.PollAsync", e); }
        }
    }

    private static void Kill(Process p)
    {
        try { if (!p.HasExited) p.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private static async Task<bool> ReadExactAsync(Stream s, byte[] buffer, CancellationToken ct)
    {
        for (int read = 0, n; read < buffer.Length; read += n)
            if ((n = await s.ReadAsync(buffer.AsMemory(read), ct)) == 0) return false;
        return true;
    }
}
