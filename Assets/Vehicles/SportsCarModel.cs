using System;
using System.Collections.Generic;
using UnityEngine;

// The sports car: a smooth body made of many slices from back to front, a glass cabin, and wheels with spokes.
// Parts: 0 paint, 1 glass, 2 dark, 3 front lights, 4 rear lights.
public partial class VehicleModels
{
    const float FrontAxle = 1.4f, RearAxle = -1.35f, WheelY = -0.222f, ArchRadius = 0.405f, Sill = -0.42f;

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

    static float Hill(float x, float from, float to)
    {
        float u = Mathf.Clamp01((x - from) / (to - from));
        return Mathf.Pow(Mathf.Sin(u * Mathf.PI), 2f);
    }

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
        x -= 0.055f * Hill(z, -1.05f, 0.75f) * Hill(y, -0.36f, 0.16f);          // hollow along the door, towards the air intake
        return x;
    }

    // Points that share their smoothing. Rows go back to front, columns left to right over the top.
    void Grid(Vector3[,] p, Func<int, int, int> part)
    {
        int rows = p.GetLength(0), cols = p.GetLength(1), first = verts.Count;
        foreach (var v in p) verts.Add(v);
        for (int i = 0; i < rows - 1; i++)
            for (int j = 0; j < cols - 1; j++)
            {
                int k = part(i, j);
                if (k < 0) continue;
                int a = first + i * cols + j, b = a + cols, c = b + 1, d = a + 1;
                parts[k].AddRange(new[] { a, b, c, a, c, d });
            }
    }

    void TwoSided(int part, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Quad(part, a, b, c, d); Quad(part, d, c, b, a); }

    void SportsCar()
    {
        // --- Body ---
        const int Side = 7, Half = 16, Cols = Half * 2 - 1;
        var zs = new List<float>();
        for (int i = 0; i <= 150; i++) zs.Add(-2.25f + i * 0.03f);
        var body = new Vector3[zs.Count, Cols];
        for (int i = 0; i < zs.Count; i++)
        {
            float z = zs[i], w = Curve(WidthAt, z), s = Curve(ShoulderAt, z), m = Curve(MiddleAt, z), b = Mathf.Min(Bottom(z), s - 0.07f);
            for (int j = 0; j < Half; j++)
            {
                Vector3 p;
                if (j < Side) { float y = Mathf.Lerp(b, s - 0.055f, j / (Side - 1f)); p = new Vector3(SideX(y, z), y, z); }
                else if (j == Side) p = new Vector3(w - 0.018f, s - 0.025f, z);
                else if (j == Side + 1) p = new Vector3(w - 0.055f, s - 0.004f, z);
                else
                {
                    float v = (j - Side - 2f) / (Half - Side - 3f);
                    p = new Vector3((w - 0.12f) * (1f - v), Mathf.Lerp(s, m, Mathf.SmoothStep(0f, 1f, v * 1.3f)), z);
                }
                body[i, Cols - 1 - j] = p;
                body[i, j] = new Vector3(-p.x, p.y, p.z);
            }
        }
        Grid(body, (i, j) => 0);
        int last = zs.Count - 1;
        for (int j = 0; j < Half - 1; j++)
        {
            int r = Cols - 1 - j;
            Quad(0, body[last, r], body[last, r - 1], body[last, j + 1], body[last, j]);         // nose
            Quad(0, body[0, j], body[0, j + 1], body[0, r - 1], body[0, r]);                     // tail
        }

        // --- Cabin: glass, roof, and slats over the engine ---
        const int Around = 18;
        var cabin = new Vector3[56, Around + 1];
        float Cz(float i) => Mathf.Lerp(-1.75f, 1.02f, i / 55f);
        for (int i = 0; i < 56; i++)
            for (int j = 0; j <= Around; j++)
            {
                float z = Cz(i), a = j * Mathf.PI / Around, c = Mathf.Cos(a), s = Mathf.Sin(a);
                cabin[i, j] = new Vector3(-Curve(CabinAt, z) * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.72f), 0.12f + (Curve(RoofAt, z) - 0.12f) * Mathf.Pow(Mathf.Max(s, 0f), 0.9f), z);
            }
        Grid(cabin, (i, j) =>
        {
            float z = Cz(i + 0.5f), a = Mathf.Min(j + 0.5f, Around - j - 0.5f) * 180f / Around;
            if (a > 40f && a < 50f) return 0;                                    // frame
            if (a < 40f) return z > -0.60f && z < 0.72f && !(z > -0.14f && z < -0.08f) ? 1 : 0;
            if (z > 0.14f) return 1;                                             // windscreen
            if (z > -0.58f) return 0;                                            // roof
            if (z > -1.42f) return i % 2 == 0 ? 2 : 0;                           // slats
            return 0;
        });

        // --- Under the body and inside the wheel arches ---
        Box(2, 0.62f, -0.43f, 0.13f, -2.1f, 1.0f);
        Box(2, 0.62f, -0.43f, -0.02f, 1.0f, 2.05f, 0.62f, 1.0f, 1.8f);
        Box(2, 0.88f, -0.435f, -0.38f, -0.96f, 1.01f);
        Box(2, 0.70f, -0.435f, -0.38f, 1.79f, 2.12f);
        foreach (float axle in new[] { FrontAxle, RearAxle })
            for (int k = 0; k < 24; k++)
            {
                float a0 = Mathf.Lerp(-0.5f, Mathf.PI + 0.5f, k / 24f), a1 = Mathf.Lerp(-0.5f, Mathf.PI + 0.5f, (k + 1) / 24f);
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 P(float a, float x) => new Vector3(s * x, WheelY + Mathf.Sin(a) * ArchRadius, axle + Mathf.Cos(a) * ArchRadius);
                    float Out(float a) => SideX(WheelY + Mathf.Sin(a) * ArchRadius, axle + Mathf.Cos(a) * ArchRadius);
                    TwoSided(2, P(a0, 0.55f), P(a1, 0.55f), P(a1, Out(a1) - 0.004f), P(a0, Out(a0) - 0.004f));
                }
            }

        // --- Front ---
        Box(2, 0.78f, -0.45f, -0.415f, 1.75f, 2.31f, 0.78f, 1.75f, 2.29f);                // splitter
        Box(2, 0.36f, -0.31f, -0.17f, 2.1f, 2.262f);                                      // air intakes
        foreach (float s in new[] { -1f, 1f })
        {
            Box(2, 0.12f, -0.32f, -0.13f, 1.85f, 2.20f, 0.12f, 1.85f, 2.17f, s * 0.66f);
            Patch(2, s, 0.42f, 0.80f, 1.74f, 2.05f, 0.14f, 0.004f);                          // lamps, lying on the bonnet
            Patch(3, s, 0.46f, 0.77f, 1.90f, 2.02f, 0.14f, 0.008f);
            Box(2, 0.12f, 0.10f, 0.222f, 1.18f, 1.36f, 0.12f, 1.16f, 1.28f, s * 0.36f);        // bonnet vents
            // Mirrors
            Box(2, 0.05f, 0.18f, 0.31f, 0.55f, 0.62f, x: s * 0.89f);
            Box(0, 0.085f, 0.29f, 0.385f, 0.52f, 0.66f, 0.07f, 0.53f, 0.63f, s * 0.95f);
            Box(1, 0.07f, 0.305f, 0.37f, 0.512f, 0.525f, x: s * 0.95f);
            // Side: air intake, skirt
            Box(2, 0.05f, -0.20f, 0.12f, -0.90f, -0.72f, 0.045f, -0.86f, -0.60f, s * 0.915f);
            Box(2, 0.035f, -0.445f, -0.385f, -0.95f, 1.0f, 0.03f, x: s * 0.915f);
            // Rear: lamps, diffuser fins, exhausts
            Box(4, 0.26f, 0.205f, 0.245f, -2.29f, -2.2f, x: s * 0.47f);
            Box(2, 0.17f, -0.10f, 0.02f, -2.275f, -2.2f, x: s * 0.55f);
            for (int i = 0; i < 3; i++) Box(2, 0.012f, -0.42f, -0.19f, -2.36f, -1.9f, 0.012f, -2.28f, -1.9f, s * (0.14f + i * 0.2f));
            Tube(3 - 2, 0.065f, 0.065f, -2.33f, -2.2f, false, s * 0.11f, -0.10f);
            Tube(2, 0.050f, 0.050f, -2.335f, -2.2f, false, s * 0.11f, -0.10f);
            // Wing
            Box(2, 0.018f, 0.34f, 0.62f, -2.12f, -1.88f, 0.018f, -2.20f, -2.0f, s * 0.48f);
            Box(2, 0.012f, 0.53f, 0.70f, -2.34f, -1.96f, x: s * 0.90f);
        }
        Box(4, 0.22f, 0.215f, 0.235f, -2.28f, -2.2f);
        Box(2, 0.80f, 0.16f, 0.29f, -2.262f, -2.2f);                                      // dark band round the rear lamps
        Box(2, 0.74f, -0.43f, -0.19f, -2.24f, -1.8f, 0.74f, -2.262f, -1.8f);              // diffuser
        Box(0, 0.90f, 0.615f, 0.650f, -2.30f, -1.98f, 0.90f, -2.30f, -2.02f);             // wing

        // --- Door lines ---
        foreach (float s in new[] { -1f, 1f })
        {
            Line(s, 0.70f, -0.33f, 0.62f, 0.19f);
            Line(s, -0.52f, -0.33f, -0.60f, 0.24f);
            Line(s, 0.70f, -0.33f, -0.52f, -0.33f);
            TwoSided(2, Skin(s, 0.06f, -0.30f), Skin(s, 0.06f, -0.16f), Skin(s, 0.085f, -0.16f), Skin(s, 0.085f, -0.30f));      // handle
        }
    }

    // Height of the top of the body
    static float Deck(float x, float z)
    {
        float w = Curve(WidthAt, z) - 0.12f, s = Curve(ShoulderAt, z);
        return Mathf.Lerp(s, Curve(MiddleAt, z), Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(1f - x / w) * 1.3f));
    }

    // A piece lying on top of the body, swept back towards the outside
    void Patch(int part, float side, float x0, float x1, float z0, float z1, float sweep, float lift)
    {
        const int n = 8;
        Vector3 P(int i, int j)
        {
            float u = i / (float)n, v = j / (float)n, x = Mathf.Lerp(x0, x1, u), z = Mathf.Lerp(Mathf.Lerp(z0, z1, 0.35f * (1f - u)), z1, v) - sweep * u * u;
            x = Mathf.Min(x, Curve(WidthAt, z) - 0.125f);
            return new Vector3(side * x, Deck(x, z) + lift, z);
        }
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++) TwoSided(part, P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j));
    }

    static Vector3 Skin(float side, float y, float z) => new Vector3(side * (SideX(y, z) + 0.004f), y, z);

    // Thin dark line that follows the side of the car
    void Line(float side, float z0, float y0, float z1, float y1)
    {
        Vector2 d = new Vector2(z1 - z0, y1 - y0).normalized * 0.005f, n = new Vector2(-d.y, d.x);
        for (int i = 0; i < 16; i++)
        {
            Vector2 a = Vector2.Lerp(new Vector2(z0, y0), new Vector2(z1, y1), i / 16f), b = Vector2.Lerp(new Vector2(z0, y0), new Vector2(z1, y1), (i + 1) / 16f);
            TwoSided(2, Skin(side, a.y - n.y, a.x - n.x), Skin(side, b.y - n.y, b.x - n.x), Skin(side, b.y + n.y, b.x + n.x), Skin(side, a.y + n.y, a.x + n.x));
        }
    }

    void SportWheel()
    {
        const int n = 40;
        float R = wheelRadius;
        Vector3 At(float x, float r, float a) => new Vector3(x, Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        // Spun shape: pairs of sideways position and radius
        void Spin(int part, params float[] q)
        {
            for (int k = 0; k < n; k++)
            {
                float a0 = k * Mathf.PI * 2 / n, a1 = (k + 1) * Mathf.PI * 2 / n;
                for (int i = 0; i < q.Length / 2 - 1; i++)
                    TwoSided(part, At(q[i * 2], q[i * 2 + 1], a0), At(q[i * 2], q[i * 2 + 1], a1), At(q[i * 2 + 2], q[i * 2 + 3], a1), At(q[i * 2 + 2], q[i * 2 + 3], a0));
            }
        }
        Spin(2, -0.115f, R * 0.73f, -0.138f, R * 0.80f, -0.138f, R * 0.90f, -0.118f, R * 0.985f, -0.06f, R, 0.06f, R, 0.118f, R * 0.985f, 0.138f, R * 0.90f, 0.138f, R * 0.80f, 0.115f, R * 0.73f);
        Spin(0, 0.118f, R * 0.755f, 0.124f, R * 0.72f, 0.08f, R * 0.68f, -0.08f, R * 0.68f, -0.124f, R * 0.72f, -0.118f, R * 0.755f);      // rim
        Spin(2, 0f, 0f, 0f, R * 0.70f);
        foreach (float s in new[] { -1f, 1f })
        {
            Spin(1, s * 0.035f, R * 0.16f, s * 0.035f, R * 0.52f, s * 0.02f, R * 0.52f);                 // brake disc
            Spin(0, s * 0.02f, R * 0.17f, s * 0.112f, R * 0.15f, s * 0.118f, R * 0.11f, s * 0.118f, 0f);  // hub
            for (int k = 0; k < 10; k++)
            {
                // Five pairs of spokes
                float a = (k / 2) * Mathf.PI * 0.4f + (k % 2 == 0 ? -0.17f : 0.17f), i0 = (k / 2) * Mathf.PI * 0.4f + (k % 2 == 0 ? -0.30f : 0.30f);
                Vector3 A(float w) => At(s * 0.110f, R * 0.12f, i0 + w * 2.2f); Vector3 B(float w) => At(s * 0.122f, R * 0.71f, a + w * 0.7f);
                Vector3 In(Vector3 v) => new Vector3(v.x - s * 0.045f, v.y, v.z);
                Vector3 p0 = A(-0.08f), p1 = A(0.08f), q0 = B(-0.08f), q1 = B(0.08f);
                TwoSided(0, p0, q0, q1, p1);
                TwoSided(0, p0, In(p0), In(q0), q0);
                TwoSided(0, p1, q1, In(q1), In(p1));
            }
        }
    }
}
