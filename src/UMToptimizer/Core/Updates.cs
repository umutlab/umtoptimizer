using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UMToptimizer.Core;

public sealed record ReleaseInfo(Version Version, Uri Page);

/// <summary>Kullanıcı tercihleri (%LOCALAPPDATA%\UMToptimizer\settings.json).</summary>
public sealed class AppSettings
{
    public bool AutoCheckUpdates { get; set; } = true;
    public string? SkippedVersion { get; set; }

    public static AppSettings Load(string file) => Json.Read<AppSettings>(file) ?? new AppSettings();

    public static void Save(string file, AppSettings settings)
    {
        try { Json.Write(file, settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UserException("Ayarlar kaydedilemedi.", e); }
    }
}

/// <summary>
/// GitHub'daki en son kararlı sürümü denetler. Hiçbir şey indirmez ya da çalıştırmaz: yalnızca projenin sürüm
/// sayfasının adresini verir; adres doğrulanır ki ele geçirilmiş bir yanıt kullanıcıyı başka bir siteye göndermesin.
/// </summary>
public static partial class Updates
{
    public const string LatestUrl = "https://api.github.com/repos/umutlab/umtoptimizer/releases/latest";
    private const string ReleasesPath = "/umutlab/umtoptimizer/releases/";
    private const long MaxReplyBytes = 1024 * 1024;

    [GeneratedRegex(@"^v?([0-9]{1,5})\.([0-9]{1,5})\.([0-9]{1,5})\z")] private static partial Regex TagRx();

    public static Version Current { get; } = Normalize(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0));

    private static Version Normalize(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));

    internal static ReleaseInfo? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (Flag(root, "draft") || Flag(root, "prerelease")) return null;
            if (!root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String) return null;
            if (!root.TryGetProperty("html_url", out var url) || url.ValueKind != JsonValueKind.String) return null;
            if (TagRx().Match(tag.GetString()!) is not { Success: true } m) return null;
            if (!Uri.TryCreate(url.GetString(), UriKind.Absolute, out var page) || !IsProjectReleasePage(page)) return null;
            return new(new Version(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)), page);
        }
        catch (JsonException) { return null; }

        static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    }

    internal static bool IsProjectReleasePage(Uri page) =>
        page.Scheme == Uri.UriSchemeHttps && page.IsDefaultPort && string.IsNullOrEmpty(page.UserInfo)
        && page.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
        && page.AbsolutePath.StartsWith(ReleasesPath, StringComparison.OrdinalIgnoreCase);

    public static bool ShouldOffer(ReleaseInfo latest, Version current, string? skipped) =>
        latest.Version > current && !(Version.TryParse(skipped, out var s) && latest.Version <= s);

    /// <returns>En son kararlı sürüm; depoda henüz sürüm yoksa null.</returns>
    /// <exception cref="UserException">Bağlantı yok, GitHub yanıt vermedi ya da yanıt anlaşılamadı.</exception>
    private static UserException TooLarge() => new("Sürüm bilgisi beklenenden büyük; denetim yapılmadı.");

    public static async Task<ReleaseInfo?> LatestAsync(HttpMessageHandler? handler = null, CancellationToken ct = default, TimeSpan? timeout = null)
    {
        using var http = new HttpClient(handler ?? new HttpClientHandler(), disposeHandler: handler is null) { Timeout = Timeout.InfiniteTimeSpan };
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
        // GitHub API, User-Agent başlığı olmayan istekleri 403 ile reddeder. Kullanıcıya ait hiçbir bilgi gönderilmez.
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("UMToptimizer", Current.ToString()));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        // Süre sınırı yanıt gövdesinin okunmasını da kapsar (HttpClient.Timeout ResponseHeadersRead ile yalnızca başlıklara
        // kadar sürer): başlığı gönderip takılan bir ağ denetimi süresiz bekletmez.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout ?? TimeSpan.FromSeconds(15));
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if (!response.IsSuccessStatusCode) throw new UserException($"GitHub şu an yanıt vermiyor ({(int)response.StatusCode}). Daha sonra tekrar dene.");
            if (response.Content.Headers.ContentLength > MaxReplyBytes) throw TooLarge();
            await using var body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
            var bytes = new MemoryStream();
            var buffer = new byte[16 * 1024];
            for (int n; (n = await body.ReadAsync(buffer, limit.Token).ConfigureAwait(false)) > 0;)
            {
                if (bytes.Length + n > MaxReplyBytes) throw TooLarge(); // uzunluğu bildirilmeyen yanıt da sınırlıdır
                bytes.Write(buffer, 0, n);
            }
            return Parse(Encoding.UTF8.GetString(bytes.GetBuffer(), 0, (int)bytes.Length)) ?? throw new UserException("GitHub'dan gelen sürüm bilgisi anlaşılamadı.");
        }
        // HttpIOException (gövde okunurken bağlantı koptu) IOException'dır, HttpRequestException değil.
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new UserException("Güncellemeler denetlenemedi. İnternet bağlantını kontrol et.", e);
        }
    }
}
