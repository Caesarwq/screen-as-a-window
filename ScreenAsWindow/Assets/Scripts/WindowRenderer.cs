// CSE462 - Adim 5 + 6: off-axis render ve birlestirme.
// Her yeni kamera karesinde: goz -> Kalman -> asimetrik frustum ile render -> 4 koseden homografi ile kareye warp.
// Tuslar: 1 = tunel testi, 2 = sanal dunya, T = fish-tank modu, yukari/asagi ok = fish-tank ongorusu, L = gecikme olc, C = birlestirme ac/kapa, F = filtre ac/kapa, D = marker cizimleri ac/kapa, R = CSV kaydi.
using UnityEngine;

public class WindowRenderer : MonoBehaviour
{
    [Header("Kalman filtresi")]
    [Tooltip("Beklenen el ivmesi (mm/s^2). Buyuk = daha hizli tepki, daha az yumusatma")]
    public float accelStd = 600f;
    [Tooltip("Goz olcumunun gurultusu (mm)")]
    public float measStd = 3f;

    public bool composite = true;
    public bool useFilter = true;
    [Tooltip("Pencere kenarindaki yumusak gecis (kamera pikseli)")]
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
    [Tooltip("1 = kalibrasyon tuneli, 2 = kiyamet sonrasi sehir")]
    public int scene = 2;
    long lastTicks;
    [Header("Fish-tank modu (T)")]
    [Tooltip("Goz bu kadar ileriye ongorulur (ms): kamera + ekran gecikmesini kapatir. L tusu olcup ayarlar.")]
    public float leadMs = 170;
    [Tooltip("Ongorunun ne kadarina guvenilir. 1'in altinda: yon degisiminde daha az savrulur (kayitlardan secildi)")]
    public float predictGain = 0.8f;
    public float HintUntil { get; private set; }
    const float MaxPredict = 0.25f;      // poz gelmezse en fazla bu kadar ileri git (sn)
    Vector3 velocity;
    float lastTankRender;
    LatencyMeter meter;
    float usedMedian;

    int lostFrames = 999;
    const int HoldFrames = 6;      // poz yoksa son pencereyi bu kadar kare tut (~0.2 sn)

    void Start()
    {
        win = GetComponent<WindowModel>();
        tracker = GetComponent<MonitorTracker>();
        QualitySettings.maxQueuedFrames = 1;      // ekran karti kuyrugunda bekleyen kare = gecikme
        kf = new KalmanAxis[3];
        for (int i = 0; i < 3; i++) kf[i] = new KalmanAxis(accelStd, measStd);

        var lit = new Material(Resources.Load<Shader>("VirtualLit"));
        compMat = new Material(Resources.Load<Shader>("WindowComposite"));
        tunnel = WorldMesh.CalibrationScene(win.widthMm, win.heightMm, lit);
        BuildCity(lit.shader);

        // Sahnedeki varsayilan kamera marker ekranini cizer; sanal dunyayi gormesi gereksiz.
        if (Camera.main != null) Camera.main.cullingMask = 0;

        windowRT = new RenderTexture(win.resX, win.resY, 24)
        {
            antiAliasing = 4, useMipMap = true, autoGenerateMips = true,
            filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
        };
        cam = new GameObject("EyeCamera").AddComponent<Camera>();
        cam.enabled = false;                      // yalniz yeni kare gelince elle render edilir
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
        // Fish-tank'te gecikme hatasi en cok uzak nesnelerde gorunur; daha yogun pus onlari yumusatir.
        cityMat.SetVector("_Fog", tracker.fishTank ? new Vector4(350, 2300, 0.7f, 1) : new Vector4(450, 4550, 0.8f, 1));
        // Normalde gokyuzune pus uygulanmaz; yogun pusta o da ayni renge doner.
        skyMat.SetVector("_Fog", tracker.fishTank ? new Vector4(0, 1, 1, 0) : new Vector4(1e6f, 1, 1, 0));
        sky.transform.position = WorldMesh.ToUnity(e.x, e.y, e.z);
        float f = 0.85f + 0.15f * Mathf.Sin(t * 11) * Mathf.Sin(t * 7.3f);
        Vector3 a = WorldMesh.ToUnity(128, g + 50, -205), b = WorldMesh.ToUnity(-195, g + 50, -470);
        cityMat.SetVector("_FireA", new Vector4(a.x, a.y, a.z, 1.5f * f));
        cityMat.SetVector("_FireB", new Vector4(b.x, b.y, b.z, 1.5f * f));
    }

    /// MonitorTracker ana thread'de, her yeni karede cagirir.
    public void OnFrame(Texture2D cameraTex, MonitorTracker.Pose pose, CameraCalibData calib)
    {
        if (cam == null) return;                  // Start henuz calismadi
        if (map == null) BuildUndistortMap(calib, cameraTex.width, cameraTex.height);

        lostFrames = pose.valid ? 0 : lostFrames + 1;
        if (pose.valid)
        {
            OnPose(pose);
            if (!tracker.fishTank)       // fish-tank'te render Update'te, ekran hizinda yapilir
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

    /// Ayni karenin pozu iki kez gelebilir (fish-tank'te once erken yayinla); ikincisi atlanir.
    public void OnPose(MonitorTracker.Pose p)
    {
        if (p.ticks != lastTicks) UpdateEye(p);
    }

    void UpdateEye(MonitorTracker.Pose p)
    {
        double dt = (p.ticks - lastTicks) / 1e7;
        lastTicks = p.ticks;
        // Takip uzun sure koptuysa eski hizla devam etme, yeni olcumden basla.
        if (dt <= 0 || dt > 0.3) { foreach (var k in kf) k.Reset(); dt = 1.0 / 30; }
        // Az nokta ya da yuksek hata = guvenilmez olcum: filtre ona daha az inanir.
        // (hiz, fish-tank ongorusu icin)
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

    /// Kamera karesi gozun GECMISTEKI yerini verir; ekranda gorunecegi ana gore ileri tasi.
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
    // leadMs karenin islenip ana thread'e gelmesini de icerir; o kisim zaten saatle sayiliyor.
    const float ProcessSec = 0.016f;

    void RenderWindow(Vector3 e)
    {
        // Yakin duzlem goze yakin: ekrandan disari tasan nesneler (z > 0) da gorunur.
        double[,] m = WindowMath.OffAxis(win.widthMm, win.heightMm, e.x, e.y, e.z, 0.1 * e.z, FarMm);
        var P = new Matrix4x4();
        for (int r = 0; r < 4; r++)
        for (int c = 0; c < 4; c++) P[r, c] = (float)m[r, c];

        cam.transform.position = WorldMesh.ToUnity(e.x, e.y, e.z);
        cam.transform.rotation = Quaternion.identity;   // bakis yonu her zaman ekrana dik
        cam.nearClipPlane = 0.1f * e.z;
        cam.farClipPlane = FarMm;
        cam.projectionMatrix = P;
        cam.Render();
    }

    /// Ekranin 4 kosesi (distorsiyonsuz kamera koordinati) -> pencere dokusu uv'si.
    /// Bu karenin kendi pozundan hesaplanir; filtre gecikmesi pencere kenarini kaydirmaz.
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

    /// Her kamera pikseli icin distorsiyonsuz koordinat; bir kez hesaplanir.
    void BuildUndistortMap(CameraCalibData calib, int w, int h)
    {
        var k = calib.ScaledTo(w, h);
        var data = new float[w * h * 2];
        for (int row = 0; row < h; row++)
        for (int x = 0; x < w; x++)
        {
            int y = h - 1 - row;                   // Unity dokusunda 0. satir en alttadir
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
