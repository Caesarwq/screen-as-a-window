// CSE462 - Step 2: Shows ArUco markers at the 4 screen corners and the camera image in the middle.
// Add it to an empty GameObject together with WindowModel. It builds the Canvas itself.
// IMPORTANT: the marker positions in mm are right only if the app runs FULL SCREEN at 1920x1080
// -> test with Build & Run (the Editor Game window does not map to physical pixels).
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(WindowModel))]
public class MarkerOverlay : MonoBehaviour
{
    [Tooltip("Image area in the middle (camera / composited output). x,y top left pixel; width, height")]
    public RectInt videoRectPx = new RectInt(360, 202, 1200, 675);

    [Tooltip("If a second display is connected, show the camera image there (the markers stay on the main screen)")]
    public bool useSecondDisplay = true;

    public RawImage VideoView { get; private set; }
    WindowModel win;
    GameObject tankGroup, latencyBox;
    RawImage tankView;

    void Awake()
    {
        win = GetComponent<WindowModel>();
        Screen.SetResolution(win.resX, win.resY, FullScreenMode.FullScreenWindow);
        BuildCanvas();
    }

    const int Rim = 14;      // strip left dark at the very edge of the screen (pixels)

    /// Bonus mode: the window image is on this screen itself, with small tracking tags on top.
    public void SetFishTank(bool on, Texture view)
    {
        tankView.texture = view;
        tankGroup.SetActive(on);
    }

    public void ShowLatencyMarker(bool on) { latencyBox.SetActive(on); }

    static Transform Group(Transform parent, string name)
    {
        var rt = new GameObject(name).AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        return rt;
    }

    void AddMarker(Transform parent, int id, int x, int y, int side, int quiet)
    {
        AddRect(parent, $"Quiet{id}", x - quiet, y - quiet, side + 2 * quiet, side + 2 * quiet, null, WindowModel.White);
        AddRect(parent, $"Marker{id}", x, y, side, side, WindowModel.MakeMarkerTexture(id), Color.white);
    }

    void BuildCanvas()
    {
        var canvasGo = new GameObject("MarkerCanvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;

        // Dark background: the outermost strip shows, so no white leaks in at the window edge.
        AddRect(canvasGo.transform, "Background", 0, 0, win.resX, win.resY, null, new Color(0.03f, 0.03f, 0.03f));

        if (useSecondDisplay && Display.displays.Length > 1)
        {
            // The markers get the whole screen: tracking goes on even if some of them are out of view.
            AddRect(canvasGo.transform, "MarkerPaper", Rim, Rim, win.resX - 2 * Rim, win.resY - 2 * Rim, null, WindowModel.White);
            // Camera image on the second display, keeping its 16:9 ratio
            Display.displays[1].Activate();
            var outGo = new GameObject("OutputCanvas");
            var outCanvas = outGo.AddComponent<Canvas>();
            outCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            outCanvas.targetDisplay = 1;
            var bg = new GameObject("OutputBackground").AddComponent<RawImage>();
            bg.transform.SetParent(outGo.transform, false);
            bg.color = Color.black;
            bg.rectTransform.anchorMin = Vector2.zero;
            bg.rectTransform.anchorMax = Vector2.one;
            bg.rectTransform.offsetMin = bg.rectTransform.offsetMax = Vector2.zero;
            var viewGo = new GameObject("VideoView");
            viewGo.transform.SetParent(outGo.transform, false);
            VideoView = viewGo.AddComponent<RawImage>();
            var fit = viewGo.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
        }
        else
        {
            // Single display: image in the middle, markers only at the corners
            win.MarkerCount = 4;
            VideoView = AddRect(canvasGo.transform, "VideoView", videoRectPx.x, videoRectPx.y,
                                videoRectPx.width, videoRectPx.height, null, Color.white);
        }

        for (int id = 0; id < win.MarkerCount; id++)
        {
            var p = win.MarkerTopLeftPx(id);
            AddMarker(canvasGo.transform, id, p.x, p.y, win.MarkerSidePx, win.QuietPx);
        }

        // Fish-tank layer (T key)
        var tank = Group(canvasGo.transform, "FishTank");
        tankView = AddRect(tank, "WindowView", 0, 0, win.resX, win.resY, null, Color.white);
        for (int id = WindowModel.TagFirst; id < WindowModel.TrackedIds; id++)
        {
            var p = win.MarkerTopLeftPx(id);
            AddMarker(tank, id, p.x, p.y, win.SidePx(id), WindowModel.TagQuietPx);
        }
        tankGroup = tank.gameObject;
        tankGroup.SetActive(false);

        // Blinking marker for the latency measurement, in the middle of the screen
        var lat = Group(canvasGo.transform, "Latency");
        AddMarker(lat, WindowModel.LatencyId, win.resX / 2 - 120, win.resY / 2 - 120, 240, 40);
        latencyBox = lat.gameObject;
        latencyBox.SetActive(false);
    }

    // Places a RawImage by pixel coordinates (origin top left, y down)
    static RawImage AddRect(Transform parent, string name, int x, int y, int w, int h, Texture tex, Color col)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<RawImage>();
        img.texture = tex;
        img.color = col;
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0, 1);   // top left
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return img;
    }

    void Update()
    {
        if (Screen.width != win.resX || Screen.height != win.resY)
        {
            if (Time.frameCount % 120 == 0)
                Debug.LogWarning($"[MarkerOverlay] Screen is {Screen.width}x{Screen.height}, expected {win.resX}x{win.resY}. Marker positions in mm will be WRONG (run full screen with Build & Run).");
        }
    }

    // Keys are read through IMGUI events: works with either the old or the new Input System setting.
    void OnGUI()
    {
        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) Application.Quit();
    }
}
