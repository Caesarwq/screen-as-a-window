// Mesh builder that creates the virtual world in code. All inputs are in the W frame, in mm: z < 0 is behind the screen.
// Unity is left-handed, so z is flipped here, in one place.
// Colour alpha channel: 1 = lit, 0 = drawn in its own colour (fire, shadow, sky).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class WorldMesh
{
    readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
    readonly List<Color> c = new List<Color>();
    readonly List<int> tri = new List<int>();

    // Local frame: the position + rotation set with Frame() applies to the shapes that follow.
    float ox, oy, oz;
    float[] m = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };

    public static Vector3 ToUnity(float x, float y, float z) => new Vector3(x, y, -z);
    public void Clear() { v.Clear(); n.Clear(); c.Clear(); tri.Clear(); Frame(0, 0, 0); }

    /// Angles in degrees. Order: roll (z) first, then pitch (x), then yaw (y).
    public void Frame(float x, float y, float z, float yaw = 0, float pitch = 0, float roll = 0)
    {
        ox = x; oy = y; oz = z;
        double d = Math.PI / 180, a = yaw * d, b = pitch * d, g = roll * d;
        double ca = Math.Cos(a), sa = Math.Sin(a), cb = Math.Cos(b), sb = Math.Sin(b), cg = Math.Cos(g), sg = Math.Sin(g);
        m = new[]
        {
            (float)(ca * cg + sa * sb * sg), (float)(-ca * sg + sa * sb * cg), (float)(sa * cb),
            (float)(cb * sg), (float)(cb * cg), (float)-sb,
            (float)(-sa * cg + ca * sb * sg), (float)(sa * sg + ca * sb * cg), (float)(ca * cb),
        };
    }

    int Vert(float x, float y, float z, float nx, float ny, float nz, Color col)
    {
        v.Add(ToUnity(m[0] * x + m[1] * y + m[2] * z + ox, m[3] * x + m[4] * y + m[5] * z + oy, m[6] * x + m[7] * y + m[8] * z + oz));
        n.Add(ToUnity(m[0] * nx + m[1] * ny + m[2] * nz, m[3] * nx + m[4] * ny + m[5] * nz, m[6] * nx + m[7] * ny + m[8] * nz));
        c.Add(col);
        return v.Count - 1;
    }

    static readonly float[,] FaceN = { { 1, 0, 0 }, { -1, 0, 0 }, { 0, 1, 0 }, { 0, -1, 0 }, { 0, 0, 1 }, { 0, 0, -1 } };
    readonly float[] lo = new float[3], hi = new float[3], p = new float[3];

    /// Box parallel to the local axes, given by two end points.
    public void Box(float x0, float y0, float z0, float x1, float y1, float z1, Color col)
    {
        lo[0] = x0; lo[1] = y0; lo[2] = z0; hi[0] = x1; hi[1] = y1; hi[2] = z1;
        for (int f = 0; f < 6; f++)
        {
            int ax = f / 2, a1 = (ax + 1) % 3, a2 = (ax + 2) % 3, s = v.Count;
            for (int k = 0; k < 4; k++)
            {
                p[ax] = f % 2 == 0 ? hi[ax] : lo[ax];
                p[a1] = (k == 1 || k == 2) ? hi[a1] : lo[a1];
                p[a2] = k >= 2 ? hi[a2] : lo[a2];
                Vert(p[0], p[1], p[2], FaceN[f, 0], FaceN[f, 1], FaceN[f, 2], col);
            }
            Quad(s);
        }
    }

    void Quad(int s) { tri.Add(s); tri.Add(s + 1); tri.Add(s + 2); tri.Add(s); tri.Add(s + 2); tri.Add(s + 3); }

    /// Square bar between two points, with a different thickness at each end (branch, arm, wire, pole).
    public void Beam(float x0, float y0, float z0, float x1, float y1, float z1, float w0, float w1, Color col)
    {
        float dx = x1 - x0, dy = y1 - y0, dz = z1 - z0;
        float L = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (L < 1e-4f) return;
        dx /= L; dy /= L; dz /= L;
        // two axes perpendicular to the bar
        float ax = Math.Abs(dy) > 0.9f ? 1 : 0, ay = 1 - ax;
        float ux = ay * dz, uy = -ax * dz, uz = ax * dy - ay * dx;
        float ul = (float)Math.Sqrt(ux * ux + uy * uy + uz * uz); ux /= ul; uy /= ul; uz /= ul;
        float wx = dy * uz - dz * uy, wy = dz * ux - dx * uz, wz = dx * uy - dy * ux;
        for (int k = 0; k < 4; k++)
        {
            float a = k == 0 ? 1 : k == 2 ? -1 : 0, b = k == 1 ? 1 : k == 3 ? -1 : 0;
            float nx = a * ux + b * wx, ny = a * uy + b * wy, nz = a * uz + b * wz;
            float tx = -b * ux + a * wx, ty = -b * uy + a * wy, tz = -b * uz + a * wz;
            int s = v.Count;
            float h0 = w0 / 2, h1 = w1 / 2;
            Vert(x0 + (nx - tx) * h0, y0 + (ny - ty) * h0, z0 + (nz - tz) * h0, nx, ny, nz, col);
            Vert(x0 + (nx + tx) * h0, y0 + (ny + ty) * h0, z0 + (nz + tz) * h0, nx, ny, nz, col);
            Vert(x1 + (nx + tx) * h1, y1 + (ny + ty) * h1, z1 + (nz + tz) * h1, nx, ny, nz, col);
            Vert(x1 + (nx - tx) * h1, y1 + (ny - ty) * h1, z1 + (nz - tz) * h1, nx, ny, nz, col);
            Quad(s);
        }
    }

    public void Triangle(float x0, float y0, float z0, float x1, float y1, float z1, float x2, float y2, float z2,
                         float nx, float ny, float nz, Color col)
    {
        int s = Vert(x0, y0, z0, nx, ny, nz, col);
        Vert(x1, y1, z1, nx, ny, nz, col); Vert(x2, y2, z2, nx, ny, nz, col);
        tri.Add(s); tri.Add(s + 1); tri.Add(s + 2);
    }

    /// Sky triangle: its colour depends on the elevation angle (hazy at the horizon, dark at the top).
    public void SkyTri(float[,] q)
    {
        int s = v.Count;
        for (int k = 0; k < 3; k++)
        {
            float e = q[k, 1] / (float)Math.Sqrt(q[k, 0] * q[k, 0] + q[k, 1] * q[k, 1] + q[k, 2] * q[k, 2]);
            float t = Math.Max(0, Math.Min(1, e / 0.75f)); t = (float)Math.Pow(t, 0.7);
            Color a = WastelandWorld.Haze;
            Vert(q[k, 0], q[k, 1], q[k, 2], 0, 1, 0,
                 new Color(a.r + (0.23f - a.r) * t, a.g + (0.215f - a.g) * t, a.b + (0.22f - a.b) * t, 0));
        }
        tri.Add(s); tri.Add(s + 1); tri.Add(s + 2);
    }

    /// Cylinder along the local x (axisX) or y axis.
    public void Cylinder(float x, float y, float z, float r, float len, bool axisX, Color side, Color cap, int seg = 14)
    {
        for (int i = 0; i < seg; i++)
        {
            double a0 = 2 * Math.PI * i / seg, a1 = 2 * Math.PI * (i + 1) / seg;
            float c0 = (float)Math.Cos(a0), s0 = (float)Math.Sin(a0), c1 = (float)Math.Cos(a1), s1 = (float)Math.Sin(a1);
            int s = v.Count;
            if (axisX)
            {
                Vert(x, y + r * c0, z + r * s0, 0, c0, s0, side); Vert(x + len, y + r * c0, z + r * s0, 0, c0, s0, side);
                Vert(x + len, y + r * c1, z + r * s1, 0, c1, s1, side); Vert(x, y + r * c1, z + r * s1, 0, c1, s1, side);
                Quad(s);
                Triangle(x, y, z, x, y + r * c0, z + r * s0, x, y + r * c1, z + r * s1, -1, 0, 0, cap);
                Triangle(x + len, y, z, x + len, y + r * c0, z + r * s0, x + len, y + r * c1, z + r * s1, 1, 0, 0, cap);
            }
            else
            {
                Vert(x + r * c0, y, z + r * s0, c0, 0, s0, side); Vert(x + r * c0, y + len, z + r * s0, c0, 0, s0, side);
                Vert(x + r * c1, y + len, z + r * s1, c1, 0, s1, side); Vert(x + r * c1, y, z + r * s1, c1, 0, s1, side);
                Quad(s);
                Triangle(x, y + len, z, x + r * c0, y + len, z + r * s0, x + r * c1, y + len, z + r * s1, 0, 1, 0, cap);
            }
        }
    }

    public void Sphere(float x, float y, float z, float r, Color col, int N = 24, int M = 16)
    {
        int s = v.Count;
        for (int j = 0; j <= M; j++)
        for (int i = 0; i <= N; i++)
        {
            double a = 2 * Math.PI * i / N, b = Math.PI * j / M;
            float dx = (float)(Math.Sin(b) * Math.Cos(a)), dy = (float)Math.Cos(b), dz = (float)(Math.Sin(b) * Math.Sin(a));
            Vert(x + r * dx, y + r * dy, z + r * dz, dx, dy, dz, col);
        }
        for (int j = 0; j < M; j++)
        for (int i = 0; i < N; i++)
        {
            int k = s + j * (N + 1) + i;
            tri.Add(k); tri.Add(k + 1); tri.Add(k + N + 1); tri.Add(k + 1); tri.Add(k + N + 2); tri.Add(k + N + 1);
        }
    }

    /// Projects the geometry so far onto the ground along the sun direction and adds it as a dark, flat shadow.
    /// (lx, ly, lz): direction in W from the ground to the sun.
    public void AddGroundShadows(float groundY, float lx, float ly, float lz, Color col)
    {
        int count = tri.Count;
        Frame(0, 0, 0);
        for (int i = 0; i < count; i += 3)
        {
            bool skip = false;
            for (int k = 0; k < 3; k++)
            {
                Vector3 q = v[tri[i + k]];
                sx[k] = q.x - lx / ly * (q.y - groundY);
                sz[k] = -q.z - lz / ly * (q.y - groundY);
                if (sz[k] > 0 || q.y < groundY - 1 || c[tri[i + k]].a < 0.5f) skip = true;
            }
            if (skip) continue;
            Triangle(sx[0], groundY, sz[0], sx[1], groundY, sz[1], sx[2], groundY, sz[2], 0, 1, 0, col);
        }
    }
    readonly float[] sx = new float[3], sz = new float[3];

    public void Fill(Mesh mesh)
    {
        mesh.Clear();
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetTriangles(tri, 0);
        mesh.RecalculateBounds();
    }

    public GameObject Build(string name, Material mat)
    {
        var mesh = new Mesh();
        Fill(mesh);
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    /// Calibration scene: 1 m wire tunnel, floor grid, objects at 10 cm / 50 cm / 2 m.
    public static GameObject CalibrationScene(float w, float h, Material mat)
    {
        var s = new WorldMesh();
        float X = w / 2, Y = h / 2;
        const float T = 3f;                          // bar thickness (mm)
        var front = new Color(1f, 0.85f, 0.1f);

        // Rings: their outer faces match the screen edges; the first one is exactly at z = 0.
        for (int i = 0; i <= 10; i++)
        {
            float z = -100f * i;
            var col = i == 0 ? front : new Color(0.2f, 0.75f, 0.95f);
            s.Box(-X, Y - T, z - T, X, Y, z, col);
            s.Box(-X, -Y, z - T, X, -Y + T, z, col);
            s.Box(-X, -Y, z - T, -X + T, Y, z, col);
            s.Box(X - T, -Y, z - T, X, Y, z, col);
        }
        // 4 corner bars running into the depth
        for (int i = 0; i < 4; i++)
        {
            float x = i % 2 == 0 ? -X : X - T, y = i < 2 ? -Y : Y - T;
            s.Box(x, y, -1000, x + T, y + T, 0, front);
        }

        // Floor grid: 10 cm spacing, 3 m deep
        float g = -Y - 1f;
        var grid = new Color(0.35f, 0.4f, 0.45f);
        for (int i = -15; i <= 15; i++) s.Box(i * 100 - 1, g - 1, -3000, i * 100 + 1, g, 0, grid);
        for (int i = 0; i <= 30; i++) s.Box(-1500, g - 1, -100 * i - 1, 1500, g, -100 * i + 1, grid);

        // Objects at known depths (front face / centre exactly at that depth)
        s.Box(-110, -Y, -140, -70, -Y + 40, -100, new Color(0.95f, 0.3f, 0.25f));       // 10 cm
        s.Sphere(60, -Y + 50, -500, 50, new Color(0.3f, 0.85f, 0.4f));                  // 50 cm
        s.Box(-350, -Y, -2150, -200, -Y + 600, -2000, new Color(0.7f, 0.5f, 0.95f));    // 2 m
        return s.Build("CalibrationScene", mat);
    }
}
