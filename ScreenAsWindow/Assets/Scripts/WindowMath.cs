// CSE462 - The pure mathematics of the project (independent of Unity, tested separately).
using System;

public static class WindowMath
{
    /// Step 5: off-axis (asymmetric) projection matrix, OpenGL layout (the eye looks along -z).
    /// The screen lies in the z=0 plane of W, centred at the origin, w x h mm. Eye e = (ex, ey, ez), ez > 0.
    /// The pyramid from the eye through the screen edges is brought to the near plane (n) with similar triangles:
    ///   l = (-w/2 - ex) n/ez,  r = (w/2 - ex) n/ez,  b = (-h/2 - ey) n/ez,  t = (h/2 - ey) n/ez
    public static double[,] OffAxis(double w, double h, double ex, double ey, double ez, double n, double f)
    {
        double s = n / ez;
        double l = (-w / 2 - ex) * s, r = (w / 2 - ex) * s;
        double b = (-h / 2 - ey) * s, t = (h / 2 - ey) * s;
        return new[,]
        {
            { 2 * n / (r - l), 0, (r + l) / (r - l), 0 },
            { 0, 2 * n / (t - b), (t + b) / (t - b), 0 },
            { 0, 0, -(f + n) / (f - n), -2 * f * n / (f - n) },
            { 0, 0, -1, 0 },
        };
    }

    /// Step 6: homography from 4 point pairs (DLT, h33 = 1). src[i] = (x, y) -> dst[i] = (u, v).
    public static double[,] Homography(double[,] src, double[,] dst)
    {
        var a = new double[8, 9];
        for (int i = 0; i < 4; i++)
        {
            double x = src[i, 0], y = src[i, 1], u = dst[i, 0], v = dst[i, 1];
            double[] r1 = { x, y, 1, 0, 0, 0, -u * x, -u * y, u };
            double[] r2 = { 0, 0, 0, x, y, 1, -v * x, -v * y, v };
            for (int k = 0; k < 9; k++) { a[2 * i, k] = r1[k]; a[2 * i + 1, k] = r2[k]; }
        }
        for (int c = 0; c < 8; c++)
        {
            int p = c;
            for (int r = c + 1; r < 8; r++) if (Math.Abs(a[r, c]) > Math.Abs(a[p, c])) p = r;
            for (int k = 0; k < 9; k++) { double tmp = a[c, k]; a[c, k] = a[p, k]; a[p, k] = tmp; }
            for (int r = 0; r < 8; r++)
            {
                if (r == c) continue;
                double m = a[r, c] / a[c, c];
                for (int k = c; k < 9; k++) a[r, k] -= m * a[c, k];
            }
        }
        var h = new double[3, 3];
        for (int i = 0; i < 8; i++) h[i / 3, i % 3] = a[i, 8] / a[i, i];
        h[2, 2] = 1;

        // Keep the denominator positive inside the window (the shader uses it to reject what is behind the horizon).
        double cx = 0, cy = 0;
        for (int i = 0; i < 4; i++) { cx += src[i, 0] / 4; cy += src[i, 1] / 4; }
        if (h[2, 0] * cx + h[2, 1] * cy + h[2, 2] < 0)
            for (int i = 0; i < 9; i++) h[i / 3, i % 3] = -h[i / 3, i % 3];
        return h;
    }

    /// Undistorted normalized camera coordinate of a point in W: (R X + t) / z
    public static void Normalized(double[,] R, double[] t, double X, double Y, double Z, out double x, out double y)
    {
        double a = R[0, 0] * X + R[0, 1] * Y + R[0, 2] * Z + t[0];
        double b = R[1, 0] * X + R[1, 1] * Y + R[1, 2] * Z + t[1];
        double c = R[2, 0] * X + R[2, 1] * Y + R[2, 2] * Z + t[2];
        x = a / c; y = b / c;
    }

    /// Pixel -> undistorted normalized coordinate (fixed-point iteration).
    /// d = k1, k2, p1, p2, k3
    public static void Undistort(double u, double v, double fx, double fy, double cx, double cy, double[] d,
                                 out double x, out double y)
    {
        double xd = (u - cx) / fx, yd = (v - cy) / fy;
        x = xd; y = yd;
        for (int i = 0; i < 60; i++)
        {
            double r2 = x * x + y * y;
            double k = 1 + r2 * (d[0] + r2 * (d[1] + r2 * d[4]));
            double nx = (xd - (2 * d[2] * x * y + d[3] * (r2 + 2 * x * x))) / k;
            double ny = (yd - (d[2] * (r2 + 2 * y * y) + 2 * d[3] * x * y)) / k;
            double step = Math.Abs(nx - x) + Math.Abs(ny - y);
            // Damping: prevents oscillation under the strong distortion at the image corners.
            x += 0.7 * (nx - x); y += 0.7 * (ny - y);
            if (step < 1e-7) break;
        }
    }
}

/// Constant-velocity Kalman filter for one axis. State: position (mm), velocity (mm/s).
public class KalmanAxis
{
    readonly double q, r;     // acceleration noise variance, measurement variance
    double x, v, p00, p01, p11;
    bool init;

    public KalmanAxis(double accelStd, double measStd) { q = accelStd * accelStd; r = measStd * measStd; }
    public void Reset() { init = false; }
    public double Velocity => v;

    /// noise: how many times noisier than normal this measurement is (large for an unreliable frame).
    public double Update(double z, double dt, double noise = 1)
    {
        double r = this.r * noise * noise;
        if (!init) { x = z; v = 0; p00 = r; p01 = 0; p11 = 1e5; init = true; return x; }
        // predict
        x += v * dt;
        double d2 = dt * dt;
        p00 += 2 * dt * p01 + d2 * p11 + q * d2 * d2 / 4;
        p01 += dt * p11 + q * d2 * dt / 2;
        p11 += q * d2;
        // update
        double k0 = p00 / (p00 + r), k1 = p01 / (p00 + r), e = z - x;
        x += k0 * e; v += k1 * e;
        p11 -= k1 * p01; p01 *= 1 - k0; p00 *= 1 - k0;
        return x;
    }
}
