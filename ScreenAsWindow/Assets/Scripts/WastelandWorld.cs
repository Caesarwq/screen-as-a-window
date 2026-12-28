// Post-apocalyptic city: built entirely in code, no external models or textures.
// Scale about 1:25 (person ~70 mm, storey ~110 mm). The street runs behind the screen, along -z.
using System;
using UnityEngine;

public class WastelandWorld
{
    public static readonly float[] Sun = { -0.62f, 0.60f, 0.38f };      // towards the sun, in W
    public static readonly Color Haze = new Color(0.66f, 0.51f, 0.36f);
    static readonly Color Shadow = new Color(0.115f, 0.10f, 0.095f, 0);

    readonly float G;                       // ground height (bottom edge of the screen)
    readonly System.Random rnd = new System.Random(7);
    readonly WorldMesh s = new WorldMesh(), dyn = new WorldMesh();

    public WastelandWorld(float screenH) { G = -screenH / 2; }

    float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
    bool Chance(double p) => rnd.NextDouble() < p;
    Color Vary(Color k, float d) { float f = R(1 - d, 1 + d); return new Color(k.r * f, k.g * f, k.b * f, k.a); }
    static Color C(float r, float g, float b, float a = 1) => new Color(r, g, b, a);

    // ---------------------------------------------------------------- static scene
    public WorldMesh BuildStatic()
    {
        // Buildings on the main street: both sides, front to back
        Building(-560, -620, 440, 520, 6, C(0.52f, 0.36f, 0.28f), 0.95f, 1, 11);
        Building(-590, -1240, 500, 560, 8, C(0.50f, 0.47f, 0.41f), 0.35f, 0, 12);
        Building(-570, -1900, 460, 540, 5, C(0.45f, 0.33f, 0.27f), 0.75f, 1, 13);
        Building(-600, -2560, 520, 560, 9, C(0.47f, 0.45f, 0.42f), 0.4f, 0, 14);
        Building(580, -760, 480, 560, 7, C(0.55f, 0.50f, 0.42f), 0.85f, 0, 15);
        Building(560, -1420, 440, 520, 5, C(0.50f, 0.34f, 0.27f), 0.7f, 1, 16);
        Building(590, -2080, 500, 560, 9, C(0.46f, 0.45f, 0.43f), 0.3f, 0, 17);
        Building(600, -2760, 520, 560, 6, C(0.48f, 0.37f, 0.30f), 0.6f, 1, 18);
        LeaningTower();
        Skyline();
        s.Frame(0, 0, 0);

        Bus(70, -1080, 62);
        Car(-118, -300, 24, 0, C(0.42f, 0.20f, 0.12f));
        Car(150, -560, -14, 0, C(0.28f, 0.34f, 0.33f));
        Car(-150, -820, -160, 180, C(0.40f, 0.28f, 0.16f));     // turned upside down
        Car(-60, -1480, 95, 0, C(0.36f, 0.33f, 0.28f));
        Car(130, -1750, 12, 0, C(0.38f, 0.18f, 0.13f));
        Barrel(128, -205); Barrel(-195, -470);
        Lamp(-262, -240, 6, -14); Lamp(262, -430, -5, 10); Lamp(-262, -980, 0, 32); Lamp(262, -1250, 0, -6);
        TrafficLight(222, -690);
        PowerPoles();
        Barricade(38, -400, 12);
        Sign(-205, -150);
        Tree(-292, -430, 1.15f); Tree(300, -300, 0.9f); Tree(290, -1000, 1.3f); Tree(-300, -1560, 1.2f);
        for (int i = 0; i < 9; i++) Rubble(i % 2 == 0 ? R(-320, -210) : R(210, 320), R(-1900, -120), R(30, 75), 26);
        Rubble(-330, -900, 120, 60); Rubble(320, -1150, 130, 60); Rubble(-40, -640, 40, 20);
        Rubble(178, -70, 34, 26); Rubble(-172, -50, 30, 22);
        s.AddGroundShadows(G + 0.5f, Sun[0], Sun[1], Sun[2], Shadow);
        Ground();
        Grass();
        s.Frame(0, 0, 0);
        return s;
    }

    void Ground()
    {
        s.Frame(0, 0, 0);
        s.Box(-7000, G - 20, -7000, 7000, G, 0, C(0.24f, 0.225f, 0.21f));
        // Pavement: shifted slabs, some missing
        for (int side = -1; side <= 1; side += 2)
        for (float z = -10; z > -3000; z -= 72)
        for (int k = 0; k < 2; k++)
        {
            if (Chance(0.12)) continue;
            s.Frame(side * (250 + k * 52), G + 3, z - 36, R(-3, 3), R(-3, 3), R(-3, 3));
            s.Box(-24, -8, -34, 24, 5, 34, Vary(C(0.40f, 0.37f, 0.33f), 0.18f));
        }
        s.Frame(0, 0, 0);
        // Faded lane markings
        for (float z = -30; z > -3200; z -= 130)
            if (!Chance(0.25)) Patch(R(-3, 3), z - 35, 5, 35, C(0.50f, 0.46f, 0.34f), 0.7f);
        // Cracks: broken lines
        for (int i = 0; i < 60; i++)
        {
            float x = R(-220, 220), z = R(-1700, -5), a = R(0, 6.28f);
            for (int k = 0; k < 9; k++)
            {
                a += R(-0.8f, 0.8f);
                float L = R(10, 28), x1 = x + L * (float)Math.Cos(a), z1 = Math.Min(-1, z + L * (float)Math.Sin(a));
                if (Math.Abs(x1) > 224) break;
                float px = -(z1 - z) / L * 1.1f, pz = (x1 - x) / L * 1.1f, y = G + 0.8f;
                var col = C(0.07f, 0.065f, 0.06f, 0);
                s.Triangle(x - px, y, z - pz, x + px, y, z + pz, x1, y, z1, 0, 1, 0, col);
                x = x1; z = z1;
            }
        }
        for (int i = 0; i < 16; i++) Pothole(R(-200, 200), R(-1900, -60), R(10, 30));
        // Loose paper and litter
        for (int i = 0; i < 90; i++)
        {
            s.Frame(R(-300, 300), G + R(1, 7), R(-1500, -15), R(0, 360), R(-25, 25), R(-25, 25));
            float w = R(2.5f, 6);
            s.Box(-w, 0, -w * 0.7f, w, 0.3f, w * 0.7f, Vary(C(0.62f, 0.58f, 0.48f), 0.25f));
        }
        s.Frame(0, 0, 0);
    }

    void Patch(float x, float z, float hx, float hz, Color col, float y)
    {
        s.Triangle(x - hx, G + y, z - hz, x + hx, G + y, z - hz, x + hx, G + y, z + hz, 0, 1, 0, col);
        s.Triangle(x - hx, G + y, z - hz, x + hx, G + y, z + hz, x - hx, G + y, z + hz, 0, 1, 0, col);
    }

    void Pothole(float x, float z, float r)
    {
        float px = 0, pz = 0;
        for (int i = 0; i <= 11; i++)
        {
            double a = 2 * Math.PI * i / 11;
            float q = r * (0.7f + 0.3f * (float)Math.Sin(i % 11 * 2.3 + x));
            float cx = x + q * (float)Math.Cos(a) * 1.3f, cz = z + q * (float)Math.Sin(a);
            if (i > 0) s.Triangle(x, G + 0.7f, z, px, G + 0.7f, pz, cx, G + 0.7f, cz, 0, 1, 0, C(0.13f, 0.115f, 0.10f));
            px = cx; pz = cz;
        }
    }

    void Grass()
    {
        s.Frame(0, 0, 0);
        for (int i = 0; i < 520; i++)
        {
            float side = Chance(0.5) ? -1 : 1;
            float x = Chance(0.8) ? side * R(218, 335) : R(-215, 215), z = R(-1900, -8);
            int blades = 7;
            for (int k = 0; k < blades; k++)
            {
                float bx = x + R(-7, 7), bz = z + R(-7, 7), h = R(8, 26), l = R(-7, 7);
                s.Triangle(bx - 0.9f, G, bz, bx + 0.9f, G, bz, bx + l, G + h, bz + R(-5, 5), 0, 0.8f, 0.6f,
                           Vary(C(0.34f, 0.34f, 0.15f), 0.35f));
            }
        }
    }

    /// Ruined building. The damage is worst at one corner: upper floors are missing there, with rubble on the ground.
    void Building(float cx, float cz, float w, float d, int floors, Color wall, float damage, int style, int seed)
    {
        const float H = 110;
        int nx = Math.Max(3, (int)(w / 88)), nz = Math.Max(3, (int)(d / 88));
        float ux = w / nx, uz = d / nz;
        s.Frame(cx, G, cz);
        float bx = cx < 0 ? 1 : -1;                       // the damaged corner faces the street
        var noise = new System.Random(seed);
        var top = new float[nx + 1, nz + 1];
        for (int i = 0; i <= nx; i++)
        for (int j = 0; j <= nz; j++)
        {
            float fx = bx > 0 ? (float)i / nx : 1 - (float)i / nx, fz = (float)j / nz;
            float hit = Math.Max(0, 1.25f * (fx + fz) / 2 - 0.25f);
            top[i, j] = floors * (1 - damage * hit) - (float)noise.NextDouble() * 1.4f;
        }
        for (int f = 0; f < floors; f++)
        {
            for (int i = 0; i < nx; i++)
            {
                if (f < top[i, nz]) Cell(-w / 2 + i * ux, f * H, d / 2, ux, H, 0, wall, style, f, top[i, nz] - f);
                if (f < top[i, 0]) Cell(-w / 2 + i * ux, f * H, -d / 2, ux, H, 0, wall, style, f, top[i, 0] - f);
            }
            for (int j = 0; j < nz; j++)
            {
                if (f < top[nx, j]) Cell(w / 2, f * H, -d / 2 + j * uz, uz, H, 1, wall, style, f, top[nx, j] - f);
                if (f < top[0, j]) Cell(-w / 2, f * H, -d / 2 + j * uz, uz, H, 1, wall, style, f, top[0, j] - f);
            }
            // Floor slabs and dark interior
            for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                if (f == 0 || f - 0.3f > top[i, j]) continue;
                float x = -w / 2 + i * ux, z = -d / 2 + j * uz;
                s.Box(x, f * H - 7, z, x + ux, f * H, z + uz, Vary(C(0.30f, 0.27f, 0.24f), 0.15f));
                if (f + 1 > top[i, j] && Chance(0.6))      // bent rebar where it broke off
                    for (int k = 0; k < 3; k++)
                    {
                        float rx = x + R(0, ux), rz = z + R(0, uz);
                        s.Beam(rx, f * H, rz, rx + R(-16, 16), f * H + R(20, 60), rz + R(-16, 16), 1.8f, 1.2f, C(0.30f, 0.16f, 0.10f));
                    }
            }
        }
        // Core: keeps the sky behind from showing through the windows
        float core = Math.Max(1, floors * (1 - damage)) * H * 0.92f;
        s.Box(-w * 0.27f, 0, -d * 0.27f, w * 0.27f, core, d * 0.27f, C(0.10f, 0.085f, 0.075f));
        s.Frame(0, 0, 0);
    }

    /// One facade cell: window opening with four wall pieces around it. dir 0: along x, 1: along z.
    void Cell(float x, float y, float z, float u, float h, int dir, Color wall, int style, int floor, float left)
    {
        if (Chance(left < 1.2f ? 0.35 : 0.05)) return;                  // blown-out panel
        const float T = 9;
        var col = Vary(wall, 0.10f);
        float a = u * 0.2f, sill = floor == 0 ? h * 0.12f : h * 0.32f, lin = h * 0.80f;
        float cut = left < 1 ? h * Math.Max(0.35f, left) : h;           // the top floor is broken off halfway
        void P(float u0, float v0, float u1, float v1, float t0, float t1, Color k)
        {
            v1 = Math.Min(v1, cut);
            if (v1 <= v0) return;
            if (dir == 0) s.Box(x + u0, y + v0, z + t0, x + u1, y + v1, z + t1, k);
            else s.Box(x + t0, y + v0, z + u0, x + t1, y + v1, z + u1, k);
        }
        P(0, 0, u, sill, -T / 2, T / 2, col);
        P(0, sill, a, h, -T / 2, T / 2, Vary(col, 0.06f));
        P(u - a, sill, u, h, -T / 2, T / 2, Vary(col, 0.06f));
        P(a, lin, u - a, h, -T / 2, T / 2, col);
        if (style == 0) P(0, h - 6, u, h, -T, T, Vary(C(0.58f, 0.54f, 0.47f), 0.08f));       // floor ledge
        else P(a - 3, sill - 5, u - a + 3, sill, -T, T, Vary(C(0.55f, 0.50f, 0.43f), 0.08f)); // window sill
        double r = rnd.NextDouble();
        if (r < 0.16)                                                    // boarded-up window
            for (int k = 0; k < 3; k++)
            {
                float v = sill + (lin - sill) * (0.12f + 0.3f * k);
                P(a - 5, v, u - a + 5, v + 11, -T / 2 - 3, T / 2 + 3, Vary(C(0.40f, 0.29f, 0.18f), 0.25f));
            }
        else if (r < 0.42) P(a, sill, u - a, lin, -1, 1, C(0.12f, 0.13f, 0.13f));      // dirty glass
        else if (r < 0.62) P(a, sill, a + (u - 2 * a) * R(0.2f, 0.5f), sill + (lin - sill) * R(0.3f, 0.9f), -1, 1, C(0.24f, 0.26f, 0.25f));
        else if (r < 0.68) P(a + 2, sill, a + 26, sill + 18, -T * 1.8f, T * 1.8f, C(0.42f, 0.38f, 0.33f)); // air conditioner
    }

    void LeaningTower()
    {
        // Far away, a skyscraper leaning on its neighbour
        s.Frame(-330, G - 40, -3250, 10, 0, -17);
        for (int f = 0; f < 15; f++)
        {
            float k = f > 11 ? 0.75f : 1;
            s.Box(-190 * k, f * 120, -170, 190 * k, f * 120 + 64, 170, Vary(C(0.36f, 0.34f, 0.32f), 0.08f));
            s.Box(-176 * k, f * 120 + 64, -156, 176 * k, f * 120 + 120, 156, C(0.13f, 0.13f, 0.13f));
            for (int i = 0; i < 6; i++) s.Box((-186 + i * 72) * k, f * 120 + 60, 150, (-174 + i * 72) * k, f * 120 + 122, 171, C(0.34f, 0.32f, 0.30f));
        }
        for (int i = 0; i < 9; i++) { float x = R(-130, 130), z = R(-150, 150); s.Beam(x, 1790, z, x + R(-60, 60), 1790 + R(60, 220), z, 6, 3, C(0.25f, 0.15f, 0.1f)); }
        s.Frame(0, 0, 0);
    }

    void Skyline()
    {
        s.Frame(0, 0, 0);
        for (int i = 0; i < 90; i++)
        {
            bool far = i < 50;
            float x = far ? R(-5200, 5200) : (Chance(0.5) ? -1 : 1) * R(1000, 3400), z = far ? R(-4700, -3500) : R(-3300, -500);
            float w = R(110, 260), h = far ? R(500, 1900) : R(260, 900);
            var col = Vary(C(0.33f, 0.29f, 0.26f), 0.15f);
            int parts = 4;                                         // broken top: slices of different heights
            for (int k = 0; k < parts; k++)
                s.Box(x - w + 2 * w * k / parts, G, z - w, x - w + 2 * w * (k + 1) / parts, G + h * R(0.72f, 1), z + w, col);
        }
    }

    void Car(float x, float z, float yaw, float roll, Color paint)
    {
        bool over = roll > 90;
        s.Frame(x, over ? G + 58 : G, z, yaw, over ? 4 : 0, roll);
        var rust = C(0.33f, 0.17f, 0.09f); var dark = C(0.07f, 0.07f, 0.07f);
        s.Box(-36, 14, -88, 36, 32, 88, paint);
        s.Box(-35, 32, 34, 35, 37, 86, Vary(paint, 0.2f));                // bonnet
        s.Box(-35, 32, -88, 35, 38, -58, rust);                           // boot
        s.Box(-31, 37, -56, 31, 56, 26, dark);                            // dark cabin
        s.Box(-32, 56, -50, 32, 60, 16, Vary(paint, 0.25f));              // roof
        for (int k = -1; k <= 1; k += 2)
        {
            s.Beam(k * 32, 36, 36, k * 31, 58, 16, 4, 4, paint);          // pillars
            s.Beam(k * 32, 36, -10, k * 32, 58, -10, 5, 5, paint);
            s.Beam(k * 32, 36, -64, k * 31, 58, -49, 5, 5, rust);
            s.Box(k * 36 - 0.8f, 18, -20, k * 36 + 0.8f, 30, 20, rust);   // rust stain
            s.Box(k * 24 - 7, 20, 87, k * 24 + 7, 29, 89.5f, C(0.45f, 0.42f, 0.36f)); // headlight
        }
        s.Box(-37, 11, 85, 37, 18, 92, C(0.25f, 0.23f, 0.21f));           // bumper
        s.Box(-37, 11, -92, 37, 18, -85, rust);
        for (int i = 0; i < 4; i++)
        {
            if (i == 1 && !over) continue;                                // one wheel was stolen
            float wx = i % 2 == 0 ? -39 : 27, wz = i < 2 ? 54 : -54;
            s.Cylinder(wx, 14, wz, 14, 12, true, dark, C(0.22f, 0.18f, 0.15f));
        }
        s.Frame(0, 0, 0);
    }

    void Bus(float x, float z, float yaw)
    {
        s.Frame(x, G, z, yaw, 0, 3);
        var body = C(0.55f, 0.38f, 0.13f); var dark = C(0.06f, 0.055f, 0.05f); var rust = C(0.30f, 0.16f, 0.09f);
        s.Box(-46, 16, -200, 46, 62, 200, body);
        s.Box(-43, 62, -196, 43, 100, 196, dark);
        s.Box(-46, 100, -200, 46, 116, 200, Vary(body, 0.1f));
        for (int i = 0; i <= 9; i++)
            for (int k = -1; k <= 1; k += 2) s.Box(k * 44 - 2.5f, 60, -200 + i * 43.5f, k * 44 + 2.5f, 102, -192 + i * 43.5f, body);
        for (int i = 0; i < 14; i++)
        {
            float bz = R(-190, 150), by = R(18, 50); int k = Chance(0.5) ? -1 : 1;
            s.Box(k * 46 - 0.8f, by, bz, k * 46 + 0.8f, by + R(6, 22), bz + R(12, 50), rust);
        }
        s.Box(-47, 34, -201, 47, 38, 201, C(0.10f, 0.09f, 0.08f));
        for (int i = 0; i < 4; i++) s.Cylinder(i % 2 == 0 ? -49 : 35, 17, i < 2 ? 130 : -120, 18, 14, true, dark, C(0.2f, 0.17f, 0.15f));
        s.Frame(0, 0, 0);
    }

    void Barrel(float x, float z)
    {
        s.Frame(x, G, z);
        var k = C(0.34f, 0.18f, 0.11f);
        s.Cylinder(0, 0, 0, 13, 36, false, k, C(0.9f, 0.35f, 0.08f, 0));
        s.Cylinder(0, 11, 0, 14, 2, false, C(0.22f, 0.13f, 0.09f), k);
        s.Cylinder(0, 23, 0, 14, 2, false, C(0.22f, 0.13f, 0.09f), k);
        s.Frame(0, 0, 0);
    }

    void Lamp(float x, float z, float pitch, float roll)
    {
        s.Frame(x, G, z, 0, pitch, roll);
        float d = x < 0 ? 1 : -1; var k = C(0.21f, 0.20f, 0.19f);
        s.Box(-6, 0, -6, 6, 14, 6, k);
        s.Beam(0, 0, 0, 0, 215, 0, 6, 4.5f, k);
        s.Beam(0, 214, 0, d * 34, 230, 0, 4, 3.5f, k);
        s.Beam(d * 34, 230, 0, d * 66, 222, 0, 3.5f, 3, k);
        s.Box(d * 66 - 14, 214, -5, d * 66 + 14, 221, 5, C(0.28f, 0.26f, 0.23f));
        s.Frame(0, 0, 0);
    }

    void TrafficLight(float x, float z)
    {
        s.Frame(x, G, z, 0, 0, 5);
        var k = C(0.20f, 0.19f, 0.18f);
        s.Beam(0, 0, 0, 0, 200, 0, 7, 5, k);
        s.Beam(0, 194, 0, -190, 186, 0, 5, 4, k);
        s.Beam(-150, 187, 0, -147, 160, 0, 1.2f, 1.2f, k);               // lamp hanging from the cable
        s.Frame(x - 160, G + 112, z, 0, 0, 22);
        s.Box(-8, 0, -7, 8, 46, 7, C(0.36f, 0.30f, 0.10f));
        for (int i = 0; i < 3; i++)
            s.Box(-5, 4 + i * 14, 7, 5, 14 + i * 14, 8.5f, i == 0 ? C(0.10f, 0.16f, 0.11f) : i == 1 ? C(0.25f, 0.19f, 0.06f) : C(0.30f, 0.07f, 0.05f));
        s.Frame(0, 0, 0);
    }

    void PowerPoles()
    {
        var wood = C(0.25f, 0.19f, 0.14f);
        float[] zs = { -200, -760, -1340, -1960 }, lean = { 4, -7, 3, 12 };
        for (int i = 0; i < zs.Length; i++)
        {
            float t = 320 * (float)Math.Sin(lean[i] * Math.PI / 180);
            s.Beam(236, G, zs[i], 236 - t, G + 318, zs[i], 9, 7, wood);
            s.Box(236 - t - 44, G + 284, zs[i] - 3, 236 - t + 44, G + 291, zs[i] + 3, wood);
            if (i == 0) continue;
            float t0 = 320 * (float)Math.Sin(lean[i - 1] * Math.PI / 180);
            for (int k = -1; k <= 1; k++)
            {
                if (i == 2 && k == 0) continue;                            // broken wire
                float px = 236 - t0 + k * 38, py = G + 291, pz = zs[i - 1];
                for (int q = 1; q <= 12; q++)
                {
                    float f = q / 12f, sag = 4 * f * (1 - f) * (34 + 16 * k);
                    float nx = px + ((236 - t + k * 38) - (236 - t0 + k * 38)) / 12, ny = G + 291 - sag, nz = zs[i - 1] + (zs[i] - zs[i - 1]) * f;
                    s.Beam(px, py, pz, nx, ny, nz, 1.3f, 1.3f, C(0.09f, 0.08f, 0.08f));
                    px = nx; py = ny; pz = nz;
                }
            }
        }
    }

    void Barricade(float x, float z, float yaw)
    {
        s.Frame(x, G, z, yaw);
        var w = C(0.38f, 0.27f, 0.17f);
        for (int i = 0; i < 3; i++)
        {
            float c = -46 + i * 46;
            s.Beam(c - 17, 0, 0, c + 17, 52, 0, 6, 5, Vary(w, 0.2f));
            s.Beam(c + 17, 0, 0, c - 17, 52, 0, 6, 5, Vary(w, 0.2f));
            s.Beam(c, 26, -16, c + 6, 40, 38, 5, 1, Vary(w, 0.2f));        // sharp stake
        }
        s.Beam(-72, 27, 0, 74, 24, 0, 7, 7, w);
        for (int i = 0; i < 26; i++)                                       // barbed wire
        {
            float a = i * 0.9f, b = a + 0.9f, x0 = -68 + i * 5.4f;
            s.Beam(x0, 36 + 7 * (float)Math.Cos(a), 7 * (float)Math.Sin(a), x0 + 5.4f, 36 + 7 * (float)Math.Cos(b), 7 * (float)Math.Sin(b), 1, 1, C(0.33f, 0.29f, 0.26f));
        }
        s.Frame(0, 0, 0);
    }

    void Sign(float x, float z)
    {
        s.Frame(x + 30, G, z, 18, -5, -11);
        s.Beam(0, 0, 0, 0, 96, 0, 4, 4, C(0.33f, 0.30f, 0.27f));
        // rusted octagonal plate
        for (int i = 0; i < 8; i++)
        {
            double a = Math.PI / 8 + i * Math.PI / 4, b = a + Math.PI / 4;
            for (int q = 0; q < 2; q++)
            {
                float r = q == 0 ? 21 : 18, zz = q == 0 ? 2.4f : 3f;
                s.Triangle(0, 96, zz, r * (float)Math.Cos(a), 96 + r * (float)Math.Sin(a), zz, r * (float)Math.Cos(b), 96 + r * (float)Math.Sin(b), zz,
                           0, 0, 1, q == 0 ? C(0.50f, 0.45f, 0.38f) : C(0.42f, 0.11f, 0.07f));
            }
        }
        for (int i = 0; i < 5; i++) { float a = R(-13, 8), b = R(82, 108); s.Box(a, b, 3.2f, a + R(3, 9), b + R(2, 5), 3.6f, C(0.27f, 0.13f, 0.08f)); }   // rust stains
        s.Frame(0, 0, 0);
    }

    void Tree(float x, float z, float k)
    {
        s.Frame(0, 0, 0);
        Branch(x, G, z, 0, 1, 0, 62 * k, 11 * k, 6);
    }

    void Branch(float x, float y, float z, float dx, float dy, float dz, float len, float w, int depth)
    {
        float x1 = x + dx * len, y1 = y + dy * len, z1 = z + dz * len;
        s.Beam(x, y, z, x1, y1, z1, w, w * 0.68f, C(0.17f, 0.14f, 0.12f));
        if (depth == 0) return;
        int kids = depth > 4 ? 2 : Chance(0.6) ? 3 : 2;
        for (int i = 0; i < kids; i++)
        {
            float a = dx + R(-0.75f, 0.75f), b = dy + R(-0.25f, 0.35f), c = dz + R(-0.75f, 0.75f);
            float l = (float)Math.Sqrt(a * a + b * b + c * c);
            Branch(x1, y1, z1, a / l, b / l, c / l, len * R(0.62f, 0.85f), w * 0.66f, depth - 1);
        }
    }

    void Rubble(float x, float z, float r, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float a = R(0, 6.28f), q = r * (float)Math.Sqrt(rnd.NextDouble()), h = (1 - q / r) * r * 0.45f, k = R(3, 13) * (r > 60 ? 1.6f : 1);
            float px = x + q * (float)Math.Cos(a), pz = Math.Min(-14, z + q * (float)Math.Sin(a));
            s.Frame(px, G + h * R(0.2f, 1), pz, R(0, 360), R(-50, 50), R(-50, 50));
            s.Box(-k, -k * 0.5f, -k * 0.7f, k, k * 0.5f, k * 0.7f, Vary(Chance(0.3) ? C(0.45f, 0.26f, 0.19f) : C(0.42f, 0.38f, 0.33f), 0.2f));
        }
        s.Frame(0, 0, 0);
        for (int i = 0; i < count / 9; i++)
        { float px = x + R(-r, r) * 0.6f, pz = Math.Min(-14, z + R(-r, r) * 0.6f); s.Beam(px, G, pz, px + R(-22, 22), G + R(20, 55), pz + R(-14, 6), 1.8f, 1.4f, C(0.30f, 0.16f, 0.10f)); }
    }

    // ---------------------------------------------------------------- moving part (rebuilt every frame)
    static readonly float[,] Walkers =      // x, z start, z end, speed (mm/s), height factor, clothing
    {
        { 22, -780, -470, 13, 1.00f, 0 }, { 92, -900, -640, 10, 0.95f, 1 }, { -224, -1300, -560, 16, 1.05f, 2 },
        { 205, -1650, -1320, 12, 1.00f, 0 }, { -182, -2000, -1200, 15, 1.02f, 1 }, { 20, -2300, -1650, 14, 0.97f, 2 },
    };

    public WorldMesh Animate(float t)
    {
        dyn.Clear();
        for (int i = 0; i < Walkers.GetLength(0); i++) Walker(i, t);
        ReachingArm(t);
        dyn.AddGroundShadows(G + 0.9f, Sun[0], Sun[1], Sun[2], Shadow);
        Flames(128, -205, t); Flames(-195, -470, t + 3.7f);
        Ash(t);
        dyn.Frame(0, 0, 0);
        return dyn;
    }

    static float Sin(double a) => (float)Math.Sin(a);

    void Walker(int i, float t)
    {
        float z0 = Walkers[i, 1], z1 = Walkers[i, 2], sp = Walkers[i, 3], k = Walkers[i, 4];
        float span = z1 - z0, u = (t * sp + i * 137) % (2 * span);
        bool back = u > span;                                   // walks back and forth
        float z = z0 + (back ? 2 * span - u : u);
        float edge = Math.Min(u % span, span - u % span);       // turns slowly at the ends
        float turn = Math.Min(1, edge / 18f);
        float yaw = back ? 180 - 90 * (1 - turn) * (u % span < span / 2 ? 1 : -1) : 90 * (1 - turn) * (u % span < span / 2 ? -1 : 1);
        double ph = t * sp * 0.22 + i * 1.9;                     // step phase follows the walking speed
        float sway = 6 * Sin(ph), step = 9 * Sin(ph);
        dyn.Frame(Walkers[i, 0] + 5 * Sin(ph * 0.5), G, z, yaw + 7 * Sin(ph * 0.5 + 1), 0, sway);

        int o = (int)Walkers[i, 5];
        var skin = C(0.42f, 0.44f, 0.33f);
        var shirt = o == 0 ? C(0.30f, 0.33f, 0.38f) : o == 1 ? C(0.42f, 0.36f, 0.27f) : C(0.36f, 0.20f, 0.17f);
        var pants = o == 1 ? C(0.18f, 0.19f, 0.22f) : C(0.23f, 0.20f, 0.17f);
        var blood = C(0.22f, 0.05f, 0.04f);
        float hip = 33 * k, sh = 58 * k;
        for (int q = -1; q <= 1; q += 2)
        {
            float fz = q * step, lift = Math.Max(0, q * 3 * (float)Math.Cos(ph));
            dyn.Beam(q * 4.6f, hip, 0, q * 5.2f, 17 * k + lift, fz * 0.6f + 2, 7.5f, 6, pants);
            dyn.Beam(q * 5.2f, 17 * k + lift, fz * 0.6f + 2, q * 5.5f, 2 + lift, fz, 6, 4.5f, pants);
            dyn.Box(q * 5.5f - 2.6f, lift, fz - 3, q * 5.5f + 2.6f, 3.4f + lift, fz + 6, C(0.10f, 0.09f, 0.08f));
            // arms reaching forward, one lower than the other
            float ay = q > 0 ? 50 : 40; ay = (ay + 3 * Sin(ph + q)) * k;
            dyn.Beam(q * 9.5f, sh - 2, 3, q * 10.5f, ay, 15, 5, 4.2f, shirt);
            dyn.Beam(q * 10.5f, ay, 15, q * 8.5f, ay + 3, 28, 3.8f, 3, skin);
            dyn.Box(q * 8.5f - 2, ay + 1, 27, q * 8.5f + 2, ay + 5, 34, skin);
        }
        dyn.Beam(0, hip - 2, 0, 0, sh, 5, 13, 17, shirt);                        // torso leaning forward
        dyn.Box(-3, 44 * k, 11, 5, 52 * k, 12.2f, blood);
        float hx = 2.5f * Sin(ph * 0.7);
        dyn.Beam(0, sh - 1, 5, hx, sh + 5, 7, 4.5f, 4.5f, skin);
        dyn.Sphere(hx, sh + 11 * k, 8, 6.4f * k, skin, 12, 8);
        dyn.Box(hx - 6, sh + 13 * k, 1.5f, hx + 6, sh + 17.6f * k, 9, C(0.13f, 0.10f, 0.08f));
        dyn.Box(hx - 3.6f, sh + 10.5f * k, 13, hx - 1.2f, sh + 12.6f * k, 14.6f, C(0.75f, 0.70f, 0.45f, 0));
        dyn.Box(hx + 1.2f, sh + 10.5f * k, 13, hx + 3.6f, sh + 12.6f * k, 14.6f, C(0.75f, 0.70f, 0.45f, 0));
        dyn.Box(hx - 2, sh + 6.2f * k, 13, hx + 2.2f, sh + 8 * k, 14.4f, blood);
    }

    /// Arm coming out of the rubble and reaching OUT of the screen (z > 0).
    void ReachingArm(float t)
    {
        dyn.Frame(0, 0, 0);
        var skin = C(0.45f, 0.47f, 0.36f); var nail = C(0.16f, 0.13f, 0.10f); var sleeve = C(0.27f, 0.25f, 0.21f);
        float a = 5 * Sin(t * 0.9), b = 4 * Sin(t * 1.3 + 1);
        float ex = 40 + a * 0.4f, ey = -62, ez = -8;                       // elbow
        float hx = 30 + a, hy = -22 + b, hz = 26 + 3 * Sin(t * 0.7);       // wrist
        dyn.Beam(58, G - 10, -44, ex, ey, ez, 17, 14, sleeve);
        dyn.Beam(ex, ey, ez, ex + (hx - ex) * 0.35f, ey + (hy - ey) * 0.35f, ez + (hz - ez) * 0.35f, 15, 14, sleeve);
        dyn.Beam(ex + (hx - ex) * 0.3f, ey + (hy - ey) * 0.3f, ez + (hz - ez) * 0.3f, hx, hy, hz, 11, 8, skin);
        dyn.Beam(hx, hy, hz, hx - 2, hy + 13, hz + 9, 11, 16, skin);         // palm
        float px = hx - 2, py = hy + 13, pz = hz + 9;
        for (int i = 0; i < 4; i++)
        {
            float o = -6 + i * 4, curl = 3 * Sin(t * 1.6 + i * 0.8), L = i == 0 || i == 3 ? 0.82f : 1;
            float x1 = px + o * 1.5f, y1 = py + 11 * L, z1 = pz + 6 + curl * 0.5f, x2 = x1 + o * 0.25f, y2 = y1 + (6 - curl) * L, z2 = z1 + 8 * L;
            dyn.Beam(px + o, py - 2, pz - 1, x1, y1, z1, 4.4f, 3.8f, skin);
            dyn.Beam(x1, y1, z1, x2, y2, z2, 3.8f, 2.6f, skin);
            dyn.Beam(x2, y2, z2, x2, y2 + 1, z2 + 3, 2.4f, 0.8f, nail);
        }
        dyn.Beam(px - 7, py - 7, pz - 4, px - 16, py, pz + 3, 4.6f, 4, skin);  // thumb
        dyn.Beam(px - 16, py, pz + 3, px - 18, py + 6, pz + 9, 4, 2.6f, skin);
        dyn.Beam(hx + 3, hy - 14, hz - 9, hx + 1, hy + 2, hz + 6, 4, 2.5f, C(0.27f, 0.06f, 0.05f));  // wound
    }

    void Flames(float x, float z, float t)
    {
        dyn.Frame(0, 0, 0);
        for (int i = 0; i < 9; i++)
        {
            float a = i * 2.4f, r = 9 * ((i * 37 % 10) / 10f), f = 0.6f + 0.4f * Sin(t * (7 + i) + i * 2);
            float bx = x + r * (float)Math.Cos(a), bz = z + r * (float)Math.Sin(a), h = (16 + 22 * (1 - r / 9)) * f, w = 5;
            float tx = bx + 4 * Sin(t * 5 + i);
            var col = i % 3 == 0 ? C(1f, 0.82f, 0.35f, 0) : C(1f, 0.45f, 0.08f, 0);
            dyn.Triangle(bx - w, G + 34, bz, bx + w, G + 34, bz, tx, G + 36 + h, bz, 0, 0, 1, col);
            dyn.Triangle(bx, G + 34, bz - w, bx, G + 34, bz + w, tx, G + 36 + h, bz, 1, 0, 0, col);
        }
        for (int i = 0; i < 10; i++)                                      // sparks
        {
            float u = (t * (0.35f + 0.03f * i) + i * 0.31f) % 1;
            float sx = x + 14 * Sin(i * 5 + t * 2 + u * 4), sy = G + 45 + u * 130, q = 0.9f * (1 - u) + 0.2f;
            dyn.Box(sx - q, sy - q, z - q, sx + q, sy + q, z + q, C(1f, 0.55f, 0.15f, 0));
        }
    }

    void Ash(float t)
    {
        for (int i = 0; i < 170; i++)
        {
            float sp = 9 + i % 7 * 2, x = (i * 97.3f + t * 11) % 900 - 450 + 14 * Sin(t * 0.6 + i), z = -30 - i * 53.7f % 1300;
            float y = G + 420 - (i * 61.7f + t * sp) % 420, q = 0.8f + i % 3 * 0.35f;
            dyn.Frame(x, y, z, i * 40 + t * 50, t * 70 + i * 30, 0);
            dyn.Triangle(-q, -q, 0, q, -q, 0, 0, q, 0, 0, 0, 1, C(0.50f, 0.42f, 0.34f, 0));
        }
        dyn.Frame(0, 0, 0);
    }

    /// Sky sphere that moves with the eye: acts as if infinitely far (no parallax).
    public static WorldMesh Sky()
    {
        var k = new WorldMesh();
        const int N = 48, M = 24; const float r = 5600;
        for (int j = 0; j < M; j++)
        for (int i = 0; i < N; i++)
            for (int h = 0; h < 2; h++)
            {
                int[,] q = h == 0 ? new[,] { { i, j }, { i + 1, j }, { i + 1, j + 1 } } : new[,] { { i, j }, { i + 1, j + 1 }, { i, j + 1 } };
                var p = new float[3, 3];
                for (int c = 0; c < 3; c++)
                {
                    double a = 2 * Math.PI * q[c, 0] / N, b = Math.PI * q[c, 1] / M;
                    p[c, 0] = r * (float)(Math.Sin(b) * Math.Cos(a)); p[c, 1] = r * (float)Math.Cos(b); p[c, 2] = r * (float)(Math.Sin(b) * Math.Sin(a));
                }
                k.SkyTri(p);
            }
        return k;
    }
}
