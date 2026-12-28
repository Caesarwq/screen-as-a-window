// CSE462 - Step 2: Window (screen) model.
// W frame: origin at the screen centre, x right, y up, z from the screen towards the viewer. Unit: mm.
// ArUco markers are shown at the 4 screen corners; pixel -> mm conversion gives their exact positions.
using OpenCvSharp;
using UnityEngine;

public class WindowModel : MonoBehaviour
{
    [Header("Screen (MEASURE and update!)")]
    [Tooltip("Width of the visible screen area (mm). 17.3\" 16:9 panel ~381.9 mm")]
    public float widthMm = 381.9f;
    [Tooltip("Height of the visible screen area (mm). 17.3\" 16:9 panel ~214.8 mm")]
    public float heightMm = 214.8f;
    public int resX = 1920;
    public int resY = 1080;

    [Header("Marker layout (pixels)")]
    [Tooltip("Size of one marker cell in pixels. Marker = 6 cells (4 bits + black border).")]
    public int cellPx = 40;
    [Tooltip("Gap between the screen edge and the white quiet zone")]
    public int edgeMarginPx = 20;

    public float PitchX => widthMm / resX;   // mm / pixel
    public float PitchY => heightMm / resY;
    public int MarkerSidePx => 6 * cellPx;
    public int QuietPx => cellPx;              // white area around a marker
    public int InsetPx => edgeMarginPx + QuietPx;

    // The markers form a 6 x 3 grid. The first 4 are the screen corners; single-display mode uses only those.
    const int Cols = 6, Rows = 3;
    public int MarkerCount { get; set; } = Cols * Rows;

    // Fish-tank tags: 4 corners + 4 edge midpoints. Their IDs differ, so when the mode changes,
    // frames captured with the old layout are not matched to the wrong geometry.
    public const int TagFirst = 18, TagCount = 8, LatencyId = 26, TrackedIds = TagFirst + TagCount;
    public const int TagCellPx = 26, TagQuietPx = 18, TagMarginPx = 4;

    // Inner bits of DICT_4X4_50 (row by row, 1 = white). Taken from OpenCV.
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
        // 18-25: small tags over the view in fish-tank mode, 26: latency measurement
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

    /// Screen pixel (u right, v down; continuous coordinates at the pixel edges) -> W (mm)
    public Point3f PixelToW(float u, float v)
    {
        return new Point3f((u - resX * 0.5f) * PitchX, (resY * 0.5f - v) * PitchY, 0f);
    }

    /// Marker id -> its place in the grid. Corners: 0 top left, 1 top right, 2 bottom right, 3 bottom left; 4+ the other cells.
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

    /// Returns the pixel position (x, y) of the marker's top left corner, y down.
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

    /// The 4 corners of a marker in W, in ArUco order: top left, top right, bottom right, bottom left.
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

    /// Screen (window) corners in W: top left, top right, bottom right, bottom left.
    public Point3f[] ScreenCornersW()
    {
        float w = widthMm * 0.5f, h = heightMm * 0.5f;
        return new[]
        {
            new Point3f(-w,  h, 0), new Point3f( w,  h, 0),
            new Point3f( w, -h, 0), new Point3f(-w, -h, 0),
        };
    }

    /// Not pure white: avoids glare in the camera that would shift the marker edges.
    public static readonly Color White = new Color(0.8f, 0.8f, 0.8f);

    /// Marker texture of 6x6 cells (enlarged sharply with the Point filter).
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
            // in a Unity texture y=0 is the bottom row -> flip image row r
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
