// CSE462 - Steps 3 + 4: Monitor detection, pose (PnP) and eye position.
// On a background thread: camera frame -> ArUco detection -> solvePnP (IPPE) -> e = -R^T t (W, mm).
// Main thread: puts the camera image (with debug drawings) on VideoView and prints the values.
// R key: start/stop recording the raw and filtered eye position to CSV (for the jitter measurement).
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using OpenCvSharp;
using OpenCvSharp.Aruco;
using UnityEngine;

[RequireComponent(typeof(WindowModel), typeof(MarkerOverlay))]
public class MonitorTracker : MonoBehaviour
{
    [Header("Camera")]
    [Tooltip("Virtual camera index of the phone app (Iriun/DroidCam). If it does not work, try 0, 1, 2.")]
    public int cameraIndex = 1;
    public int requestWidth = 1280;
    public int requestHeight = 720;
    public bool useDirectShow = true;

    [Header("Status (read only)")]
    public bool poseValid;
    public Vector3 eyeW;               // eye (camera centre) in W, mm
    public float reprojErrorPx;        // mean reprojection error of the marker corners
    public int markersFound;
    public float trackerFps;

    [Tooltip("Draw the marker and screen outlines on the camera image (D key)")]
    public volatile bool drawDebug = false;

    /// Pose of one frame. R, t: W -> camera. eye: the eye in W, mm.
    public struct Pose
    {
        public bool valid;
        public double[,] R;
        public double[] t;
        public Vector3 eye;
        public long ticks;       // when the frame was captured
        public int points;       // number of points used in PnP
        public bool flow;        // found with optical flow instead of markers
        public float err;        // reprojection error (px)
        public float cornerErr;  // screen corner check (px), -1 if not measured
        public bool latencySeen; // the latency marker was seen in this frame
    }

    // For the other scripts
    public double[] Rvec { get; private set; } = new double[3];
    public double[] Tvec { get; private set; } = new double[3];
    public Point2f[] ScreenCornersImg { get; private set; } = new Point2f[4]; // top left, top right, bottom right, bottom left
    public CameraCalibData Calib { get; private set; }
    public Texture2D CameraTexture { get; private set; }
    public long FrameTimestampTicks { get; private set; }  // for the latency measurement

    WindowModel win;
    MarkerOverlay overlay;
    Thread worker;
    volatile bool running;
    readonly object lockObj = new object();

    // data shared from the thread to the main thread
    byte[] frameBuffer;
    int frameW, frameH;
    bool newFrame;
    Point3f[][] markerCornersW;
    Point3f[] screenCornersW;

    Pose pose, earlyPose;
    bool earlyPending;
    volatile bool recording;
    [NonSerialized] public volatile bool fishTank;
    LatencyMeter meter;
    WindowRenderer view;
    float latencyMs;

    // CSV recording
    StreamWriter csv;

    void Start()
    {
        win = GetComponent<WindowModel>();
        overlay = GetComponent<MarkerOverlay>();
        view = GetComponent<WindowRenderer>();
        if (view == null) view = gameObject.AddComponent<WindowRenderer>();
        meter = GetComponent<LatencyMeter>();
        if (meter == null) meter = gameObject.AddComponent<LatencyMeter>();
        Calib = CameraCalibData.Load();
        if (Calib == null) { enabled = false; return; }

        markerCornersW = new Point3f[WindowModel.TrackedIds][];
        for (int i = 0; i < WindowModel.TrackedIds; i++) markerCornersW[i] = win.MarkerCornersW(i);
        screenCornersW = win.ScreenCornersW();

        running = true;
        worker = new Thread(TrackLoop) { IsBackground = true, Name = "MonitorTracker" };
        worker.Start();
    }

    // Measured (18 markers, fast motion): with 1 marker the eye is off by 8-14 cm, with 2 markers by 4-6 cm;
    // optical flow is off by ~1 cm on the same frames. So the points of at least 3 markers are required.
    const int MinPoints = 12;
    const int MaxFlowFrames = 15;     // flow error accumulates; go on without markers for at most ~0.5 s

    /// Tracks points from the previous frame into this one; drops those that do not return to the same place when tracked back.
    static void TrackFlow(Mat prev, Mat cur, List<Point3f> pObj, List<Point2f> pImg,
                          List<Point3f> outObj, List<Point2f> outImg)
    {
        outObj.Clear(); outImg.Clear();
        var a = pImg.ToArray();
        var b = new Point2f[a.Length];
        var back = new Point2f[a.Length];
        var size = new Size(31, 31);
        Cv2.CalcOpticalFlowPyrLK(prev, cur, a, ref b, out byte[] s1, out _, size, 4);
        Cv2.CalcOpticalFlowPyrLK(cur, prev, b, ref back, out byte[] s2, out _, size, 4);
        for (int i = 0; i < a.Length; i++)
        {
            if (s1[i] == 0 || s2[i] == 0) continue;
            double dx = back[i].X - a[i].X, dy = back[i].Y - a[i].Y;
            if (dx * dx + dy * dy > 1) continue;
            outObj.Add(pObj[i]); outImg.Add(b[i]);
        }
    }

    /// Geometric consistency check: the pose is found WITHOUT the corner marker, then that marker's point
    /// nearest to the screen corner (~1 cm from the edge) is projected and compared with where it is in the image.
    float HoldOutCornerError(Point2f[][] corners, int[] best, int first, double[,] K, double[] dist, double[] rv, double[] tv)
    {
        double sum = 0; int n = 0;
        var o = new List<Point3f>(); var m = new List<Point2f>();
        for (int c = 0; c < 4; c++)
        {
            int id = first + c;
            if (best[id] == 0) continue;
            o.Clear(); m.Clear();
            for (int k = 0; k < best.Length; k++)
                if (k != id && best[k] != 0) { o.AddRange(markerCornersW[k]); m.AddRange(corners[best[k] - 1]); }
            if (o.Count < MinPoints) continue;
            var r = (double[])rv.Clone(); var t = (double[])tv.Clone();
            Cv2.SolvePnP(o, m, K, dist, ref r, ref t, true, SolvePnPFlags.Iterative);
            Cv2.ProjectPoints(new[] { markerCornersW[id][c] }, r, t, K, dist, out Point2f[] p, out _);
            Point2f d = corners[best[id] - 1][c];
            sum += Math.Sqrt((p[0].X - d.X) * (p[0].X - d.X) + (p[0].Y - d.Y) * (p[0].Y - d.Y)); n++;
        }
        return n > 0 ? (float)(sum / n) : -1;
    }

    static double QuadArea(Point2f[] c)
    {
        double a = 0;
        for (int i = 0; i < c.Length; i++)
        {
            var p = c[i]; var q = c[(i + 1) % c.Length];
            a += p.X * q.Y - q.X * p.Y;
        }
        return Math.Abs(a) * 0.5;
    }

    void TrackLoop()
    {
        var api = useDirectShow ? VideoCaptureAPIs.DSHOW : VideoCaptureAPIs.ANY;
        using var cap = new VideoCapture(cameraIndex, api);
        if (!cap.IsOpened()) { Debug.LogError($"[Tracker] Could not open camera {cameraIndex}."); return; }
        cap.Set(VideoCaptureProperties.FrameWidth, requestWidth);
        cap.Set(VideoCaptureProperties.FrameHeight, requestHeight);
        cap.Set(VideoCaptureProperties.AutoFocus, 0);

        var dict = CvAruco.GetPredefinedDictionary(PredefinedDictionaryName.Dict4X4_50);
        var prm = new DetectorParameters();   // in older versions: DetectorParameters.Create()
        prm.CornerRefinementMethod = CornerRefineMethod.Subpix;

        using var frame = new Mat();
        using var gray = new Mat();
        using var rgba = new Mat();
        CameraCalibData calib = null;
        double[,] K = null;
        double[] dist = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int fpsCount = 0;
        double[] rvec = new double[3], tvec = new double[3];

        var obj = new List<Point3f>(16);
        var img = new List<Point2f>(16);

        // optical flow fallback
        using var prevGray = new Mat();
        var prevObj = new List<Point3f>();
        var prevImg = new List<Point2f>();
        var flowObj = new List<Point3f>();
        var flowImg = new List<Point2f>();
        int flowFrames = 0;

        while (running)
        {
            if (!cap.Read(frame) || frame.Empty()) { Thread.Sleep(1); continue; }
            long stamp = DateTime.UtcNow.Ticks;

            if (calib == null || calib.image_width != frame.Width || calib.image_height != frame.Height)
            {
                calib = Calib.ScaledTo(frame.Width, frame.Height);
                K = calib.K;
                dist = calib.dist;
                Debug.Log($"[Tracker] Camera frame {frame.Width}x{frame.Height}");
            }

            Cv2.CvtColor(frame, gray, ColorConversionCodes.BGR2GRAY);
            CvAruco.DetectMarkers(gray, dict, out Point2f[][] corners, out int[] ids, prm, out _);

            obj.Clear(); img.Clear();
            int found = 0;
            bool latSeen = false;
            int[] best = null;
            if (ids != null)
            {
                // If the camera image is also visible on the tracked screen, small copies of the same ID
                // appear. The real marker is always larger than its copy: keep the largest one per ID.
                best = new int[markerCornersW.Length];
                var bestArea = new double[markerCornersW.Length];
                for (int i = 0; i < ids.Length; i++)
                {
                    int id = ids[i];
                    if (id == WindowModel.LatencyId) latSeen = true;
                    if (id < 0 || id >= best.Length) continue;
                    double area = QuadArea(corners[i]);
                    if (area > bestArea[id]) { bestArea[id] = area; best[id] = i + 1; }
                }
                for (int id = 0; id < best.Length; id++)
                {
                    int i = best[id] - 1;
                    if (i < 0) continue;
                    found++;
                    obj.AddRange(markerCornersW[id]);
                    img.AddRange(corners[i]);
                }
            }

            // Fallback: if the markers are lost (motion blur), track the points of the previous frame with optical flow.
            bool flow = false;
            if (found < 4 && prevImg.Count >= MinPoints && flowFrames < MaxFlowFrames)
            {
                TrackFlow(prevGray, gray, prevObj, prevImg, flowObj, flowImg);
                if (flowImg.Count > img.Count)
                {
                    obj.Clear(); obj.AddRange(flowObj);
                    img.Clear(); img.AddRange(flowImg);
                    flow = true;
                }
            }

            bool valid = false;
            float err = 0;
            Vector3 eye = Vector3.zero;
            double[,] Rm = null;
            Point2f[] scrImg = null;

            if (img.Count >= 4)
            {
                // IPPE = 6 (for a planar target). Distortion is applied to the corners inside PnP
                // (the whole image is not undistorted).
                Cv2.SolvePnP(obj, img, K, dist, ref rvec, ref tvec, false, (SolvePnPFlags)6);
                // IPPE alone can be off by ~2-3 cm when viewed straight on (seen in simulation).
                // Refine it with Levenberg-Marquardt, starting from the IPPE result -> <2 mm.
                Cv2.SolvePnP(obj, img, K, dist, ref rvec, ref tvec, true, SolvePnPFlags.Iterative);

                Cv2.Rodrigues(rvec, out double[,] R, out _);
                Rm = R;
                // e = -R^T t : position of the camera centre in W
                double ex = -(R[0, 0] * tvec[0] + R[1, 0] * tvec[1] + R[2, 0] * tvec[2]);
                double ey = -(R[0, 1] * tvec[0] + R[1, 1] * tvec[1] + R[2, 1] * tvec[2]);
                double ez = -(R[0, 2] * tvec[0] + R[1, 2] * tvec[1] + R[2, 2] * tvec[2]);
                eye = new Vector3((float)ex, (float)ey, (float)ez);

                // Two-fold PnP ambiguity: the eye must be IN FRONT of the screen (e_z > 0)
                valid = ez > 0;

                Cv2.ProjectPoints(obj, rvec, tvec, K, dist, out Point2f[] proj, out _);
                double sum = 0;
                for (int i = 0; i < proj.Length; i++)
                {
                    double dx = proj[i].X - img[i].X, dy = proj[i].Y - img[i].Y;
                    sum += Math.Sqrt(dx * dx + dy * dy);
                }
                err = (float)(sum / proj.Length);
                if (img.Count < MinPoints) valid = false;
                if (err > (flow ? 3f : 6f)) valid = false;     // inconsistent pose: do not use it at all

                Cv2.ProjectPoints(screenCornersW, rvec, tvec, K, dist, out scrImg, out _);
            }

            float cornerErr = -1;
            if (recording && valid && !flow && best != null)
                cornerErr = HoldOutCornerError(corners, best, fishTank ? WindowModel.TagFirst : 0, K, dist, rvec, tvec);

            // In fish-tank mode the pose is published at once, before the image conversion (saves a few ms).
            if (fishTank && valid)
                lock (lockObj)
                {
                    earlyPose = new Pose { valid = true, R = Rm, t = (double[])tvec.Clone(), eye = eye, ticks = stamp,
                                           points = img.Count, flow = flow, err = err, cornerErr = cornerErr };
                    earlyPending = true;
                }

            // Points to track in the next frame
            flowFrames = flow ? flowFrames + 1 : 0;
            prevObj.Clear(); prevImg.Clear();
            if (valid) { prevObj.AddRange(obj); prevImg.AddRange(img); }
            gray.CopyTo(prevGray);

            // ---- debug drawing ----
            bool dbg = drawDebug;
            if (dbg && ids != null && ids.Length > 0) CvAruco.DrawDetectedMarkers(frame, corners, ids);
            if (dbg && valid && scrImg != null)
            {
                for (int i = 0; i < 4; i++)
                    {
                    var a = scrImg[i]; var b = scrImg[(i + 1) % 4];
                    Cv2.Line(frame, new Point((int)a.X, (int)a.Y), new Point((int)b.X, (int)b.Y), new Scalar(0, 255, 255), 2);
                }
            }
            string txt = valid
                ? $"eye W = ({eye.x:F0}, {eye.y:F0}, {eye.z:F0}) mm  |e|={eye.magnitude:F0}  err={err:F2}px"
                : (found > 0 ? "POSE INVALID (e_z<0)" : "NO MARKERS");
            if (dbg) Cv2.PutText(frame, txt, new Point(15, 35), HersheyFonts.HersheySimplex, 0.8,
                        valid ? new Scalar(0, 255, 0) : new Scalar(0, 0, 255), 2);

            // RGBA + vertical flip for the Unity texture
            Cv2.CvtColor(frame, rgba, ColorConversionCodes.BGR2RGBA);
            Cv2.Flip(rgba, rgba, FlipMode.X);
            int len = rgba.Width * rgba.Height * 4;

            lock (lockObj)
            {
                if (frameBuffer == null || frameBuffer.Length != len) frameBuffer = new byte[len];
                Marshal.Copy(rgba.Data, frameBuffer, 0, len);
                frameW = rgba.Width; frameH = rgba.Height;
                newFrame = true;

                markersFound = found;
                poseValid = valid;
                pose = new Pose { valid = valid, R = Rm, t = (double[])tvec.Clone(), eye = eye, ticks = stamp,
                                  points = img.Count, flow = flow, err = err,
                                  cornerErr = cornerErr, latencySeen = latSeen };
                if (valid)
                {
                    eyeW = eye;
                    reprojErrorPx = err;
                    Rvec = (double[])rvec.Clone();
                    Tvec = (double[])tvec.Clone();
                    ScreenCornersImg = scrImg;
                    FrameTimestampTicks = stamp;
                }
            }

            fpsCount++;
            if (sw.ElapsedMilliseconds >= 1000)
            {
                trackerFps = fpsCount * 1000f / sw.ElapsedMilliseconds;
                fpsCount = 0; sw.Restart();
            }
        }
    }

    void Update()
    {
        if (fishTank)
        {
            Pose q = default;
            bool has;
            lock (lockObj) { has = earlyPending; if (has) { q = earlyPose; earlyPending = false; } }
            if (has) view.OnPose(q);
        }

        Pose p;
        float err;
        lock (lockObj)
        {
            if (!newFrame) return;
            if (CameraTexture == null || CameraTexture.width != frameW || CameraTexture.height != frameH)
                CameraTexture = new Texture2D(frameW, frameH, TextureFormat.RGBA32, false);
            CameraTexture.LoadRawTextureData(frameBuffer);
            newFrame = false;
            p = pose;                 // the frame and its pose are taken together, so both always belong to the same moment
            err = reprojErrorPx;
        }
        CameraTexture.Apply(false);
        meter.OnFrame(p.latencySeen);
        view.OnFrame(CameraTexture, p, Calib);
        latencyMs = Mathf.Lerp(latencyMs, (DateTime.UtcNow.Ticks - p.ticks) / 1e4f, 0.1f);

        if (csv != null && p.valid)
        {
            Vector3 f = view.EyeFiltered;
            csv.WriteLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0:F4},{1:F3},{2:F3},{3:F3},{4:F3},{5:F3},{6:F3},{7:F3},{8:F2},{9},{10},{11:F3},{12}",
                p.ticks / 1e7 % 86400, p.eye.x, p.eye.y, p.eye.z, f.x, f.y, f.z, err, latencyMs, p.points, p.flow ? 1 : 0,
                p.cornerErr, fishTank ? 1 : 0));
        }
    }

    /// Measurements/ in the project folder (exe: two levels up from Builds/ScreenAsWindow_Data)
    public static string MeasurementDir()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, Application.isEditor ? ".." : "../..", "Measurements"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    void ToggleRecording()
    {
        if (csv == null)
        {
            string path = Path.Combine(MeasurementDir(), $"eye_log_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
            csv = new StreamWriter(path);
            csv.WriteLine("t,ex,ey,ez,fx,fy,fz,reproj_px,process_ms,points,flow,corner_err_px,fishtank");
            recording = true;
            Debug.Log($"[Tracker] Recording started: {path}");
        }
        else
        {
            csv.Close(); csv = null; recording = false;
            Debug.Log("[Tracker] Recording stopped.");
        }
    }

    void OnGUI()
    {
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.R) ToggleRecording();
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.L) meter.Begin();
        // In fish-tank mode the text shows only with D, while recording or while measuring, so it does not cover the view.
        if (fishTank && !drawDebug && csv == null && !meter.Running && Time.time > view.HintUntil) return;

        // One line: it fits in the empty strip between the marker rows and does not cover the markers.
        var style = new GUIStyle(GUI.skin.label) { fontSize = 18 };
        bool paper = win.MarkerCount > 4 && !fishTank;
        style.normal.textColor = poseValid ? (paper ? new Color(0f, 0.35f, 0f) : Color.green) : Color.red;
        string pos = poseValid ? $"eye = ({eyeW.x:F0}, {eyeW.y:F0}, {eyeW.z:F0}) mm   reproj {reprojErrorPx:F2} px" : "no pose";
        int total = fishTank ? WindowModel.TagCount : win.MarkerCount;
        GUI.Label(new UnityEngine.Rect(400, paper ? 347 : 240, 1300, 28),
            $"marker {markersFound}/{total}   {trackerFps:F0} fps   {pos}   proc {latencyMs:F0} ms   filter {(view.useFilter ? "on" : "off")}" +
            (fishTank ? $"   lead {view.leadMs:F0} ms" : "") + (csv != null ? "   ● REC" : ""), style);
        if (meter.Result != "")
            GUI.Label(new UnityEngine.Rect(400, paper ? 707 : 268, 1300, 28), meter.Result, style);
    }

    void OnDestroy()
    {
        running = false;
        worker?.Join(500);
        csv?.Close();
    }
}
