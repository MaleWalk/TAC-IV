using System.Collections.Generic;
using UnityEngine;

// Twin-engine fighter jet built in code.
// Parts: body, glass, engine, darker paint, missiles, engine glow.
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class AircraftModel : MonoBehaviour
{
    static readonly float[] Width = { -6.3f, 0.42f, -4f, 0.70f, 0f, 0.82f, 3f, 0.76f, 4.6f, 0.63f, 5.8f, 0.45f, 6.8f, 0.24f, 7.35f, 0.10f, 7.6f, 0.015f };
    static readonly float[] Top = { -6.3f, 0.32f, -4f, 0.60f, -1f, 0.86f, 1.6f, 0.98f, 3f, 0.80f, 4.4f, 0.62f, 5.6f, 0.44f, 6.8f, 0.14f, 7.6f, -0.09f };
    static readonly float[] Bottom = { -6.3f, -0.30f, -3f, -0.55f, 1f, -0.66f, 3.5f, -0.68f, 5.2f, -0.56f, 6.6f, -0.36f, 7.6f, -0.12f };

    void Awake()
    {
        var m = new MeshMaker();
        Vector3 X = Vector3.right, Y = Vector3.up;

        // Body
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= 70; i++)
        {
            float z = Mathf.Lerp(-6.3f, 7.6f, i / 70f), t = MeshMaker.Curve(z, Top), b = MeshMaker.Curve(z, Bottom);
            rings.Add(MeshMaker.Oval(new Vector3(0, (t + b) * 0.5f, z), X, Y, MeshMaker.Curve(z, Width), (t - b) * 0.5f, 28, Mathf.Lerp(2.5f, 2f, Mathf.InverseLerp(4f, 7f, z))));
        }
        m.Loft(0, rings, true, (i, j) => i >= 62 ? 3 : 0);                      // dark nose cone
        m.Rod(2, new Vector3(0, -0.10f, 7.5f), new Vector3(0, -0.10f, 8.1f), 0.018f, 0.008f, 8);

        // Canopy and the windscreen frame
        var canopy = new List<Vector3[]>();
        for (int i = 0; i <= 30; i++)
        {
            float z = Mathf.Lerp(1.5f, 5.65f, i / 30f);
            float h = MeshMaker.Curve(z, 1.5f, 0.99f, 2.2f, 1.22f, 3.2f, 1.47f, 4.1f, 1.53f, 4.9f, 1.22f, 5.65f, 0.43f);
            float w = MeshMaker.Curve(z, 1.5f, 0.12f, 2.4f, 0.40f, 3.5f, 0.50f, 4.4f, 0.48f, 5.2f, 0.30f, 5.65f, 0.04f);
            const float low = 0.35f;
            canopy.Add(MeshMaker.Oval(new Vector3(0, low, z), X, Y, w, h - low, 24));
        }
        m.Loft(1, canopy, true, (i, j) => i == 22 || i <= 2 ? 0 : 1);
        m.Side(0, -0.012f, 0.012f, -0.9f, 0.85f, -0.35f, 1.16f, -0.15f, 1.16f, 0.1f, 0.9f);              // aerial
        m.Side(0, -0.012f, 0.012f, 2.0f, -0.65f, 1.75f, -0.92f, 1.6f, -0.92f, 1.6f, -0.65f);
        m.Lathe(0, new Vector3(0, 0.40f, 5.95f), new Vector3(0, 1f, 0.2f), 10, 0, 0.012f, 0.14f, 0.012f, 0.14f, 0f);

        m.Mirror(() =>
        {
            // Air intake and engine housing
            var pod = new List<Vector3[]>();
            float[] zs = { 2.75f, 2.4f, 1.6f, 0.6f, -0.8f, -2.2f, -3.6f, -5f, -6.0f, -6.35f };
            foreach (float z in zs)
            {
                float u = Mathf.InverseLerp(2.75f, -6.35f, z);
                var c = new Vector3(Mathf.Lerp(1.10f, 0.66f, Mathf.SmoothStep(0, 1, u)), MeshMaker.Curve(z, -6.35f, 0f, -2f, -0.04f, 2.75f, -0.16f), z);
                float hw = MeshMaker.Curve(z, -6.35f, 0.60f, -4f, 0.68f, -1f, 0.60f, 1.5f, 0.42f, 2.75f, 0.36f), hh = MeshMaker.Curve(z, -6.35f, 0.56f, -3f, 0.66f, 0.5f, 0.60f, 2.75f, 0.52f);
                var r = MeshMaker.Oval(c, X, Y, hw, hh, 28, Mathf.Lerp(5f, 2f, Mathf.SmoothStep(0, 1, u)));
                if (z > 2.3f) for (int i = 0; i < r.Length; i++) r[i].z += (r[i].y - c.y) * 0.55f + (c.x - r[i].x) * 0.35f;      // slanted mouth
                pod.Add(r);
            }
            m.Loft(0, pod, false);
            // Inside of the intake: a lip, then a dark tunnel
            var mouth = new List<Vector3[]>();
            foreach (var (k, back) in new[] { (1f, 0f), (0.92f, 0.015f), (0.90f, 0.12f), (0.80f, 0.8f), (0.02f, 0.82f) })
            {
                Vector3 c = Vector3.zero;
                foreach (var q in pod[0]) c += q;
                c /= pod[0].Length;
                var r = new Vector3[pod[0].Length];
                for (int i = 0; i < r.Length; i++) r[i] = c + (pod[0][i] - c) * k + Vector3.back * back;
                mouth.Add(r);
            }
            mouth.Reverse();
            InsideOut(m, mouth);
            m.Box(0, new Vector3(0.78f, -0.02f, 1.9f), new Vector3(0.10f, 0.50f, 1.6f), 0.03f);              // joins it to the body

            // Engine nozzle: overlapping petals outside, dark tunnel with a glow inside
            m.Lathe(2, new Vector3(0.66f, 0, -6.30f), Vector3.back, 24, 0f, 0.58f, 0.12f, 0.59f, 0.14f, 0.555f, 1.05f, 0.43f, 1.07f, 0.41f, 0.9f, 0.40f, 0.3f, 0.46f, 0.0f, 0.46f);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f;
                Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                m.Rod(3, new Vector3(0.66f, 0, -6.46f) + d * 0.555f, new Vector3(0.66f, 0, -7.33f) + d * 0.433f, 0.022f, 0.016f, 5);
            }
            m.Lathe(5, new Vector3(0.66f, 0, -6.62f), Vector3.back, 20, 0f, 0f, 0f, 0.44f, 0.02f, 0.44f, 0.02f, 0.30f, 0.10f, 0.10f, 0.12f, 0f);

            // Front wing edge, wings, flaps
            m.Extrude(0, Y * 0.05f, new Vector3(0.62f, 0.26f, 4.35f), new Vector3(0.95f, 0.22f, 3.3f), new Vector3(1.45f, 0.16f, 2.2f), new Vector3(1.75f, 0.10f, 1.35f), new Vector3(0.6f, 0.10f, 1.0f));
            Vector3 rf = new Vector3(1.0f, 0.08f, 1.75f), rb = new Vector3(1.0f, 0.08f, -3.7f), tf = new Vector3(5.12f, 0.0f, -1.75f), tb = new Vector3(5.12f, 0.0f, -3.35f);
            m.Wing(0, rf, rb, tf, tb, 0.26f, 0.09f, Y);
            Vector3 On(float u, float w, float y) { Vector3 q = Vector3.Lerp(Vector3.Lerp(rf, tf, u), Vector3.Lerp(rb, tb, u), w); q.y += y * Mathf.Lerp(0.085f, 0.030f, u); return q; }
            void Seam(float u0, float w0, float u1, float w1)
            {
                foreach (float s in new[] { 1f, -1f })
                    m.Rod(3, On(u0, w0, s * (w0 > 0.6f ? 0.95f : 1.5f)), On(u1, w1, s * (w1 > 0.6f ? 0.95f : 1.5f)), 0.010f, 0.010f, 4);
            }
            Seam(0.10f, 0.74f, 0.52f, 0.74f); Seam(0.56f, 0.74f, 0.94f, 0.74f);
            Seam(0.10f, 0.74f, 0.10f, 0.99f); Seam(0.54f, 0.74f, 0.54f, 0.99f); Seam(0.94f, 0.74f, 0.94f, 0.99f);

            // Tail fins
            m.Wing(0, new Vector3(0.92f, 0.05f, -4.1f), new Vector3(0.92f, 0.05f, -6.6f), new Vector3(3.15f, -0.06f, -6.1f), new Vector3(3.15f, -0.06f, -7.2f), 0.15f, 0.05f, Y);
            Vector3 lean = new Vector3(0.95f, -0.3f, 0).normalized;
            m.Wing(0, new Vector3(0.86f, 0.35f, -3.5f), new Vector3(0.86f, 0.35f, -6.35f), new Vector3(1.72f, 2.9f, -5.85f), new Vector3(1.72f, 2.9f, -7.0f), 0.17f, 0.06f, lean);
            m.Rod(3, new Vector3(1.66f, 2.75f, -5.5f), new Vector3(1.66f, 2.75f, -7.1f), 0.05f, 0.035f, 8);
            m.Extrude(3, lean * 0.14f, new Vector3(1.10f, 1.2f, -6.05f), new Vector3(1.47f, 2.3f, -6.55f), new Vector3(1.48f, 2.3f, -6.57f), new Vector3(1.11f, 1.2f, -6.07f));

            // Missiles on the wing tips and under the wings
            Missile(m, new Vector3(5.22f, 0.0f, -2.4f), 3.0f, 0.075f);
            m.Box(0, new Vector3(5.16f, 0.0f, -2.6f), new Vector3(0.10f, 0.06f, 1.7f), 0.02f);
            m.Side(0, 3.36f, 3.46f, 0.1f, -0.02f, -0.2f, -0.36f, -1.6f, -0.36f, -2.1f, -0.02f);
            Missile(m, new Vector3(3.41f, -0.45f, -0.7f), 3.5f, 0.09f);
            // Rack for three bombs (the bombs are in Bomb.cs)
            m.Side(0, 2.14f, 2.26f, 0.8f, 0f, 0.5f, -0.45f, -1.9f, -0.45f, -2.4f, 0f);
            m.Lathe(0, new Vector3(2.2f, -0.52f, 0.65f), Vector3.back, 16, 0f, 0f, 0.06f, 0.05f, 0.22f, 0.085f, 2.1f, 0.085f, 2.35f, 0.05f, 2.4f, 0f);
            foreach (float z in new[] { -0.22f, -0.58f })
            {
                m.Box(2, new Vector3(2.2f, -0.60f, z), new Vector3(0.10f, 0.06f, 0.06f), 0.01f);
                m.Box(2, new Vector3(2.30f, -0.54f, z), new Vector3(0.06f, 0.08f, 0.06f), 0.01f);
                m.Box(2, new Vector3(2.10f, -0.54f, z), new Vector3(0.06f, 0.08f, 0.06f), 0.01f);
            }

            // Cannon opening, wheel doors, panel lines, vents
            m.Rod(2, new Vector3(0.40f, 0.16f, 5.55f), new Vector3(0.355f, 0.15f, 6.15f), 0.055f, 0.04f, 10);
            m.Box(3, new Vector3(1.05f, -0.665f, -1.2f), new Vector3(0.50f, 0.02f, 1.7f), 0.008f);
            m.Box(3, new Vector3(0.15f, -0.685f, 3.2f), new Vector3(0.24f, 0.03f, 1.4f), 0.008f);
            for (int i = 0; i < 5; i++) m.Box(2, new Vector3(0.62f, 0.625f - i * 0.012f, -1.3f - i * 0.2f), new Vector3(0.30f, 0.03f, 0.09f), Quaternion.Euler(0, 0, -28), 0.01f);
        });
        m.Box(3, new Vector3(0, 0.80f, -1.9f), new Vector3(0.22f, 0.10f, 2.0f), Quaternion.Euler(-5, 0, 0), 0.04f);
        GetComponent<MeshFilter>().sharedMesh = m.Finish("Fighter jet", 6);
    }

    // Two faces so a tunnel can be seen from inside
    static void InsideOut(MeshMaker m, List<Vector3[]> rings)
    {
        for (int i = 0; i < rings.Count - 1; i++)
        {
            int n = rings[i].Length;
            for (int j = 0; j < n; j++) m.Sheet(i >= rings.Count - 2 ? 0 : 2, rings[i][j], rings[i][(j + 1) % n], rings[i + 1][(j + 1) % n], rings[i + 1][j]);
        }
    }

    static void Missile(MeshMaker m, Vector3 c, float length, float r)
    {
        float h = length * 0.5f;
        m.Lathe(4, c + Vector3.forward * h, Vector3.back, 14, 0, 0, 0.03f, r * 0.35f, 0.14f, r * 0.75f, 0.34f, r, length, r, length, 0);
        m.Lathe(2, c + Vector3.forward * (h + 0.002f), Vector3.back, 14, 0, 0, 0.03f, r * 0.37f, 0.14f, r * 0.77f, 0.15f, 0f);
        for (int i = 0; i < 4; i++)
        {
            float a = (i + 0.5f) * Mathf.PI / 2;
            Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0), t = Vector3.Cross(d, Vector3.forward) * 0.008f;
            m.Extrude(4, t * 2, c + d * r - t + Vector3.forward * (-h + 0.55f), c + d * (r + 0.20f) - t + Vector3.forward * (-h + 0.22f), c + d * (r + 0.20f) - t - Vector3.forward * h, c + d * r - t - Vector3.forward * h);
            m.Extrude(4, t * 2, c + d * r - t + Vector3.forward * (h - 0.45f), c + d * (r + 0.13f) - t + Vector3.forward * (h - 0.68f), c + d * r - t + Vector3.forward * (h - 0.74f));
        }
    }
}
