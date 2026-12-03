using System;
using System.Collections.Generic;
using UnityEngine;

// Outside of the sports car: smooth body, glass cabin, lamps, wing and wheels.
public static partial class SportsCarBuilder
{
    // Same order as SportsCarMaterials.All
    const int Paint = 0, Dark = 1, Rubber = 2, Gloss = 3, Alu = 4, Gun = 5, Glass = 6, LampGlass = 7, Front = 8, Rear = 9, Leather = 10, Tan = 11, Stitch = 12,
        Suede = 13, Plastic = 14, Carpet = 15, Mirror = 16, Face = 17, White = 18, Red = 19, Screen = 20, Caliper = 21, Disc = 22, Carbon = 23, Belt = 24, Cyan = 25, Count = 26;

    const float FrontAxle = 1.4f, RearAxle = -1.35f, WheelY = -0.222f, ArchRadius = 0.405f, Sill = -0.42f, WheelR = 0.36f;
    const float CabBack = -0.66f;                    // the cabin is open in front of this

    // Each table: position along the car, value. Smooth in between.
    static readonly float[] WidthAt = { -2.25f, 0.78f, -2.1f, 0.92f, -1.7f, 0.985f, -1.35f, 1.0f, -0.8f, 0.965f, 0f, 0.925f, 0.7f, 0.94f, 1.1f, 0.975f, 1.4f, 0.99f, 1.8f, 0.945f, 2.1f, 0.80f, 2.25f, 0.58f };
    static readonly float[] ShoulderAt = { -2.25f, 0.33f, -1.9f, 0.36f, -1.35f, 0.37f, -0.7f, 0.30f, 0f, 0.24f, 0.7f, 0.235f, 1.2f, 0.285f, 1.4f, 0.29f, 1.8f, 0.20f, 2.1f, 0.06f, 2.25f, -0.05f };
    static readonly float[] MiddleAt = { -2.25f, 0.36f, -1.7f, 0.37f, -1.2f, 0.35f, 0f, 0.26f, 0.8f, 0.245f, 1.2f, 0.205f, 1.6f, 0.13f, 2.0f, 0.03f, 2.25f, -0.09f };
    static readonly float[] BottomAt = { -2.25f, -0.18f, -2.0f, -0.36f, -1.8f, Sill, 2.0f, Sill, 2.25f, -0.37f };
    static readonly float[] RoofAt = { -1.75f, 0.36f, -1.4f, 0.42f, -0.95f, 0.51f, -0.55f, 0.59f, -0.2f, 0.615f, 0.15f, 0.585f, 0.45f, 0.49f, 0.75f, 0.36f, 1.02f, 0.21f };
    static readonly float[] CabinAt = { -1.75f, 0.50f, -1.4f, 0.64f, -0.9f, 0.76f, -0.3f, 0.82f, 0.3f, 0.81f, 0.7f, 0.74f, 1.02f, 0.60f };

    static float Curve(float[] t, float z)
    {
        int n = t.Length / 2;
        if (z <= t[0]) return t[1];
        if (z >= t[n * 2 - 2]) return t[n * 2 - 1];
        int i = 0;
        while (t[i * 2 + 2] < z) i++;
        float Slope(int k)
        {
            int a = Mathf.Max(k - 1, 0), b = Mathf.Min(k + 1, n - 1);
            return (t[b * 2 + 1] - t[a * 2 + 1]) / (t[b * 2] - t[a * 2]);
        }
        float h = t[i * 2 + 2] - t[i * 2], u = (z - t[i * 2]) / h, u2 = u * u, u3 = u2 * u;
        return (2 * u3 - 3 * u2 + 1) * t[i * 2 + 1] + (u3 - 2 * u2 + u) * h * Slope(i) + (-2 * u3 + 3 * u2) * t[i * 2 + 3] + (u3 - u2) * h * Slope(i + 1);
    }

    static float Hill(float x, float from, float to) => Mathf.Pow(Mathf.Sin(Mathf.Clamp01((x - from) / (to - from)) * Mathf.PI), 2f);

    static float Bottom(float z)
    {
        float b = Curve(BottomAt, z);
        foreach (float axle in new[] { FrontAxle, RearAxle })
        {
            float d = ArchRadius * ArchRadius - (z - axle) * (z - axle);
            if (d > 0f) b = Mathf.Max(b, WheelY + Mathf.Sqrt(d));
        }
        return b;
    }

    // Half width of the side at a height
    static float SideX(float y, float z)
    {
        float w = Curve(WidthAt, z), s = Curve(ShoulderAt, z), h = Mathf.Clamp01((y - Sill) / (s - Sill));
        float x = w * (1f - 0.055f * (1f - h) * (1f - h));
        return x - 0.055f * Hill(z, -1.05f, 0.75f) * Hill(y, -0.36f, 0.16f);          // hollow along the door, towards the air intake
    }

    // Height of the top of the body
    static float Deck(float x, float z)
    {
        float w = Curve(WidthAt, z) - 0.12f, s = Curve(ShoulderAt, z);
        return Mathf.Lerp(s, Curve(MiddleAt, z), Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - Mathf.Abs(x) / w) * 1.3f));
    }

    // Point on the cabin. a = angle in degrees, 0 = left bottom, 90 = roof middle.
    static Vector3 Cab(float z, float a, float lift = 0f)
    {
        Vector3 P(float zz, float aa)
        {
            float c = Mathf.Cos(aa * Mathf.Deg2Rad), s = Mathf.Sin(aa * Mathf.Deg2Rad);
            return new Vector3(-Curve(CabinAt, zz) * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.72f), 0.12f + (Curve(RoofAt, zz) - 0.12f) * Mathf.Pow(Mathf.Max(s, 0f), 0.9f), zz);
        }
        Vector3 p = P(z, a);
        if (lift == 0f) return p;
        float a0 = Mathf.Clamp(a, 1.5f, 178.5f);
        Vector3 n = Vector3.Cross(P(z + 0.01f, a0) - P(z - 0.01f, a0), P(z, a0 + 1f) - P(z, a0 - 1f)).normalized;
        if (n.y * 0.5f + n.x * p.x < 0f) n = -n;
        return p + n * lift;
    }

    static float CabY(float x, float z)
    {
        float c = Mathf.Pow(Mathf.Clamp01(Mathf.Abs(x) / Curve(CabinAt, z)), 1f / 0.72f);
        return 0.12f + (Curve(RoofAt, z) - 0.12f) * Mathf.Pow(Mathf.Sqrt(1f - c * c), 0.9f);
    }

    // Where the cabin comes out of the body: half width, 0 = nowhere
    static float Edge(float z)
    {
        float w = Mathf.Min(Curve(CabinAt, z), Curve(WidthAt, z) - 0.122f);
        for (int i = 0; i <= 800; i++)
        {
            float x = w * (1f - i / 800f);
            if (CabY(x, z) >= Deck(x, z)) return x;
        }
        return 0f;
    }

    static List<float> Steps(float from, float to, float step, params float[] more)
    {
        var l = new List<float>();
        int n = Mathf.CeilToInt((to - from) / step);
        for (int i = 0; i <= n; i++)
        {
            float z = Mathf.Lerp(from, to, i / (float)n);
            bool close = false;
            foreach (float m in more) if (Mathf.Abs(m - z) < step * 0.35f) close = true;
            if (!close || i == 0 || i == n) l.Add(z);
        }
        foreach (float m in more) if (m > from && m < to) l.Add(m);
        l.Sort();
        return l;
    }

    static void Body(MeshMaker m)
    {
        var special = new List<float> { CabBack };
        foreach (float axle in new[] { FrontAxle, RearAxle })
            for (int s = -1; s <= 1; s += 2)
            {
                special.Add(axle + s * (ArchRadius + 0.0006f));
                for (int k = 0; k < 14; k++) special.Add(axle + s * ArchRadius * Mathf.Cos(k * 3.2f * Mathf.Deg2Rad + 0.002f));
            }
        var zs = Steps(-2.25f, 2.25f, 0.02f, special.ToArray());
        float frontEdge = 0f;
        for (float z = 0.7f; z < 1.02f; z += 0.001f) if (Edge(z) > 0.005f) frontEdge = z;
        zs.Add(frontEdge - 0.004f); zs.Add(frontEdge - 0.012f);
        zs.Sort();

        const int Low = 16, Out = 14, In = 10, Half = Low + 3 + Out + In, Round = 6;
        int rows = zs.Count + Round * 2, cols = Half * 2 - 1;
        var body = new Vector3[rows, cols];
        var hole = new bool[rows];
        for (int i = 0; i < rows; i++)
        {
            int at = Mathf.Clamp(i - Round, 0, zs.Count - 1);
            float z = zs[at], w = Curve(WidthAt, z), s = Curve(ShoulderAt, z), b = Mathf.Min(Bottom(z), s - 0.07f), e = Mathf.Min(Edge(z), w - 0.124f);
            hole[i] = z >= CabBack && z <= frontEdge;
            if (z < CabBack || e < 0.01f) e = hole[i] ? e : 0.4f * (w - 0.12f);
            for (int j = 0; j < Half; j++)
            {
                Vector3 p;
                if (j < Low) { float y = Mathf.Lerp(b, s - 0.055f, j / (Low - 1f)); p = new Vector3(SideX(y, z), y, z); }
                else if (j < Low + 3)
                {
                    // Rounded shoulder
                    float u = (j - Low + 1) / 4f;
                    Vector3 p0 = new Vector3(SideX(s - 0.055f, z), s - 0.055f, z), p1 = new Vector3(w + 0.002f, s - 0.004f, z), p2 = new Vector3(w - 0.12f, Deck(w - 0.12f, z), z);
                    p = Vector3.Lerp(Vector3.Lerp(p0, p1, u), Vector3.Lerp(p1, p2, u), u);
                }
                else
                {
                    int k = j - Low - 3;
                    float x = k < Out ? Mathf.Lerp(w - 0.12f, e, k / (Out - 1f)) : Mathf.Lerp(e, 0f, (k - Out + 1f) / In);
                    p = new Vector3(x, Deck(x, z), z);
                }
                // Round off the nose and the tail
                int r = i < Round ? Round - i : i - (rows - 1 - Round);
                if (r > 0)
                {
                    float a = r / (float)Round * Mathf.PI * 0.5f, mid = (b + Curve(MiddleAt, z)) * 0.5f, f = 1f - Mathf.Cos(a), g = Mathf.Sin(a);
                    bool tail = i < Round;
                    p = new Vector3(p.x * (tail ? 1f - 0.04f * g - 0.08f * f : 1f - 0.20f * g - 0.30f * f), mid + (p.y - mid) * (tail ? 1f - 0.16f * f : 1f - 0.26f * g - 0.20f * f), z + g * (tail ? -0.03f : 0.09f));
                }
                body[i, cols - 1 - j] = p;
                body[i, j] = new Vector3(-p.x, p.y, p.z);
            }
        }
        int from = Low + 3 + Out - 1, to = cols - 1 - from;
        m.Grid(body, (i, j) => hole[i] && hole[i + 1] && j >= from && j < to ? -1 : Paint);
        for (int end = 0; end < 2; end++)
        {
            int i = end * (rows - 1);
            var cap = new Vector3[2, Half];
            for (int j = 0; j < Half; j++) { cap[0, j] = body[i, j]; cap[1, j] = body[i, cols - 1 - j]; }
            m.Grid(cap, (a, b) => Paint, end == 0);
        }

        // Lip round the wheel openings and dark liners inside
        m.Mirror(() =>
        {
            foreach (float axle in new[] { FrontAxle, RearAxle })
            {
                var lip = new List<Vector3[]>();
                var liner = new Vector3[2, 49];
                for (int k = 0; k <= 48; k++)
                {
                    float a = Mathf.Lerp(-0.5f, Mathf.PI + 0.5f, k / 48f), y = WheelY + Mathf.Sin(a) * ArchRadius, z = axle + Mathf.Cos(a) * ArchRadius;
                    Vector3 dir = new Vector3(0, Mathf.Sin(a), Mathf.Cos(a));
                    float x = SideX(Mathf.Max(y, Sill), z);
                    liner[0, k] = new Vector3(0.55f, y, z); liner[1, k] = new Vector3(x - 0.004f, y, z);
                    if (y > Sill + 0.005f) lip.Add(MeshMaker.Oval(new Vector3(x - 0.006f, y, z), Vector3.right, dir, 0.012f, 0.007f, 10));
                }
                m.Loft(Paint, lip);
                m.Grid(liner, (a, b) => Rubber); m.Grid(liner, (a, b) => Rubber, true);
                m.Lathe(Rubber, new Vector3(0.55f, WheelY, axle), Vector3.right, 40, 0f, 0f, 0f, ArchRadius + 0.01f, -0.01f, ArchRadius + 0.01f, -0.01f, 0f);
            }
        });

        // Underneath
        m.Block(Dark, 0, -0.43f, 0.62f, -2.1f, -0.70f, 0.13f, 0.60f, -2.05f, -0.72f, 0.02f);
        m.Block(Dark, 0, -0.43f, 0.55f, 1.0f, 2.05f, -0.02f, 0.53f, 1.0f, 1.8f, 0.02f);
        m.Box(Dark, new Vector3(0, -0.418f, 0.02f), new Vector3(1.72f, 0.03f, 1.94f));
        m.Box(Dark, new Vector3(0, -0.41f, 1.95f), new Vector3(1.40f, 0.05f, 0.34f));

        Cabin(m);
        Trim(m);
    }

    // --- Glass cabin, roof and the slats over the engine ---
    static readonly float[] cabZ = { -1.75f, -1.42f, CabBack, -0.60f, -0.58f, -0.14f, -0.08f, 0.14f, 0.165f, 0.72f, 1.02f };
    static int CabPart(float z, float a0)
    {
        float a = Mathf.Min(a0, 180f - a0);
        if (a < 40f) return z > -0.60f && z < 0.72f && !(z > -0.14f && z < -0.08f) ? (a > 38f || z < -0.585f || z > 0.70f ? Gloss : Glass) : Paint;
        if (a < 50f) return Paint;
        if (z > 0.14f) return a < 52f || z < 0.165f ? Gloss : Glass;
        if (z < -0.66f && z > -1.42f) return -2;                  // engine slats
        return Paint;
    }

    static void CabGrid(out List<float> z, out List<float> a, out int[,] part, out bool[,] under)
    {
        z = Steps(-1.75f, 1.02f, 0.03f, cabZ[1], cabZ[2], cabZ[3], -0.585f, cabZ[5], cabZ[6], cabZ[7], cabZ[8], 0.70f, cabZ[9]);
        a = Steps(0f, 180f, 4f, 38f, 40f, 50f, 52f, 128f, 130f, 140f, 142f);
        part = new int[z.Count - 1, a.Count - 1];
        under = new bool[z.Count - 1, a.Count - 1];
        for (int i = 0; i < z.Count - 1; i++)
            for (int j = 0; j < a.Count - 1; j++)
            {
                part[i, j] = CabPart((z[i] + z[i + 1]) * 0.5f, (a[j] + a[j + 1]) * 0.5f);
                bool u = true;
                for (int k = 0; k < 4; k++) { Vector3 p = Cab(z[i + (k & 1)], a[j + (k >> 1)]); u &= p.y < Deck(p.x, p.z) - 0.004f; }
                under[i, j] = u;
            }
    }

    static Vector3[,] CabPoints(List<float> z, List<float> a, float lift)
    {
        var p = new Vector3[z.Count, a.Count];
        for (int i = 0; i < z.Count; i++) for (int j = 0; j < a.Count; j++) p[i, j] = Cab(z[i], a[j], lift);
        return p;
    }

    static void Cabin(MeshMaker m)
    {
        CabGrid(out var z, out var a, out var part, out var under);
        var outer = CabPoints(z, a, 0f);
        m.Grid(outer, (i, j) => under[i, j] || part[i, j] == Glass || part[i, j] == -2 ? -1 : part[i, j]);

        // Slats over the engine, in a dark hollow
        var deep = CabPoints(z, a, -0.035f);
        m.Grid(deep, (i, j) => part[i, j] == -2 ? Dark : -1);
        for (int i = 0; i < z.Count - 1; i++)
            for (int j = 0; j < a.Count - 1; j++)
            {
                if (part[i, j] != -2) continue;
                if (j == 0 || part[i, j - 1] != -2) m.Sheet(Paint, outer[i, j], outer[i + 1, j], deep[i + 1, j], deep[i, j]);
                if (j == a.Count - 2 || part[i, j + 1] != -2) m.Sheet(Paint, outer[i, j + 1], outer[i + 1, j + 1], deep[i + 1, j + 1], deep[i, j + 1]);
                if (part[i - 1, j] != -2) m.Sheet(Paint, outer[i, j], outer[i, j + 1], deep[i, j + 1], deep[i, j]);
                if (part[i + 1, j] != -2) m.Sheet(Paint, outer[i + 1, j], outer[i + 1, j + 1], deep[i + 1, j + 1], deep[i + 1, j]);
            }
        for (int k = 0; k < 7; k++)
        {
            float z0 = -1.40f + k * 0.106f;
            var rings = new List<Vector3[]>();
            for (int j = 0; j <= 26; j++)
            {
                float g = Mathf.Lerp(50.5f, 129.5f, j / 26f);
                rings.Add(new[] { Cab(z0, g, -0.022f), Cab(z0 + 0.004f, g, -0.012f), Cab(z0 + 0.085f, g, 0.012f), Cab(z0 + 0.095f, g, 0.008f), Cab(z0 + 0.092f, g, 0.0f), Cab(z0 + 0.01f, g, -0.028f) });
            }
            m.Loft(Paint, rings);
        }

        // Rubber where the cabin meets the body
        m.Mirror(() =>
        {
            var rings = new List<Vector3[]>();
            for (int i = 0; i <= 120; i++)
            {
                float t = i / 120f, zz = Mathf.Lerp(-0.58f, 0.952f, 1f - (1f - t) * (1f - t)), x = Edge(zz), x1 = Edge(zz + 0.004f);
                if (x < 0.01f) break;
                Vector3 p = new Vector3(x, Deck(x, zz) + 0.001f, zz), f = new Vector3(x1 - x, 0, 0.004f).normalized;
                rings.Add(MeshMaker.Oval(p, Vector3.Cross(Vector3.up, f), Vector3.up, 0.008f, 0.005f, 8));
            }
            m.Loft(Rubber, rings);
        });
        // Wipers
        for (int k = 0; k < 2; k++)
        {
            float x0 = k == 0 ? -0.06f : -0.52f, x1 = k == 0 ? 0.50f : 0.02f;
            Vector3 W(float u, float lift) { float x = Mathf.Lerp(x0, x1, u), zz = 0.895f - 0.05f * u - 0.22f * x * x; return new Vector3(x, Mathf.Max(CabY(x, zz), Deck(x, zz)) + lift, zz); }
            var blade = new Vector3[10];
            for (int i = 0; i < 10; i++) blade[i] = W(i / 9f, 0.007f);
            m.Bar(Rubber, 0.006f, 6, blade);
            m.Bar(Dark, 0.007f, 6, W(0f, 0.02f) + Vector3.forward * 0.06f, W(0.25f, 0.025f), W(0.5f, 0.016f));
            m.Rod(Dark, W(0f, -0.02f) + Vector3.forward * 0.06f, W(0f, 0.018f) + Vector3.forward * 0.06f, 0.014f, 0.010f);
        }
    }

    static void GlassParts(MeshMaker m)
    {
        CabGrid(out var z, out var a, out var part, out var under);
        m.Grid(CabPoints(z, a, 0f), (i, j) => !under[i, j] && part[i, j] == Glass ? Glass : -1);
        // Seen from inside too, so reflections show there as well
        m.Grid(CabPoints(z, a, -0.004f), (i, j) => !under[i, j] && part[i, j] == Glass ? Glass : -1, true);
        m.Mirror(() => Patch(m, LampGlass, 0.415f, 0.805f, 1.735f, 2.055f, 0.030f));
    }

    // --- Pieces lying on the body ---
    static Vector3 LampPoint(float u, float v, float x0, float x1, float z0, float z1, float lift)
    {
        float x = Mathf.Lerp(x0, x1, u), z = Mathf.Lerp(Mathf.Lerp(z0, z1, 0.35f * (1f - u)), z1, v) - 0.14f * u * u;
        x = Mathf.Min(x, Curve(WidthAt, z) - 0.125f);
        return new Vector3(x, Deck(x, z) + lift, z);
    }

    static void Patch(MeshMaker m, int part, float x0, float x1, float z0, float z1, float lift)
    {
        const int n = 20;
        var p = new Vector3[n + 1, n + 1];
        for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n; j++)
            {
                float u = j / (float)n, v = i / (float)n, rim = Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v));
                p[i, j] = LampPoint(u, v, x0, x1, z0, z1, 0.003f + (lift - 0.003f) * Mathf.Pow(Mathf.Clamp01(rim * 4f), 0.6f));
            }
        m.Grid(p, (i, j) => part);
    }

    static Vector3 Skin(float y, float z, float lift) => new Vector3(SideX(y, z) + lift, y, z);

    // Thin dark gap that follows the body. q = pairs; side: z, y. Top: x, z.
    static void Seam(MeshMaker m, bool side, float width, params float[] q)
    {
        const int n = 24;
        for (int k = 0; k < q.Length / 2 - 1; k++)
        {
            Vector2 a = new Vector2(q[k * 2], q[k * 2 + 1]), b = new Vector2(q[k * 2 + 2], q[k * 2 + 3]), d = (b - a).normalized * width * 0.5f, e = new Vector2(-d.y, d.x);
            a -= d; b += d;
            var g = new Vector3[n + 1, 2];
            for (int i = 0; i <= n; i++)
            {
                Vector2 c = Vector2.Lerp(a, b, i / (float)n);
                for (int j = 0; j < 2; j++)
                {
                    Vector2 h = c + e * (j * 2 - 1);
                    g[i, j] = side ? Skin(h.y, h.x, 0.0016f) : new Vector3(h.x, Deck(h.x, h.y) + 0.0016f, h.y);
                }
            }
            m.Grid(g, (i, j) => Gloss); m.Grid(g, (i, j) => Gloss, true);
        }
    }

    // Dark opening in the side with a rim and slats. z0-z1 = bottom edge, z2-z3 = top edge.
    static void Scoop(MeshMaker m, float z0, float z1, float z2, float z3, float y0, float y1, int slats)
    {
        Vector3 P(float u, float v, float lift) => Skin(Mathf.Lerp(y0, y1, v), Mathf.Lerp(Mathf.Lerp(z0, z2, v), Mathf.Lerp(z1, z3, v), u), lift);
        // Rounded outline
        Vector2 O(float a, float k)
        {
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(0.5f + 0.5f * k * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.45f), 0.5f + 0.5f * k * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.45f));
        }
        const int n = 64;
        float[] size = { 1.0f, 0.97f, 0.91f, 0.88f, 0.75f, 0.60f, 0.45f, 0.30f, 0.15f, 0.0f }, lift = { -0.002f, 0.010f, 0.010f, 0.003f, 0.003f, 0.003f, 0.003f, 0.003f, 0.003f, 0.003f };
        var g = new Vector3[n + 1, size.Length];
        for (int i = 0; i <= n; i++)
            for (int j = 0; j < size.Length; j++) { Vector2 q = O(i * Mathf.PI * 2 / n, size[j]); g[i, j] = P(q.x, q.y, lift[j]); }
        m.Grid(g, (i, j) => j < 3 ? Carbon : Gloss, true);
        for (int k = 0; k < slats; k++)
        {
            float v = (k + 1f) / (slats + 1f);
            var r = new List<Vector3[]>();
            for (int i = 0; i <= 8; i++)
            {
                Vector3 c = P(Mathf.Lerp(0.07f, 0.93f, i / 8f), v, 0.004f);
                r.Add(MeshMaker.Rect(c, Vector3.right, Vector3.up, 0.005f, 0.0035f, 0.002f, 2));
            }
            m.Loft(Dark, r);
        }
    }

    static void Trim(MeshMaker m)
    {
        m.Mirror(() =>
        {
            // Door, with handle, and other gaps
            Seam(m, true, 0.006f, -0.52f, -0.33f, 0.70f, -0.33f, 0.66f, 0.0f, 0.62f, 0.19f);
            Seam(m, true, 0.006f, -0.52f, -0.33f, -0.55f, 0f, -0.60f, 0.24f);
            Seam(m, true, 0.005f, 1.84f, -0.02f, 1.84f, -0.36f);
            Seam(m, true, 0.005f, -1.80f, 0.28f, -1.80f, -0.36f);
            Seam(m, false, 0.006f, 0.50f, 1.02f, 0.53f, 1.35f, 0.44f, 1.72f);
            Seam(m, false, 0.006f, 0.62f, -1.45f, 0.70f, -1.9f);
            var handle = new List<Vector3[]>();
            for (int i = 0; i <= 12; i++)
            {
                float t = i / 12f, zz = Mathf.Lerp(-0.42f, -0.24f, t), k = Mathf.Pow(Mathf.Sin(Mathf.PI * t), 0.4f);
                handle.Add(MeshMaker.Oval(Skin(0.10f, zz, 0.002f), X, Y, 0.004f + 0.026f * k, 0.005f + 0.014f * k, 12, 2.5f));
            }
            m.Loft(Paint, handle);
            // Mirror on a stalk
            m.Loft(Gloss, new[] { MeshMaker.Oval(new Vector3(0.80f, 0.235f, 0.60f), Z, Y, 0.035f, 0.012f, 12), MeshMaker.Oval(new Vector3(0.90f, 0.29f, 0.60f), Z, Y, 0.030f, 0.010f, 12), MeshMaker.Oval(new Vector3(0.95f, 0.315f, 0.59f), Z, Y, 0.026f, 0.012f, 12) });
            var head = new List<Vector3[]>();
            Vector3 mc = new Vector3(0.985f, 0.335f, 0.52f);
            foreach (var (zz, k) in new[] { (0f, 0.90f), (0.004f, 0.97f), (0.02f, 1f), (0.06f, 0.97f), (0.10f, 0.86f), (0.135f, 0.62f), (0.155f, 0.35f), (0.162f, 0.05f) })
                head.Add(MeshMaker.Oval(mc + new Vector3(-0.02f * zz / 0.16f, -0.005f * zz / 0.16f, zz), X, Y, 0.098f * k, 0.056f * k, 28, 2.6f));
            m.Loft(Paint, head, true, (i, j) => i == 0 ? Gloss : Paint);
            m.Loft(Mirror, new[] { MeshMaker.Oval(mc + Z * -0.0035f, X, Y, 0.083f, 0.046f, 28, 2.6f), MeshMaker.Oval(mc + Z * 0.004f, X, Y, 0.083f, 0.046f, 28, 2.6f) });

            // Head lamp: dark bowl, three projectors, light strip
            Patch(m, Gloss, 0.42f, 0.80f, 1.74f, 2.05f, 0.005f);
            for (int k = 0; k < 3; k++)
            {
                Vector3 c = LampPoint(0.28f + 0.25f * k, 0.50f, 0.42f, 0.80f, 1.74f, 2.05f, 0f), d = new Vector3(0.05f, 0.5f, 1f).normalized;
                float r = 0.034f - 0.004f * k;
                m.Lathe(Alu, c - d * 0.02f, d, 24, 0.0f, r * 1.25f, 0.026f, r * 1.25f, 0.030f, r * 1.12f, 0.026f, r, 0.015f, r * 0.95f);
                m.Lathe(Front, c - d * 0.02f, d, 24, 0.016f, r, 0.024f, r * 0.85f, 0.030f, r * 0.5f, 0.032f, 0f);
            }
            var strip = new List<Vector3[]>();
            for (int i = 0; i <= 30; i++)
            {
                float t = i / 30f;
                Vector3 c = t < 0.6f ? LampPoint(Mathf.Lerp(0.06f, 0.94f, t / 0.6f), 0.90f, 0.42f, 0.80f, 1.74f, 2.05f, 0.008f) : LampPoint(0.94f, Mathf.Lerp(0.90f, 0.08f, (t - 0.6f) / 0.4f), 0.42f, 0.80f, 1.74f, 2.05f, 0.008f);
                strip.Add(MeshMaker.Oval(c, (X + Z * 0.4f).normalized, Y, 0.006f, 0.005f, 8));
            }
            m.Loft(Front, strip);

            // Bonnet vents
            for (int k = 0; k < 4; k++)
                m.Box(Gloss, new Vector3(0.36f - 0.012f * k, Deck(0.36f, 1.17f + k * 0.05f) + 0.002f, 1.17f + k * 0.05f), new Vector3(0.22f, 0.012f, 0.026f), Quaternion.Euler(18, 8, -3), 0.004f);

            // Front side intake, lying on the body
            Scoop(m, 1.94f, 2.17f, 1.99f, 2.20f, -0.33f, -0.16f, 4);

            // Side: air intake with blades, skirt
            Scoop(m, -0.88f, -0.69f, -0.92f, -0.64f, -0.22f, 0.13f, 5);
            var skirt = new List<Vector3[]>();
            for (int i = 0; i <= 30; i++)
            {
                float zz = Mathf.Lerp(-0.93f, 0.985f, i / 30f), k = Mathf.Min(1f, Mathf.Min(i, 30 - i) / 4f + 0.3f);
                skirt.Add(MeshMaker.Oval(new Vector3(SideX(-0.40f, zz) - 0.005f, -0.418f, zz), X, Y, 0.045f * k, 0.018f, 14, 3f));
            }
            m.Loft(Carbon, skirt);

            // Rear lamps, side vents, fins, exhausts
            for (int k = 0; k < 2; k++) m.Box(Gloss, new Vector3(0.56f, -0.04f - k * 0.045f + 0.02f, -2.272f), new Vector3(0.34f, 0.030f, 0.03f), 0.008f);
            for (int i = 0; i < 3; i++) m.Side(Carbon, 0.134f + i * 0.2f, 0.146f + i * 0.2f, -1.9f, -0.42f, -2.36f, -0.42f, -2.37f, -0.39f, -2.30f, -0.19f, -1.9f, -0.19f);
            m.Lathe(Alu, new Vector3(0.11f, -0.10f, -2.22f), -Z, 32, 0, 0.06f, 0.105f, 0.066f, 0.115f, 0.064f, 0.117f, 0.059f, 0.11f, 0.056f, 0.01f, 0.052f);
            m.Lathe(Dark, new Vector3(0.11f, -0.10f, -2.22f), -Z, 24, 0.02f, 0f, 0.02f, 0.053f, 0.10f, 0.055f);
            m.Rod(Dark, new Vector3(0.11f, -0.10f, -2.20f), new Vector3(0.11f, -0.10f, -2.262f), 0.080f, 0.078f, 32);

            // Wing: curved blade, swan-neck mount, end plate
            m.Wing(Carbon, new Vector3(0f, 0.632f, -2.0f), new Vector3(0f, 0.648f, -2.31f), new Vector3(0.90f, 0.625f, -2.02f), new Vector3(0.90f, 0.645f, -2.31f), 0.035f, 0.028f, Y);
            m.Box(Carbon, new Vector3(0.45f, 0.668f, -2.315f), new Vector3(0.90f, 0.035f, 0.008f), Quaternion.Euler(-14, 0, 0), 0.003f);
            m.Side(Carbon, 0.47f, 0.486f, -1.88f, 0.33f, -1.90f, 0.50f, -1.96f, 0.63f, -2.04f, 0.69f, -2.14f, 0.69f, -2.18f, 0.645f, -2.10f, 0.645f, -2.04f, 0.58f, -2.02f, 0.48f, -2.06f, 0.33f);
            m.Side(Carbon, 0.895f, 0.907f, -1.97f, 0.60f, -1.95f, 0.66f, -2.02f, 0.70f, -2.33f, 0.70f, -2.35f, 0.66f, -2.31f, 0.54f, -2.08f, 0.53f);
        });

        // Front: splitter, middle grille
        var split = new List<Vector3[]>();
        for (int i = 0; i <= 40; i++)
        {
            float x = Mathf.Lerp(-0.80f, 0.80f, i / 40f), f = 2.37f - 0.60f * Mathf.Pow(Mathf.Abs(x) / 0.80f, 3f) * 0.62f;
            split.Add(new[] { new Vector3(x, -0.447f, 1.75f), new Vector3(x, -0.447f, f - 0.01f), new Vector3(x, -0.440f, f), new Vector3(x, -0.430f, f - 0.008f), new Vector3(x, -0.418f, f - 0.06f), new Vector3(x, -0.418f, 1.75f) });
        }
        m.Loft(Carbon, split);
        m.Loft(Gloss, new[] { MeshMaker.Rect(new Vector3(0, -0.24f, 2.2f), X, Y, 0.27f, 0.052f, 0.03f, 4), MeshMaker.Rect(new Vector3(0, -0.24f, 2.343f), X, Y, 0.27f, 0.052f, 0.03f, 4), MeshMaker.Rect(new Vector3(0, -0.24f, 2.347f), X, Y, 0.26f, 0.043f, 0.02f, 4) });
        for (int k = 0; k < 4; k++) m.Box(Dark, new Vector3(0, -0.270f + k * 0.020f, 2.348f), new Vector3(0.50f, 0.007f, 0.012f), 0.003f);
        for (int k = -6; k <= 6; k++) m.Box(Dark, new Vector3(k * 0.039f, -0.24f, 2.348f), new Vector3(0.006f, 0.08f, 0.010f), 0.002f);
        Seam(m, false, 0.006f, -0.44f, 1.72f, 0.44f, 1.72f);
        m.Lathe(Alu, new Vector3(0, Deck(0, 1.93f) - 0.004f, 1.93f), new Vector3(0, 1f, 0.28f), 28, 0, 0.030f, 0.008f, 0.030f, 0.010f, 0.026f, 0.010f, 0f);
        m.Lathe(Gloss, new Vector3(0, Deck(0, 1.93f) - 0.003f, 1.93f), new Vector3(0, 1f, 0.28f), 28, 0.004f, 0.023f, 0.011f, 0.022f, 0.012f, 0f);

        // Back: dark band, diffuser, number plate, fuel cap
        m.Box(Gloss, new Vector3(0, 0.225f, -2.262f), new Vector3(1.52f, 0.135f, 0.06f), 0.02f);
        m.Loft(Carbon, new[] { MeshMaker.Rect(new Vector3(0, -0.31f, -1.8f), X, Y, 0.74f, 0.12f, 0.02f, 3), MeshMaker.Rect(new Vector3(0, -0.315f, -2.24f), X, Y, 0.74f, 0.115f, 0.02f, 3), MeshMaker.Rect(new Vector3(0, -0.25f, -2.27f), X, Y, 0.73f, 0.05f, 0.02f, 3) });
        m.Box(Gloss, new Vector3(0, 0.075f, -2.285f), new Vector3(0.40f, 0.13f, 0.02f), 0.006f);
        m.Box(Alu, new Vector3(0, 0.075f, -2.294f), new Vector3(0.36f, 0.10f, 0.008f), 0.003f);
        Text(m, Gloss, "GT-6", new Vector3(0, 0.075f, -2.2990f), Vector3.right, Y, 0.055f, 0.009f);
    }

    static void RearLampParts(MeshMaker m)
    {
        m.Mirror(() =>
        {
            m.Box(Rear, new Vector3(0.47f, 0.25f, -2.293f), new Vector3(0.52f, 0.014f, 0.014f), 0.004f);
            m.Box(Rear, new Vector3(0.47f, 0.20f, -2.293f), new Vector3(0.52f, 0.014f, 0.014f), 0.004f);
            m.Box(Rear, new Vector3(0.725f, 0.225f, -2.293f), new Vector3(0.014f, 0.06f, 0.014f), 0.004f);
            for (int k = 0; k < 9; k++) m.Box(Rear, new Vector3(0.25f + k * 0.052f, 0.225f, -2.291f), new Vector3(0.034f, 0.010f, 0.008f), 0.003f);
        });
        m.Box(Rear, new Vector3(0, 0.225f, -2.293f), new Vector3(0.46f, 0.010f, 0.012f), 0.004f);
    }

    // --- Wheel: outside is at +x ---
    static void Wheel(MeshMaker m)
    {
        float R = WheelR;
        Vector3 X = Vector3.right;
        Vector3 At(float x, float r, float a) => new Vector3(x, Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        // Tyre with rings on the side and grooves
        var q = new List<float> { -0.112f, R * 0.715f, -0.122f, R * 0.735f, -0.132f, R * 0.77f, -0.1345f, R * 0.78f, -0.1355f, R * 0.80f, -0.140f, R * 0.83f, -0.140f, R * 0.88f, -0.137f, R * 0.89f, -0.136f, R * 0.925f, -0.130f, R * 0.96f, -0.118f, R * 0.985f, -0.098f, R * 0.996f };
        foreach (float g in new[] { -0.066f, -0.024f, 0.024f, 0.066f }) q.AddRange(new[] { g - 0.0062f, R * 0.9995f, g - 0.0045f, R - 0.007f, g + 0.0045f, R - 0.007f, g + 0.0062f, R * 0.9995f });
        for (int i = 22; i >= 0; i -= 2) { q.Add(-q[i]); q.Add(q[i + 1]); }
        m.Lathe(Rubber, Vector3.zero, X, 96, q.ToArray());
        for (int k = 0; k < 64; k++)
            foreach (float s in new[] { -1f, 1f })
            {
                // Cuts on the tyre shoulder
                float a = k * Mathf.PI / 32f;
                Vector3 c = At(s * 0.106f, R * 0.9905f, a);
                m.Box(Dark, c, new Vector3(0.026f, 0.004f, 0.006f), Quaternion.Euler(a * Mathf.Rad2Deg, 0, 0) * Quaternion.Euler(0, 0, -s * 22f), 0.0005f);
            }
        // Rim
        m.Lathe(Alu, Vector3.zero, X, 80, 0.112f, R * 0.715f, 0.121f, R * 0.742f, 0.127f, R * 0.742f, 0.130f, R * 0.730f, 0.126f, R * 0.715f, 0.105f, R * 0.700f, 0.07f, R * 0.665f, -0.08f, R * 0.665f, -0.112f, R * 0.700f, -0.126f, R * 0.715f,
            -0.128f, R * 0.742f, -0.121f, R * 0.742f, -0.112f, R * 0.715f, -0.08f, R * 0.68f, 0.07f, R * 0.68f, 0.112f, R * 0.715f);
        m.Lathe(Alu, Vector3.zero, X, 80, 0.1255f, R * 0.741f, 0.1312f, R * 0.732f, 0.1272f, R * 0.715f, 0.124f, R * 0.715f);     // bright edge
        // Five pairs of spokes
        for (int k = 0; k < 10; k++)
        {
            float mid = (k / 2) * Mathf.PI * 0.4f, s = k % 2 == 0 ? -1f : 1f;
            var rings = new List<Vector3[]>();
            for (int i = 0; i <= 12; i++)
            {
                float t = i / 12f, r = Mathf.Lerp(0.045f, R * 0.708f, t), a = mid + s * Mathf.Lerp(0.36f, 0.185f, Mathf.Pow(t, 0.55f));
                float depth = MeshMaker.Curve(t, 0f, 0.092f, 0.25f, 0.089f, 0.7f, 0.103f, 1f, 0.122f), wide = MeshMaker.Curve(t, 0f, 0.017f, 0.3f, 0.0135f, 0.8f, 0.0125f, 1f, 0.022f), thick = Mathf.Lerp(0.024f, 0.014f, t);
                Vector3 tan = new Vector3(0, -Mathf.Sin(a), Mathf.Cos(a));
                rings.Add(MeshMaker.Rect(At(depth - thick, r, a), tan, X, wide, thick, 0.005f, 3));
            }
            m.Loft(Alu, rings);
        }
        // Middle with nuts and cap
        m.Lathe(Gun, Vector3.zero, X, 48, 0.02f, 0.0f, 0.02f, 0.07f, 0.085f, 0.068f, 0.094f, 0.060f, 0.092f, 0.036f, 0.086f, 0.034f, 0.086f, 0f);
        m.Lathe(Alu, Vector3.zero, X, 36, 0.08f, 0.032f, 0.098f, 0.031f, 0.102f, 0.027f, 0.102f, 0f);
        m.Lathe(Caliper, Vector3.zero, X, 36, 0.095f, 0.020f, 0.1028f, 0.020f, 0.1034f, 0f);
        for (int k = 0; k < 5; k++)
        {
            float a = k * Mathf.PI * 0.4f + 0.63f;
            m.Lathe(Gloss, At(0.08f, 0.049f, a), X, 6, 0f, 0.0095f, 0.020f, 0.0095f, 0.024f, 0.007f, 0.024f, 0f);
        }
        m.Rod(Rubber, At(0.10f, R * 0.69f, 0.63f), At(0.128f, R * 0.665f, 0.63f), 0.004f, 0.003f, 8);          // valve
        // Brake disc with holes
        m.Lathe(Gun, Vector3.zero, X, 40, 0.012f, 0f, 0.030f, 0.098f, 0.058f, 0.095f, 0.062f, 0.088f, 0.062f, 0f);
        m.Lathe(Disc, Vector3.zero, X, 72, 0.016f, 0.096f, 0.016f, 0.186f, 0.018f, 0.188f, 0.028f, 0.188f, 0.030f, 0.180f, 0.036f, 0.180f, 0.038f, 0.188f, 0.046f, 0.188f, 0.048f, 0.186f, 0.048f, 0.096f, 0.016f, 0.096f);
        for (int k = 0; k < 48; k++)
        {
            float a = k * Mathf.PI / 24f, r = 0.116f + (k % 4) * 0.018f;
            m.Lathe(Dark, At(0.0470f, r, a), X, 8, 0f, 0.0042f, 0.0016f, 0.0042f, 0.0016f, 0f);
        }
    }

    static void BrakeCaliper(MeshMaker m)
    {
        Vector3 X = Vector3.right;
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= 16; i++)
        {
            float t = i / 16f, a = Mathf.Lerp(58f, 122f, t) * Mathf.Deg2Rad, k = Mathf.Min(1f, Mathf.Sin(Mathf.PI * t) * 1.6f + 0.45f);
            Vector3 d = new Vector3(0, Mathf.Cos(a), -Mathf.Sin(a));
            rings.Add(MeshMaker.Rect(d * 0.180f + X * 0.032f, X, d, 0.044f * Mathf.Lerp(0.8f, 1f, k), 0.042f * k, 0.012f, 3));
        }
        m.Loft(Caliper, rings);
        for (int i = 0; i < 3; i++)
        {
            float a = Mathf.Lerp(74f, 106f, i / 2f) * Mathf.Deg2Rad;
            m.Lathe(Alu, new Vector3(0.074f, Mathf.Cos(a) * 0.182f, -Mathf.Sin(a) * 0.182f), X, 20, 0f, 0.013f, 0.004f, 0.013f, 0.005f, 0.010f, 0.003f, 0.008f, 0.003f, 0f);
        }
        m.Rod(Dark, new Vector3(-0.10f, 0.02f, -0.02f), new Vector3(0.01f, 0.0f, 0f), 0.05f, 0.06f, 20);           // hub carrier
        m.Bar(Dark, 0.014f, 8, new Vector3(-0.26f, -0.07f, 0.12f), new Vector3(-0.06f, -0.05f, 0.0f), new Vector3(-0.26f, -0.07f, -0.12f));
        m.Bar(Dark, 0.012f, 8, new Vector3(-0.24f, 0.11f, 0.08f), new Vector3(-0.06f, 0.07f, 0.0f), new Vector3(-0.24f, 0.11f, -0.08f));
    }

    // --- Letters made of small strips ---
    static readonly Dictionary<char, float[][]> font = new Dictionary<char, float[][]>
    {
        ['0'] = new[] { new float[] { 0, 0, 1, 0, 1, 2, 0, 2, 0, 0 } }, ['1'] = new[] { new float[] { 0.1f, 1.6f, 0.6f, 2, 0.6f, 0 } }, ['2'] = new[] { new float[] { 0, 2, 1, 2, 1, 1, 0, 1, 0, 0, 1, 0 } },
        ['3'] = new[] { new float[] { 0, 2, 1, 2, 1, 0, 0, 0 }, new float[] { 0.2f, 1, 1, 1 } }, ['4'] = new[] { new float[] { 0, 2, 0, 0.8f, 1, 0.8f }, new float[] { 0.8f, 1.5f, 0.8f, 0 } },
        ['5'] = new[] { new float[] { 1, 2, 0, 2, 0, 1.1f, 1, 1.1f, 1, 0, 0, 0 } }, ['6'] = new[] { new float[] { 1, 2, 0, 2, 0, 0, 1, 0, 1, 1.1f, 0, 1.1f } }, ['7'] = new[] { new float[] { 0, 2, 1, 2, 0.4f, 0 } },
        ['8'] = new[] { new float[] { 0, 0, 1, 0, 1, 2, 0, 2, 0, 0 }, new float[] { 0, 1, 1, 1 } }, ['9'] = new[] { new float[] { 0, 0, 1, 0, 1, 2, 0, 2, 0, 0.9f, 1, 0.9f } },
        ['R'] = new[] { new float[] { 0, 0, 0, 2, 1, 2, 1, 1, 0, 1 }, new float[] { 0.4f, 1, 1, 0 } }, ['N'] = new[] { new float[] { 0, 0, 0, 2, 1, 0, 1, 2 } }, ['K'] = new[] { new float[] { 0, 0, 0, 2 }, new float[] { 1, 2, 0, 0.9f, 1, 0 } },
        ['M'] = new[] { new float[] { 0, 0, 0, 2, 0.5f, 1, 1, 2, 1, 0 } }, ['H'] = new[] { new float[] { 0, 0, 0, 2 }, new float[] { 1, 0, 1, 2 }, new float[] { 0, 1, 1, 1 } }, ['P'] = new[] { new float[] { 0, 0, 0, 2, 1, 2, 1, 1, 0, 1 } },
        ['X'] = new[] { new float[] { 0, 0, 1, 2 }, new float[] { 0, 2, 1, 0 } }, ['L'] = new[] { new float[] { 0, 2, 0, 0, 1, 0 } }, ['T'] = new[] { new float[] { 0, 2, 1, 2 }, new float[] { 0.5f, 2, 0.5f, 0 } }, ['S'] = new[] { new float[] { 1, 2, 0, 2, 0, 1.1f, 1, 1.1f, 1, 0, 0, 0 } },
        ['A'] = new[] { new float[] { 0, 0, 0.5f, 2, 1, 0 }, new float[] { 0.25f, 0.8f, 0.75f, 0.8f } }, ['E'] = new[] { new float[] { 1, 2, 0, 2, 0, 0, 1, 0 }, new float[] { 0, 1, 0.8f, 1 } }, ['F'] = new[] { new float[] { 1, 2, 0, 2, 0, 0 }, new float[] { 0, 1, 0.8f, 1 } },
        ['C'] = new[] { new float[] { 1, 2, 0, 2, 0, 0, 1, 0 } }, ['G'] = new[] { new float[] { 1, 2, 0, 2, 0, 0, 1, 0, 1, 0.9f, 0.5f, 0.9f } }, ['I'] = new[] { new float[] { 0.5f, 0, 0.5f, 2 } }, ['O'] = new[] { new float[] { 0, 0, 1, 0, 1, 2, 0, 2, 0, 0 } },
        ['U'] = new[] { new float[] { 0, 2, 0, 0, 1, 0, 1, 2 } }, ['V'] = new[] { new float[] { 0, 2, 0.5f, 0, 1, 2 } }, ['D'] = new[] { new float[] { 0, 0, 0, 2, 0.7f, 2, 1, 1.6f, 1, 0.4f, 0.7f, 0, 0, 0 } }, ['B'] = new[] { new float[] { 0, 0, 0, 2, 1, 2, 1, 0, 0, 0 }, new float[] { 0, 1, 1, 1 } },
        ['/'] = new[] { new float[] { 0, 0, 1, 2 } }, ['-'] = new[] { new float[] { 0.1f, 1, 0.9f, 1 } }, ['.'] = new[] { new float[] { 0.4f, 0, 0.6f, 0 } }, [' '] = new float[0][]
    };

    static void Text(MeshMaker m, int part, string s, Vector3 middle, Vector3 right, Vector3 up, float height, float thick)
    {
        float unit = height * 0.5f, step = unit * 1.55f;
        Vector3 at = middle - right * (step * s.Length - unit * 0.55f) * 0.5f - up * height * 0.5f;
        foreach (char c in s)
        {
            foreach (var line in font[c])
                for (int i = 0; i < line.Length / 2 - 1; i++)
                {
                    Vector3 a = at + (right * line[i * 2] + up * line[i * 2 + 1]) * unit, b = at + (right * line[i * 2 + 2] + up * line[i * 2 + 3]) * unit, d = (b - a).normalized * thick * 0.5f;
                    Vector3 e = Vector3.Cross(d, Vector3.Cross(right, up)).normalized * thick * 0.5f;
                    m.Sheet(part, a - d - e, a - d + e, b + d + e, b + d - e);
                }
            at += right * step;
        }
    }
}
