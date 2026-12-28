// CSE462 - Steps 5 + 6: off-axis rendering and compositing.
// On every new camera frame: eye -> Kalman -> render with an asymmetric frustum -> warp into the frame with the 4-corner homography.
// Keys: 1 = tunnel test, 2 = virtual world, T = fish-tank mode, up/down arrow = fish-tank prediction, L = measure latency, C = compositing on/off, F = filter on/off, D = marker drawings on/off, R = CSV recording.
using UnityEngine;

public class WindowRenderer : MonoBehaviour
{
    [Header("Kalman filter")]
    [Tooltip("Expected hand acceleration (mm/s^2). Larger = faster response, less smoothing")]
    public float accelStd = 600f;
    [Tooltip("Noise of the eye measurement (mm)")]
    public float measStd = 3f;

    public bool composite = true;
    public bool useFilter = true;
    [Tooltip("Soft transition at the window edge (camera pixels)")]
    public float featherPx = 1.5f;

    public Vector3 EyeFiltered { get; private set; }

    const float FarMm = 6000f;
    WindowModel win;
    MonitorTracker tracker;
    Camera cam;
    RenderTexture windowRT, outputRT;
    Texture2D map;
    Material compMat;
    KalmanAxis[] kf;
    GameObject tunnel, city, cityMoving, sky;
    WastelandWorld wasteland;
    Mesh movingMesh;
    Material cityMat, skyMat;
    [Tooltip("1 = calibration tunnel, 2 = post-apocalyptic city")]
    public int scene = 2;
    long lastTicks;
    [Header("Fish-tank mode (T)")]
    [Tooltip("The eye is predicted this far ahead (ms) to make up for camera + screen latency. The L key measures and sets it.")]
    public float leadMs = 170;
    [Tooltip("How much of the prediction is trusted. Below 1: less overshoot when the direction changes (chosen from recordings)")]
    public float predictGain = 0.8f;
    public float HintUntil { get; private set; }
    const float MaxPredict = 0.25f;      // if no pose arrives, predict at most this far ahead (s)
    Vector3 velocity;
    float lastTankRender;
    LatencyMeter meter;
    float usedMedian;

    int lostFrames = 999;
    const int HoldFrames = 6;      // without a pose, keep the last window for this many frames (~0.2 s)

    void Start()
    {
        win = GetComponent<WindowModel>();
        tracker = GetComponent<MonitorTracker>();
        QualitySettings.maxQueuedFrames = 1;      // a frame waiting in the GPU queue = latency
        kf = new KalmanAxis[3];
        for (int i = 0; i < 3; i++) kf[i] = new KalmanAxis(accelStd, measStd);

        var lit = new Material(Resources.Load<Shader>("VirtualLit"));
        compMat = new Material(Resources.Load<Shader>("WindowComposite"));
        tunnel = WorldMesh.CalibrationScene(win.widthMm, win.heightMm, lit);
        BuildCity(lit.shader);

        // The default scene camera draws the marker screen; it does not need to see the virtual world.
        if (Camera.main != null) Camera.main.cullingMask = 0;

        windowRT = new RenderTexture(win.resX, win.resY, 24)
        {
            antiAliasing = 4, useMipMap = true, autoGenerateMips = true,
            filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
        };
        cam = new GameObject("EyeCamera").AddComponent<Camera>();
        cam.enabled = false;                      // rendered by hand, only when a new frame arrives
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.05f, 0.09f);
        cam.targetTexture = windowRT;
    }

    void BuildCity(Shader shader)
    {
        float[] sun = WastelandWorld.Sun;
        Color h = WastelandWorld.Haze;
        cityMat = new Material(shader);
        cityMat.SetVector("_Sun", WorldMesh.ToUnity(sun[0], sun[1], sun[2]));
        cityMat.SetVector("_SunColor", new Vector4(1.35f, 1.04f, 0.70f, 0));
        cityMat.SetVector("_Ambient", new Vector4(0.66f, 0.61f, 0.59f, 0));
        cityMat.SetVector("_FogColor", new Vector4(h.r, h.g, h.b, 0));
        cityMat.SetVector("_Fog", new Vector4(450, 4550, 0.8f, 1));
        cityMat.SetFloat("_Ground", -win.heightMm / 2);

        wasteland = new WastelandWorld(win.heightMm);
        city = wasteland.BuildStatic().Build("Wasteland", cityMat);
        cityMoving = wasteland.Animate(0).Build("WastelandMoving", cityMat);
        movingMesh = cityMoving.GetComponent<MeshFilter>().sharedMesh;

        skyMat = new Material(shader);
        skyMat.SetVector("_FogColor", new Vector4(h.r, h.g, h.b, 0));
        sky = WastelandWorld.Sky().Build("Sky", skyMat);
    }

    void UpdateScene(Vector3 e)
    {
        bool on = scene == 2;
        tunnel.SetActive(!on); city.SetActive(on); cityMoving.SetActive(on); sky.SetActive(on);
        if (!on) return;
        float t = Time.time, g = -win.heightMm / 2;
        wasteland.Animate(t).Fill(movingMesh);
        // In fish-tank mode the latency error shows most on far objects; denser fog softens them.
        cityMat.SetVector("_Fog", tracker.fishTank ? new Vector4(350, 2300, 0.7f, 1) : new Vector4(450, 4550, 0.8f, 1));
        // Normally the sky gets no fog; in dense fog it takes the same colour.
        skyMat.SetVector("_Fog", tracker.fishTank ? new Vector4(0, 1, 1, 0) : new Vector4(1e6f, 1, 1, 0));
        sky.transform.position = WorldMesh.ToUnity(e.x, e.y, e.z);
        float f = 0.85f + 0.15f * Mathf.Sin(t * 11) * Mathf.Sin(t * 7.3f);
        Vector3 a = WorldMesh.ToUnity(128, g + 50, -205), b = WorldMesh.ToUnity(-195, g + 50, -470);
        cityMat.SetVector("_FireA", new Vector4(a.x, a.y, a.z, 1.5f * f));
        cityMat.SetVector("_FireB", new Vector4(b.x, b.y, b.z, 1.5f * f));
    }

    /// Called by MonitorTracker on the main thread, on every new frame.
    public void OnFrame(Texture2D cameraTex, MonitorTracker.Pose pose, CameraCalibData calib)
    {
        if (cam == null) return;                  // Start has not run yet
        if (map == null) BuildUndistortMap(calib, cameraTex.width, cameraTex.height);

        lostFrames = pose.valid ? 0 : lostFrames + 1;
        if (pose.valid)
        {
            OnPose(pose);
            if (!tracker.fishTank)       // in fish-tank mode rendering is done in Update, at the screen rate
            {
                Vector3 e = useFilter ? EyeFiltered : pose.eye;
                UpdateScene(e);
                RenderWindow(e);
            }
            compMat.SetMatrix("_H", ScreenHomography(pose));
        }
        compMat.SetFloat("_On", lostFrames <= HoldFrames && composite && !tracker.fishTank ? 1f : 0f);
        compMat.SetFloat("_Feather", featherPx);
        compMat.SetTexture("_WindowTex", windowRT);
        compMat.SetTexture("_MapTex", map);
        Graphics.Blit(cameraTex, outputRT, compMat);
        GetComponent<MarkerOverlay>().VideoView.texture = outputRT;
    }

    /// The pose of the same frame can arrive twice (published early in fish-tank mode); the second one is skipped.
    public void OnPose(MonitorTracker.Pose p)
    {
        if (p.ticks != lastTicks) UpdateEye(p);
    }

    void UpdateEye(MonitorTracker.Pose p)
    {
        double dt = (p.ticks - lastTicks) / 1e7;
        lastTicks = p.ticks;
        // After a long tracking loss, do not keep the old velocity; start from the new measurement.
        if (dt <= 0 || dt > 0.3) { foreach (var k in kf) k.Reset(); dt = 1.0 / 30; }
        // Few points or a high error = unreliable measurement: the filter trusts it less.
        // (velocity is for the fish-tank prediction)
        double noise = System.Math.Pow(System.Math.Max(1, 32.0 / p.points) * System.Math.Max(1, p.err), 1.5);
        EyeFiltered = new Vector3((float)kf[0].Update(p.eye.x, dt, noise), (float)kf[1].Update(p.eye.y, dt, noise),
                                  Mathf.Max(20f, (float)kf[2].Update(p.eye.z, dt, noise)));
        velocity = new Vector3((float)kf[0].Velocity, (float)kf[1].Velocity, (float)kf[2].Velocity);
    }

    void ToggleFishTank()
    {
        tracker.fishTank = !tracker.fishTank;
        if (tracker.fishTank) RenderTank();
        GetComponent<MarkerOverlay>().SetFishTank(tracker.fishTank, windowRT);
        HintUntil = Time.time + 3;
    }

    void Update()
    {
        if (meter == null) meter = GetComponent<LatencyMeter>();
        if (meter != null && meter.MedianMs > 0 && meter.MedianMs != usedMedian) leadMs = usedMedian = meter.MedianMs;
        if (!tracker.fishTank || Time.unscaledTime - lastTankRender < 1f / 75) return;
        RenderTank();
    }

    /// A camera frame gives where the eye WAS; move it forward to the moment it will be shown on the screen.
    void RenderTank()
    {
        lastTankRender = Time.unscaledTime;
        if (lastTicks == 0) return;
        float dt = (float)((System.DateTime.UtcNow.Ticks - lastTicks) / 1e7) + leadMs / 1000f - ProcessSec;
        Vector3 e = EyeFiltered + velocity * (predictGain * Mathf.Clamp(dt, 0, MaxPredict));
        e.z = Mathf.Max(60, e.z);
        UpdateScene(e);
        RenderWindow(e);
    }
    // leadMs also includes processing the frame and passing it to the main thread; the clock already counts that part.
    const float ProcessSec = 0.016f;

    void RenderWindow(Vector3 e)
    {
        // The near plane is close to the eye, so objects that come out of the screen (z > 0) are visible too.
        double[,] m = WindowMath.OffAxis(win.widthMm, win.heightMm, e.x, e.y, e.z, 0.1 * e.z, FarMm);
        var P = new Matrix4x4();
        for (int r = 0; r < 4; r++)
        for (int c = 0; c < 4; c++) P[r, c] = (float)m[r, c];

        cam.transform.position = WorldMesh.ToUnity(e.x, e.y, e.z);
        cam.transform.rotation = Quaternion.identity;   // the view direction is always perpendicular to the screen
        cam.nearClipPlane = 0.1f * e.z;
        cam.farClipPlane = FarMm;
        cam.projectionMatrix = P;
        cam.Render();
    }

    /// The 4 screen corners (undistorted camera coordinates) -> uv of the window texture.
    /// Computed from the pose of this very frame; filter lag does not shift the window edge.
    Matrix4x4 ScreenHomography(MonitorTracker.Pose p)
    {
        double w = win.widthMm / 2.0, h = win.heightMm / 2.0;
        double[,] W = { { -w, h }, { w, h }, { w, -h }, { -w, -h } };
        double[,] uv = { { 0, 1 }, { 1, 1 }, { 1, 0 }, { 0, 0 } };
        var n = new double[4, 2];
        for (int i = 0; i < 4; i++)
        {
            WindowMath.Normalized(p.R, p.t, W[i, 0], W[i, 1], 0, out double x, out double y);
            n[i, 0] = x; n[i, 1] = y;
        }
        double[,] H = WindowMath.Homography(n, uv);
        var m = Matrix4x4.identity;
        for (int r = 0; r < 3; r++)
        for (int c = 0; c < 3; c++) m[r, c] = (float)H[r, c];
        return m;
    }

    /// Undistorted coordinate for every camera pixel; computed once.
    void BuildUndistortMap(CameraCalibData calib, int w, int h)
    {
        var k = calib.ScaledTo(w, h);
        var data = new float[w * h * 2];
        for (int row = 0; row < h; row++)
        for (int x = 0; x < w; x++)
        {
            int y = h - 1 - row;                   // row 0 of a Unity texture is at the bottom
            WindowMath.Undistort(x, y, k.fx, k.fy, k.cx, k.cy, k.dist, out double nx, out double ny);
            int i = 2 * (row * w + x);
            data[i] = (float)nx; data[i + 1] = (float)ny;
        }
        map = new Texture2D(w, h, TextureFormat.RGFloat, false, true)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        map.SetPixelData(data, 0);
        map.Apply(false);
        outputRT = new RenderTexture(w, h, 0);
    }

    void OnGUI()
    {
        var e = Event.current;
        if (e.type != EventType.KeyDown) return;
        if (e.keyCode == KeyCode.Alpha1) scene = 1;
        if (e.keyCode == KeyCode.Alpha2) scene = 2;
        if (e.keyCode == KeyCode.T) ToggleFishTank();
        if (e.keyCode == KeyCode.UpArrow) { leadMs = Mathf.Min(300, leadMs + 10); HintUntil = Time.time + 2; }
        if (e.keyCode == KeyCode.DownArrow) { leadMs = Mathf.Max(0, leadMs - 10); HintUntil = Time.time + 2; }
        if (e.keyCode == KeyCode.C) composite = !composite;
        if (e.keyCode == KeyCode.F) useFilter = !useFilter;
        if (e.keyCode == KeyCode.D) tracker.drawDebug = !tracker.drawDebug;
    }
}
