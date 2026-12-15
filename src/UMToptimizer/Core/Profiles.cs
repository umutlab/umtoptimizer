using System.IO;
using System.Reflection;

namespace UMToptimizer.Core;

public enum Platform { Windows, Android }

public sealed class Profile(string id, Platform platform, string name, string subtitle, string description, string risk, string source, params string[] highlights)
{
    public string Id { get; } = id;
    public Platform Platform { get; } = platform;
    public string Name { get; } = name;
    public string Subtitle { get; } = subtitle;
    public string Description { get; } = description;
    public string Risk { get; } = risk;
    public string Source { get; } = source;
    public IReadOnlyList<string> Highlights { get; } = highlights;

    private IReadOnlyList<string>? _commands;

    public IReadOnlyList<string> Commands => _commands ??= Platform == Platform.Android ? LoadCommands(Source) : [];

    public string Badge => Platform == Platform.Android ? $"{Commands.Count:N0} komut" : Source == "Aggressive" ? "İleri seviye" : "Önerilen";

    private static string[] LoadCommands(string file)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(file)
            ?? throw new InvalidOperationException($"Gömülü profil bulunamadı: {file}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n')
            .Select(Normalize)
            .Where(l => l.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    internal static string Normalize(string line)
    {
        line = line.Trim();
        if (line.StartsWith("adb shell ", StringComparison.OrdinalIgnoreCase)) line = line[10..].Trim();
        if (line.Length > 1 && line[0] == '\'' && line[^1] == '\'' && line.Count(c => c == '\'') == 2) line = line[1..^1];
        return line;
    }
}

public static class Profiles
{
    public static IReadOnlyList<Profile> All { get; } =
    [
        new("standard", Platform.Windows, "Standart", "WinUtil Standard ön ayarı",
            "Chris Titus WinUtil'in Standard ön ayarındaki ayarların tamamı: etkinlik geçmişi, tüketici özellikleri, otomatik klasör türü algılama, WPBT, konum, telemetri, Teslim İyileştirme kapatılır; bazı hizmetler elle başlatmaya alınır, geçici dosyalar temizlenir, görev çubuğuna \"Görevi sonlandır\" eklenir.",
            "Geçici dosyalar, Disk Temizleme'nin sildikleri (Geri Dönüşüm Kutusu ve önceki Windows kurulumu dahil; önceki Windows sürümüne dönülemez) ve Windows bileşen önbelleği silinir (geri getirilemez). Diğer her değişiklik yedeklenir ve Geri yükleme ile varsayılana döner. BitLocker yalnızca ayrıca izin verirseniz kapatılır.",
            "Standard",
            "Gizlilik: telemetri, konum, etkinlik geçmişi, reklam kimliği kapatılır",
            "Hizmetler: DiagTrack, WerSvc, lfsvc, MapsBroker vb. WinUtil değerlerine alınır",
            "Temizlik: TEMP, Disk Temizleme, DISM bileşen temizliği",
            "Yedek: kayıt defteri, hizmetler ve klasör görünümleri; isteğe bağlı geri yükleme noktası"),
        new("aggressive", Platform.Windows, "Agresif", "Standart + WinUtil Advanced",
            "Standart profilin tamamına ek olarak WinUtil Advanced ön ayarındakiler (Mağaza araması, klasik sağ tık menüsü, Pencere öğeleri, OneDrive, Windows AI/Recall) ile hazırda bekletme, IPv6/Teredo, ayrılmış depolama, Edge/Brave politikaları ve isteğe bağlı uygulamalar.",
            "Edge, OneDrive, Copilot ve isteğe bağlı uygulamalar kaldırılır (Edge yer imleri ve parolaları silinmez). Geri yükleme bunları winget/Microsoft Store ile geri yüklemeyi yapan kullanıcı için yeniden kurar; internet gerekir. IPv6 kapanır. Performans artışı garanti edilmez.",
            "Aggressive",
            "Arayüz: klasik sağ tık menüsü, Pencere öğeleri ve Mağaza önerileri kapatılır",
            "Ağ: IPv6 ve Teredo devre dışı, hazırda bekletme kapalı",
            "Kaldırma: Edge, OneDrive, Copilot, Haberler, Hava Durumu vb. (geri yüklemede yeniden kurulur)",
            "Hosts: Adobe engelleme listesi (geri yüklemede temizlenir)"),

        new("balanced", Platform.Android, "Balanced", "Günlük kullanım",
            "Pil, uygulama ve performans davranışını dengelemeyi hedefler; Android çalışma zamanı, bellek, ağ, güç ve üretici ayarlarına dokunur.",
            "Üretici ve ağ ayarlarına geniş ölçüde dokunur; bazı cihazlarda bildirim ya da arka plan davranışı değişebilir. setprop ile yazılan ayarlar yeniden başlatmada sıfırlanır.", "Balanced.bat"),
        new("extra-boost", Platform.Android, "Extra Boost", "Yüksek performans",
            "CPU/GPU, çizim ve ekran yenileme davranışını yükseltmeyi hedefleyen geniş profil.",
            "120 Hz ve frekans değerlerini zorlar; daha fazla pil tüketimi ve ısınma yapabilir.", "Extra_Boost.bat"),
        new("hardware", Platform.Android, "Hardware", "Donanım hızlandırma",
            "Donanım bileşimi, GPU çizimi ve video hızlandırma bayraklarını etkinleştirmeyi dener.",
            "Üreticiye bağlı bayraklar; desteklemeyen cihazlarda etkisiz kalabilir veya görüntüyü bozabilir.", "Hardware.bat"),
        new("lite-ps", Platform.Android, "Lite PS", "Hafif güç tasarrufu",
            "Performans kısıtlaması, arka plan uygulamaları ve düşük güç davranışını ayarlar.",
            "Arka plan uygulamalarını ve bildirimleri sınırlayabilir.", "Lite_ps.bat"),
        new("power-saving", Platform.Android, "Power Saving", "Güç tasarrufu",
            "Pil, boşta kalma, ağ ve sistem kaynaklarını güç tasarrufu yönünde değiştirir.",
            "Zorunlu idle ve ağ politikası komutları içerir; bildirimler ve bağlantı etkilenebilir.", "Power_Saving.bat"),
        new("qualcomm", Platform.Android, "Qualcomm only", "Qualcomm cihazlar",
            "Qualcomm/MDP görüntü birleştirme bayraklarını yazar.",
            "Yalnızca bazı Qualcomm cihazlarda anlamlıdır.", "Qualcom_only.bat"),
        new("vulkan", Platform.Android, "Vulkan", "Vulkan çizim yolu",
            "Arayüz çizimini Vulkan/Skia yoluna yönlendirmeyi dener.",
            "Vulkan desteği zayıf cihazlarda grafik hatası veya kararsızlık yapabilir.", "Vulkan.bat"),
        new("compile", Platform.Android, "Compile", "Uygulama derleme",
            "Tüm uygulamalar için 'everything' derlemesini ve arka plan dexopt işini başlatır.",
            "Uzun sürer; pil, ısı ve depolama kullanır. Geri yükleme derlemeyi kurulum hâline sıfırlar (pm compile --reset; uzun sürer).", "Compile.bat"),
    ];

    public static IEnumerable<Profile> For(Platform p) => All.Where(x => x.Platform == p);

    public static Profile? Find(Platform p, string key)
    {
        static string Flat(string s) => s.Replace(" ", "").Replace("-", "").Replace("_", "").ToLowerInvariant();
        if (p == Platform.Windows) key = key.ToLowerInvariant() switch { "balanced" => "standard", "performance" => "aggressive", _ => key };
        return For(p).FirstOrDefault(x => Flat(x.Id) == Flat(key) || Flat(x.Name) == Flat(key) || Flat(x.Source) == Flat(key));
    }
}
