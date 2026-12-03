using System.Collections.Generic;
using UnityEngine;

// Inside of the sports car: seats, dashboard, gauges, gear gate, doors, pedals.
public static partial class SportsCarBuilder
{
    static readonly Vector3 WheelAt = new Vector3(-0.36f, 0.165f, 0.24f), GaugeAt = new Vector3(-0.36f, 0.222f, 0.425f), StickAt = new Vector3(0f, -0.175f, 0.13f), HandAt = new Vector3(0.075f, -0.10f, -0.22f);
    static readonly Quaternion WheelTurn = Quaternion.Euler(22, 0, 0), GaugeTurn = Quaternion.Euler(13, 0, 0);
    const float GateY = -0.075f;                         // top of the gear gate, StickHeight above the pivot
    static readonly Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;

    static void Interior(MeshMaker m)
    {
        Lining(m);
        Floor(m);
        Door(m, -1f); Door(m, 1f);
        Dash(m);
        Gauges(m);
        Console(m);
        Seat(m, -0.36f); Seat(m, 0.36f);
        Overhead(m);
    }

    // Roof lining, pillars, window edges
    static void Lining(MeshMaker m)
    {
        CabGrid(out var z, out var a, out var part, out var under);
        var outer = CabPoints(z, a, -0.001f);
        var inner = CabPoints(z, a, -0.024f);
        bool Solid(int i, int j) => i >= 0 && j >= 0 && i < z.Count - 1 && j < a.Count - 1 && part[i, j] != Glass && z[i] > -0.72f;
        m.Grid(inner, (i, j) => Solid(i, j) && !under[i, j] ? Suede : -1, true);
        for (int i = 0; i < z.Count - 1; i++)
            for (int j = 0; j < a.Count - 1; j++)
            {
                if (part[i, j] != Glass || under[i, j]) continue;
                if (Solid(i - 1, j)) m.Sheet(Rubber, outer[i, j], outer[i, j + 1], inner[i, j + 1], inner[i, j]);
                if (Solid(i + 1, j)) m.Sheet(Rubber, outer[i + 1, j], outer[i + 1, j + 1], inner[i + 1, j + 1], inner[i + 1, j]);
                if (Solid(i, j - 1)) m.Sheet(Rubber, outer[i, j], outer[i + 1, j], inner[i + 1, j], inner[i, j]);
                if (Solid(i, j + 1)) m.Sheet(Rubber, outer[i, j + 1], outer[i + 1, j + 1], inner[i + 1, j + 1], inner[i, j + 1]);
            }
    }

    static void Floor(MeshMaker m)
    {
        m.Box(Carpet, new Vector3(0, -0.392f, 0.16f), new Vector3(1.62f, 0.02f, 1.66f), 0.005f);
        m.Box(Carpet, new Vector3(0, -0.10f, 0.975f), new Vector3(1.58f, 0.66f, 0.02f), 0.005f);
        m.Box(Carpet, new Vector3(0, -0.34f, 0.89f), new Vector3(1.58f, 0.02f, 0.26f), Quaternion.Euler(-32, 0, 0), 0.005f);
        // Mats with a coloured edge
        foreach (float s in new[] { -0.39f, 0.39f })
        {
            m.Loft(Carpet, Slab(new Vector3(s, -0.381f, 0.42f), 0.22f, 0.30f, 0.05f, 0.008f));
            m.Loft(Stitch, Slab(new Vector3(s, -0.382f, 0.42f), 0.226f, 0.306f, 0.055f, 0.007f));
            m.Box(Alu, new Vector3(s, -0.372f, 0.36f), new Vector3(0.16f, 0.004f, 0.10f), 0.002f);
            for (int k = 0; k < 6; k++) m.Box(Rubber, new Vector3(s, -0.369f, 0.325f + k * 0.014f), new Vector3(0.14f, 0.004f, 0.005f), 0.001f);
        }
        // Wall behind the seats, with a small window
        var wall = new List<Vector3> { new Vector3(-0.78f, -0.39f, -0.66f), new Vector3(-0.78f, 0.15f, -0.66f) };
        for (int i = 0; i <= 30; i++) { Vector3 p = Cab(-0.66f, Mathf.Lerp(10f, 170f, i / 30f), -0.012f); p.z = -0.66f; wall.Add(p); }
        wall.Add(new Vector3(0.78f, 0.15f, -0.66f)); wall.Add(new Vector3(0.78f, -0.39f, -0.66f));
        m.Extrude(Suede, Z * -0.03f, wall.ToArray());
        m.Side(Carpet, -0.76f, 0.76f, -0.50f, -0.39f, -0.655f, 0.05f, -0.67f, 0.05f, -0.67f, -0.39f);
        m.Loft(Gloss, new[] { MeshMaker.Rect(new Vector3(0, 0.44f, -0.660f), X, Y, 0.34f, 0.050f, 0.03f, 4), MeshMaker.Rect(new Vector3(0, 0.44f, -0.650f), X, Y, 0.33f, 0.042f, 0.026f, 4) });
        for (int k = -3; k <= 3; k++) m.Box(Plastic, new Vector3(k * 0.10f, 0.16f, -0.655f), new Vector3(0.07f, 0.16f, 0.02f), Quaternion.identity, 0.008f);
        // Roll hoop
        var hoop = new List<Vector3[]>();
        for (int i = 0; i <= 40; i++)
        {
            float t = Mathf.Lerp(-1f, 1f, i / 40f), k = Mathf.Pow(1f - Mathf.Pow(Mathf.Abs(t), 4f), 0.5f);
            Vector3 p = new Vector3(t * 0.70f, -0.1f + 0.63f * k, -0.63f);
            hoop.Add(MeshMaker.Oval(p, Vector3.Lerp(Y, X, Mathf.Pow(Mathf.Abs(t), 3f)).normalized, Z, 0.019f, 0.019f, 12));
        }
        m.Loft(Gun, hoop);
    }

    // Thin rounded plate lying flat
    static Vector3[][] Slab(Vector3 c, float hw, float hl, float round, float thick) => new[]
    {
        MeshMaker.Rect(c - Y * thick * 0.5f, X, Z, hw, hl, round, 5), MeshMaker.Rect(c + Y * thick * 0.2f, X, Z, hw, hl, round, 5), MeshMaker.Rect(c + Y * thick * 0.5f, X, Z, hw - thick * 0.3f, hl - thick * 0.3f, round, 5)
    };

    static float DoorTop(float z) => Edge(Mathf.Min(z, 0.5f)) - 0.022f;

    static void Door(MeshMaker m, float side)
    {
        var zs = Steps(-0.68f, 0.95f, 0.025f);
        Vector2[] prof =
        {
            new Vector2(0f, 0.262f), new Vector2(0.006f, 0.266f), new Vector2(0.020f, 0.258f), new Vector2(0.028f, 0.235f), new Vector2(0.034f, 0.195f), new Vector2(0.040f, 0.172f), new Vector2(0.034f, 0.166f),
            new Vector2(0.026f, 0.160f), new Vector2(0.028f, 0.11f), new Vector2(0.030f, 0.05f), new Vector2(0.034f, 0.025f),
            new Vector2(0.060f, 0.012f), new Vector2(0.100f, 0.006f), new Vector2(0.112f, -0.004f), new Vector2(0.112f, -0.026f), new Vector2(0.096f, -0.040f), new Vector2(0.050f, -0.052f), new Vector2(0.034f, -0.066f),
            new Vector2(0.030f, -0.12f), new Vector2(0.030f, -0.20f), new Vector2(0.048f, -0.225f), new Vector2(0.056f, -0.25f), new Vector2(0.056f, -0.32f), new Vector2(0.066f, -0.385f)
        };
        var g = new Vector3[zs.Count, prof.Length];
        for (int i = 0; i < zs.Count; i++)
        {
            float z = zs[i], top = DoorTop(z), arm = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.50f, -0.30f, z)) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.40f, 0.22f, z));
            float rise = 0.05f * Mathf.InverseLerp(-0.1f, 0.4f, z);
            for (int j = 0; j < prof.Length; j++)
            {
                float x = prof[j].x, y = prof[j].y;
                if (j >= 10 && j <= 17) { x = Mathf.Lerp(Mathf.Min(x, 0.034f), x, arm); y += rise * arm; }
                if (y > 0.15f) y += Deck(top, z) - 0.25f;
                g[i, j] = new Vector3(side * (top - x), y, z);
            }
        }
        m.Grid(g, (i, j) => j < 5 ? Leather : j < 7 ? Carbon : j < 10 ? Tan : j < 17 ? Leather : j < 19 ? Suede : Plastic, side > 0);
        // Stitching along the top and the arm rest
        foreach (int j in new[] { 4, 12 })
            for (int i = 4; i < zs.Count - 5; i++)
            {
                if (j == 12 && (zs[i] < -0.32f || zs[i] > 0.24f)) continue;
                Vector3 p = g[i, j], q = g[i + 1, j], n = new Vector3(-side, 0.5f, 0) * 0.0012f;
                if (j == 12) n = Y * 0.0015f;
                for (int k = 0; k < 2; k++) m.Rod(Stitch, Vector3.Lerp(p, q, k * 0.5f + 0.06f) + n, Vector3.Lerp(p, q, k * 0.5f + 0.40f) + n, 0.0013f, 0.0013f, 5);
            }
        float xi = DoorTop(0f);
        // Opening handle, pull grip, switches, speaker, pocket
        m.Loft(Gloss, new[] { MeshMaker.Rect(new Vector3(side * (xi - 0.020f), 0.10f, 0.26f), Z, Y, 0.065f, 0.026f, 0.024f, 6), MeshMaker.Rect(new Vector3(side * (xi - 0.033f), 0.10f, 0.26f), Z, Y, 0.062f, 0.023f, 0.022f, 6) });
        m.Loft(Alu, new[] { MeshMaker.Rect(new Vector3(side * (xi - 0.034f), 0.10f, 0.29f), Z, Y, 0.008f, 0.012f, 0.005f, 3), MeshMaker.Rect(new Vector3(side * (xi - 0.045f), 0.102f, 0.27f), Z, Y, 0.022f, 0.011f, 0.008f, 3), MeshMaker.Rect(new Vector3(side * (xi - 0.047f), 0.102f, 0.265f), Z, Y, 0.020f, 0.009f, 0.007f, 3) });
        m.Bar(Alu, 0.0095f, 12, new Vector3(side * (xi - 0.03f), 0.085f, -0.02f), new Vector3(side * (xi - 0.068f), 0.088f, 0.0f), new Vector3(side * (xi - 0.074f), 0.092f, 0.06f), new Vector3(side * (xi - 0.068f), 0.096f, 0.12f), new Vector3(side * (xi - 0.03f), 0.10f, 0.14f));
        for (int k = 0; k < 2; k++) m.Box(Gloss, new Vector3(side * (xi - 0.078f), 0.037f + k * 0.007f, 0.10f + k * 0.045f), new Vector3(0.022f, 0.010f, 0.032f), Quaternion.Euler(-14, 0, 0), 0.004f);
        Vector3 sp = new Vector3(side * (xi - 0.028f), -0.15f, 0.30f);
        m.Lathe(Alu, sp, -X * side, 40, 0, 0.078f, 0.010f, 0.076f, 0.013f, 0.072f, 0.008f, 0.069f);
        m.Lathe(Dark, sp, -X * side, 40, 0, 0.070f, 0.006f, 0.069f, 0.010f, 0.03f, 0.011f, 0f);
        for (int r = 1; r <= 4; r++)
            for (int k = 0; k < r * 7; k++)
            {
                float a = k * Mathf.PI * 2 / (r * 7);
                m.Ball(Gun, sp + new Vector3(-side * 0.0085f, Mathf.Cos(a) * r * 0.0155f, Mathf.Sin(a) * r * 0.0155f), Vector3.one * 0.0032f, 6);
            }
        m.Side(Plastic, side * (xi - 0.115f), side * (xi - 0.105f), -0.42f, -0.36f, -0.44f, -0.27f, 0.10f, -0.25f, 0.16f, -0.36f);
        m.Box(Alu, new Vector3(side * 0.80f, -0.374f, 0.12f), new Vector3(0.05f, 0.012f, 0.9f), 0.004f);      // sill plate
    }

    static void Dash(MeshMaker m)
    {
        // One shape from door to door
        Vector2[] prof =
        {
            new Vector2(0.97f, 0.10f), new Vector2(0.965f, 0.215f), new Vector2(0.93f, 0.228f), new Vector2(0.80f, 0.230f), new Vector2(0.62f, 0.230f), new Vector2(0.50f, 0.226f), new Vector2(0.455f, 0.217f), new Vector2(0.432f, 0.200f), new Vector2(0.425f, 0.180f),
            new Vector2(0.432f, 0.150f), new Vector2(0.440f, 0.128f), new Vector2(0.432f, 0.122f), new Vector2(0.428f, 0.112f), new Vector2(0.432f, 0.094f), new Vector2(0.440f, 0.088f), new Vector2(0.452f, 0.050f), new Vector2(0.475f, 0.000f), new Vector2(0.505f, -0.045f), new Vector2(0.55f, -0.075f), new Vector2(0.62f, -0.09f), new Vector2(0.97f, -0.09f)
        };
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= 80; i++)
        {
            float x = Mathf.Lerp(-0.785f, 0.785f, i / 80f), k = Mathf.Pow(Mathf.Abs(x) / 0.785f, 2f), mid = Mathf.Exp(-x * x / 0.018f);
            var r = new Vector3[prof.Length];
            for (int j = 0; j < prof.Length; j++)
            {
                float z = prof[j].x, y = prof[j].y;
                if (z < 0.7f) z += 0.03f * k * Mathf.InverseLerp(0.7f, 0.45f, z) - (j >= 8 ? 0.012f * mid : 0f);
                r[j] = new Vector3(x, y, z);
            }
            rings.Add(r);
        }
        m.Loft(Leather, rings, true, (i, j) => j >= 10 && j < 14 ? Carbon : j >= 14 && j < 18 ? Tan : j >= 18 ? Plastic : j <= 5 ? Suede : Leather);
        // Stitches along the front edge of the top
        for (int i = 0; i < 80; i++)
            for (int k = 0; k < 2; k++)
            {
                Vector3 p = rings[i][7], q = rings[i + 1][7], n = new Vector3(0, 0.0008f, -0.0012f);
                m.Rod(Stitch, Vector3.Lerp(p, q, k * 0.5f + 0.06f) + n, Vector3.Lerp(p, q, k * 0.5f + 0.40f) + n, 0.0013f, 0.0013f, 5);
            }
        // Round air vents
        foreach (float x in new[] { -0.665f, -0.085f, 0.085f, 0.665f })
        {
            Vector3 c = new Vector3(x, 0.170f, 0.418f + 0.03f * Mathf.Pow(Mathf.Abs(x) / 0.785f, 2f) - 0.008f * Mathf.Exp(-x * x / 0.018f));
            Vector3 d = new Vector3(x < -0.3f ? 0.1f : x > 0.3f ? -0.1f : 0f, 0.10f, -1f).normalized, u = Vector3.Cross(d, Vector3.Cross(Y, d)).normalized;
            Quaternion t = Quaternion.LookRotation(d, Y);
            m.Lathe(Alu, c, d, 40, -0.03f, 0.041f, 0.012f, 0.040f, 0.016f, 0.037f, 0.016f, 0.034f, 0.010f, 0.032f);
            m.Lathe(Gloss, c, d, 40, 0.012f, 0.033f, -0.01f, 0.031f, -0.01f, 0f);
            for (int k = 0; k < 12; k++) m.Box(Dark, c + t * (Quaternion.Euler(0, 0, k * 30f) * new Vector3(0, 0.019f, 0.004f)), new Vector3(0.003f, 0.026f, 0.010f), t * Quaternion.Euler(0, 0, k * 30f) * Quaternion.Euler(0, 35, 0), 0.0008f);
            m.Lathe(Gun, c, d, 24, 0.0f, 0.010f, 0.013f, 0.010f, 0.015f, 0.008f, 0.015f, 0f);
        }
        // Glove box
        float gx = 0.42f;
        m.Loft(Tan, new[] { MeshMaker.Rect(new Vector3(gx, 0.030f, 0.474f), X, new Vector3(0, 1, -0.42f).normalized, 0.20f, 0.040f, 0.016f, 4), MeshMaker.Rect(new Vector3(gx, 0.026f, 0.462f), X, new Vector3(0, 1, -0.42f).normalized, 0.197f, 0.038f, 0.015f, 4), MeshMaker.Rect(new Vector3(gx, 0.025f, 0.459f), X, new Vector3(0, 1, -0.42f).normalized, 0.192f, 0.034f, 0.013f, 4) });
        m.Box(Alu, new Vector3(gx, 0.048f, 0.450f), new Vector3(0.05f, 0.010f, 0.010f), 0.003f);
        Text(m, Alu, "GT-6", new Vector3(0.50f, 0.108f, 0.4395f), X, Y, 0.016f, 0.0028f);
        // Screen in the middle, standing on the dash
        Vector3 sc = new Vector3(0f, 0.058f, 0.398f);
        Vector3 su = new Vector3(0, 1f, 0.30f).normalized, sn = Vector3.Cross(X, su).normalized;
        if (sn.z > 0) sn = -sn;
        Vector3 S(float x, float y, float z) => sc + X * x + su * y + sn * z;
        m.Loft(Gloss, new[] { MeshMaker.Rect(S(0, 0, -0.02f), X, su, 0.118f, 0.066f, 0.010f, 4), MeshMaker.Rect(S(0, 0, 0.010f), X, su, 0.118f, 0.066f, 0.010f, 4), MeshMaker.Rect(S(0, 0, 0.012f), X, su, 0.116f, 0.064f, 0.009f, 4) });
        m.Sheet(Screen, S(-0.110f, -0.058f, 0.0126f), S(-0.110f, 0.058f, 0.0126f), S(0.110f, 0.058f, 0.0126f), S(0.110f, -0.058f, 0.0126f));
        void Strip(int p, float x0, float y0, float x1, float y1, float w)
        {
            Vector2 d = new Vector2(x1 - x0, y1 - y0).normalized, n = new Vector2(-d.y, d.x) * w * 0.5f;
            m.Sheet(p, S(x0 - n.x, y0 - n.y, 0.0131f), S(x1 - n.x, y1 - n.y, 0.0131f), S(x1 + n.x, y1 + n.y, 0.0131f), S(x0 + n.x, y0 + n.y, 0.0131f));
        }
        // A little map, and a column of numbers
        Strip(Cyan, -0.10f, -0.02f, -0.055f, -0.005f, 0.0035f); Strip(Cyan, -0.055f, -0.005f, -0.03f, 0.03f, 0.0035f); Strip(Cyan, -0.03f, 0.03f, 0.02f, 0.045f, 0.0035f);
        foreach (var (x0, y0, x1, y1) in new[] { (-0.10f, 0.03f, 0.02f, -0.03f), (-0.08f, 0.05f, -0.06f, -0.05f), (-0.02f, 0.05f, 0.0f, -0.05f), (-0.10f, -0.04f, 0.02f, -0.045f) }) Strip(Gun, x0, y0, x1, y1, 0.0016f);
        Strip(White, 0.035f, -0.05f, 0.035f, 0.05f, 0.0008f);
        Text(m, White, "21.5", S(0.072f, 0.034f, 0.0131f), X, su, 0.018f, 0.0022f);
        Text(m, Cyan, "FM 98.3", S(0.073f, 0.006f, 0.0131f), X, su, 0.010f, 0.0012f);
        for (int k = 0; k < 9; k++) { float h = 0.006f + 0.016f * Mathf.Abs(Mathf.Sin(k * 1.7f)); Strip(Cyan, 0.048f + k * 0.0065f, -0.045f, 0.048f + k * 0.0065f, -0.045f + h, 0.0042f); }
        // Column and stalks behind the steering wheel
        Vector3 back = WheelTurn * Z;
        m.Lathe(Plastic, WheelAt + back * 0.055f, back, 28, 0f, 0f, 0f, 0.036f, 0.01f, 0.042f, 0.12f, 0.052f, 0.20f, 0.06f);
        foreach (float s in new[] { -1f, 1f })
        {
            Vector3 a = WheelAt + back * 0.078f, side = X * s;
            m.Rod(Plastic, a + side * 0.03f, a + side * 0.085f - Y * 0.004f, 0.0075f, 0.007f, 12);
            m.Loft(Plastic, new[] { MeshMaker.Oval(a + side * 0.08f, Y, Z, 0.007f, 0.007f, 14), MeshMaker.Oval(a + side * 0.10f, Y, Z, 0.013f, 0.008f, 14), MeshMaker.Oval(a + side * 0.145f, Y, Z, 0.013f, 0.008f, 14), MeshMaker.Oval(a + side * 0.15f, Y, Z, 0.008f, 0.005f, 14) });
            m.Box(White, a + side * 0.125f - back * 0.0082f, new Vector3(0.012f, 0.002f, 0.001f), WheelTurn, 0.0003f);
        }
        // Foot rest and steering shaft in the footwell
        m.Box(Alu, new Vector3(-0.61f, -0.27f, 0.82f), new Vector3(0.07f, 0.20f, 0.012f), Quaternion.Euler(-32, 0, 0), 0.004f);
        for (int k = 0; k < 5; k++) m.Box(Rubber, new Vector3(-0.61f, -0.33f + k * 0.026f, 0.772f + k * 0.0163f + 0.006f), new Vector3(0.055f, 0.010f, 0.010f), Quaternion.Euler(-32, 0, 0), 0.002f);
        m.Box(Dark, new Vector3(-0.36f, -0.04f, 0.80f), new Vector3(0.36f, 0.05f, 0.10f), 0.01f);
    }

    static Vector3 G(float x, float y, float z) => GaugeAt + GaugeTurn * new Vector3(x, y, z);

    static void Gauges(MeshMaker m)
    {
        Vector3 gx = GaugeTurn * X, gy = GaugeTurn * Y, n = GaugeTurn * -Z;
        // Hood round the dials
        var pod = new List<Vector3[]>();
        Vector3[] Ring(float z, float hw, float hh, float over)
        {
            var r = MeshMaker.Oval(G(0, 0, z), gx, gy, hw, hh, 64, 2.9f);
            for (int i = 0; i < r.Length; i++) r[i] -= GaugeTurn * Z * (over * Mathf.Max(0f, (r[i].y - GaugeAt.y) / hh));
            return r;
        }
        pod.Add(Ring(0.10f, 0.188f, 0.072f, 0f)); pod.Add(Ring(0.03f, 0.196f, 0.083f, 0f)); pod.Add(Ring(-0.03f, 0.198f, 0.086f, 0.03f)); pod.Add(Ring(-0.052f, 0.197f, 0.085f, 0.04f)); pod.Add(Ring(-0.058f, 0.193f, 0.081f, 0.042f));
        pod.Add(Ring(-0.054f, 0.189f, 0.077f, 0.040f)); pod.Add(Ring(0.0f, 0.184f, 0.073f, 0f)); pod.Add(Ring(0.006f, 0.183f, 0.072f, 0f));
        m.Loft(Leather, pod, false, (i, j) => i >= 5 ? Plastic : Leather);
        m.Loft(Face, new[] { MeshMaker.Oval(G(0, 0, 0.006f), gx, gy, 0.187f, 0.075f, 64, 2.9f), MeshMaker.Oval(G(0, 0, 0.0045f), gx, gy, 0.187f, 0.075f, 64, 2.9f) });
        for (int i = 2; i < 64; i++)                                                                       // stitches on the hood
        {
            Vector3 p = pod[3][i], q = pod[3][(i + 1) % 64];
            if (p.y < GaugeAt.y + 0.02f) continue;
            m.Rod(Stitch, Vector3.Lerp(p, q, 0.1f) + gy * 0.0009f, Vector3.Lerp(p, q, 0.75f) + gy * 0.0009f, 0.0013f, 0.0013f, 5);
        }

        // Round dial with ticks and numbers
        void Dial(float cx, float r, int big, int small, System.Func<int, string> label, float redFrom, float textSize)
        {
            m.Lathe(Alu, G(cx, 0, 0.004f), n, 64, 0f, r + 0.004f, 0.010f, r + 0.004f, 0.012f, r + 0.002f, 0.011f, r, 0.002f, r - 0.001f);
            m.Lathe(Face, G(cx, 0, 0.004f), n, 64, 0f, r, 0.002f, r, 0.002f, 0f);
            int total = big * small;
            for (int i = 0; i <= total; i++)
            {
                float t = i / (float)total, a = (225f - 270f * t) * Mathf.Deg2Rad;
                bool main = i % small == 0;
                Vector3 d = gx * Mathf.Cos(a) + gy * Mathf.Sin(a), e = gx * -Mathf.Sin(a) + gy * Mathf.Cos(a), c = G(cx, 0, 0.0014f);
                float r0 = r * (main ? 0.82f : 0.89f), w = main ? 0.0012f : 0.0005f;
                m.Sheet(t >= redFrom ? Red : White, c + d * r0 - e * w, c + d * r0 + e * w, c + d * r * 0.96f + e * w, c + d * r * 0.96f - e * w);
                if (main) Text(m, t >= redFrom ? Red : White, label(i / small), c + d * r * 0.665f, gx, gy, textSize, textSize * 0.14f);
            }
            if (redFrom < 1f)
                for (int i = 0; i < 12; i++)
                {
                    float a0 = (225f - 270f * Mathf.Lerp(redFrom, 1f, i / 12f)) * Mathf.Deg2Rad, a1 = (225f - 270f * Mathf.Lerp(redFrom, 1f, (i + 1) / 12f)) * Mathf.Deg2Rad;
                    Vector3 d0 = gx * Mathf.Cos(a0) + gy * Mathf.Sin(a0), d1 = gx * Mathf.Cos(a1) + gy * Mathf.Sin(a1), c = G(cx, 0, 0.0012f);
                    m.Sheet(Red, c + d0 * r * 0.94f, c + d0 * r * 0.985f, c + d1 * r * 0.985f, c + d1 * r * 0.94f);
                }
        }
        Dial(0f, 0.066f, 9, 5, i => i.ToString(), 7.6f / 9f, 0.0115f);
        Dial(0.124f, 0.053f, 8, 4, i => (i * 40).ToString(), 2f, 0.0068f);
        Text(m, White, "RPM X1000", G(0, 0.022f, 0.0014f), gx, gy, 0.0046f, 0.0007f);
        Text(m, White, "KM/H", G(0.124f, -0.030f, 0.0014f), gx, gy, 0.0055f, 0.0008f);
        // Left: fuel and heat as bars in one ring
        m.Lathe(Alu, G(-0.124f, 0, 0.004f), n, 64, 0f, 0.057f, 0.010f, 0.057f, 0.012f, 0.055f, 0.011f, 0.053f, 0.002f, 0.052f);
        m.Lathe(Face, G(-0.124f, 0, 0.004f), n, 64, 0f, 0.053f, 0.002f, 0.053f, 0.002f, 0f);
        for (int s = -1; s <= 1; s += 2)
            for (int i = 0; i < 12; i++)
            {
                float a0 = (s * (20f + i * 11.5f) + 90f) * Mathf.Deg2Rad, a1 = (s * (28.5f + i * 11.5f) + 90f) * Mathf.Deg2Rad;
                Vector3 c = G(-0.124f, 0, 0.0014f), d0 = gx * Mathf.Cos(a0) + gy * Mathf.Sin(a0), d1 = gx * Mathf.Cos(a1) + gy * Mathf.Sin(a1);
                int p = s < 0 ? (i > 9 ? Red : i < 3 ? Gun : White) : (i < 2 ? Red : i < 5 ? Gun : Cyan);
                m.Sheet(p, c + d0 * 0.041f, c + d0 * 0.048f, c + d1 * 0.048f, c + d1 * 0.041f);
            }
        Text(m, White, "FUEL", G(-0.124f, 0.012f, 0.0014f), gx, gy, 0.0075f, 0.001f);
        Text(m, White, "OIL", G(-0.124f, -0.012f, 0.0014f), gx, gy, 0.0075f, 0.001f);
        m.Lathe(Gloss, G(0.124f, 0, 0.001f), n, 20, 0f, 0.008f, 0.005f, 0.007f, 0.006f, 0f);
        m.Lathe(Gloss, G(0f, 0, 0.001f), n, 20, 0f, 0.010f, 0.005f, 0.009f, 0.006f, 0f);
        // Warning lamps
        for (int k = 0; k < 4; k++) m.Box(k == 1 ? Red : k == 2 ? Cyan : Gun, G(-0.018f + k * 0.012f, -0.0735f + 0.004f, 0.0012f), new Vector3(0.006f, 0.0025f, 0.0006f), GaugeTurn, 0.0002f);
    }

    static void NeedleShape(MeshMaker m, float r)
    {
        m.Extrude(Red, Z * 0.0012f, new Vector3(-0.0022f, -r * 0.22f, -0.006f), new Vector3(0.0022f, -r * 0.22f, -0.006f), new Vector3(0.0006f, r * 0.90f, -0.006f), new Vector3(-0.0006f, r * 0.90f, -0.006f));
        m.Lathe(Gloss, new Vector3(0, 0, -0.004f), -Z, 24, 0f, 0.009f, 0.005f, 0.008f, 0.006f, 0.006f, 0.006f, 0f);
    }

    static void Console(MeshMaker m)
    {
        // Tunnel between the seats, rising to the dash
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= 50; i++)
        {
            float z = Mathf.Lerp(-0.60f, 0.52f, i / 50f);
            float top = MeshMaker.Curve(z, -0.60f, -0.105f, -0.30f, -0.105f, -0.14f, -0.080f, 0.0f, GateY - 0.003f, 0.25f, GateY - 0.003f, 0.36f, -0.045f, 0.46f, 0.02f, 0.52f, 0.05f);
            float hw = MeshMaker.Curve(z, -0.60f, 0.115f, 0f, 0.108f, 0.3f, 0.115f, 0.52f, 0.135f);
            rings.Add(MeshMaker.Rect(new Vector3(0, (top - 0.39f) * 0.5f, z), X, Y, hw, (top + 0.39f) * 0.5f, 0.022f, 5));
        }
        // Columns 0-5 are the right top corner, 6-11 the left one
        m.Loft(Leather, rings, true, (i, j) => j == 5 ? Carbon : j == 11 || j == 23 ? Tan : Leather);
        for (int s = -1; s <= 1; s += 2)
            for (int i = 1; i < 49; i++)
            {
                Vector3 p = rings[i][s > 0 ? 2 : 9], q = rings[i + 1][s > 0 ? 2 : 9], up = new Vector3(s, 1, 0) * 0.0009f;
                for (int k = 0; k < 2; k++) m.Rod(Stitch, Vector3.Lerp(p, q, k * 0.5f + 0.06f) + up, Vector3.Lerp(p, q, k * 0.5f + 0.40f) + up, 0.0013f, 0.0013f, 5);
            }

        // Gear gate: a metal plate with real slots. R, then 1/2, 3/4, 5/6.
        const float col = 0.028f, half = 0.006f, throwZ = 0.036f, depth = 0.006f;
        Vector3 o = new Vector3(0, GateY, StickAt.z);
        float left = -2f * col - 0.022f, right = col + 0.022f, front = throwZ + 0.018f, back = -front;
        float cx = (left + right) * 0.5f, hwp = (right - left) * 0.5f;
        void Plate(float x0, float x1, float z0, float z1) => m.Box(Alu, o + new Vector3((x0 + x1) * 0.5f, depth * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, depth, z1 - z0), 0.0008f);
        m.Box(Dark, o + new Vector3(cx, -0.004f, 0), new Vector3(hwp * 2, 0.006f, front * 2), 0.001f);
        float[] cols = { -2f * col, -col, 0f, col };
        Plate(left, right, throwZ + half, front);                     // front and back edges
        Plate(left, right, back, -throwZ - half);
        Plate(left, cols[0] - half, -throwZ - half, throwZ + half);
        Plate(cols[3] + half, right, -throwZ - half, throwZ + half);
        for (int i = 0; i < 3; i++)
        {
            Plate(cols[i] + half, cols[i + 1] - half, half, throwZ + half);
            if (i > 0) Plate(cols[i] + half, cols[i + 1] - half, -throwZ - half, -half);
        }
        Plate(cols[0] - half, cols[1] - half, -throwZ - half, -half); // reverse has no lower slot
        string[] names = { "R", "1", "3", "5", "2", "4", "6" };
        for (int i = 0; i < 7; i++)
        {
            float x = i < 4 ? cols[i] : cols[i - 3], z = i < 4 ? throwZ + half + 0.0065f : -throwZ - half - 0.0065f;
            Text(m, i == 0 ? Red : Gloss, names[i], o + new Vector3(x, depth + 0.0004f, z), X, Z, 0.0085f, 0.0014f);
        }
        foreach (float sx in new[] { left + 0.005f, right - 0.005f })
            foreach (float sz in new[] { back + 0.005f, front - 0.005f }) m.Lathe(Gun, o + new Vector3(sx, depth - 0.0005f, sz), Y, 12, 0, 0.0032f, 0.0012f, 0.003f, 0.0016f, 0.002f, 0.0008f, 0.0016f, 0.0008f, 0f);
        m.Loft(Gloss, new[] { MeshMaker.Rect(o + new Vector3(cx, -0.003f, 0), X, Z, hwp + 0.005f, front + 0.005f, 0.004f, 3), MeshMaker.Rect(o + new Vector3(cx, 0.002f, 0), X, Z, hwp + 0.005f, front + 0.005f, 0.004f, 3), MeshMaker.Rect(o + new Vector3(cx, 0.003f, 0), X, Z, hwp + 0.001f, front + 0.001f, 0.002f, 3), MeshMaker.Rect(o + new Vector3(cx, -0.002f, 0), X, Z, hwp, front, 0.002f, 3) }, false);

        // Climate knobs and buttons on the slope
        float Top(float z) => MeshMaker.Curve(z, 0.25f, GateY - 0.003f, 0.36f, -0.045f, 0.46f, 0.02f, 0.52f, 0.05f);
        Vector3 nUp = new Vector3(0, 1f, -0.5f).normalized;
        for (int k = -1; k <= 1; k++)
        {
            Vector3 c = new Vector3(k * 0.062f, Top(0.36f) - 0.002f, 0.36f);
            m.Lathe(Gloss, c, nUp, 32, 0f, 0.024f, 0.004f, 0.023f, 0.005f, 0.019f);
            m.Lathe(Alu, c, nUp, 32, 0.002f, 0.018f, 0.016f, 0.0172f, 0.019f, 0.015f, 0.019f, 0f);
            for (int i = 0; i < 24; i++) { Vector3 t = Vector3.Cross(nUp, X), d = X * Mathf.Cos(i * 0.2618f) + t * Mathf.Sin(i * 0.2618f); m.Rod(Gun, c + nUp * 0.004f + d * 0.0178f, c + nUp * 0.015f + d * 0.0173f, 0.0007f, 0.0007f, 4); }
            m.Box(White, c + nUp * 0.0192f + Vector3.Cross(X, nUp) * -0.009f, new Vector3(0.0018f, 0.0006f, 0.010f), Quaternion.LookRotation(Vector3.Cross(X, nUp), nUp), 0.0002f);
        }
        for (int k = 0; k < 6; k++)
        {
            float z = 0.295f;
            m.Box(k == 5 ? Red : Gloss, new Vector3(-0.0725f + k * 0.029f, Top(z) + 0.003f, z), new Vector3(0.023f, 0.010f, 0.016f), Quaternion.Euler(-22, 0, 0), 0.003f);
            if (k < 5) m.Box(White, new Vector3(-0.0725f + k * 0.029f, Top(z) + 0.0084f, z), new Vector3(0.008f, 0.0008f, 0.0016f), Quaternion.Euler(-22, 0, 0), 0.0002f);
        }
        // Cup holder, hand brake slot, arm rest
        Vector3 cup = new Vector3(-0.035f, -0.094f, -0.07f);
        m.Lathe(Alu, cup, Y, 40, 0f, 0.044f, 0.014f, 0.042f, 0.017f, 0.039f, 0.014f, 0.036f, 0.0f, 0.035f);
        m.Lathe(Dark, cup, Y, 40, 0.004f, 0f, 0.004f, 0.037f, 0.012f, 0.037f);
        m.Box(Gloss, new Vector3(HandAt.x, -0.094f, -0.12f), new Vector3(0.036f, 0.016f, 0.26f), 0.006f);
        m.Loft(Tan, new[] { MeshMaker.Rect(new Vector3(-0.005f, -0.115f, -0.44f), X, Z, 0.092f, 0.145f, 0.03f, 6), MeshMaker.Rect(new Vector3(-0.005f, -0.085f, -0.44f), X, Z, 0.094f, 0.147f, 0.03f, 6), MeshMaker.Rect(new Vector3(-0.005f, -0.074f, -0.44f), X, Z, 0.088f, 0.141f, 0.028f, 6), MeshMaker.Rect(new Vector3(-0.005f, -0.070f, -0.44f), X, Z, 0.07f, 0.123f, 0.024f, 6) });
    }

    static void SteeringShape(MeshMaker m)
    {
        // Rim, flat at the bottom
        const int n = 120;
        const float R = 0.172f;
        Vector3 P(int i) { float a = i * Mathf.PI * 2 / n; return new Vector3(Mathf.Sin(a) * R, Mathf.Max(Mathf.Cos(a) * R, -0.138f - 0.004f * Mathf.Cos(Mathf.Sin(a) * 4f)), 0f); }
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= n; i++)
        {
            Vector3 p = P(i % n), t = (P((i + 1) % n) - P((i + n - 1) % n)).normalized, d = Vector3.Cross(t, Z).normalized;
            if (Vector3.Dot(d, p) < 0f) d = -d;
            float deg = Mathf.Abs(Mathf.DeltaAngle(0f, i * 360f / n)), grip = Mathf.Exp(-Mathf.Pow((deg - 68f) / 10f, 2f)) * 0.0035f;
            rings.Add(MeshMaker.Oval(p, d, Z, 0.0145f + grip * 0.6f, 0.0165f + grip, 20));
        }
        m.Loft(Leather, rings, false, (i, j) => { float deg = Mathf.Abs(Mathf.DeltaAngle(0f, (i + 0.5f) * 360f / n)); return deg < 4.6f ? Stitch : deg > 40f && deg < 122f ? Suede : Leather; });
        // Stitches round the inside of the rim
        for (int i = 0; i < n; i++)
        {
            Vector3 p = P(i), d = -p.normalized * 0.0146f;
            m.Rod(Stitch, p + d + new Vector3(0, 0, 0.003f), p + d - new Vector3(0, 0, 0.003f) + (P((i + 1) % n) - p) * 0.4f, 0.0009f, 0.0009f, 4);
        }
        // Spokes
        void Spoke(Vector3 from, Vector3 to, float w0, float w1, int part)
        {
            var s = new List<Vector3[]>();
            Vector3 f = (to - from).normalized, w = Vector3.Cross(f, Z).normalized;
            for (int i = 0; i <= 12; i++)
            {
                float t = i / 12f;
                Vector3 c = Vector3.Lerp(from, to, t) + Z * (0.010f * Mathf.Sin(t * Mathf.PI));
                s.Add(MeshMaker.Rect(c, w, Z, MeshMaker.Curve(t, 0f, w0, 0.5f, Mathf.Min(w0, w1) * 0.82f, 1f, w1), Mathf.Lerp(0.007f, 0.005f, t), 0.003f, 2));
            }
            m.Loft(part, s);
        }
        foreach (float s in new[] { -1f, 1f })
        {
            Spoke(new Vector3(s * 0.03f, -0.004f, 0.022f), new Vector3(s * 0.160f, 0.010f, 0.002f), 0.026f, 0.020f, Gun);
            Spoke(new Vector3(s * 0.018f, -0.03f, 0.022f), new Vector3(s * 0.040f, -0.134f, 0.002f), 0.013f, 0.011f, Gun);
            // Thumb buttons
            m.Loft(Gloss, new[] { MeshMaker.Rect(new Vector3(s * 0.092f, 0.004f, 0.016f), X, Y, 0.024f, 0.016f, 0.006f, 3), MeshMaker.Rect(new Vector3(s * 0.092f, 0.004f, 0.003f), X, Y, 0.022f, 0.014f, 0.005f, 3) });
            for (int k = 0; k < 2; k++) m.Box(Plastic, new Vector3(s * 0.092f, -0.003f + k * 0.014f, 0.002f), new Vector3(0.030f, 0.010f, 0.006f), 0.002f);
            m.Box(White, new Vector3(s * 0.092f, -0.003f, -0.0012f), new Vector3(0.008f, 0.0015f, 0.0008f), 0.0002f);
            m.Box(White, new Vector3(s * 0.092f, 0.011f, -0.0012f), new Vector3(0.0015f, 0.006f, 0.0008f), 0.0002f);
        }
        // Middle with badge, start button, mode switch
        m.Lathe(Leather, new Vector3(0, 0, 0.05f), -Z, 56, 0f, 0.03f, 0.015f, 0.052f, 0.040f, 0.056f, 0.052f, 0.053f, 0.059f, 0.044f, 0.063f, 0.030f, 0.064f, 0.022f);
        m.Lathe(Alu, new Vector3(0, 0, -0.0125f), -Z, 40, -0.003f, 0.0235f, 0.0025f, 0.023f, 0.0035f, 0.021f, 0.0025f, 0.019f);
        m.Lathe(Caliper, new Vector3(0, 0, -0.0125f), -Z, 40, -0.001f, 0.020f, 0.0022f, 0.019f, 0.0026f, 0f);
        Text(m, Alu, "GT", new Vector3(0, 0, -0.0157f), X, Y, 0.013f, 0.0022f);
        Vector3 st = new Vector3(-0.058f, -0.052f, 0.018f);
        m.Lathe(Alu, st, -Z, 32, 0f, 0.016f, 0.010f, 0.0155f, 0.012f, 0.0135f, 0.010f, 0.012f);
        m.Lathe(Caliper, st, -Z, 32, 0f, 0.0122f, 0.011f, 0.0118f, 0.013f, 0.009f, 0.0135f, 0f);
        Vector3 md = new Vector3(0.058f, -0.052f, 0.018f);
        m.Lathe(Gloss, md, -Z, 32, 0f, 0.016f, 0.010f, 0.015f, 0.011f, 0f);
        m.Box(Alu, md + new Vector3(0, 0, -0.014f), new Vector3(0.006f, 0.024f, 0.009f), Quaternion.Euler(0, 0, 25), 0.002f);
        m.Bar(Gun, 0.006f, 8, st, new Vector3(-0.04f, -0.03f, 0.03f)); m.Bar(Gun, 0.006f, 8, md, new Vector3(0.04f, -0.03f, 0.03f));
    }

    // Gear stick; the pivot is under the gate
    static void StickShape(MeshMaker m)
    {
        m.Rod(Alu, Vector3.zero, new Vector3(0, 0.20f, 0), 0.0052f, 0.0046f, 20);
        m.Lathe(Gun, new Vector3(0, 0.106f, 0), Y, 24, 0f, 0.0053f, 0.002f, 0.0075f, 0.008f, 0.0075f, 0.010f, 0.0053f);
        m.Lathe(Alu, new Vector3(0, 0.184f, 0), Y, 32, 0f, 0.0046f, 0.002f, 0.0100f, 0.010f, 0.0115f, 0.013f, 0.010f);
        // Round knob with the gear pattern on top
        m.Lathe(Leather, new Vector3(0, 0.194f, 0), Y, 40, 0f, 0.0105f, 0.004f, 0.0155f, 0.012f, 0.0215f, 0.022f, 0.0245f, 0.032f, 0.0232f, 0.040f, 0.0185f, 0.0435f, 0.0150f);
        m.Lathe(Alu, new Vector3(0, 0.194f, 0), Y, 40, 0.0425f, 0.0160f, 0.0448f, 0.0156f, 0.0455f, 0.0146f, 0.0448f, 0.0138f);
        m.Lathe(Gloss, new Vector3(0, 0.194f, 0), Y, 40, 0.0430f, 0.0145f, 0.0447f, 0.0140f, 0.0449f, 0f);
        Vector3 o = new Vector3(0, 0.2393f, 0);
        void L(float x0, float z0, float x1, float z1) { Vector3 a = o + new Vector3(x0, 0, z0), b = o + new Vector3(x1, 0, z1), d = (b - a).normalized * 0.0003f, e = Vector3.Cross(d, Y).normalized * 0.0003f; m.Sheet(White, a - d - e, a - d + e, b + d + e, b + d - e); }
        const float c = 0.0046f, h = 0.0040f;
        L(-2 * c + c * 0.5f, 0, c + c * 0.5f, 0);
        for (int i = 0; i < 4; i++) { float x = (i - 2) * c + c * 0.5f; L(x, i == 0 ? 0 : -h, x, h); Text(m, i == 0 ? Red : White, "R135"[i].ToString(), o + new Vector3(x, 0.0001f, h + 0.0028f), X, Z, 0.0032f, 0.0006f); if (i > 0) Text(m, White, "0246"[i].ToString(), o + new Vector3(x, 0.0001f, -h - 0.0028f), X, Z, 0.0032f, 0.0006f); }
        for (int i = 0; i < 28; i++)
        {
            float a = i * Mathf.PI / 14f;
            Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), t = new Vector3(-d.z, 0, d.x) * 0.0016f;
            m.Rod(Stitch, new Vector3(0, 0.217f, 0) + d * 0.02465f - t, new Vector3(0, 0.217f, 0) + d * 0.02465f + t, 0.0006f, 0.0006f, 4);
        }
    }

    static void HandbrakeShape(MeshMaker m)
    {
        Vector3 d = new Vector3(0, 0.16f, 1f).normalized;
        m.Loft(Leather, new[] { MeshMaker.Oval(d * 0.03f, X, Y, 0.012f, 0.012f, 16), MeshMaker.Oval(d * 0.09f, X, Y, 0.012f, 0.013f, 16), MeshMaker.Oval(d * 0.15f, X, Y, 0.015f, 0.017f, 16), MeshMaker.Oval(d * 0.21f, X, Y, 0.0145f, 0.016f, 16), MeshMaker.Oval(d * 0.222f, X, Y, 0.012f, 0.013f, 16) });
        m.Lathe(Alu, d * 0.218f, d, 20, 0f, 0.0125f, 0.006f, 0.012f, 0.008f, 0.007f, 0.016f, 0.007f, 0.018f, 0.005f, 0.018f, 0f);
        m.Rod(Dark, -d * 0.02f, d * 0.04f, 0.011f, 0.011f, 14);
    }

    // Pedal hanging from its pivot. Width, height of the plate.
    static void PedalShape(MeshMaker m, float w, float h)
    {
        Quaternion t = Quaternion.Euler(-28, 0, 0);
        Vector3 c = new Vector3(0, -0.20f, -0.045f);
        m.Bar(Dark, 0.008f, 8, Vector3.zero, new Vector3(0, -0.09f, 0.0f), c + new Vector3(0, 0, 0.004f));
        m.Box(Alu, c, new Vector3(w, h, 0.010f), t, 0.004f);
        int n = Mathf.RoundToInt(h / 0.017f);
        for (int i = 0; i < n; i++) m.Box(Rubber, c + t * new Vector3(0, (i - (n - 1) * 0.5f) * 0.016f, -0.0055f), new Vector3(w * 0.82f, 0.009f, 0.005f), t, 0.0015f);
    }

    static void Seat(MeshMaker m, float sx)
    {
        float[] S = { 0f, 0.06f, 0.12f, 0.25f, 0.38f, 0.46f, 0.52f, 0.62f, 0.75f, 0.84f, 0.89f, 0.93f, 0.97f, 1f };
        float[] zt = { 0.175f, 0.190f, 0.15f, 0.0f, -0.17f, -0.265f, -0.320f, -0.385f, -0.465f, -0.515f, -0.540f, -0.557f, -0.572f, -0.585f };
        float[] yt = { -0.245f, -0.195f, -0.170f, -0.195f, -0.225f, -0.222f, -0.165f, -0.03f, 0.14f, 0.26f, 0.33f, 0.385f, 0.44f, 0.480f };
        float[] wt = { 0.225f, 0.235f, 0.243f, 0.248f, 0.250f, 0.248f, 0.248f, 0.252f, 0.255f, 0.232f, 0.175f, 0.135f, 0.125f, 0.100f };
        float[] bt = { 0.010f, 0.020f, 0.035f, 0.058f, 0.062f, 0.066f, 0.070f, 0.080f, 0.075f, 0.045f, 0.025f, 0.015f, 0.012f, 0.0f };
        float At(float[] t, float s) { var q = new float[S.Length * 2]; for (int i = 0; i < S.Length; i++) { q[i * 2] = S[i]; q[i * 2 + 1] = t[i]; } return MeshMaker.Curve(s, q); }
        const int N = 36, B = 14, V = 150;
        var rings = new List<Vector3[]>();
        Vector3 Mid(float s, out Vector3 n)
        {
            float s0 = Mathf.Max(0, s - 0.012f), s1 = Mathf.Min(1, s + 0.012f);
            Vector3 d = new Vector3(0, At(yt, s1) - At(yt, s0), At(zt, s1) - At(zt, s0)).normalized;
            n = new Vector3(0, -d.z, d.y);
            return new Vector3(sx, At(yt, s), At(zt, s));
        }
        Vector3 Surface(float s, float u, float lift)
        {
            Vector3 p = Mid(s, out Vector3 n);
            float au = Mathf.Abs(u), w = At(wt, s), b = At(bt, s);
            float bulge = b * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.50f, 0.82f, au)) - (b + 0.03f) * Mathf.Pow(Mathf.InverseLerp(0.84f, 1f, au), 2.2f);
            // Pillows across the middle, deep line beside them
            bool pad = s > 0.10f && s < 0.83f;
            if (pad && au < 0.56f) bulge += -0.007f * Mathf.Pow(Mathf.Abs(Mathf.Cos(s * 60f)), 5f) + 0.003f;
            if (pad) bulge -= 0.007f * Mathf.Exp(-Mathf.Pow((au - 0.56f) / 0.025f, 2f));
            return p + X * (u * w) + n * (bulge + lift);
        }
        for (int v = 0; v <= V; v++)
        {
            float s = v / (float)V;
            Vector3 p = Mid(s, out Vector3 n);
            var r = new Vector3[N + 1 + B];
            for (int j = 0; j <= N; j++) r[j] = Surface(s, Mathf.Sin((j / (float)N - 0.5f) * Mathf.PI) * 0.35f + (j / (float)N * 2f - 1f) * 0.65f, 0f);
            float thick = MeshMaker.Curve(s, 0f, 0.03f, 0.2f, 0.07f, 0.5f, 0.10f, 0.8f, 0.07f, 1f, 0.035f);
            for (int j = 0; j < B; j++)
            {
                float u = 1f - (j + 1f) / (B + 1f) * 2f, k = Mathf.Pow(1f - Mathf.Pow(Mathf.Abs(u), 3f), 0.6f);
                r[N + 1 + j] = p + X * (u * At(wt, s) * 1.0f) - n * (0.035f + thick * k);
            }
            rings.Add(r);
        }
        m.Loft(Leather, rings, true, (i, j) =>
        {
            float s = (i + 0.5f) / V;
            if (j >= N + 1 || j == N) return Carbon;
            float u = (j + 0.5f) / N, au = Mathf.Abs(Mathf.Sin((u - 0.5f) * Mathf.PI) * 0.35f + (u * 2f - 1f) * 0.65f);
            return s > 0.10f && s < 0.83f && au < 0.56f ? Tan : Leather;
        });
        // Stitched lines
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 110; i++)
            {
                float s0 = 0.10f + i * 0.73f / 110f, s1 = s0 + 0.0042f;
                m.Rod(Stitch, Surface(s0, side * 0.60f, 0.0007f), Surface(s1, side * 0.60f, 0.0007f), 0.0012f, 0.0012f, 4);
            }
        // Belt slots and shoulder belts
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 hole = Surface(0.855f, side * 0.42f, 0.002f);
            m.Loft(Alu, new[] { MeshMaker.Rect(hole + new Vector3(0, -0.004f, -0.006f), X, Y, 0.036f, 0.016f, 0.012f, 4), MeshMaker.Rect(hole + new Vector3(0, -0.002f, 0.004f), X, Y, 0.034f, 0.014f, 0.011f, 4) });
            var strap = new Vector3[40, 2];
            for (int i = 0; i < 40; i++)
            {
                float t = i / 39f, s = Mathf.Lerp(0.855f, 0.50f, t), u = side * Mathf.Lerp(0.42f, 0.20f, Mathf.SmoothStep(0, 1, t));
                for (int k = 0; k < 2; k++) strap[i, k] = Surface(s, u, 0.010f) + X * ((k * 2 - 1) * 0.023f);
            }
            m.Grid(strap, (i, j) => Belt); m.Grid(strap, (i, j) => Belt, true);
            Vector3 adj = Surface(0.66f, side * 0.31f, 0.013f);
            m.Box(Gun, adj, new Vector3(0.060f, 0.026f, 0.006f), Quaternion.Euler(-25, 0, 0), 0.002f);
        }
        Vector3 bk = Surface(0.47f, 0f, 0.016f);
        m.Lathe(Gun, bk, new Vector3(0, 1f, 1f), 32, 0f, 0.033f, 0.010f, 0.032f, 0.014f, 0.026f, 0.014f, 0f);
        m.Lathe(Red, bk, new Vector3(0, 1f, 1f), 24, 0.012f, 0.012f, 0.016f, 0.011f, 0.017f, 0f);
        for (int side = -1; side <= 1; side += 2)
        {
            var lap = new Vector3[14, 2];
            for (int i = 0; i < 14; i++)
            {
                float u = side * Mathf.Lerp(0.10f, 0.93f, i / 13f);
                for (int k = 0; k < 2; k++) lap[i, k] = Surface(0.455f, u, 0.012f) + new Vector3(0, 0.6f, 0.8f) * ((k * 2 - 1) * 0.022f);
            }
            m.Grid(lap, (i, j) => Belt); m.Grid(lap, (i, j) => Belt, true);
        }
        // Headrest badge, rails
        Text(m, Stitch, "GT", Surface(0.935f, 0f, 0.003f), -X, (Surface(0.96f, 0, 0) - Surface(0.91f, 0, 0)).normalized, 0.026f, 0.0035f);
        foreach (float s in new[] { -0.17f, 0.17f })
        {
            m.Box(Gun, new Vector3(sx + s, -0.372f, -0.10f), new Vector3(0.035f, 0.022f, 0.52f), 0.005f);
            m.Side(Dark, sx + s - 0.006f, sx + s + 0.006f, 0.10f, -0.365f, 0.10f, -0.25f, -0.22f, -0.29f, -0.30f, -0.365f);
        }
    }

    static void Overhead(MeshMaker m)
    {
        // Mirror
        Vector3 c = new Vector3(0.0f, 0.475f, 0.22f);
        Quaternion t = Quaternion.Euler(8, 12, 0);
        Vector3 r = t * X, u = t * Y, f = t * Z;
        m.Loft(Gloss, new[] { MeshMaker.Rect(c + f * 0.026f, r, u, 0.06f, 0.018f, 0.015f, 5), MeshMaker.Rect(c + f * 0.014f, r, u, 0.105f, 0.030f, 0.022f, 5), MeshMaker.Rect(c, r, u, 0.112f, 0.034f, 0.024f, 5), MeshMaker.Rect(c - f * 0.004f, r, u, 0.110f, 0.032f, 0.023f, 5) });
        m.Loft(Mirror, new[] { MeshMaker.Rect(c - f * 0.003f, r, u, 0.104f, 0.027f, 0.019f, 5), MeshMaker.Rect(c - f * 0.0045f, r, u, 0.104f, 0.027f, 0.019f, 5) });
        m.Bar(Gloss, 0.008f, 10, c + f * 0.02f, c + new Vector3(0, 0.035f, 0.045f), new Vector3(0, CabY(0f, 0.22f) - 0.008f, 0.22f));
        // Sun visors, lamp, grab handles
        foreach (float s in new[] { -0.33f, 0.33f })
        {
            Vector3 vc = new Vector3(s * 0.92f, CabY(s, 0.09f) - 0.046f, 0.045f), vd = new Vector3(0, 0.28f, -1f).normalized;
            m.Loft(Suede, new[] { MeshMaker.Rect(vc, X, vd, 0.135f, 0.050f, 0.02f, 5), MeshMaker.Rect(vc + Y * 0.010f, X, vd, 0.138f, 0.052f, 0.02f, 5), MeshMaker.Rect(vc + Y * 0.016f, X, vd, 0.130f, 0.046f, 0.02f, 5) });
            Vector3 g = Cab(-0.1f, s < 0 ? 50f : 130f, -0.028f);
            m.Bar(Plastic, 0.008f, 10, Cab(-0.02f, s < 0 ? 46f : 134f, -0.02f), Cab(-0.04f, s < 0 ? 47f : 133f, -0.05f), Cab(-0.18f, s < 0 ? 47f : 133f, -0.05f), Cab(-0.20f, s < 0 ? 46f : 134f, -0.02f));
        }
        m.Box(Plastic, new Vector3(0, CabY(0, 0.02f) - 0.032f, 0.0f), new Vector3(0.12f, 0.018f, 0.10f), 0.006f);
        m.Box(Alu, new Vector3(0, CabY(0, 0.02f) - 0.042f, 0.0f), new Vector3(0.06f, 0.004f, 0.03f), 0.002f);
    }
}
