// CSE462 - Adim 2: Pencere (ekran) modeli.
// W cercevesi: orijin ekran merkezi, x sag, y yukari, z ekrandan izleyiciye dogru. Birim: mm.
// Ekranin 4 kosesinde ArUco marker gosterilir; konumlari piksel -> mm donusumuyle tam bilinir.
using OpenCvSharp;
using UnityEngine;

public class WindowModel : MonoBehaviour
{
    [Header("Ekran (OLC ve guncelle!)")]
    [Tooltip("Gorunen ekran alani genisligi (mm). 17.3\" 16:9 panel ~381.9 mm")]
    public float widthMm = 381.9f;
    [Tooltip("Gorunen ekran alani yuksekligi (mm). 17.3\" 16:9 panel ~214.8 mm")]
    public float heightMm = 214.8f;
    public int resX = 1920;
    public int resY = 1080;

    [Header("Marker yerlesimi (piksel)")]
    [Tooltip("Bir marker hucresinin piksel boyu. Marker = 6 hucre (4 bit + siyah cerceve).")]
    public int cellPx = 40;
    [Tooltip("Ekran kenari ile beyaz sessiz bolge arasindaki bosluk")]
    public int edgeMarginPx = 20;

    public float PitchX => widthMm / resX;   // mm / piksel
    public float PitchY => heightMm / resY;
    public int MarkerSidePx => 6 * cellPx;
    public int QuietPx => cellPx;              // marker etrafindaki beyaz bolge
    public int InsetPx => edgeMarginPx + QuietPx;

    // Marker'lar 6 x 3 izgara. Ilk 4'u ekranin koseleri; tek ekran modunda yalniz onlar kullanilir.
    const int Cols = 6, Rows = 3;
    public int MarkerCount { get; set; } = Cols * Rows;

    // Fish-tank etiketleri: 4 kose + 4 kenar ortasi. ID'leri farkli oldugu icin mod degisirken
    // eski duzende cekilmis kareler yanlis geometriyle eslesmez.
    public const int TagFirst = 18, TagCount = 8, LatencyId = 26, TrackedIds = TagFirst + TagCount;
    public const int TagCellPx = 26, TagQuietPx = 18, TagMarginPx = 4;

    // DICT_4X4_50 ic bitleri (satir satir, 1 = beyaz). OpenCV'den cikarildi.
    public static readonly string[] MarkerBits =
    {
        "1011010100110010",
        "0000111110011010",
        "0011001100101101",
        "1001100101000110",
        "0101010010011110",
        "0111100111001101",
        "1001111000101110",
        "1100010011110010",
        "1111111011011010",
        "1100111101010110",
        "1111100110010001",
        "0001000110100111",
        "0000111010110111",
        "0010101000001111",
        "0010010010110001",
        "0010011000111110",
        "0100011001100101",
        "0110011000000000",
        // 18-25: fish-tank modunda manzaranin ustundeki kucuk etiketler, 26: gecikme olcumu
        "0110110001011110",
        "0111011010101111",
        "1000011010001011",
        "1011000000101011",
        "1100110011010101",
        "1101110110000010",
        "1111111001000111",
        "1001010001110001",
        "1010110011100100",
    };

    /// Ekran pikseli (u sag, v asagi; piksel kenarlari surekli koordinat) -> W (mm)
    public Point3f PixelToW(float u, float v)
    {
        return new Point3f((u - resX * 0.5f) * PitchX, (resY * 0.5f - v) * PitchY, 0f);
    }

    /// Marker id -> izgaradaki yeri. 0 sol-ust, 1 sag-ust, 2 sag-alt, 3 sol-alt kose; 4+ kalan hucreler.
    static Vector2Int Cell(int id)
    {
        if (id == 0) return new Vector2Int(0, 0);
        if (id == 1) return new Vector2Int(Cols - 1, 0);
        if (id == 2) return new Vector2Int(Cols - 1, Rows - 1);
        if (id == 3) return new Vector2Int(0, Rows - 1);
        int k = 4;
        for (int r = 0; r < Rows; r++)
        for (int c = 0; c < Cols; c++)
        {
            if ((c == 0 || c == Cols - 1) && (r == 0 || r == Rows - 1)) continue;
            if (k++ == id) return new Vector2Int(c, r);
        }
        return new Vector2Int(0, 0);
    }

    /// Donus: marker'in sol-ust kosesinin piksel konumu (x, y) - y asagi dogru.
    public Vector2Int MarkerTopLeftPx(int id)
    {
        if (id >= TagFirst)
        {
            int k = TagMarginPx + TagQuietPx, s = 6 * TagCellPx;
            int r = resX - k - s, b = resY - k - s, mx = (resX - s) / 2, my = (resY - s) / 2;
            switch (id - TagFirst)
            {
                case 0: return new Vector2Int(k, k);
                case 1: return new Vector2Int(r, k);
                case 2: return new Vector2Int(r, b);
                case 3: return new Vector2Int(k, b);
                case 4: return new Vector2Int(mx, k);
                case 5: return new Vector2Int(mx, b);
                case 6: return new Vector2Int(k, my);
                default: return new Vector2Int(r, my);
            }
        }
        var cell = Cell(id);
        int spanX = resX - 2 * InsetPx - MarkerSidePx, spanY = resY - 2 * InsetPx - MarkerSidePx;
        return new Vector2Int(InsetPx + spanX * cell.x / (Cols - 1), InsetPx + spanY * cell.y / (Rows - 1));
    }

    public int SidePx(int id) => id >= TagFirst ? 6 * TagCellPx : MarkerSidePx;

    /// Marker'in 4 kosesi W'de, ArUco sirasiyla: sol-ust, sag-ust, sag-alt, sol-alt.
    public Point3f[] MarkerCornersW(int id)
    {
        var p = MarkerTopLeftPx(id);
        float s = SidePx(id);
        return new[]
        {
            PixelToW(p.x,     p.y),
            PixelToW(p.x + s, p.y),
            PixelToW(p.x + s, p.y + s),
            PixelToW(p.x,     p.y + s),
        };
    }

    /// Ekran (pencere) kosleri W'de: sol-ust, sag-ust, sag-alt, sol-alt.
    public Point3f[] ScreenCornersW()
    {
        float w = widthMm * 0.5f, h = heightMm * 0.5f;
        return new[]
        {
            new Point3f(-w,  h, 0), new Point3f( w,  h, 0),
            new Point3f( w, -h, 0), new Point3f(-w, -h, 0),
        };
    }

    /// Tam beyaz degil: kamerada parlayip marker kenarlarini kaydirmasin.
    public static readonly Color White = new Color(0.8f, 0.8f, 0.8f);

    /// 6x6 hucrelik marker dokusu (Point filtre ile keskin buyutulur).
    public static Texture2D MakeMarkerTexture(int id)
    {
        var tex = new Texture2D(6, 6, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        string bits = MarkerBits[id];
        for (int r = 0; r < 6; r++)
        for (int c = 0; c < 6; c++)
        {
            bool white = false;
            if (r >= 1 && r <= 4 && c >= 1 && c <= 4)
                white = bits[(r - 1) * 4 + (c - 1)] == '1';
            // Unity dokusunda y=0 alt satir -> goruntu satiri r'yi ters cevir
            tex.SetPixel(c, 5 - r, white ? White : Color.black);
        }
        tex.Apply(false);
        return tex;
    }

    void OnValidate()
    {
        Debug.Log($"[WindowModel] pitch = {PitchX:F4} x {PitchY:F4} mm/px, marker = {MarkerSidePx * PitchX:F1} mm");
    }
}
