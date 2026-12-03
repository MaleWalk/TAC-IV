using System;
using System.Collections.Generic;
using UnityEngine;

// Off-road truck, battle tank, their guns and wheels.
// Parts: 0 paint, 1 glass, 2 dark, 3 front lamps, 4 rear lamps, 5 second colour.
public partial class VehicleModels
{
    static float Hill(float x, float from, float to) => Mathf.Pow(Mathf.Sin(Mathf.Clamp01((x - from) / (to - from)) * Mathf.PI), 2f);

    static Vector3 P(float x, float y, float z) => new Vector3(x, y, z);

    // ---------------------------------------------------------------- truck

    static void Truck(MeshMaker m)
    {
        // Wheel openings
        float Arch(float z)
        {
            float low = -0.26f;
            foreach (float a in new[] { 1.4f, -1.35f })
            {
                float d = (z - a) / 0.56f;
                if (Mathf.Abs(d) < 1f) low = Mathf.Max(low, -0.40f + Mathf.Sqrt(1f - d * d) * 0.56f);
            }
            return low;
        }
        List<float> Steps(float from, float to)
        {
            var z = new List<float>();
            int n = Mathf.RoundToInt((to - from) / 0.03f);
            for (int i = 0; i <= n; i++) z.Add(Mathf.Lerp(from, to, i / (float)n));
            return z;
        }

        // Front of the body, from the cab to the nose
        var rings = new List<Vector3[]>();
        foreach (float z in Steps(-0.80f, 2.12f))
        {
            float top = MeshMaker.Curve(z, -0.8f, 0.50f, 0.85f, 0.50f, 1.05f, 0.49f, 1.8f, 0.43f, 2.05f, 0.37f, 2.12f, 0.31f);
            float w = MeshMaker.Curve(z, -0.8f, 0.90f, 1.2f, 0.90f, 1.8f, 0.87f, 2.12f, 0.80f);
            float low = Mathf.Min(Arch(z), top - 0.12f), up = 0.5f * Hill(z, 1.0f, 2.1f) * 0.06f;
            var half = new[] { P(0, low, z), P(w - 0.06f, low, z), P(w, low + 0.02f, z), P(w + 0.012f, Mathf.Max(low + 0.04f, 0.17f), z), P(w, Mathf.Max(low + 0.05f, 0.22f), z), P(w - 0.015f, top - 0.07f, z), P(w - 0.07f, top - 0.005f, z), P(w - 0.17f, top, z), P(0.42f, top + 0.005f, z), P(0.36f, top + up + 0.005f, z), P(0, top + up + 0.015f, z) };
            rings.Add(Both(half));
        }
        m.Loft(0, rings);

        // Load bed: a tray with thick sides
        rings.Clear();
        foreach (float z in Steps(-2.12f, -0.84f))
        {
            float low = Arch(z);
            rings.Add(Both(new[] { P(0, low, z), P(0.84f, low, z), P(0.90f, low + 0.02f, z), P(0.912f, Mathf.Max(low + 0.04f, 0.17f), z), P(0.90f, Mathf.Max(low + 0.05f, 0.22f), z), P(0.885f, 0.50f, z), P(0.87f, 0.53f, z), P(0.80f, 0.53f, z), P(0.79f, 0.50f, z), P(0.79f, 0.19f, z), P(0, 0.19f, z) }));
        }
        m.Loft(0, rings, false);
        m.Box(0, P(0, 0.20f, -2.10f), P(1.76f, 0.66f, 0.06f), 0.015f);                                  // tailgate
        m.Box(0, P(0, 0.20f, -0.86f), P(1.76f, 0.62f, 0.06f), 0.015f);
        for (int i = -2; i <= 2; i++) m.Box(0, P(i * 0.30f, 0.21f, -2.135f), P(0.22f, 0.38f, 0.02f), 0.008f);
        for (int i = -5; i <= 5; i++) m.Box(2, P(i * 0.14f, 0.195f, -1.48f), P(0.06f, 0.02f, 1.2f), 0.005f);
        m.Box(2, P(0, -0.12f, 0.0f), P(1.16f, 0.46f, 4.0f), 0.04f);                                       // frame and inside of the wheel openings
        m.Box(2, P(0, 0.05f, 1.4f), P(1.16f, 0.22f, 1.1f), 0.04f);
        foreach (float z in new[] { 1.4f, -1.35f })
        {
            m.Rod(2, P(-0.75f, -0.39f, z), P(0.75f, -0.39f, z), 0.055f, 0.055f, 10);
            m.Ball(2, P(0.12f, -0.39f, z), P(0.16f, 0.14f, 0.15f), 12);
        }

        // Cab
        const float b = 0.49f, t = 1.02f, hb = 0.86f, ht = 0.73f, zb0 = -0.79f, zb1 = 0.90f, zt0 = -0.70f, zt1 = 0.40f;
        m.Block(0, 0, b, hb, zb0, zb1, t, ht, zt0, zt1, 0.06f, 3);
        m.Block(0, 0, t - 0.015f, ht - 0.02f, zt0 + 0.03f, zt1 - 0.03f, t + 0.045f, ht - 0.08f, zt0 + 0.10f, zt1 - 0.10f, 0.08f, 3);
        Vector3 rb = P(hb, b, zb0), rf = P(hb, b, zb1), rt = P(ht, t, zt1), ru = P(ht, t, zt0);
        m.Mirror(() =>
        {
            m.Window(1, P(0, 0.7f, 0), rb, rf, rt, ru, 0.06f, 0.43f, 0.10f, 0.86f, 0.006f);                                // side windows
            m.Window(1, P(0, 0.7f, 0), rb, rf, rt, ru, 0.49f, 0.925f, 0.10f, 0.86f, 0.006f);
            m.Pane(2, rb, rf, rt, ru, 0.452f, 0.458f, -0.02f, 0.95f, 0.004f);
            // Doors: gaps, handles, hinges
            foreach (float z in new[] { -0.74f, 0.02f, 0.78f }) m.Box(2, P(0.892f, 0.12f, z), P(0.03f, 0.70f, 0.012f), 0.003f);
            m.Box(2, P(0.892f, -0.22f, 0.02f), P(0.035f, 0.012f, 1.52f), 0.003f);
            foreach (float z in new[] { -0.58f, 0.16f }) m.Box(2, P(0.900f, 0.33f, z), P(0.04f, 0.035f, 0.16f), 0.01f);
            foreach (float z in new[] { 0.73f, -0.02f }) foreach (float y in new[] { 0.36f, 0.0f }) m.Box(0, P(0.905f, y, z), P(0.035f, 0.07f, 0.05f), 0.01f);
            // Mirrors
            m.Bar(2, 0.014f, 6, P(0.80f, 0.56f, 0.72f), P(1.0f, 0.60f, 0.75f), P(1.02f, 0.72f, 0.75f));
            m.Box(2, P(1.02f, 0.71f, 0.75f), P(0.15f, 0.22f, 0.06f), 0.025f);
            m.Box(1, P(1.02f, 0.71f, 0.717f), P(0.12f, 0.18f, 0.01f), 0.004f);
            // Fender flares
            foreach (float a in new[] { 1.4f, -1.35f })
                for (int i = 0; i < 14; i++)
                {
                    float a0 = Mathf.Lerp(10f, 170f, i / 14f) * Mathf.Deg2Rad, a1 = Mathf.Lerp(10f, 170f, (i + 1.15f) / 14f) * Mathf.Deg2Rad;
                    float y = a > 0 && Mathf.Abs(i - 3) < 3 ? 0.89f : 0.905f;
                    m.Extrude(2, Vector3.right * 0.09f, Ring(a, a0, 0.545f, y - 0.03f), Ring(a, a0, 0.60f, y - 0.03f), Ring(a, a1, 0.60f, y - 0.03f), Ring(a, a1, 0.545f, y - 0.03f));
                }
            // Steps, mud flaps
            m.Bar(2, 0.035f, 8, P(0.80f, -0.28f, 0.74f), P(0.97f, -0.31f, 0.66f), P(0.97f, -0.31f, -0.58f), P(0.80f, -0.28f, -0.68f));
            m.Box(2, P(0.82f, -0.38f, -1.99f), P(0.24f, 0.34f, 0.015f), 0.004f);
            m.Box(2, P(0.82f, -0.36f, 0.80f), P(0.24f, 0.28f, 0.015f), 0.004f);
            // Lamps
            m.Lathe(2, P(0.58f, 0.18f, 2.05f), Vector3.forward, 20, 0, 0, 0, 0.15f, 0.10f, 0.15f, 0.11f, 0.125f);
            m.Lathe(3, P(0.58f, 0.18f, 2.05f), Vector3.forward, 20, 0, 0.125f, 0.095f, 0.125f, 0.12f, 0.09f, 0.13f, 0f);
            m.Box(3, P(0.80f, 0.19f, 2.09f), P(0.07f, 0.13f, 0.05f), 0.015f);
            m.Box(4, P(0.82f, 0.33f, -2.135f), P(0.11f, 0.26f, 0.04f), 0.012f);
            m.Box(2, P(0.82f, 0.33f, -2.122f), P(0.14f, 0.29f, 0.04f), 0.012f);
            // Bonnet catches and vents
            m.Box(2, P(0.50f, 0.470f, 1.75f), P(0.05f, 0.05f, 0.11f), 0.012f);
            for (int i = 0; i < 4; i++) m.Box(2, P(0.21f, 0.537f - i * 0.004f, 1.22f + i * 0.07f), P(0.18f, 0.02f, 0.03f), 0.005f);
            m.Box(2, P(0.55f, 0.486f, 1.45f), P(0.008f, 0.016f, 1.05f), 0.002f);
            // Wipers
            m.Rod(2, P(0.12f, 0.515f, 0.90f), P(0.62f, 0.535f, 0.885f), 0.010f, 0.008f, 5);
            // Bumper hooks and bed rails
            m.Bar(5, 0.022f, 8, P(0.50f, -0.16f, 2.2f), P(0.50f, -0.16f, 2.36f), P(0.56f, -0.16f, 2.36f), P(0.56f, -0.16f, 2.2f));
            m.Bar(2, 0.022f, 8, P(0.835f, 0.50f, -1.0f), P(0.835f, 0.64f, -1.06f), P(0.835f, 0.64f, -1.95f), P(0.835f, 0.50f, -2.02f));
            // Roof rack
            m.Bar(2, 0.016f, 6, P(0.60f, 1.02f, 0.32f), P(0.62f, 1.13f, 0.28f), P(0.62f, 1.13f, -0.56f), P(0.60f, 1.02f, -0.60f));
        });
        m.Window(1, P(0, 0.7f, 0), P(-hb, b, zb1), P(hb, b, zb1), P(ht, t, zt1), P(-ht, t, zt1), 0.06f, 0.485f, 0.07f, 0.90f, 0.006f);      // windscreen, two halves
        m.Window(1, P(0, 0.7f, 0), P(-hb, b, zb1), P(hb, b, zb1), P(ht, t, zt1), P(-ht, t, zt1), 0.515f, 0.94f, 0.07f, 0.90f, 0.006f);
        m.Window(1, P(0, 0.7f, 0), P(-hb, b, zb0), P(hb, b, zb0), P(ht, t, zt0), P(-ht, t, zt0), 0.15f, 0.85f, 0.15f, 0.82f, 0.006f);
        // Grille
        m.Box(2, P(0, 0.17f, 2.10f), P(0.80f, 0.28f, 0.05f), 0.012f);
        for (int i = -4; i <= 4; i++) m.Box(0, P(i * 0.088f, 0.17f, 2.125f), P(0.035f, 0.26f, 0.03f), 0.008f);
        // Bumpers, bull bar, winch
        m.Box(2, P(0, -0.17f, 2.20f), P(1.78f, 0.20f, 0.16f), 0.04f);
        m.Box(2, P(0, -0.17f, -2.20f), P(1.74f, 0.17f, 0.13f), 0.03f);
        m.Bar(2, 0.032f, 8, P(-0.52f, -0.12f, 2.24f), P(-0.50f, 0.30f, 2.30f), P(-0.40f, 0.40f, 2.28f), P(0.40f, 0.40f, 2.28f), P(0.50f, 0.30f, 2.30f), P(0.52f, -0.12f, 2.24f));
        m.Rod(2, P(-0.51f, 0.12f, 2.28f), P(0.51f, 0.12f, 2.28f), 0.026f, 0.026f, 8);
        m.Rod(5, P(-0.17f, -0.03f, 2.23f), P(0.17f, -0.03f, 2.23f), 0.065f, 0.065f, 14);
        m.Box(5, P(0.24f, -0.03f, 2.22f), P(0.12f, 0.15f, 0.15f), 0.02f);
        m.Box(5, P(-0.24f, -0.03f, 2.22f), P(0.12f, 0.15f, 0.15f), 0.02f);
        for (int i = -2; i <= 2; i++)                                                                        // roof lamps
        {
            if (i == 0) continue;
            m.Rod(2, P(i * 0.20f, 1.13f, 0.30f), P(i * 0.20f, 1.13f, 0.37f), 0.06f, 0.07f, 14);
            m.Rod(3, P(i * 0.20f, 1.13f, 0.37f), P(i * 0.20f, 1.13f, 0.385f), 0.062f, 0.05f, 14);
        }
        m.Rod(2, P(-0.62f, 1.10f, 0.29f), P(0.62f, 1.10f, 0.29f), 0.016f, 0.016f, 6);
        m.Rod(2, P(-0.62f, 1.13f, -0.56f), P(0.62f, 1.13f, -0.56f), 0.016f, 0.016f, 6);
        // Air pipe, aerial, exhaust
        m.Bar(2, 0.04f, 10, P(0.885f, 0.36f, 1.10f), P(0.91f, 0.40f, 0.96f), P(0.80f, 1.04f, 0.50f), P(0.80f, 1.16f, 0.47f));
        m.Box(2, P(0.80f, 1.18f, 0.50f), P(0.10f, 0.11f, 0.13f), 0.025f);
        m.Rod(2, P(-0.80f, 0.48f, 1.0f), P(-0.80f, 0.52f, 1.0f), 0.03f, 0.02f, 8);
        m.Rod(2, P(-0.80f, 0.5f, 1.0f), P(-0.83f, 1.75f, 0.80f), 0.007f, 0.004f, 5);
        m.Bar(5, 0.04f, 10, P(-0.6f, -0.35f, -0.7f), P(-0.68f, -0.34f, -1.95f), P(-0.72f, -0.34f, -2.28f));
        // Load: spare wheel, cans, boxes, rolled canvas
        m.Lathe(2, P(0.28f, 0.22f, -1.64f), Vector3.up, 28, 0, 0.20f, 0f, 0.38f, 0.04f, 0.41f, 0.20f, 0.41f, 0.24f, 0.38f, 0.24f, 0.25f);
        m.Lathe(5, P(0.28f, 0.22f, -1.64f), Vector3.up, 20, 0, 0.25f, 0.22f, 0.25f, 0.18f, 0.21f, 0.17f, 0.08f, 0.21f, 0.07f, 0.21f, 0f);
        for (int i = 0; i < 2; i++)
        {
            m.Box(5, P(-0.66f, 0.43f, -1.82f + i * 0.21f), P(0.34f, 0.46f, 0.17f), 0.04f);
            m.Bar(5, 0.015f, 6, P(-0.77f, 0.64f, -1.82f + i * 0.21f), P(-0.77f, 0.70f, -1.82f + i * 0.21f), P(-0.58f, 0.70f, -1.82f + i * 0.21f), P(-0.58f, 0.64f, -1.82f + i * 0.21f));
            m.Rod(2, P(-0.53f, 0.64f, -1.82f + i * 0.21f), P(-0.53f, 0.69f, -1.82f + i * 0.21f), 0.035f, 0.035f, 10);
        }
        m.Box(0, P(-0.48f, 0.33f, -1.18f), P(0.55f, 0.28f, 0.40f), 0.02f);
        foreach (float x in new[] { -0.62f, -0.34f }) m.Box(2, P(x, 0.33f, -1.18f), P(0.04f, 0.29f, 0.41f), 0.01f);
        m.Rod(5, P(-0.70f, 0.58f, -0.99f), P(0.70f, 0.58f, -0.99f), 0.12f, 0.12f, 16);
        foreach (float x in new[] { -0.45f, 0f, 0.45f }) m.Rod(2, P(x - 0.02f, 0.58f, -0.99f), P(x + 0.02f, 0.58f, -0.99f), 0.126f, 0.126f, 16);
        // Ring in the roof for the gun
        m.Lathe(2, P(0, 1.03f, -0.1f), Vector3.up, 28, 0, 0f, 0f, 0.36f, 0.045f, 0.36f, 0.055f, 0.33f, 0.045f, 0.30f, 0.045f, 0f);

        static Vector3 Ring(float z, float a, float r, float x) => P(x, -0.40f + Mathf.Sin(a) * r, z + Mathf.Cos(a) * r);
    }

    // Half an outline from the middle below, round the right side, to the middle above: adds the left side
    static Vector3[] Both(Vector3[] half)
    {
        int n = half.Length;
        var r = new Vector3[n * 2 - 2];
        for (int i = 0; i < n; i++) r[i] = half[i];
        for (int i = 1; i < n - 1; i++) r[n * 2 - 2 - i] = new Vector3(-half[i].x, half[i].y, half[i].z);
        return r;
    }

    static void TruckMount(MeshMaker m)
    {
        m.Lathe(2, P(0, -0.21f, 0), Vector3.up, 20, 0, 0, 0, 0.17f, 0.05f, 0.16f, 0.10f, 0.09f, 0.22f, 0.07f, 0.26f, 0.10f, 0.28f, 0f);
        m.Box(2, P(0, 0.05f, 0), P(0.30f, 0.05f, 0.26f), 0.015f);
        m.Mirror(() =>
        {
            m.Side(2, 0.095f, 0.125f, -0.08f, 0.05f, 0.02f, 0.20f, 0.18f, 0.20f, 0.22f, 0.05f);             // cradle
            m.Rod(2, P(0.09f, 0.16f, 0.1f), P(0.15f, 0.16f, 0.1f), 0.035f, 0.035f, 12);
            // Shield: three angled plates each side of the gun slot
            Plate(m, 0, P(0.12f, -0.02f, 0.40f), P(0.42f, -0.02f, 0.36f), P(0.40f, 0.48f, 0.30f), P(0.12f, 0.48f, 0.34f), 0.018f);
            Plate(m, 0, P(0.42f, -0.02f, 0.36f), P(0.60f, 0.0f, 0.16f), P(0.56f, 0.42f, 0.12f), P(0.40f, 0.48f, 0.30f), 0.018f);
            m.Bar(2, 0.016f, 6, P(0.12f, 0.05f, 0.08f), P(0.30f, 0.12f, 0.34f));
            m.Box(1, P(0.27f, 0.36f, 0.338f), P(0.14f, 0.10f, 0.05f), 0.01f);
            m.Box(2, P(0.27f, 0.36f, 0.336f), P(0.18f, 0.14f, 0.04f), 0.01f);
            foreach (float y in new[] { 0.06f, 0.24f }) m.Rod(2, P(0.18f, y, 0.36f), P(0.18f, y, 0.40f), 0.013f, 0.013f, 6);
        });
        Plate(m, 0, P(-0.12f, 0.30f, 0.36f), P(0.12f, 0.30f, 0.36f), P(0.12f, 0.48f, 0.34f), P(-0.12f, 0.48f, 0.34f), 0.018f);
        m.Bar(2, 0.014f, 6, P(-0.19f, -0.02f, -0.1f), P(-0.24f, 0.02f, -0.42f), P(0.24f, 0.02f, -0.42f), P(0.19f, -0.02f, -0.1f));
    }

    static void Plate(MeshMaker m, int part, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float thick) =>
        m.Extrude(part, Vector3.Cross(b - a, d - a).normalized * thick, a, b, c, d);

    static void TruckGun(MeshMaker m)
    {
        m.Box(2, P(0, -0.005f, -0.05f), P(0.14f, 0.17f, 0.80f), 0.02f);                                  // body of the gun
        m.Box(2, P(0, 0.095f, -0.05f), P(0.125f, 0.05f, 0.50f), 0.018f);
        m.Box(5, P(0, 0.125f, -0.06f), P(0.05f, 0.02f, 0.30f), 0.006f);
        m.Box(2, P(0, 0.02f, 0.01f), P(0.21f, 0.09f, 0.20f), 0.02f);                                     // feed tray
        m.Rod(2, P(-0.08f, 0.115f, 0.22f), P(0.08f, 0.115f, 0.22f), 0.02f, 0.02f, 10);
        m.Box(2, P(0, 0, -0.47f), P(0.16f, 0.15f, 0.04f), 0.015f);
        m.Mirror(() =>
        {
            m.Bar(2, 0.014f, 8, P(0.05f, 0.06f, -0.48f), P(0.075f, 0.065f, -0.60f), P(0.075f, -0.07f, -0.60f), P(0.05f, -0.06f, -0.48f));
            m.Rod(5, P(0.075f, -0.055f, -0.60f), P(0.075f, 0.05f, -0.60f), 0.022f, 0.020f, 10);
            foreach (float z in new[] { -0.35f, -0.15f, 0.15f, 0.30f }) m.Rod(5, P(0.066f, -0.03f, z), P(0.076f, -0.03f, z), 0.014f, 0.014f, 6);
        });
        m.Bar(2, 0.012f, 6, P(0.07f, 0.015f, -0.18f), P(0.12f, 0.015f, -0.18f), P(0.12f, -0.005f, -0.18f));
        m.Lathe(2, P(0, 0, 0.34f), Vector3.forward, 18, 0, 0, 0, 0.062f, 0.05f, 0.062f, 0.06f, 0.048f, 0.46f, 0.048f, 0.47f, 0.032f, 0.50f, 0.028f, 1.06f, 0.025f);
        for (int i = 0; i < 6; i++)                                                                     // holes in the cooling jacket
            for (int k = 0; k < 8; k++)
            {
                float a = (k + (i % 2) * 0.5f) * Mathf.PI / 4f;
                Vector3 d = P(Mathf.Cos(a), Mathf.Sin(a), 0);
                m.Rod(5, d * 0.040f + P(0, 0, 0.45f + i * 0.058f), d * 0.0495f + P(0, 0, 0.45f + i * 0.058f), 0.011f, 0.011f, 6);
            }
        m.Lathe(2, P(0, 0, 1.38f), Vector3.forward, 14, 0, 0.026f, 0.01f, 0.036f, 0.12f, 0.050f, 0.17f, 0.050f, 0.17f, 0.018f, 0.05f, 0.018f, 0.05f, 0f);
        m.Bar(2, 0.010f, 6, P(-0.02f, 0.05f, 0.76f), P(-0.02f, 0.12f, 0.77f), P(0.02f, 0.12f, 0.77f), P(0.02f, 0.05f, 0.76f));
        m.Rod(2, P(0, 0.05f, 0.77f), P(0, 0.10f, 0.77f), 0.005f, 0.004f, 5);
        m.Box(2, P(0, 0.14f, -0.30f), P(0.07f, 0.07f, 0.012f), 0.004f);
        m.Rod(2, P(0, -0.09f, 0.0f), P(0, -0.15f, 0.0f), 0.04f, 0.05f, 12);
        m.Bar(2, 0.015f, 6, P(0.03f, 0.05f, 0.45f), P(0.05f, 0.11f, 0.45f), P(0.05f, 0.11f, 0.58f), P(0.03f, 0.05f, 0.58f));
    }

    static void TruckAmmo(MeshMaker m)
    {
        m.Box(0, P(0, -0.065f, -0.01f), P(0.17f, 0.21f, 0.28f), 0.012f);
        m.Box(0, P(0, 0.045f, -0.01f), P(0.18f, 0.025f, 0.29f), 0.008f);
        foreach (float z in new[] { -0.10f, 0.08f }) m.Box(0, P(0, -0.065f, z), P(0.182f, 0.18f, 0.02f), 0.006f);
        m.Bar(2, 0.008f, 6, P(0, 0.05f, -0.09f), P(0, 0.085f, -0.07f), P(0, 0.085f, 0.05f), P(0, 0.05f, 0.07f));
        m.Box(2, P(0.0f, 0.0f, 0.135f), P(0.05f, 0.08f, 0.014f), 0.004f);
        for (int i = 0; i < 4; i++) m.Rod(5, P(-0.10f - i * 0.004f, 0.055f + Mathf.Sin(i * 0.8f) * 0.008f, -0.07f + i * 0.028f), P(-0.02f, 0.055f + Mathf.Sin(i * 0.8f) * 0.008f, -0.07f + i * 0.028f), 0.011f, 0.011f, 6);
    }

    // Off-road tyre with deep tread
    static void TruckWheel(MeshMaker m, float R)
    {
        Vector3 X = Vector3.right;
        m.Lathe(2, Vector3.zero, X, 36, -0.10f, R * 0.60f, -0.135f, R * 0.66f, -0.145f, R * 0.78f, -0.135f, R * 0.89f, -0.11f, R * 0.945f, 0.11f, R * 0.945f, 0.135f, R * 0.89f, 0.145f, R * 0.78f, 0.135f, R * 0.66f, 0.10f, R * 0.60f);
        m.Lathe(0, Vector3.zero, X, 28, -0.115f, R * 0.64f, -0.125f, R * 0.60f, -0.08f, R * 0.54f, 0.08f, R * 0.54f, 0.125f, R * 0.60f, 0.115f, R * 0.64f);
        foreach (float s in new[] { -1f, 1f })
        {
            m.Lathe(0, Vector3.zero, X * s, 24, 0.035f, R * 0.55f, 0.06f, R * 0.40f, 0.085f, R * 0.30f, 0.09f, R * 0.17f, 0.13f, R * 0.15f, 0.14f, R * 0.11f, 0.14f, 0f);
            m.Lathe(2, Vector3.zero, X * s, 24, 0.0f, 0f, 0.0f, R * 0.56f, 0.02f, R * 0.56f, 0.03f, 0f);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                Vector3 d = P(0, Mathf.Cos(a), Mathf.Sin(a));
                m.Rod(2, d * (R * 0.23f) + X * (s * 0.08f), d * (R * 0.23f) + X * (s * 0.108f), 0.014f, 0.014f, 6);
                d = P(0, Mathf.Cos(a + 0.5f), Mathf.Sin(a + 0.5f));
                m.Rod(2, d * (R * 0.43f) + X * (s * 0.045f), d * (R * 0.43f) + X * (s * 0.066f), R * 0.065f, R * 0.06f, 10);      // holes
            }
        }
        for (int i = 0; i < 24; i++)
        {
            float a = i * Mathf.PI / 12f;
            foreach (float s in new[] { -1f, 1f })
            {
                float b = a + (s > 0 ? Mathf.PI / 24f : 0f);
                var turn = Quaternion.Euler(b * Mathf.Rad2Deg, 0, 0);
                m.Box(2, turn * P(s * 0.092f, R * 0.955f, 0), P(0.085f, R * 0.09f, 0.062f), turn * Quaternion.Euler(0, s * 14, s * -9), 0.008f);
                m.Box(2, turn * P(s * 0.028f, R * 0.965f, 0.02f), P(0.045f, R * 0.07f, 0.055f), turn * Quaternion.Euler(0, s * -24, 0), 0.007f);
            }
        }
    }

    // ---------------------------------------------------------------- tank

    static void Tank(MeshMaker m)
    {
        // Lower hull and sloped front
        m.Side(0, -1.10f, 1.10f, -3.45f, -0.62f, 2.85f, -0.62f, 3.62f, -0.12f, 3.66f, 0.02f, 3.5f, 0.12f, 1.75f, 0.50f, -3.35f, 0.50f, -3.62f, 0.38f, -3.66f, -0.25f);
        m.Mirror(() =>
        {
            // Over the tracks: boxes with lids
            m.Side(0, 1.06f, 1.80f, -3.60f, 0.06f, 2.95f, 0.06f, 3.45f, 0.09f, 2.85f, 0.30f, 1.75f, 0.47f, -3.40f, 0.47f, -3.60f, 0.36f);
            for (int i = 0; i < 4; i++)
            {
                m.Box(0, P(1.50f, 0.475f, -2.75f + i * 1.12f), P(0.52f, 0.035f, 1.02f), 0.012f);
                foreach (float z in new[] { -0.3f, 0.3f }) m.Box(2, P(1.775f, 0.46f, -2.75f + i * 1.12f + z), P(0.06f, 0.05f, 0.10f), 0.012f);
            }
            // Side armour: separate panels, thicker at the front
            for (int i = 0; i < 6; i++)
            {
                float z0 = -3.15f + i * 1.0f, z1 = z0 + 0.975f, low = i == 0 ? -0.18f : -0.36f, x = 1.795f, w = i >= 3 ? 0.075f : 0.04f;
                m.Side(0, x, x + w, z0, 0.36f, z1, 0.36f, z1, i == 5 ? -0.22f : -0.36f, i == 5 ? z1 - 0.25f : z1, -0.36f, i == 0 ? z0 + 0.25f : z0, -0.36f, z0, low);
                m.Side(2, x, x + 0.02f, z0 + 0.02f, -0.35f, z1 - 0.02f, -0.35f, z1 - 0.04f, -0.48f, z0 + 0.04f, -0.48f);          // rubber edge
                foreach (float z in new[] { z0 + 0.15f, z1 - 0.15f }) m.Rod(2, P(x + w, 0.24f, z), P(x + w + 0.018f, 0.24f, z), 0.035f, 0.030f, 8);
            }
            m.Side(0, 1.15f, 1.78f, 3.15f, 0.20f, 3.55f, 0.08f, 3.60f, -0.02f, 3.57f, -0.02f, 3.48f, 0.07f, 3.15f, 0.15f);              // front mudguard
            m.Box(2, P(1.46f, -0.10f, 3.60f), P(0.62f, 0.20f, 0.02f), 0.005f);
            m.Box(2, P(1.46f, -0.02f, -3.62f), P(0.66f, 0.34f, 0.02f), 0.005f);
            // Lamps with a guard
            m.Rod(2, P(0.86f, 0.22f, 3.10f), P(0.86f, 0.20f, 3.28f), 0.10f, 0.11f, 16);
            m.Rod(3, P(0.86f, 0.20f, 3.28f), P(0.86f, 0.197f, 3.30f), 0.09f, 0.075f, 16);
            m.Bar(0, 0.018f, 6, P(0.70f, 0.10f, 3.38f), P(0.70f, 0.36f, 3.34f), P(1.02f, 0.36f, 3.34f), P(1.02f, 0.10f, 3.38f));
            m.Box(4, P(1.25f, 0.28f, -3.615f), P(0.22f, 0.10f, 0.03f), 0.01f);
            // Tow hooks and cables
            m.Bar(2, 0.045f, 8, P(0.70f, -0.25f, 3.40f), P(0.70f, -0.28f, 3.62f), P(0.84f, -0.28f, 3.62f), P(0.84f, -0.25f, 3.40f));
            m.Bar(2, 0.045f, 8, P(0.70f, -0.20f, -3.60f), P(0.70f, -0.24f, -3.78f), P(0.84f, -0.24f, -3.78f), P(0.84f, -0.20f, -3.60f));
            m.Bar(2, 0.024f, 6, P(1.12f, 0.50f, 1.55f), P(1.14f, 0.515f, 0.6f), P(1.10f, 0.515f, -0.8f), P(1.14f, 0.515f, -2.2f), P(1.05f, 0.515f, -3.2f), P(0.90f, 0.50f, -3.35f));
            // Exhaust grilles
            m.Box(2, P(0.62f, 0.12f, -3.655f), P(0.72f, 0.34f, 0.06f), 0.02f);
            for (int i = 0; i < 6; i++) m.Box(0, P(0.62f, 0.00f + i * 0.048f, -3.69f), P(0.68f, 0.018f, 0.05f), Quaternion.Euler(30, 0, 0), 0.005f);
            // Engine deck: fans and louvres
            m.Lathe(2, P(0.58f, 0.49f, -2.95f), Vector3.up, 28, 0, 0, 0, 0.40f, 0.04f, 0.40f, 0.05f, 0.36f, 0.025f, 0.34f, 0.025f, 0f);
            for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f; m.Rod(0, P(0.58f, 0.53f, -2.95f), P(0.58f + Mathf.Cos(a) * 0.35f, 0.53f, -2.95f + Mathf.Sin(a) * 0.35f), 0.012f, 0.012f, 4); }
            m.Lathe(0, P(0.58f, 0.51f, -2.95f), Vector3.up, 14, 0, 0.09f, 0.04f, 0.09f, 0.04f, 0f);
            m.Box(0, P(0.55f, 0.505f, -2.05f), P(0.95f, 0.03f, 0.70f), 0.01f);
            for (int i = 0; i < 8; i++) m.Box(2, P(0.55f, 0.525f, -2.34f + i * 0.083f), P(0.84f, 0.02f, 0.035f), 0.005f);
            // Tools
            m.Rod(5, P(1.30f, 0.52f, -0.9f), P(1.30f, 0.52f, 0.35f), 0.02f, 0.02f, 8);
            m.Box(2, P(1.30f, 0.515f, 0.50f), P(0.18f, 0.02f, 0.28f), 0.008f);
        });
        m.Box(0, P(0, -0.28f, 3.40f), P(1.1f, 0.04f, 0.50f), Quaternion.Euler(-33, 0, 0), 0.01f);
        // Spare links on the sloped front
        for (int i = -3; i <= 3; i++) m.Box(2, P(i * 0.17f, 0.315f, 2.82f), P(0.15f, 0.07f, 0.30f), Quaternion.Euler(12.3f, 0, 0), 0.02f);
        // Driver's hatch and periscopes
        m.Lathe(0, P(0, 0.40f, 1.98f), Quaternion.Euler(12.3f, 0, 0) * Vector3.up, 24, 0, 0.34f, 0.10f, 0.33f, 0.13f, 0.28f, 0.13f, 0f);
        for (int i = -1; i <= 1; i++) { var q = Quaternion.Euler(0, i * 32, 0); m.Box(1, P(0, 0.47f, 1.98f) + q * P(0, 0, 0.33f), P(0.17f, 0.09f, 0.08f), q, 0.015f); m.Box(0, P(0, 0.515f, 1.96f) + q * P(0, 0, 0.33f), P(0.20f, 0.03f, 0.13f), q, 0.01f); }
        m.Box(2, P(0, -0.08f, -3.70f), P(0.30f, 0.26f, 0.10f), 0.03f);                                   // telephone box and tow bar
    }

    static void TankMount(MeshMaker m)
    {
        m.Lathe(2, P(0, -0.12f, 0), Vector3.up, 40, 0, 1.28f, 0.16f, 1.28f, 0.17f, 1.1f);
        // Main shape, seen from above, narrower at the top
        Vector3[] Plan(float y, float k, float front) => new[]
        {
            P(0.50f, y, 1.12f), P(0.56f, y, 1.12f + front), P(1.10f * k, y, 1.05f + front * 0.8f), P(1.58f * k, y, 0.30f), P(1.62f * k, y, -0.60f), P(1.42f * k, y, -2.15f), P(1.30f * k, y, -2.28f),
            P(-1.30f * k, y, -2.28f), P(-1.42f * k, y, -2.15f), P(-1.62f * k, y, -0.60f), P(-1.58f * k, y, 0.30f), P(-1.10f * k, y, 1.05f + front * 0.8f), P(-0.56f, y, 1.12f + front), P(-0.50f, y, 1.12f)
        };
        m.Loft(0, new[] { Plan(0.06f, 0.94f, 0.35f), Plan(0.14f, 1f, 0.62f), Plan(0.36f, 1f, 0.70f), Plan(0.72f, 0.83f, 0.16f), Plan(0.77f, 0.79f, 0.08f) });
        m.Box(0, P(0, 0.72f, 1.0f), P(1.06f, 0.10f, 0.50f), 0.02f);                                       // roof over the gun
        m.Mirror(() =>
        {
            // Armour joints and bolts
            m.Pane(2, P(1.62f, 0.14f, -0.60f), P(1.58f, 0.14f, 0.30f), P(1.31f, 0.74f, 0.30f), P(1.345f, 0.74f, -0.60f), 0.985f, 1.0f, 0.02f, 0.95f, 0.008f);
            // Smoke launchers
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = P(1.50f + (i % 2) * 0.10f, 0.42f + (i / 2) * 0.13f, -0.42f + (i % 2) * 0.02f + (i / 2) * 0.10f), d = P(0.45f, 0.38f, 0.75f).normalized;
                m.Rod(2, a - d * 0.10f, a + d * 0.20f, 0.052f, 0.052f, 12);
                m.Rod(5, a + d * 0.20f, a + d * 0.215f, 0.040f, 0.036f, 10);
            }
            m.Box(2, P(1.48f, 0.46f, -0.42f), P(0.14f, 0.24f, 0.20f), 0.02f);
            // Side boxes and basket
            m.Box(0, P(1.50f, 0.36f, -1.32f), P(0.22f, 0.36f, 1.2f), Quaternion.Euler(0, 7, 12), 0.025f);
            foreach (float z in new[] { -1.65f, -0.98f }) m.Box(2, P(1.60f, 0.40f, z), P(0.05f, 0.08f, 0.08f), 0.015f);
            m.Bar(2, 0.020f, 6, P(1.26f, 0.20f, -2.25f), P(1.26f, 0.20f, -2.78f), P(0f, 0.20f, -2.78f));
            m.Bar(2, 0.020f, 6, P(1.26f, 0.58f, -2.25f), P(1.26f, 0.58f, -2.78f), P(0f, 0.58f, -2.78f));
            foreach (float x in new[] { 0.0f, 0.42f, 0.84f, 1.26f }) m.Bar(2, 0.014f, 6, P(x, 0.20f, -2.25f), P(x, 0.20f, -2.78f), P(x, 0.58f, -2.78f));
            m.Rod(2, P(0.95f, 0.72f, -2.0f), P(0.95f, 0.86f, -2.0f), 0.05f, 0.035f, 10);                  // aerials
            m.Rod(2, P(0.95f, 0.86f, -2.0f), P(0.97f, 2.5f, -2.12f), 0.012f, 0.005f, 5);
            foreach (float z in new[] { -1.7f, 0.2f }) m.Bar(2, 0.022f, 6, P(1.16f, 0.72f, z), P(1.18f, 0.84f, z), P(1.14f, 0.84f, z - 0.2f), P(1.12f, 0.72f, z - 0.2f));
        });
        m.Box(5, P(0.45f, 0.38f, -2.52f), P(1.0f, 0.30f, 0.42f), 0.08f);                                  // bags in the basket
        m.Rod(5, P(-1.15f, 0.38f, -2.54f), P(-0.15f, 0.38f, -2.54f), 0.17f, 0.17f, 16);
        // Commander's hatch with a ring of periscopes
        Vector3 c = P(0.52f, 0.76f, -0.35f);
        m.Lathe(0, c, Vector3.up, 32, 0, 0.46f, 0.12f, 0.43f, 0.15f, 0.39f, 0.15f, 0.33f, 0.20f, 0.32f, 0.23f, 0.27f, 0.24f, 0f);
        for (int i = 0; i < 8; i++)
        {
            var q = Quaternion.Euler(0, i * 45, 0);
            m.Box(1, c + P(0, 0.10f, 0) + q * P(0, 0, 0.42f), P(0.18f, 0.08f, 0.06f), q, 0.012f);
        }
        // Loader's hatch
        m.Lathe(0, P(-0.52f, 0.76f, -0.45f), Vector3.up, 28, 0, 0.38f, 0.05f, 0.37f, 0.07f, 0.33f, 0.09f, 0.31f, 0.11f, 0.26f, 0.11f, 0f);
        m.Box(2, P(-0.52f, 0.88f, -0.62f), P(0.20f, 0.03f, 0.06f), 0.01f);
        // Machine gun beside the loader's hatch
        m.Bar(2, 0.03f, 8, P(-0.52f, 0.80f, -0.08f), P(-0.52f, 1.00f, -0.06f));
        m.Box(2, P(-0.52f, 1.06f, -0.16f), P(0.10f, 0.13f, 0.50f), 0.02f);
        m.Rod(2, P(-0.52f, 1.07f, 0.08f), P(-0.52f, 1.07f, 0.85f), 0.022f, 0.018f, 10);
        m.Rod(2, P(-0.52f, 1.07f, 0.12f), P(-0.52f, 1.07f, 0.42f), 0.032f, 0.030f, 10);
        m.Box(0, P(-0.64f, 1.03f, -0.10f), P(0.13f, 0.16f, 0.22f), 0.015f);
        // Gunner's sight with doors, and the commander's turning sight
        m.Block(0, 0.82f, 0.74f, 0.24f, 0.20f, 0.72f, 1.04f, 0.20f, 0.24f, 0.62f, 0.03f);
        m.Box(1, P(0.82f, 0.89f, 0.675f), P(0.28f, 0.15f, 0.03f), Quaternion.Euler(-18, 0, 0), 0.01f);
        m.Lathe(0, P(-0.86f, 0.72f, 0.35f), Vector3.up, 24, 0, 0.17f, 0.08f, 0.16f, 0.12f, 0.12f, 0.16f, 0.12f, 0.18f, 0.17f, 0.42f, 0.17f, 0.46f, 0.12f, 0.46f, 0f);
        m.Box(1, P(-0.86f, 1.04f, 0.50f), P(0.19f, 0.16f, 0.06f), 0.015f);
        m.Rod(2, P(0f, 0.75f, -1.95f), P(0f, 1.15f, -1.95f), 0.035f, 0.025f, 10);                          // wind sensor
        m.Lathe(2, P(0, 1.15f, -1.95f), Vector3.up, 12, 0, 0, 0, 0.06f, 0.05f, 0.06f, 0.07f, 0f);
        for (int i = -1; i <= 1; i++) m.Box(0, P(i * 0.62f, 0.77f, -1.45f), P(0.56f, 0.03f, 0.85f), 0.012f);   // roof panels
    }

    static void TankGun(MeshMaker m)
    {
        m.Loft(0, new[]                                                                                 // shield round the gun
        {
            MeshMaker.Rect(P(0, 0, -0.25f), Vector3.right, Vector3.up, 0.48f, 0.27f, 0.05f, 2), MeshMaker.Rect(P(0, 0, 0.30f), Vector3.right, Vector3.up, 0.48f, 0.28f, 0.05f, 2),
            MeshMaker.Rect(P(0, 0.0f, 0.62f), Vector3.right, Vector3.up, 0.44f, 0.22f, 0.06f, 2), MeshMaker.Rect(P(0, 0, 0.68f), Vector3.right, Vector3.up, 0.38f, 0.17f, 0.06f, 2)
        });
        m.Loft(0, new[] { MeshMaker.Oval(P(0, 0, 0.6f), Vector3.right, Vector3.up, 0.27f, 0.23f, 24, 4f), MeshMaker.Oval(P(0, 0, 0.82f), Vector3.right, Vector3.up, 0.21f, 0.20f, 24, 3f), MeshMaker.Oval(P(0, 0, 0.92f), Vector3.right, Vector3.up, 0.18f, 0.18f, 24) });
        m.Lathe(2, P(0.38f, 0.05f, 0.45f), Vector3.forward, 14, 0, 0.07f, 0.20f, 0.06f, 0.21f, 0.03f, 0.40f, 0.028f, 0.42f, 0.04f, 0.48f, 0.04f, 0.48f, 0.015f, 0.40f, 0.015f, 0.40f, 0f);
        m.Box(1, P(-0.36f, 0.06f, 0.63f), P(0.13f, 0.11f, 0.06f), 0.015f);
        // Barrel with its heat sleeve, smoke clearer and muzzle
        m.Lathe(0, P(0, 0, 0.85f), Vector3.forward, 28, 0, 0.165f, 1.32f, 0.155f, 1.35f, 0.16f, 1.38f, 0.195f, 1.50f, 0.205f, 1.95f, 0.205f, 2.08f, 0.185f, 2.10f, 0.15f, 2.12f, 0.145f, 3.90f, 0.130f, 3.93f, 0.118f);
        m.Lathe(2, P(0, 0, 4.75f), Vector3.forward, 24, 0, 0.12f, 0.02f, 0.128f, 0.06f, 0.128f, 0.07f, 0.118f, 0.27f, 0.114f, 0.28f, 0.128f, 0.34f, 0.128f, 0.35f, 0.12f, 0.35f, 0.062f, -0.3f, 0.062f, -0.3f, 0f);
        foreach (float z in new[] { 0.98f, 1.40f, 1.82f }) Band(z, 0.166f);
        foreach (float z in new[] { 3.15f, 3.65f, 4.15f, 4.62f }) Band(z, 0.148f);
        void Band(float z, float r)
        {
            m.Lathe(5, P(0, 0, z), Vector3.forward, 24, 0, r - 0.02f, 0.005f, r, 0.04f, r, 0.045f, r - 0.02f);
            m.Box(5, P(0, r, z + 0.02f), P(0.06f, 0.03f, 0.05f), 0.008f);
        }
        m.Box(2, P(0, 0.15f, 4.92f), P(0.08f, 0.09f, 0.10f), 0.02f);                                      // aiming mirror
        m.Box(1, P(0, 0.15f, 4.865f), P(0.05f, 0.05f, 0.01f), 0.004f);
    }

    static void TankWheel(MeshMaker m, float R)
    {
        Vector3 X = Vector3.right;
        foreach (float s in new[] { -1f, 1f })
        {
            // Two discs side by side, with a gap for the track guides
            m.Lathe(2, X * (s * 0.135f), X * s, 32, -0.075f, R * 0.86f, -0.075f, R, 0.075f, R, 0.085f, R * 0.96f, 0.085f, R * 0.86f);
            m.Lathe(0, X * (s * 0.135f), X * s, 32, -0.08f, 0f, -0.07f, R * 0.86f, 0.07f, R * 0.86f, 0.075f, R * 0.80f, 0.035f, R * 0.76f, 0.005f, R * 0.46f, 0.035f, R * 0.38f, 0.075f, R * 0.36f, 0.085f, R * 0.30f, 0.12f, R * 0.28f, 0.13f, R * 0.22f, 0.13f, 0f);
            for (int i = 0; i < 10; i++)
            {
                float a = i * Mathf.PI / 5f;
                Vector3 d = P(0, Mathf.Cos(a), Mathf.Sin(a));
                m.Rod(0, d * (R * 0.37f) + X * (s * 0.16f), d * (R * 0.37f) + X * (s * 0.225f), 0.016f, 0.016f, 6);
                if (i % 2 == 0) m.Rod(2, d * (R * 0.62f) + X * (s * 0.14f), d * (R * 0.62f) + X * (s * 0.165f), R * 0.08f, R * 0.08f, 10);
            }
        }
    }

    // Toothed wheel that pulls the track
    static void Sprocket(MeshMaker m, float R)
    {
        TankWheel(m, R * 0.90f);
        foreach (float s in new[] { -1f, 1f })
        {
            m.Lathe(0, Vector3.right * (s * 0.20f), Vector3.right * s, 24, 0, R * 0.6f, 0, R * 0.95f, 0.03f, R * 0.95f, 0.03f, R * 0.6f);
            for (int i = 0; i < 11; i++)
                m.Box(0, Quaternion.Euler(i * 360f / 11f, 0, 0) * P(s * 0.215f, R * 0.98f, 0), P(0.035f, R * 0.2f, R * 0.2f), Quaternion.Euler(i * 360f / 11f, 0, 0), 0.02f);
        }
    }
}
