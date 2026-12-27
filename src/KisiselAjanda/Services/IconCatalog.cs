using System.Windows.Media;
using KisiselAjanda.Models;

namespace KisiselAjanda.Services;

public static class IconCatalog
{
    public static readonly IReadOnlyList<string> Groups = new[]
    {
        "Tümü",
        "Yazılım & Teknoloji",
        "Alışveriş & Finans",
        "Ev & Tamir",
        "Eğitim & Not",
        "Genel"
    };

    public static readonly IReadOnlyList<string> ColorPalette = new[]
    {
        "#EB4D2D", // Signal Red-Orange (İsviçre Stüdyo)
        "#DF9F49", // Warm Ochre
        "#5BB98B", // Sage Green
        "#2DD4BF", // Teal
        "#7CA6D1", // Steel Blue
        "#818CF8", // Indigo
        "#B08CE2", // Soft Violet
        "#D985A8", // Dusty Rose
        "#C96A55", // Terracotta
        "#929087", // Concrete Gray
        "#6E6C64", // Charcoal Gray
        "#D93E1F"  // Deep Signal Red
    };

    public static readonly IReadOnlyList<IconDefinition> All = new List<IconDefinition>
    {
        // Yazılım & Teknoloji
        new("code", "Kod", "Yazılım & Teknoloji", "M16 18 L22 12 L16 6 M8 6 L2 12 L8 18"),
        new("terminal", "Terminal", "Yazılım & Teknoloji", "M4 17 L10 11 L4 5 M12 19 L20 19"),
        new("bug", "Hata / Bug", "Yazılım & Teknoloji", "M8 2 L9.88 3.88 M14.12 3.88 L16 2 M9 7.13 V6 A3 3 0 1 1 15 6 V7.13 M12 20 C8.7 20 6 17.3 6 14 V10 A6 6 0 0 1 18 10 V14 C18 17.3 15.3 20 12 20 Z M12 20 V11 M3 13 H6 M18 13 H21 M4 8 L6.5 9.5 M20 8 L17.5 9.5"),
        new("cpu", "İşlemci", "Yazılım & Teknoloji", "M6 6 H18 V18 H6 Z M9 9 H15 V15 H9 Z M9 2 V6 M15 2 V6 M9 18 V22 M15 18 V22 M2 9 H6 M2 15 H6 M18 9 H22 M18 15 H22"),
        new("database", "Veritabanı", "Yazılım & Teknoloji", "M4 6 A8 3 0 1 0 20 6 A8 3 0 1 0 4 6 M4 6 V18 A8 3 0 0 0 20 18 V6 M4 12 A8 3 0 0 0 20 12"),
        new("git-branch", "Git Dalı", "Yazılım & Teknoloji", "M6 3 V15 M18 6 A3 3 0 1 0 18 6.01 M6 18 A3 3 0 1 0 6 18.01 M18 9 A9 9 0 0 1 9 18"),
        new("globe", "Web / İnternet", "Yazılım & Teknoloji", "M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 M2 12 H22 M12 2 A15 15 0 0 1 16 12 A15 15 0 0 1 12 22 A15 15 0 0 1 8 12 A15 15 0 0 1 12 2"),
        new("server", "Sunucu", "Yazılım & Teknoloji", "M3 4 H21 V10 H3 Z M3 14 H21 V20 H3 Z M7 7 H7.01 M7 17 H7.01"),
        new("smartphone", "Mobil", "Yazılım & Teknoloji", "M7 2 H17 A2 2 0 0 1 19 4 V20 A2 2 0 0 1 17 22 H7 A2 2 0 0 1 5 20 V4 A2 2 0 0 1 7 2 Z M12 18 H12.01"),
        new("monitor", "Masaüstü", "Yazılım & Teknoloji", "M3 4 H21 A1 1 0 0 1 22 5 V15 A1 1 0 0 1 21 16 H3 A1 1 0 0 1 2 15 V5 A1 1 0 0 1 3 4 Z M8 20 H16 M12 16 V20"),
        new("rocket", "Roket / Yayın", "Yazılım & Teknoloji", "M4.5 16.5 C3 17.76 2.5 21.5 2.5 21.5 C2.5 21.5 6.24 21 7.5 19.5 C8.21 18.66 8.2 17.37 7.41 16.59 C6.63 15.8 5.34 15.79 4.5 16.5 Z M12 15 L9 12 C9.53 10.6 10.2 9.27 11 8 C12.8 5.2 15.9 3.2 21.5 2.5 C20.8 8.1 18.8 11.2 16 13 C14.73 13.8 13.4 14.47 12 15 Z"),
        new("shield", "Güvenlik", "Yazılım & Teknoloji", "M12 22 S20 18 20 12 V5 L12 2 L4 5 V12 C4 18 12 22 12 22 Z"),
        new("gamepad", "Oyun", "Yazılım & Teknoloji", "M6 11 H10 M8 9 V13 M15 12 H15.01 M18 10 H18.01 M6 6 H18 A4 4 0 0 1 22 10 L21 17 A3 3 0 0 1 16 18 L14 16 H10 L8 18 A3 3 0 0 1 3 17 L2 10 A4 4 0 0 1 6 6 Z"),
        new("layout", "Arayüz / Widget", "Yazılım & Teknoloji", "M3 3 H21 V21 H3 Z M3 9 H21 M9 9 V21"),
        new("cloud", "Bulut / Sync", "Yazılım & Teknoloji", "M17.5 19 H7 A5 5 0 0 1 6.7 9.02 A6 6 0 0 1 18.4 10.1 A4.5 4.5 0 0 1 17.5 19 Z"),

        // Alışveriş & Finans
        new("credit-card", "Kart / Ödeme", "Alışveriş & Finans", "M2 6 A2 2 0 0 1 4 4 H20 A2 2 0 0 1 22 6 V18 A2 2 0 0 1 20 20 H4 A2 2 0 0 1 2 18 Z M2 10 H22"),
        new("wallet", "Cüzdan", "Alışveriş & Finans", "M3 6 A2 2 0 0 1 5 4 H19 A2 2 0 0 1 21 6 V18 A2 2 0 0 1 19 20 H5 A2 2 0 0 1 3 18 Z M16 12 H21"),
        new("shopping-cart", "Market", "Alışveriş & Finans", "M2 3 H5 L7.5 15 H19 L21 7 H6 M9 20 A1 1 0 1 0 9 20.01 M18 20 A1 1 0 1 0 18 20.01"),
        new("shopping-bag", "Alışveriş", "Alışveriş & Finans", "M6 2 L3 6 V20 A2 2 0 0 0 5 22 H19 A2 2 0 0 0 21 20 V6 L18 2 Z M3 6 H21 M16 10 A4 4 0 0 1 8 10"),
        new("receipt", "Fatura", "Alışveriş & Finans", "M4 2 V22 L7 20 L10 22 L12 20 L14 22 L17 20 L20 22 V2 L17 4 L14 2 L12 4 L10 2 L7 4 Z M8 9 H16 M8 13 H14"),
        new("tag", "Etiket / Fiyat", "Alışveriş & Finans", "M12 2 H2 V12 L11.3 21.3 A2 2 0 0 0 14.1 21.3 L21.3 14.1 A2 2 0 0 0 21.3 11.3 Z M7 7 H7.01"),

        // Ev & Tamir
        new("home", "Ev / Ana Sayfa", "Ev & Tamir", "M3 10 L12 3 L21 10 V20 A1 1 0 0 1 20 21 H4 A1 1 0 0 1 3 20 Z M9 21 V13 H15 V21"),
        new("wrench", "Tamir / Bakım", "Ev & Tamir", "M14.7 6.3 a1 1 0 0 0 0 1.4 l1.6 1.6 a1 1 0 0 0 1.4 0 l3.77-3.77 a6 6 0 0 1-7.94 7.94 l-6.91 6.91 a2.12 2.12 0 0 1-3-3 l6.91-6.91 a6 6 0 0 1 7.94-7.94 l-3.76 3.76 z"),
        new("lightbulb", "Fikir / Ampul", "Ev & Tamir", "M9 18 H15 M10 22 H14 M12 2 A7 7 0 0 0 8 14.7 C8.6 15.2 9 16 9 17 H15 C15 16 15.4 15.2 16 14.7 A7 7 0 0 0 12 2 Z"),
        new("key", "Anahtar", "Ev & Tamir", "M7.5 15.5 A4.5 4.5 0 1 1 12 11 L21 2 M18 5 L20 7 M15 8 L17 10"),
        new("package", "Kargo / Paket", "Ev & Tamir", "M12 2 L21 7 V17 L12 22 L3 17 V7 Z M3 7 L12 12 L21 7 M12 12 V22"),

        // Eğitim & Not
        new("file-text", "Not", "Eğitim & Not", "M14 2 H6 A2 2 0 0 0 4 4 V20 A2 2 0 0 0 6 22 H18 A2 2 0 0 0 20 20 V8 Z M14 2 V8 H20 M8 13 H16 M8 17 H14"),
        new("file-pdf", "PDF Belgesi", "Eğitim & Not", "M14 2 H6 A2 2 0 0 0 4 4 V20 A2 2 0 0 0 6 22 H18 A2 2 0 0 0 20 20 V8 Z M14 2 V8 H20 M8 14 H16 M8 18 H12"),
        new("book-open", "Kitap / Doküman", "Eğitim & Not", "M2 4 H9 A3 3 0 0 1 12 7 V20 A2 2 0 0 0 10 18 H2 Z M22 4 H15 A3 3 0 0 0 12 7 V20 A2 2 0 0 1 14 18 H22 Z"),
        new("bookmark", "Yer İmi", "Eğitim & Not", "M6 3 H18 V21 L12 16 L6 21 Z"),
        new("check-square", "Görev Listesi", "Eğitim & Not", "M4 4 H20 V20 H4 Z M8 12 L11 15 L16 9"),
        new("calendar", "Takvim", "Eğitim & Not", "M3 5 H21 V21 H3 Z M3 10 H21 M8 2 V6 M16 2 V6"),
        new("clock", "Saat / Sayaç", "Eğitim & Not", "M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 M12 6 V12 L16 14"),
        new("palette", "Tasarım", "Eğitim & Not", "M12 2 A10 10 0 1 0 12 22 C13.7 22 14.5 20.8 14.5 19.5 C14.5 18.8 14.2 18.2 13.8 17.8 C13.5 17.4 13.3 16.9 13.3 16.4 A1.5 1.5 0 0 1 14.8 15 H17 A5 5 0 0 0 22 10 A10 10 0 0 0 12 2 Z"),
        new("image", "Görsel", "Eğitim & Not", "M3 4 H21 V20 H3 Z M8.5 9.5 A1.5 1.5 0 1 0 8.5 9.51 M21 15 L16 10 L5 20"),

        // Genel
        new("folder", "Klasör", "Genel", "M3 6 A2 2 0 0 1 5 4 H9.5 L11.5 7 H19 A2 2 0 0 1 21 9 V18 A2 2 0 0 1 19 20 H5 A2 2 0 0 1 3 18 Z"),
        new("star", "Yıldız", "Genel", "M12 2 L15.09 8.26 L22 9.27 L17 14.14 L18.18 21.02 L12 17.77 L5.82 21.02 L7 14.14 L2 9.27 L8.91 8.26 Z"),
        new("pin", "Sabitle", "Genel", "M12 17 V22 M5 17 H19 V15 L17 13 V6 L19 4 H5 L7 6 V13 L5 15 Z"),
        new("flag", "Bayrak", "Genel", "M4 22 V4 H19 L16 9.5 L19 15 H4"),
        new("bell", "Bildirim", "Genel", "M18 8 A6 6 0 0 0 6 8 C6 15 3 17 3 17 H21 C21 17 18 15 18 8 M13.73 21 A2 2 0 0 1 10.27 21"),
        new("sparkles", "Şablon", "Genel", "M12 2 L14.4 9.6 L22 12 L14.4 14.4 L12 22 L9.6 14.4 L2 12 L9.6 9.6 Z"),
        new("target", "Hedef", "Genel", "M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 M12 6 A6 6 0 1 0 12 18 A6 6 0 1 0 12 6 M12 10 A2 2 0 1 0 12 14 A2 2 0 1 0 12 10"),
        new("trash", "Çöp Kutusu", "Genel", "M3 6 H21 M8 6 V4 H16 V6 M19 6 L18 20 A2 2 0 0 1 16 22 H8 A2 2 0 0 1 6 20 L5 6 M10 11 V17 M14 11 V17"),
        new("settings", "Ayarlar", "Genel", "M12 8 A4 4 0 1 0 12 16 A4 4 0 1 0 12 8 M12 2 V4 M12 20 V22 M4.93 4.93 L6.34 6.34 M17.66 17.66 L19.07 19.07 M2 12 H4 M20 12 H22 M4.93 19.07 L6.34 17.66 M17.66 6.34 L19.07 4.93"),
        new("search", "Ara", "Genel", "M11 3 A8 8 0 1 0 11 19 A8 8 0 1 0 11 3 M21 21 L16.65 16.65"),
        new("zap", "Hızlı", "Genel", "M13 2 L3 14 H12 L11 22 L21 10 H12 Z"),
        new("copy", "Kopyala", "Genel", "M9 9 H20 V20 H9 Z M5 15 H4 A2 2 0 0 1 2 13 V4 A2 2 0 0 1 4 2 H13 A2 2 0 0 1 15 4 V5"),
        new("plus", "Ekle", "Genel", "M12 5 V19 M5 12 H19"),
        new("sidebar", "Panel", "Genel", "M3 4 H21 V20 H3 Z M9 4 V20"),
        new("sort", "Sırala", "Genel", "M3 6 H21 M3 12 H15 M3 18 H9"),
        new("mic", "Mikrofon", "Genel", "M12 2 A3 3 0 0 0 9 5 V12 A3 3 0 0 0 15 12 V5 A3 3 0 0 0 12 2 Z M19 10 V12 A7 7 0 0 1 5 12 V10 M12 19 V22 M8 22 H16"),
        new("stop-circle", "Durdur", "Genel", "M12 2 A10 10 0 1 0 12 22 A10 10 0 1 0 12 2 M9 9 H15 V15 H9 Z"),
        new("sun", "Açık Tema", "Genel", "M12 7 A5 5 0 1 0 12 17 A5 5 0 1 0 12 7 M12 2 V4 M12 20 V22 M4.93 4.93 L6.34 6.34 M17.66 17.66 L19.07 19.07 M2 12 H4 M20 12 H22 M4.93 19.07 L6.34 17.66 M17.66 6.34 L19.07 4.93"),
        new("moon", "Koyu Tema", "Genel", "M21 12.79 A9 9 0 1 1 11.21 3 A7 7 0 0 0 21 12.79 Z"),
        new("eye", "Göster", "Genel", "M2 12 S5.5 5 12 5 S22 12 22 12 S18.5 19 12 19 S2 12 2 12 Z M12 9 A3 3 0 1 0 12 15 A3 3 0 1 0 12 9"),
        new("eye-off", "Gizle", "Genel", "M3 3 L21 21 M10.6 10.6 A2 2 0 0 0 13.4 13.4 M9.88 5.09 A10.9 10.9 0 0 1 12 5 C18.5 5 22 12 22 12 A18 18 0 0 1 16.5 17.3 M6.6 6.6 A18 18 0 0 0 2 12 S5.5 19 12 19 A10 10 0 0 0 15.2 18.5"),
        new("minimize", "Küçült", "Genel", "M4 14 H10 V20 M20 10 H14 V4 M14 10 L21 3 M3 21 L10 14"),
        new("maximize", "Büyüt", "Genel", "M15 3 H21 V9 M9 21 H3 V15 M21 3 L14 10 M3 21 L10 14"),
        new("rotate-ccw", "Sıfırla", "Genel", "M3 12 A9 9 0 1 0 9 3.6 L3 8 M3 3 V8 H8"),
        new("edit", "Düzenle", "Genel", "M11 4 H4 A2 2 0 0 0 2 6 V20 A2 2 0 0 0 4 22 H18 A2 2 0 0 0 20 20 V13 M18.5 2.5 A2.1 2.1 0 0 1 21.5 5.5 L12 15 L8 16 L9 12 Z")
    };

    private static readonly Dictionary<string, IconDefinition> ByKey = All.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Geometry> GeometryCache = new(StringComparer.OrdinalIgnoreCase);

    public static string GetPathData(string? key)
    {
        if (!string.IsNullOrWhiteSpace(key) && ByKey.TryGetValue(key, out var def))
            return def.PathData;
        return ByKey["file-text"].PathData;
    }

    public static Geometry GetGeometry(string? key)
    {
        var k = string.IsNullOrWhiteSpace(key) ? "file-text" : key;
        if (GeometryCache.TryGetValue(k, out var cached))
            return cached;

        var geom = Geometry.Parse(GetPathData(k));
        geom.Freeze();
        GeometryCache[k] = geom;
        return geom;
    }

    public static IEnumerable<IconDefinition> Filter(string? group, string? search)
    {
        IEnumerable<IconDefinition> q = All;
        if (!string.IsNullOrWhiteSpace(group) && group != "Tümü")
            q = q.Where(x => x.Group.Equals(group, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(x =>
                x.Name.Contains(s, StringComparison.CurrentCultureIgnoreCase) ||
                x.Key.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                x.Group.Contains(s, StringComparison.CurrentCultureIgnoreCase));
        }

        return q;
    }
}
