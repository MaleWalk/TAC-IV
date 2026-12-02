using System;
using System.Collections.Generic;
using UnityEngine;

// Patrol boat, frigate and their guns. The water line is at y = 0.
// Parts: 0 paint, 1 glass, 2 dark, 3 lamps, 4 deck, 5 red underwater paint.
public partial class VehicleModels
{
    // Smooth hull. deck/water = half widths, high = deck height, deep = keel depth (all along the length)
    static void Hull(MeshMaker m, float back, float front, int steps, float[] deck, float[] water, float[] high, float[] deep, float bulwark, float bulwarkFrom, float lean)
    {
        const int under = 9, over = 8;
        float band = deepest(deep) * 0.10f;
        var rings = new List<Vector3[]>();
        var top = new List<Vector3[]>();
        for (int i = 0; i <= steps; i++)
        {
            float u = i / (float)steps, z = Mathf.Lerp(back, front, 1f - Mathf.Pow(1f - u, 1.35f));
            float d = MeshMaker.Curve(z, deck), w = MeshMaker.Curve(z, water), h = MeshMaker.Curve(z, high), k = MeshMaker.Curve(z, deep);
            float wall = bulwark * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(bulwarkFrom, bulwarkFrom + (front - back) * 0.06f, z));
            float e = Mathf.InverseLerp(front - (front - back) * 0.30f, front, z);          // the bow leans forward
            float Z(float y) => z + lean * e * e * Mathf.InverseLerp(-k, h, y);
            var half = new List<Vector3>();
            for (int j = 0; j < under; j++)
            {
                float a = j / (under - 1f) * Mathf.PI * 0.5f, y = -k * Mathf.Pow(Mathf.Cos(a), 0.8f);
                if (j == under - 1) y = -band;
                half.Add(P(w * Mathf.Pow(Mathf.Sin(a), 0.75f), y, Z(y)));
            }
            half.Add(P(w + (d - w) * 0.02f, band, Z(band)));
            for (int j = 1; j <= over; j++)
            {
                float t = j / (float)over, y = Mathf.Lerp(band, h + wall, t);
                half.Add(P(w + (d - w) * Mathf.Lerp(0.02f, 1f, t * t * 0.55f + t * 0.45f), y, Z(y)));
            }
            float rim = Mathf.Min(0.12f * Mathf.Max(0.5f, (front - back) * 0.01f), d * 0.5f);
            half.Add(P(Mathf.Max(0, d - rim), h + wall, Z(h + wall)));
            half.Add(P(Mathf.Max(0, d - rim), h, Z(h)));
            half.Add(P(0, h + d * 0.012f, Z(h)));
            rings.Add(Both(half.ToArray()));
        }
        int half0 = under + 1 + over + 3, n = half0 * 2 - 2;
        m.Loft(0, rings, true, (i, j) =>
        {
            int k = j < half0 - 1 ? j : n - 1 - j;                   // same on both sides
            return k < under - 1 ? 5 : k == under - 1 ? 2 : k >= half0 - 2 ? 4 : 0;
        });
        static float deepest(float[] t) { float x = 0; for (int i = 1; i < t.Length; i += 2) x = Mathf.Max(x, t[i]); return x; }
    }

    // Row of windows on a face
    static void Windows(MeshMaker m, int count, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float v0, float v1, float gap, float thick, int frame = 2)
    {
        for (int i = 0; i < count; i++)
        {
            float u0 = (i + gap) / count, u1 = (i + 1 - gap) / count;
            m.Pane(1, a, b, c, d, u0, u1, v0, v1, thick);
            if (frame >= 0) m.Pane(frame, a, b, c, d, u0 - gap * 0.4f / count, u1 + gap * 0.4f / count, v0 - 0.04f, v1 + 0.04f, thick * 0.5f);
        }
    }

    static void Raft(MeshMaker m, Vector3 c, float r, float length)
    {
        m.Rod(0, c - Vector3.forward * length * 0.5f, c + Vector3.forward * length * 0.5f, r, r, 16);
        foreach (float z in new[] { -0.25f, 0.25f }) m.Rod(2, c + Vector3.forward * (z * length - 0.03f), c + Vector3.forward * (z * length + 0.03f), r * 1.03f, r * 1.03f, 16);
        m.Box(2, c + Vector3.down * r * 0.9f, P(r * 1.5f, r * 0.5f, length * 0.7f), 0.03f);
    }

    static void PatrolBoat(MeshMaker m)
    {
        Hull(m, -11f, 10.6f, 60,
            new[] { -11f, 2.55f, -4f, 2.75f, 2f, 2.72f, 6f, 2.2f, 9f, 1.15f, 10.6f, 0.06f },
            new[] { -11f, 2.35f, -4f, 2.45f, 2f, 2.1f, 6f, 1.25f, 9f, 0.45f, 10.6f, 0.02f },
            new[] { -11f, 1.35f, -4f, 1.4f, 2f, 1.6f, 6f, 1.95f, 10.6f, 2.5f },
            new[] { -11f, 0.85f, -4f, 1.15f, 4f, 1.2f, 8.5f, 0.8f, 10.6f, 0.15f }, 0.35f, 2.5f, 1.2f);
        m.Mirror(() =>
        {
            m.Rod(2, P(2.66f, 1.10f, -10.6f), P(2.83f, 1.16f, -4f), 0.09f, 0.09f, 8);                        // rubbing strip
            m.Rod(2, P(2.83f, 1.16f, -4f), P(2.80f, 1.36f, 2f), 0.09f, 0.09f, 8);
            m.Box(2, P(1.2f, -0.65f, -11.1f), P(0.30f, 0.5f, 0.6f), 0.08f);                                  // water jets
            m.Rod(2, P(1.2f, -0.25f, -10.9f), P(1.2f, -0.28f, -11.5f), 0.34f, 0.28f, 16);
            for (int i = 0; i < 5; i++) m.Rod(2, P(2.74f + (i < 2 ? -0.02f : 0.0f), 0.95f, -8.5f + i * 2.6f), P(2.76f, 0.55f, -8.5f + i * 2.6f), 0.14f, 0.14f, 10);      // fenders
        });

        // Lower cabin, bridge, roof
        m.Block(0, 0, 1.3f, 1.98f, -4.8f, 4.4f, 3.0f, 1.80f, -4.5f, 3.1f, 0.20f, 4);
        float b = 2.98f, t = 4.10f;
        m.Block(0, 0, b, 1.76f, -2.2f, 2.95f, t, 1.50f, -1.9f, 1.95f, 0.16f, 4);
        m.Block(0, 0, t - 0.05f, 1.62f, -2.15f, 2.2f, t + 0.13f, 1.52f, -2.0f, 2.05f, 0.14f, 4);
        Windows(m, 5, P(-1.66f, b, 2.96f), P(1.66f, b, 2.96f), P(1.40f, t, 1.96f), P(-1.40f, t, 1.96f), 0.30f, 0.82f, 0.06f, 0.02f);
        Windows(m, 3, P(-1.5f, b, -2.2f), P(1.5f, b, -2.2f), P(1.3f, t, -1.9f), P(-1.3f, t, -1.9f), 0.35f, 0.80f, 0.10f, 0.02f);
        m.Mirror(() =>
        {
            Windows(m, 4, P(1.765f, b, -2.1f), P(1.765f, b, 2.75f), P(1.505f, t, 1.80f), P(1.505f, t, -1.8f), 0.30f, 0.80f, 0.06f, 0.02f);
            for (int i = 0; i < 4; i++) m.Rod(2, P(1.86f, 2.25f, -3.2f + i * 1.5f), P(1.925f, 2.25f, -3.2f + i * 1.5f), 0.23f, 0.22f, 18);           // round windows
            for (int i = 0; i < 4; i++) m.Rod(1, P(1.90f, 2.25f, -3.2f + i * 1.5f), P(1.935f, 2.25f, -3.2f + i * 1.5f), 0.17f, 0.17f, 18);
            m.Box(0, P(1.84f, 2.25f, 2.8f), P(0.12f, 1.35f, 0.62f), Quaternion.Euler(0, 0, 6), 0.03f);                                        // door
            m.Bar(2, 0.025f, 6, P(1.90f, 3.05f, -3.9f), P(1.96f, 3.15f, -2.5f), P(1.94f, 3.15f, 2.6f));
            // Railings
            m.Rail(2, 0.85f, 1.2f, 0.025f, P(2.42f, 1.36f, -10.7f), P(2.62f, 1.4f, -4f), P(2.62f, 1.55f, 1.6f));
            m.Rail(2, 0.75f, 0.9f, 0.022f, P(1.62f, 2.98f, -4.2f), P(1.66f, 2.98f, -2.4f));
            m.Rail(2, 0.65f, 1.2f, 0.022f, P(2.55f, 2.02f, 4.5f), P(1.75f, 2.55f, 8.0f), P(0.25f, 2.90f, 11.2f));
            m.Box(2, P(2.2f, 1.45f, -9.8f), P(0.16f, 0.16f, 0.45f), 0.04f);                                  // posts for ropes
            m.Box(2, P(1.35f, 2.50f, 8.0f), P(0.14f, 0.16f, 0.40f), 0.04f);
            // Lamps, life rings
            m.Box(3, P(1.66f, 3.95f, 1.2f), P(0.14f, 0.12f, 0.20f), 0.03f);
            m.Lathe(5, P(1.70f, 3.5f, -2.45f), Vector3.back, 20, 0, 0.20f, -0.03f, 0.26f, 0f, 0.32f, 0.06f, 0.32f, 0.09f, 0.26f, 0.06f, 0.20f);
            Raft(m, P(1.25f, 3.32f, -3.35f), 0.28f, 1.1f);
            // Roof lamp and horn
            m.Rod(2, P(0.95f, 4.2f, 1.55f), P(0.95f, 4.45f, 1.55f), 0.05f, 0.05f, 8);
            m.Rod(2, P(0.95f, 4.55f, 1.40f), P(0.95f, 4.55f, 1.70f), 0.14f, 0.18f, 16);
            m.Rod(3, P(0.95f, 4.55f, 1.70f), P(0.95f, 4.55f, 1.72f), 0.155f, 0.14f, 16);
            // Slanted exhausts and mast legs
            m.Box(0, P(1.30f, 1.95f, -6.2f), P(0.9f, 1.2f, 1.6f), 0.12f);
            for (int i = 0; i < 5; i++) m.Box(2, P(1.765f, 1.75f + i * 0.14f, -6.2f), P(0.04f, 0.05f, 1.2f), 0.01f);
            m.Rod(0, P(0.75f, 4.1f, -1.4f), P(0.20f, 6.1f, -1.05f), 0.07f, 0.05f, 8);
        });
        // Mast
        m.Rod(0, P(0, 4.1f, -0.3f), P(0, 6.1f, -0.9f), 0.07f, 0.05f, 8);
        m.Box(0, P(0, 6.1f, -0.95f), P(0.9f, 0.10f, 0.7f), 0.03f);
        m.Rod(0, P(0, 6.1f, -1.0f), P(0, 7.6f, -1.0f), 0.05f, 0.03f, 8);
        m.Rod(0, P(-0.9f, 6.75f, -1.0f), P(0.9f, 6.75f, -1.0f), 0.03f, 0.03f, 6);
        foreach (float x in new[] { -0.85f, 0.85f }) m.Rod(2, P(x, 6.75f, -1.0f), P(x, 7.9f, -1.0f), 0.015f, 0.008f, 5);
        m.Rod(2, P(0, 6.15f, -0.75f), P(0, 6.35f, -0.75f), 0.09f, 0.08f, 12);
        m.Box(0, P(0, 6.42f, -0.75f), P(1.5f, 0.14f, 0.20f), 0.04f);                                         // radar bar
        m.Ball(0, P(0, 5.15f, -0.15f), P(0.34f, 0.34f, 0.34f), 20);                                           // dome
        m.Lathe(0, P(0, 4.2f, -0.15f), Vector3.up, 14, 0, 0.18f, 0.7f, 0.14f);
        m.Lathe(3, P(0, 7.6f, -1.0f), Vector3.up, 10, 0, 0.05f, 0.1f, 0.05f, 0.12f, 0f);
        // Gun base on the front deck
        m.Lathe(0, P(0, 1.75f, 5.7f), Vector3.up, 32, 0, 0.95f, 0.08f, 0.95f, 0.14f, 0.80f, 0.52f, 0.72f, 0.60f, 0.68f, 0.62f, 0f);
        // Hatch, winch and anchor
        m.Box(4, P(0, 2.12f, 7.5f), P(0.8f, 0.12f, 0.8f), 0.04f);
        m.Rod(2, P(-0.3f, 2.45f, 8.9f), P(0.3f, 2.45f, 8.9f), 0.16f, 0.16f, 14);
        m.Box(2, P(0, 2.32f, 8.9f), P(0.8f, 0.2f, 0.5f), 0.04f);
        m.Rod(2, P(0, 2.48f, 9.2f), P(0, 2.60f, 11.1f), 0.05f, 0.04f, 8);
        // Back deck: rubber boat on a ramp, and its crane
        m.Mirror(() => m.Bar(2, 0.26f, 14, P(0.75f, 1.85f, -10.8f), P(0.75f, 1.85f, -8.6f), P(0.45f, 1.95f, -7.7f), P(0f, 2.0f, -7.45f)));
        m.Box(4, P(0, 1.72f, -9.5f), P(1.4f, 0.16f, 2.9f), 0.04f);
        m.Box(2, P(0, 2.0f, -9.3f), P(0.5f, 0.55f, 0.6f), 0.08f);
        m.Box(2, P(0, 2.0f, -10.95f), P(0.4f, 0.7f, 0.45f), 0.08f);
        m.Bar(0, 0.09f, 8, P(0f, 3.0f, -4.4f), P(0f, 4.0f, -4.5f), P(0f, 4.3f, -7.6f));
        m.Rod(2, P(0, 4.28f, -7.5f), P(0, 2.4f, -7.5f), 0.012f, 0.012f, 4);
        m.Rail(2, 0.85f, 1.2f, 0.025f, P(-2.42f, 1.36f, -10.8f), P(-1.1f, 1.36f, -10.8f));
        m.Rail(2, 0.85f, 1.2f, 0.025f, P(1.1f, 1.36f, -10.8f), P(2.42f, 1.36f, -10.8f));
    }

    static void BoatMount(MeshMaker m)
    {
        m.Lathe(0, P(0, -0.65f, 0), Vector3.up, 32, 0, 0.62f, 0.12f, 0.62f, 0.14f, 0.56f, 0.30f, 0.54f, 0.32f, 0.1f);
        m.Mirror(() =>
        {
            m.Side(0, 0.26f, 0.58f, -0.80f, -0.36f, 0.55f, -0.36f, 0.72f, -0.10f, 0.42f, 0.42f, -0.45f, 0.50f, -0.86f, 0.10f);
            m.Side(0, 0.58f, 0.64f, -0.55f, -0.25f, 0.40f, -0.25f, 0.46f, 0.0f, 0.28f, 0.28f, -0.38f, 0.34f, -0.60f, 0.06f);
            m.Rod(2, P(0.20f, 0.1f, 0.2f), P(0.66f, 0.1f, 0.2f), 0.10f, 0.10f, 16);
            foreach (float z in new[] { -0.4f, 0.25f }) m.Rod(2, P(0.63f, -0.15f, z), P(0.655f, -0.15f, z), 0.03f, 0.03f, 6);
        });
        m.Side(0, -0.26f, 0.26f, -0.80f, -0.36f, 0.40f, -0.36f, 0.30f, -0.24f, -0.50f, -0.22f, -0.62f, 0.20f, -0.86f, 0.10f);
    }

    static void BoatGun(MeshMaker m)
    {
        m.Box(0, P(0, 0, 0.05f), P(0.40f, 0.40f, 1.0f), 0.06f);
        m.Box(0, P(0, 0.19f, -0.05f), P(0.26f, 0.08f, 0.6f), 0.03f);
        m.Lathe(0, P(0, 0, 0.52f), Vector3.forward, 20, 0, 0.20f, 0.14f, 0.17f, 0.24f, 0.12f);
        m.Bar(2, 0.06f, 8, P(0.15f, -0.05f, 0.1f), P(0.25f, 0.02f, 0.12f), P(0.25f, -0.20f, 0.10f), P(0.2f, -0.35f, 0.05f));
        m.Box(2, P(-0.15f, 0.31f, 0.02f), P(0.20f, 0.20f, 0.40f), 0.04f);                                  // sight
        m.Box(1, P(-0.15f, 0.32f, 0.225f), P(0.14f, 0.13f, 0.03f), 0.01f);
        m.Rod(2, P(0.12f, 0.28f, -0.05f), P(0.12f, 0.28f, 0.28f), 0.055f, 0.065f, 14);
        m.Rod(1, P(0.12f, 0.28f, 0.28f), P(0.12f, 0.28f, 0.29f), 0.05f, 0.05f, 14);
        for (int i = 0; i < 9; i++) m.Lathe(2, P(0, 0, 0.76f + i * 0.055f), Vector3.forward, 18, 0, 0.085f, 0.008f, 0.115f, 0.028f, 0.115f, 0.036f, 0.085f);      // recoil spring
        m.Lathe(2, P(0, 0, 0.74f), Vector3.forward, 18, 0, 0.095f, 0.52f, 0.085f, 0.55f, 0.072f, 1.35f, 0.064f, 1.95f, 0.054f);
        m.Lathe(2, P(0, 0, 2.66f), Vector3.forward, 18, 0, 0.055f, 0.02f, 0.085f, 0.08f, 0.088f, 0.09f, 0.062f, 0.13f, 0.062f, 0.14f, 0.092f, 0.20f, 0.092f, 0.21f, 0.062f, 0.25f, 0.062f, 0.26f, 0.088f, 0.34f, 0.075f, 0.34f, 0.03f, 0.2f, 0.03f, 0.2f, 0f);
    }

    static void Frigate(MeshMaker m)
    {
        float[] high = { -55f, 5.0f, -20f, 5.0f, 5f, 5.2f, 25f, 6.0f, 43f, 7.2f, 53f, 8.2f };
        float[] wide = { -55f, 5.9f, -35f, 6.8f, 0f, 7.0f, 20f, 6.75f, 33f, 5.5f, 43f, 3.7f, 50f, 1.5f, 53f, 0.10f };
        Hull(m, -55f, 53f, 110, wide, new[] { -55f, 5.3f, -35f, 6.4f, 0f, 6.8f, 20f, 5.6f, 33f, 3.5f, 43f, 1.6f, 50f, 0.4f, 53f, 0.04f }, high,
            new[] { -55f, 1.6f, -45f, 2.8f, -30f, 4.3f, 0f, 4.5f, 40f, 4.4f, 49f, 3.6f, 53f, 0.8f }, 0.9f, 30f, 4.5f);
        m.Ball(5, P(0, -3.4f, 48.5f), P(1.3f, 1.5f, 4.6f), 24);                                                // sonar dome
        float Deck(float z) => MeshMaker.Curve(z, high);
        float Wide(float z) => MeshMaker.Curve(z, wide);

        m.Mirror(() =>
        {
            // Propeller, shaft, rudder, stabiliser fin
            m.Rod(2, P(2.6f, -3.0f, -30f), P(2.6f, -3.6f, -47f), 0.28f, 0.28f, 10);
            m.Rod(2, P(2.6f, -3.6f, -46.6f), P(2.6f, -3.62f, -48.2f), 0.55f, 0.20f, 14);
            for (int i = 0; i < 5; i++) { var q = Quaternion.Euler(0, 0, i * 72); m.Box(2, P(2.6f, -3.6f, -47.2f) + q * P(0, 1.0f, 0), P(0.75f, 1.6f, 0.12f), q * Quaternion.Euler(0, 35, 0), 0.05f); }
            m.Side(5, 2.45f, 2.75f, -52.5f, -0.5f, -49.8f, -0.5f, -50.3f, -4.2f, -52f, -4.2f);
            m.Extrude(5, Vector3.up * 0.2f, P(6.0f, -3.0f, 1f), P(8.0f, -3.9f, 0.4f), P(8.0f, -3.9f, -1f), P(6.0f, -3.0f, -1.6f));
            // Rails round the deck
            Vector3 Edge(float z) => P(Wide(z) - 0.25f, Deck(z), z);
            m.Rail(2, 1.05f, 2.2f, 0.035f, Edge(-54.5f), Edge(-46f), Edge(-35f));
            m.Rail(2, 1.05f, 2.2f, 0.035f, Edge(20f), Edge(25f), Edge(29.5f));
            // Openings and an anchor in the side
            m.Box(2, P(3.55f, 5.6f, 44.4f), P(0.5f, 0.9f, 1.0f), Quaternion.Euler(0, -20, -28), 0.15f);
            m.Bar(2, 0.14f, 8, P(3.3f, 5.5f, 44.4f), P(3.45f, 4.5f, 44.5f), P(3.5f, 4.2f, 43.9f));
            m.Bar(2, 0.14f, 8, P(3.45f, 4.3f, 44.5f), P(3.5f, 4.2f, 45.1f));
            for (int i = 0; i < 7; i++) m.Rod(2, P(6.6f, 3.3f, -28f + i * 7f), P(7.02f, 3.3f, -28f + i * 7f), 0.26f, 0.26f, 14);
        });

        // Front block and bridge
        m.Block(0, 0, 5.0f, 6.35f, -9f, 20f, 8.2f, 5.75f, -8.6f, 18.9f, 0.5f, 4);
        m.Block(0, 0, 8.1f, 5.6f, -7.5f, 18.6f, 10.7f, 5.15f, -7f, 17.7f, 0.5f, 4);
        const float b = 10.6f, t = 12.9f;
        m.Block(0, 0, b, 5.5f, 8.2f, 17.6f, t, 4.9f, 8.6f, 16.6f, 0.4f, 4);
        m.Block(0, 0, t - 0.05f, 5.15f, 8.3f, 17.0f, t + 0.28f, 4.9f, 8.6f, 16.7f, 0.35f, 4);
        Windows(m, 9, P(-5.1f, b, 17.6f), P(5.1f, b, 17.6f), P(4.55f, t, 16.6f), P(-4.55f, t, 16.6f), 0.42f, 0.80f, 0.06f, 0.05f);
        m.Mirror(() =>
        {
            Windows(m, 6, P(5.5f, b, 9f), P(5.5f, b, 17.2f), P(4.9f, t, 16.2f), P(4.9f, t, 9.2f), 0.42f, 0.80f, 0.06f, 0.05f);
            // Bridge wing
            m.Box(0, P(5.95f, 10.75f, 13.5f), P(1.7f, 0.22f, 3.4f), 0.06f);
            m.Box(0, P(6.75f, 11.3f, 13.5f), P(0.10f, 1.0f, 3.4f), 0.03f);
            m.Box(0, P(6.0f, 11.3f, 15.15f), P(1.5f, 1.0f, 0.10f), 0.03f);
            m.Rod(2, P(6.3f, 10.8f, 14.3f), P(6.3f, 12.1f, 14.3f), 0.07f, 0.07f, 8);
            m.Rod(2, P(6.3f, 12.2f, 14.1f), P(6.3f, 12.2f, 14.5f), 0.26f, 0.30f, 16);
            m.Rod(3, P(6.3f, 12.2f, 14.5f), P(6.3f, 12.2f, 14.54f), 0.26f, 0.24f, 16);
            // Doors, vents, ladders on the block sides
            foreach (float z in new[] { -5f, 2.5f, 11f })
            {
                m.Box(0, P(6.16f, 6.3f, z), P(0.18f, 2.0f, 1.0f), Quaternion.Euler(0, 0, 10.6f), 0.08f);
                m.Box(2, P(6.22f, 6.4f, z + 0.35f), P(0.14f, 0.3f, 0.07f), 0.02f);
            }
            for (int k = 0; k < 2; k++)
            {
                m.Box(2, P(6.02f, 7.1f, -1.8f + k * 8.4f), P(0.12f, 1.0f, 2.2f), Quaternion.Euler(0, 0, 10.6f), 0.03f);
                for (int i = 0; i < 6; i++) m.Box(0, P(6.08f, 6.72f + i * 0.15f, -1.8f + k * 8.4f), P(0.16f, 0.04f, 2.1f), Quaternion.Euler(0, 0, 30f), 0.01f);
            }
            foreach (float z in new[] { 1f, 6f, 14.5f }) { m.Rod(2, P(5.2f, 9.5f, z), P(5.44f, 9.5f, z), 0.30f, 0.30f, 16); m.Rod(1, P(5.3f, 9.5f, z), P(5.47f, 9.5f, z), 0.23f, 0.23f, 16); }
            m.Rail(2, 1.0f, 1.8f, 0.03f, P(5.65f, 8.2f, -8.3f), P(5.65f, 8.2f, 18.3f), P(0f, 8.2f, 18.6f));
            m.Rail(2, 1.0f, 1.8f, 0.03f, P(5.0f, 10.7f, -6.8f), P(5.0f, 10.7f, 8.0f));
            for (int i = 0; i < 4; i++) Raft(m, P(5.4f, 8.75f, -6.5f + i * 2.2f), 0.45f, 1.7f);
            m.Rod(0, P(4.2f, 13.1f, 10f), P(4.2f, 14.2f, 10f), 0.35f, 0.25f, 14);                              // satellite domes
            m.Ball(0, P(4.2f, 15.0f, 10f), P(1.05f, 1.05f, 1.05f), 24);
            foreach (float z in new[] { 9f, 16f }) { m.Rod(2, P(4.7f, 13.1f, z), P(5.3f, 19f, z - 0.6f), 0.06f, 0.02f, 6); }
            // Torpedo tubes
            for (int i = 0; i < 3; i++) m.Rod(0, P(5.9f + (i == 1 ? 0.28f : 0f), 6.0f + i * 0.45f, -12.4f), P(5.9f + (i == 1 ? 0.28f : 0f), 6.0f + i * 0.45f, -9.2f), 0.25f, 0.25f, 14);
        });

        // Main mast: tapering tower with platforms
        m.Block(0, 0, 10.6f, 2.6f, 1.6f, 8.8f, 16.5f, 1.7f, 2.9f, 7.6f, 0.3f, 3);
        m.Block(0, 0, 16.4f, 1.6f, 3.0f, 7.4f, 22.5f, 0.75f, 4.3f, 6.5f, 0.2f, 3);
        m.Rod(0, P(0, 22.4f, 5.4f), P(0, 29f, 5.2f), 0.28f, 0.08f, 10);
        m.Block(0, 0, 16.4f, 2.5f, 2.3f, 8.3f, 16.75f, 2.5f, 2.3f, 8.3f, 0.4f, 3);
        m.Rail(2, 0.9f, 1.2f, 0.03f, P(-2.4f, 16.75f, 2.5f), P(-2.4f, 16.75f, 8.1f), P(2.4f, 16.75f, 8.1f), P(2.4f, 16.75f, 2.5f), P(-2.4f, 16.75f, 2.5f));
        m.Block(0, 0, 22.4f, 1.5f, 3.9f, 7.0f, 22.65f, 1.5f, 3.9f, 7.0f, 0.3f, 3);
        foreach (float a in new[] { 0f, 90f, 180f, 270f })                                                    // flat radars on four sides
        {
            var q = Quaternion.Euler(0, a, 0);
            m.Box(2, P(0, 20.2f, 5.3f) + q * P(0, 0, a % 180 == 0 ? 1.75f : 1.28f), P(a % 180 == 0 ? 1.7f : 2.2f, 2.3f, 0.12f), q * Quaternion.Euler(a % 180 == 0 ? -9 : -8, 0, 0), 0.05f);
        }
        m.Rod(0, P(0, 22.6f, 6.6f), P(0, 23.5f, 6.6f), 0.22f, 0.22f, 12);                                       // turning radar
        m.Loft(0, new[] { MeshMaker.Rect(P(-2.6f, 24.1f, 6.6f), Vector3.up, Vector3.forward, 0.35f, 0.10f, 0.05f), MeshMaker.Rect(P(0, 24.1f, 6.35f), Vector3.up, Vector3.forward, 0.75f, 0.16f, 0.05f), MeshMaker.Rect(P(2.6f, 24.1f, 6.6f), Vector3.up, Vector3.forward, 0.35f, 0.10f, 0.05f) });
        foreach (float y in new[] { 25.0f, 26.8f })
        {
            m.Rod(0, P(-3.2f + (y - 25f) * 0.5f, y, 5.3f), P(3.2f - (y - 25f) * 0.5f, y, 5.3f), 0.07f, 0.07f, 8);
            foreach (float x in new[] { -1f, -0.5f, 0.5f, 1f }) m.Rod(2, P(x * (3.1f - (y - 25f) * 0.5f), y - 0.4f, 5.3f), P(x * (3.1f - (y - 25f) * 0.5f), y + 1.1f, 5.3f), 0.05f, 0.02f, 6);
        }
        m.Lathe(3, P(0, 29f, 5.2f), Vector3.up, 10, 0, 0.12f, 0.2f, 0.12f, 0.26f, 0f);
        m.Rod(0, P(0, 13.1f, 13.4f), P(0, 14.0f, 13.4f), 0.7f, 0.5f, 16);                                        // gun director on the bridge roof
        m.Box(0, P(0, 14.6f, 13.4f), P(1.4f, 1.1f, 1.1f), 0.15f);
        m.Lathe(2, P(0, 14.7f, 13.85f), Vector3.forward, 24, 0, 0.15f, 0.12f, 0.45f, 0.30f, 0.72f, 0.33f, 0.72f, 0.20f, 0.42f, 0.12f, 0f);

        // Funnel with slanted sides and louvres
        m.Block(0, 0, 4.9f, 4.4f, -14.6f, -8.4f, 9.6f, 3.7f, -14.0f, -8.8f, 0.4f, 3);
        m.Block(0, 0, 9.4f, 2.9f, -13.4f, -7.0f, 14.8f, 2.0f, -12.6f, -7.4f, 0.5f, 4);
        m.Block(2, 0, 14.7f, 2.05f, -12.6f, -7.3f, 15.4f, 1.95f, -12.5f, -7.4f, 0.5f, 4);
        for (int i = 0; i < 2; i++) m.Lathe(2, P(0, 15.2f, -8.9f - i * 2.2f), P(0, 1f, -0.25f), 20, 0, 0.8f, 1.1f, 0.75f, 1.1f, 0.62f, 0.2f, 0.62f, 0.2f, 0f);
        m.Mirror(() =>
        {
            m.Box(2, P(2.55f, 12.0f, -10.1f), P(0.14f, 2.4f, 3.6f), Quaternion.Euler(0, 0, 9.5f), 0.05f);
            for (int i = 0; i < 9; i++) m.Box(0, P(2.80f - i * 0.045f, 11.0f + i * 0.25f, -10.1f), P(0.25f, 0.06f, 3.5f), Quaternion.Euler(0, 0, 35f), 0.015f);
        });

        // Missile launchers behind the bridge block, crossed
        for (int s = -1; s <= 1; s += 2)
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = P(s * (i % 2 * 0.75f - 0.37f), 10.2f + (i / 2) * 0.75f, -4.6f + s * 1.1f), d = P(s * 0.95f, 0.28f, 0).normalized;
                m.Rod(0, c + Vector3.forward * (i % 2 * 0.8f) - d * 2.0f + Vector3.up * 0.9f, c + Vector3.forward * (i % 2 * 0.8f) + d * 2.0f + Vector3.up * 0.9f, 0.34f, 0.34f, 14);
            }
        m.Box(0, P(0, 10.9f, -4.6f), P(1.6f, 0.8f, 4.0f), 0.1f);

        // Hangar
        m.Block(0, 0, 4.8f, 6.2f, -34f, -14f, 9.9f, 5.4f, -33.4f, -14.4f, 0.4f, 4);
        m.Box(2, P(0, 7.0f, -33.86f), P(7.6f, 4.0f, 0.14f), Quaternion.Euler(6.7f, 0, 0), 0.04f);
        for (int i = 0; i < 9; i++) m.Box(0, P(0, 5.35f + i * 0.42f, -34.0f + i * 0.049f), P(7.4f, 0.34f, 0.06f), Quaternion.Euler(6.7f, 0, 0), 0.02f);
        m.Mirror(() =>
        {
            m.Rail(2, 1.0f, 2f, 0.03f, P(0f, 9.9f, -33.1f), P(5.2f, 9.9f, -33.1f), P(5.2f, 9.9f, -14.7f));
            for (int i = 0; i < 3; i++) Raft(m, P(4.6f, 10.45f, -24f + i * 2.4f), 0.45f, 1.7f);
            // Rubber boat in a side bay
            m.Box(2, P(5.95f, 6.6f, -21.5f), P(0.5f, 2.8f, 8.2f), Quaternion.Euler(0, 0, 9), 0.1f);
            m.Bar(2, 0.40f, 14, P(6.3f, 6.2f, -25f), P(6.3f, 6.2f, -19.5f), P(6.15f, 6.5f, -18.2f));
            m.Box(5, P(6.25f, 6.6f, -22.5f), P(0.6f, 0.5f, 4.0f), 0.15f);
            m.Bar(0, 0.14f, 8, P(5.6f, 8.2f, -24f), P(6.6f, 8.6f, -24f)); m.Bar(0, 0.14f, 8, P(5.6f, 8.2f, -19.5f), P(6.6f, 8.6f, -19.5f));
            foreach (float z in new[] { -30f, -17f }) m.Box(0, P(6.0f, 6.2f, z), P(0.2f, 2.0f, 1.0f), Quaternion.Euler(0, 0, 9), 0.08f);
            m.Rod(2, P(3.2f, 9.9f, -17f), P(3.4f, 15f, -17.8f), 0.06f, 0.02f, 6);
        });
        m.Lathe(0, P(0, 9.5f, -29f), Vector3.up, 32, 0, 1.5f, 0.15f, 1.5f, 0.3f, 1.2f, 0.4f, 0f);               // base of the rear gun
        m.Rod(0, P(0, 9.9f, -20.5f), P(0, 11.0f, -20.5f), 0.9f, 0.6f, 16);                                       // second dome
        m.Ball(0, P(0, 11.9f, -20.5f), P(1.4f, 1.4f, 1.4f), 24);
        m.Box(3, P(0, 9.5f, -33.75f), P(3f, 0.2f, 0.2f), 0.04f);

        // Helicopter deck: markings
        m.Lathe(0, P(0, 5.02f, -44.5f), Vector3.up, 48, 0, 4.2f, 0.06f, 4.2f, 0.06f, 3.8f, 0f, 3.8f);
        m.Box(0, P(0, 5.06f, -44.5f), P(0.35f, 0.04f, 2.6f), 0.01f);
        foreach (float x in new[] { -1f, 1f }) m.Box(0, P(x, 5.06f, -44.5f), P(0.35f, 0.04f, 2.6f), 0.01f);
        m.Box(0, P(0, 5.065f, -44.5f), P(2f, 0.04f, 0.35f), 0.01f);
        m.Box(0, P(0, 5.05f, -53.6f), P(10.2f, 0.04f, 0.25f), 0.01f);
        m.Box(0, P(0, 5.05f, -35.4f), P(11f, 0.04f, 0.25f), 0.01f);
        m.Box(2, P(0, 5.07f, -40f), P(0.5f, 0.06f, 9f), 0.02f);

        // Front deck: gun base, missile cells, breakwater, winches
        m.Lathe(0, P(0, 5.7f, 31.2f), Vector3.up, 40, 0, 3.2f, 0.4f, 3.2f, 0.5f, 2.7f, 0.95f, 2.5f, 1.05f, 2.3f, 1.05f, 0f);
        m.Block(0, 0, 5.6f, 2.9f, 21.2f, 26.4f, 6.75f, 2.8f, 21.4f, 26.2f, 0.2f, 2);
        for (int x = 0; x < 4; x++)
            for (int z = 0; z < 4; z++)
            {
                m.Box(2, P(-1.95f + x * 1.3f, 6.76f, 22.0f + z * 1.2f), P(1.1f, 0.10f, 1.0f), 0.04f);
                m.Box(0, P(-1.95f + x * 1.3f, 6.80f, 22.0f + z * 1.2f), P(0.95f, 0.08f, 0.85f), 0.03f);
            }
        m.Extrude(0, P(0, 0, 0.15f), P(-4.6f, 6.4f, 35.2f), P(0, 6.4f, 37.2f), P(0, 7.6f, 37.5f), P(-4.5f, 7.4f, 35.5f));
        m.Extrude(0, P(0, 0, 0.15f), P(4.6f, 6.4f, 35.2f), P(0, 6.4f, 37.2f), P(0, 7.6f, 37.5f), P(4.5f, 7.4f, 35.5f));
        m.Mirror(() =>
        {
            m.Rod(2, P(1.2f, 7.1f, 42.5f), P(1.2f, 7.9f, 42.5f), 0.42f, 0.36f, 18);
            m.Lathe(2, P(1.2f, 7.9f, 42.5f), Vector3.up, 18, 0, 0.5f, 0.15f, 0.5f, 0.2f, 0f);
            m.Bar(2, 0.10f, 6, P(1.2f, 7.35f, 43f), P(1.5f, 7.75f, 46f), P(2.2f, 7.85f, 46.5f));
            foreach (float z in new[] { 39f, 48.5f }) for (int k = 0; k < 2; k++) m.Rod(2, P(Wide(z) - 1.0f, Deck(z), z + k * 0.7f), P(Wide(z) - 1.0f, Deck(z) + 0.6f, z + k * 0.7f), 0.18f, 0.2f, 12);
            foreach (float z in new[] { -52f }) for (int k = 0; k < 2; k++) m.Rod(2, P(5.1f, 5f, z + k * 0.7f), P(5.1f, 5.6f, z + k * 0.7f), 0.18f, 0.2f, 12);
        });
        m.Rod(0, P(0, 8.3f, 54.5f), P(0, 11.5f, 54.5f), 0.07f, 0.05f, 8);
        m.Rod(0, P(0, 5f, -54.5f), P(0, 8.5f, -54.9f), 0.07f, 0.05f, 8);
    }

    static void ShipMount(MeshMaker m)
    {
        m.Lathe(0, P(0, -2.2f, 0), Vector3.up, 40, 0, 2.3f, 0.5f, 2.3f, 0.6f, 2.15f, 0.95f, 2.1f, 0.95f, 0.5f);
        // Faceted turret
        Vector3[] R(float y, float w, float nose, float back, float cut) => new[] { P(w * 0.50f, y, nose), P(w, y, nose - cut * 1.6f), P(w, y, back + cut), P(w - cut, y, back), P(-w + cut, y, back), P(-w, y, back + cut), P(-w, y, nose - cut * 1.6f), P(-w * 0.50f, y, nose) };
        m.Loft(0, new[] { R(-1.35f, 1.75f, 2.2f, -2.5f, 0.5f), R(-0.95f, 2.0f, 2.55f, -2.75f, 0.55f), R(0.1f, 1.80f, 2.15f, -2.6f, 0.5f), R(1.25f, 1.10f, 0.75f, -2.1f, 0.4f), R(1.35f, 0.95f, 0.55f, -1.95f, 0.35f) });
        m.Block(2, 0, -0.75f, 0.58f, 0.4f, 2.50f, 0.95f, 0.50f, 0.2f, 1.28f, 0.05f);                        // slot for the gun
        m.Mirror(() =>
        {
            m.Pane(2, P(1.96f, -0.9f, -1.6f), P(1.96f, -0.9f, 0.6f), P(1.80f, 0.1f, 0.5f), P(1.80f, 0.1f, -1.5f), 0.1f, 0.5f, 0.1f, 0.95f, 0.03f);
            m.Bar(2, 0.035f, 6, P(1.05f, 1.28f, -1.6f), P(1.05f, 1.5f, -1.5f), P(1.05f, 1.5f, -0.6f), P(1.05f, 1.28f, -0.5f));
        });
        m.Lathe(0, P(0.35f, 1.3f, -1.2f), Vector3.up, 20, 0, 0.42f, 0.14f, 0.4f, 0.18f, 0.3f, 0.18f, 0f);
        m.Pane(2, P(-1.4f, -0.95f, -2.77f), P(1.4f, -0.95f, -2.77f), P(1.2f, 0.1f, -2.62f), P(-1.2f, 0.1f, -2.62f), 0.32f, 0.68f, 0.05f, 0.95f, 0.03f);
    }

    static void ShipGun(MeshMaker m)
    {
        m.Loft(0, new[] { MeshMaker.Rect(P(0, 0, 0.5f), Vector3.right, Vector3.up, 0.46f, 0.52f, 0.12f, 2), MeshMaker.Rect(P(0, 0, 2.2f), Vector3.right, Vector3.up, 0.46f, 0.46f, 0.14f, 2), MeshMaker.Rect(P(0, 0, 2.5f), Vector3.right, Vector3.up, 0.36f, 0.36f, 0.14f, 2) });
        m.Rod(2, P(0.28f, 0.30f, 1.8f), P(0.28f, 0.30f, 2.75f), 0.09f, 0.09f, 10);
        m.Rod(2, P(-0.28f, 0.30f, 1.8f), P(-0.28f, 0.30f, 2.75f), 0.09f, 0.09f, 10);
        m.Lathe(0, P(0, 0, 2.35f), Vector3.forward, 28, 0, 0.35f, 0.45f, 0.32f, 0.55f, 0.26f, 2.0f, 0.22f, 2.04f, 0.26f, 2.2f, 0.26f, 2.24f, 0.19f);
        m.Lathe(2, P(0, 0, 4.5f), Vector3.forward, 24, 0, 0.185f, 2.15f, 0.135f, 2.18f, 0.19f, 2.30f, 0.20f, 2.33f, 0.15f, 2.42f, 0.15f, 2.45f, 0.20f, 2.60f, 0.20f, 2.70f, 0.17f, 2.70f, 0.07f, 2.3f, 0.07f, 2.3f, 0f);
    }

    static void CloseMount(MeshMaker m)
    {
        m.Lathe(0, P(0, -1.1f, 0), Vector3.up, 32, 0, 0.95f, 0.1f, 0.95f, 0.18f, 0.8f, 0.5f, 0.72f, 0.5f, 0f);
        m.Mirror(() =>
        {
            m.Side(0, 0.30f, 0.62f, -0.65f, -0.65f, 0.35f, -0.65f, 0.40f, -0.2f, 0.20f, 0.45f, -0.40f, 0.55f, -0.70f, 0.1f);
            m.Rod(2, P(0.25f, 0, 0), P(0.68f, 0, 0), 0.16f, 0.16f, 16);
            m.Box(0, P(0.74f, -0.25f, -0.2f), P(0.22f, 0.5f, 0.6f), 0.04f);
            foreach (float z in new[] { -0.35f, 0.05f }) m.Rod(2, P(0.84f, -0.12f, z), P(0.865f, -0.12f, z), 0.03f, 0.03f, 6);
        });
        // White dome with its radar inside
        m.Lathe(0, P(0, 0.48f, -0.12f), Vector3.up, 32, 0, 0.40f, 0.05f, 0.46f, 0.75f, 0.46f, 0.95f, 0.40f, 1.1f, 0.26f, 1.17f, 0.10f, 1.18f, 0f);
        m.Lathe(2, P(0, 0.50f, -0.12f), Vector3.up, 32, 0, 0.465f, 0.02f, 0.475f, 0.07f, 0.475f, 0.09f, 0.45f);
        m.Box(2, P(0.0f, 0.60f, 0.36f), P(0.34f, 0.26f, 0.26f), 0.05f);
        m.Box(1, P(0.0f, 0.60f, 0.495f), P(0.22f, 0.16f, 0.02f), 0.01f);
    }

    static void CloseGun(MeshMaker m)
    {
        m.Box(2, P(0, 0, 0.35f), P(0.46f, 0.36f, 0.9f), 0.05f);
        m.Lathe(0, P(0, 0, 0.65f), Vector3.forward, 24, 0, 0.21f, 0.10f, 0.20f, 0.28f, 0.165f, 0.30f, 0.14f);
        m.Lathe(0, P(0, -0.32f, -0.30f), Vector3.forward, 28, 0, 0f, 0, 0.20f, 0.03f, 0.24f, 0.52f, 0.24f, 0.55f, 0.20f, 0.55f, 0f);
        for (int i = 0; i < 3; i++) m.Lathe(2, P(0, -0.32f, -0.2f + i * 0.14f), Vector3.forward, 28, 0, 0.235f, 0.005f, 0.25f, 0.03f, 0.25f, 0.035f, 0.235f);
        m.Bar(2, 0.06f, 8, P(0.18f, -0.28f, 0.1f), P(0.28f, -0.12f, 0.25f), P(0.2f, 0f, 0.35f));
    }

    static void CloseBarrels(MeshMaker m)
    {
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI / 3f;
            m.Lathe(2, P(Mathf.Cos(a) * 0.085f, Mathf.Sin(a) * 0.085f, 0.85f), Vector3.forward, 12, 0, 0.030f, 0.6f, 0.026f, 1.35f, 0.024f, 1.35f, 0.012f, 1.2f, 0.012f, 1.2f, 0f);
        }
        foreach (float z in new[] { 1.25f, 1.70f, 2.08f }) m.Lathe(0, P(0, 0, z), Vector3.forward, 24, 0, 0f, 0f, 0.115f, 0.01f, 0.122f, 0.05f, 0.122f, 0.06f, 0.115f, 0.06f, 0f);
        m.Rod(2, P(0, 0, 0.85f), P(0, 0, 2.05f), 0.04f, 0.04f, 10);
    }
}
