// CSE462 - Projenin saf matematigi (Unity'den bagimsiz, ayrica test edilir).
using System;

public static class WindowMath
{
    /// Adim 5: off-axis (asimetrik) projeksiyon matrisi, OpenGL duzeni (goz -z'ye bakar).
    /// Ekran W'de z=0 duzleminde, merkezi orijinde, w x h mm. Goz e = (ex, ey, ez), ez > 0.
    /// Goz ile ekran kenarlarindan gecen piramit, benzer ucgenlerle yakin duzleme (n) indirilir:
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

    /// Adim 6: 4 nokta eslesmesinden homografi (DLT, h33 = 1). src[i] = (x, y) -> dst[i] = (u, v).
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

        // Pencerenin icinde payda pozitif olsun (shader ufkun arkasini buna gore eler).
        double cx = 0, cy = 0;
        for (int i = 0; i < 4; i++) { cx += src[i, 0] / 4; cy += src[i, 1] / 4; }
        if (h[2, 0] * cx + h[2, 1] * cy + h[2, 2] < 0)
            for (int i = 0; i < 9; i++) h[i / 3, i % 3] = -h[i / 3, i % 3];
        return h;
    }

    /// W'deki noktanin distorsiyonsuz normalize kamera koordinati: (R X + t) / z
    public static void Normalized(double[,] R, double[] t, double X, double Y, double Z, out double x, out double y)
    {
        double a = R[0, 0] * X + R[0, 1] * Y + R[0, 2] * Z + t[0];
        double b = R[1, 0] * X + R[1, 1] * Y + R[1, 2] * Z + t[1];
        double c = R[2, 0] * X + R[2, 1] * Y + R[2, 2] * Z + t[2];
        x = a / c; y = b / c;
    }

    /// Piksel -> distorsiyonu giderilmis normalize koordinat (sabit nokta iterasyonu).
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
            // Sonumleme: goruntu koselerindeki guclu distorsiyonda salinimi onler.
            x += 0.7 * (nx - x); y += 0.7 * (ny - y);
            if (step < 1e-7) break;
        }
    }
}

/// Tek eksen icin sabit hizli Kalman filtresi. Durum: konum (mm), hiz (mm/s).
public class KalmanAxis
{
    readonly double q, r;     // ivme gurultusu varyansi, olcum varyansi
    double x, v, p00, p01, p11;
    bool init;

    public KalmanAxis(double accelStd, double measStd) { q = accelStd * accelStd; r = measStd * measStd; }
    public void Reset() { init = false; }
    public double Velocity => v;

    /// noise: bu olcumun gurultusu normalin kac kati (guvenilmez karede buyuk).
    public double Update(double z, double dt, double noise = 1)
    {
        double r = this.r * noise * noise;
        if (!init) { x = z; v = 0; p00 = r; p01 = 0; p11 = 1e5; init = true; return x; }
        // tahmin
        x += v * dt;
        double d2 = dt * dt;
        p00 += 2 * dt * p01 + d2 * p11 + q * d2 * d2 / 4;
        p01 += dt * p11 + q * d2 * dt / 2;
        p11 += q * d2;
        // duzeltme
        double k0 = p00 / (p00 + r), k1 = p01 / (p00 + r), e = z - x;
        x += k0 * e; v += k1 * e;
        p11 -= k1 * p01; p01 *= 1 - k0; p00 *= 1 - k0;
        return x;
    }
}
