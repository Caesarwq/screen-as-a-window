// CSE462 - Loads the result of step 1 (camera_calib.json) into Unity.
// The file belongs at Assets/StreamingAssets/camera_calib.json.
using System.IO;
using UnityEngine;

[System.Serializable]
public class CameraCalibData
{
    public int image_width;
    public int image_height;
    public double fx, fy, cx, cy;
    public double[] dist;     // k1, k2, p1, p2, k3
    public double rms_px;

    public double[,] K => new double[,] { { fx, 0, cx }, { 0, fy, cy }, { 0, 0, 1 } };

    /// Scales K if the camera opened at another resolution with the same aspect ratio.
    public CameraCalibData ScaledTo(int w, int h)
    {
        if (w == image_width && h == image_height) return this;
        double sx = (double)w / image_width, sy = (double)h / image_height;
        if (System.Math.Abs(sx - sy) > 1e-3)
            Debug.LogError($"[Calib] Aspect ratio differs! Calibration {image_width}x{image_height}, camera {w}x{h}. Calibrate again at the same resolution.");
        else
            Debug.LogWarning($"[Calib] K scaled from {image_width}x{image_height} to {w}x{h}. Calibrating at the same resolution is better.");
        return new CameraCalibData
        {
            image_width = w, image_height = h,
            fx = fx * sx, fy = fy * sy, cx = cx * sx, cy = cy * sy,
            dist = dist, rms_px = rms_px
        };
    }

    public static CameraCalibData Load(string fileName = "camera_calib.json")
    {
        string path = Path.Combine(Application.streamingAssetsPath, fileName);
        if (!File.Exists(path))
        {
            Debug.LogError($"[Calib] Not found: {path}");
            return null;
        }
        var d = JsonUtility.FromJson<CameraCalibData>(File.ReadAllText(path));
        Debug.Log($"[Calib] {d.image_width}x{d.image_height} fx={d.fx:F1} fy={d.fy:F1} cx={d.cx:F1} cy={d.cy:F1} RMS={d.rms_px:F3}px");
        return d;
    }
}
