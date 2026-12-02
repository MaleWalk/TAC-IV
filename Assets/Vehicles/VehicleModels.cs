using System.Collections.Generic;
using UnityEngine;

// Simple car and ship shapes built in code. Replace with real models later.
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class VehicleModels : MonoBehaviour
{
    public enum Shape { Truck, SportsCar, Wheel, PatrolBoat, Frigate, TruckMount, TruckGun, BoatMount, BoatGun, ShipMount, ShipGun, CloseMount, CloseGun, Tank, TankMount, TankGun, TruckAmmo, CloseBarrels }
    public Shape shape;
    public float wheelRadius = 0.42f;

    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<int>[] parts = { new List<int>(), new List<int>(), new List<int>() };   // paint, glass, dark

    void Awake()
    {
        switch (shape)
        {
            case Shape.Truck: Truck(); break;
            case Shape.SportsCar: SportsCar(); break;
            case Shape.Wheel: Wheel(); break;
            case Shape.PatrolBoat: PatrolBoat(); break;
            case Shape.Frigate: Frigate(); break;
            case Shape.TruckMount:
                Tube(2, 0.09f, 0.11f, -0.25f, 0.02f, true);
                Box(2, 0.13f, -0.02f, 0.06f, -0.12f, 0.14f);
                Box(0, 0.40f, 0.02f, 0.40f, 0.22f, 0.26f, 0.34f);                       // shield
                break;
            case Shape.TruckGun:
                Box(2, 0.075f, -0.09f, 0.085f, -0.45f, 0.35f);
                Box(0, 0.060f, 0.085f, 0.115f, -0.30f, 0.20f, 0.045f, -0.28f, 0.17f);       // feed cover
                Box(2, 0.10f, -0.02f, 0.06f, -0.08f, 0.10f);                                // feed tray
                Box(2, 0.02f, -0.06f, 0.06f, -0.58f, -0.44f, x: -0.07f);                    // grips
                Box(2, 0.02f, -0.06f, 0.06f, -0.58f, -0.44f, x: 0.07f);
                Box(2, 0.015f, 0.0f, 0.03f, -0.20f, 0.02f, x: 0.095f);                      // handle
                Tube(2, 0.05f, 0.048f, 0.35f, 0.82f);
                for (int i = 0; i < 6; i++) Tube(0, 0.054f, 0.054f, 0.38f + i * 0.07f, 0.41f + i * 0.07f);     // cooling rings
                Tube(2, 0.026f, 0.024f, 0.82f, 1.42f);
                Tube(2, 0.032f, 0.052f, 1.42f, 1.55f);
                Box(2, 0.006f, 0.02f, 0.13f, 0.76f, 0.79f);                                 // front sight
                Box(2, 0.03f, 0.11f, 0.17f, -0.36f, -0.33f);
                break;
            case Shape.TruckAmmo:
                Box(0, 0.085f, -0.17f, 0.04f, -0.15f, 0.13f);
                Box(2, 0.088f, 0.035f, 0.055f, -0.155f, 0.135f);
                Box(2, 0.092f, -0.10f, -0.08f, -0.155f, 0.135f);
                break;
            case Shape.BoatMount:
                Tube(0, 0.6f, 0.55f, -0.65f, -0.35f, true);
                Box(0, 0.55f, -0.4f, 0.45f, -0.7f, 0.65f, 0.40f, -0.55f, 0.35f);
                break;
            case Shape.BoatGun:
                Box(0, 0.20f, -0.20f, 0.20f, -0.45f, 0.75f, 0.17f, -0.40f, 0.65f);
                Box(2, 0.12f, -0.14f, 0.14f, 0.0f, 0.30f, x: 0.30f);                        // ammunition feed
                Box(1, 0.07f, 0.20f, 0.36f, -0.1f, 0.22f, 0.06f, x: -0.10f);                // sight
                Tube(2, 0.11f, 0.095f, 0.75f, 1.25f);
                for (int i = 0; i < 5; i++) Tube(0, 0.125f, 0.125f, 0.80f + i * 0.09f, 0.84f + i * 0.09f);     // recoil spring
                Tube(2, 0.075f, 0.066f, 1.25f, 2.1f);
                Tube(2, 0.060f, 0.052f, 2.1f, 2.75f);
                Tube(2, 0.090f, 0.090f, 2.72f, 2.79f);
                Tube(2, 0.065f, 0.065f, 2.79f, 2.84f);
                Tube(2, 0.095f, 0.095f, 2.84f, 2.92f);
                Tube(2, 0.065f, 0.085f, 2.92f, 3.0f);
                break;
            case Shape.ShipMount:
                Tube(0, 2.2f, 2.0f, -2.2f, -1.3f, true);
                Box(0, 1.9f, -1.4f, 1.3f, -2.6f, 2.4f, 1.2f, -2.1f, 1.1f);
                break;
            case Shape.ShipGun:
                Box(2, 0.5f, -0.45f, 0.45f, 0.6f, 2.3f, 0.4f);
                Tube(0, 0.34f, 0.30f, 2.2f, 2.9f);
                Tube(2, 0.26f, 0.21f, 2.9f, 4.4f);
                Tube(0, 0.25f, 0.25f, 4.35f, 4.55f);
                Tube(2, 0.18f, 0.135f, 4.55f, 6.75f);
                Tube(2, 0.20f, 0.20f, 6.70f, 6.85f);
                Tube(2, 0.15f, 0.15f, 6.85f, 6.95f);
                Tube(2, 0.20f, 0.18f, 6.95f, 7.2f);
                break;
            case Shape.Tank: Tank(); break;
            case Shape.TankMount:
                Tube(2, 1.25f, 1.25f, -0.12f, 0.04f, true);
                Box(0, 1.30f, 0.03f, 0.72f, -0.9f, 1.15f, 1.05f, -0.8f, 0.75f);
                Box(0, 0.55f, 0.06f, 0.62f, 0.9f, 1.75f, 0.30f, 0.8f, 1.15f, x: -0.82f);          // cheek armour
                Box(0, 0.55f, 0.06f, 0.62f, 0.9f, 1.75f, 0.30f, 0.8f, 1.15f, x: 0.82f);
                Box(0, 1.18f, 0.16f, 0.68f, -2.2f, -0.85f, 1.0f, -2.1f, -0.85f);                  // back of the turret
                Box(2, 1.22f, 0.18f, 0.42f, -2.45f, -2.2f);                                       // basket
                Tube(0, 0.36f, 0.33f, 0.70f, 0.84f, true);                                        // hatch
                Box(1, 0.16f, 0.72f, 0.98f, 0.05f, 0.35f, 0.14f, x: 0.6f);                        // gunner's sight
                Box(2, 0.012f, 0.6f, 2.3f, -1.9f, -1.87f, x: -0.8f);                              // aerial
                break;
            case Shape.TankGun:
                Box(0, 0.48f, -0.26f, 0.26f, -0.25f, 0.55f, 0.40f);                               // shield round the gun
                Box(0, 0.30f, -0.20f, 0.20f, 0.50f, 0.85f, 0.24f, 0.50f, 0.80f);
                Tube(2, 0.04f, 0.04f, 0.5f, 0.75f, false, 0.38f, 0.05f);                          // machine gun
                Tube(0, 0.165f, 0.155f, 0.80f, 2.2f);                                             // heat sleeve
                for (int i = 0; i < 4; i++) Tube(2, 0.170f, 0.170f, 0.95f + i * 0.36f, 0.99f + i * 0.36f);
                Tube(2, 0.20f, 0.20f, 2.2f, 2.24f);
                Tube(0, 0.19f, 0.19f, 2.24f, 2.95f);                                              // smoke clearer
                Tube(2, 0.20f, 0.20f, 2.95f, 2.99f);
                Tube(0, 0.145f, 0.130f, 2.99f, 4.75f);
                for (int i = 0; i < 3; i++) Tube(2, 0.150f, 0.150f, 3.35f + i * 0.45f, 3.39f + i * 0.45f);
                Tube(2, 0.125f, 0.125f, 4.75f, 5.1f);
                Box(2, 0.05f, 0.10f, 0.20f, 4.88f, 5.04f);                                        // aiming mirror
                break;
            case Shape.CloseMount:
                Tube(0, 0.8f, 0.7f, -1.1f, -0.6f, true);
                Box(0, 0.6f, -0.7f, 0.5f, -0.6f, 0.3f, 0.5f);
                Box(0, 0.42f, 0.5f, 1.5f, -0.5f, 0.3f, 0.3f, -0.4f, 0.2f);              // radar
                break;
            case Shape.CloseGun:
                Box(2, 0.25f, -0.2f, 0.2f, 0.1f, 0.7f);
                Tube(0, 0.20f, 0.17f, 0.65f, 0.95f);
                Tube(0, 0.22f, 0.22f, -0.15f, 0.12f, false, 0f, -0.32f);                          // ammunition drum
                break;
            case Shape.CloseBarrels:
                for (int i = 0; i < 6; i++) { float t = i * Mathf.PI / 3f; Tube(2, 0.026f, 0.026f, 0.9f, 2.2f, false, Mathf.Cos(t) * 0.085f, Mathf.Sin(t) * 0.085f); }
                foreach (float z in new[] { 1.25f, 1.7f, 2.1f }) Tube(2, 0.118f, 0.118f, z, z + 0.06f);
                break;
        }
        var mesh = new Mesh { name = shape.ToString(), subMeshCount = 3 };
        mesh.SetVertices(verts);
        for (int i = 0; i < 3; i++) mesh.SetTriangles(parts[i], i);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        if (shape == Shape.Tank)                 // so the turret and tracks can be hit too
        {
            var b = mesh.bounds;
            b.Encapsulate(new Vector3(0, 1.35f, 0));
            b.Encapsulate(new Vector3(0, -1f, 0));
            mesh.bounds = b;
        }
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    // Clockwise seen from outside.
    void Quad(int part, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int i = verts.Count;
        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
        parts[part].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
    }

    // Box with its own top rectangle, so sides can slope. z0/z1 = back/front.
    void Box(int part, float halfW, float y0, float y1, float z0, float z1, float topHalfW = -1, float topZ0 = float.NaN, float topZ1 = float.NaN, float x = 0)
    {
        if (topHalfW < 0) topHalfW = halfW;
        if (float.IsNaN(topZ0)) topZ0 = z0;
        if (float.IsNaN(topZ1)) topZ1 = z1;
        Vector3 a = new Vector3(x - halfW, y0, z0), b = new Vector3(x - halfW, y0, z1), c = new Vector3(x + halfW, y0, z1), d = new Vector3(x + halfW, y0, z0);
        Vector3 e = new Vector3(x - topHalfW, y1, topZ0), f = new Vector3(x - topHalfW, y1, topZ1), g = new Vector3(x + topHalfW, y1, topZ1), h = new Vector3(x + topHalfW, y1, topZ0);
        Quad(part, e, f, g, h);      // top
        Quad(part, d, c, b, a);      // bottom
        Quad(part, a, e, h, d);      // back
        Quad(part, c, g, f, b);      // front
        Quad(part, b, f, e, a);      // left
        Quad(part, d, h, g, c);      // right
    }

    // Round bar along z, or standing up along y.
    void Tube(int part, float r0, float r1, float z0, float z1, bool upright = false, float atX = 0f, float atY = 0f)
    {
        const int n = 14;
        Vector3 P(float a, float r, float z) => upright ? new Vector3(Mathf.Cos(a) * r, z, -Mathf.Sin(a) * r) : new Vector3(atX + Mathf.Cos(a) * r, atY + Mathf.Sin(a) * r, z);
        Vector3 c0 = P(0, 0, z0), c1 = P(0, 0, z1);
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2 / n, b = (i + 1) * Mathf.PI * 2 / n;
            Vector3 p = P(a, r0, z0), q = P(b, r0, z0), s = P(b, r1, z1), t = P(a, r1, z1);
            Quad(part, p, q, s, t);
            Quad(part, t, s, c1, c1);
            Quad(part, q, p, c0, c0);
        }
    }

    void Truck()
    {
        Box(0, 0.92f, -0.30f, 0.30f, -2.15f, 2.15f);
        Box(0, 0.88f, 0.30f, 0.48f, 0.85f, 2.10f, 0.80f, 0.85f, 2.0f);              // bonnet
        Box(1, 0.86f, 0.30f, 0.95f, -0.75f, 0.95f, 0.72f, -0.65f, 0.45f);           // cabin glass
        Box(0, 0.74f, 0.95f, 1.02f, -0.68f, 0.50f);                                 // roof
        Box(0, 0.06f, 0.30f, 0.60f, -2.12f, -0.78f, x: -0.84f);                     // bed sides
        Box(0, 0.06f, 0.30f, 0.60f, -2.12f, -0.78f, x: 0.84f);
        Box(0, 0.84f, 0.30f, 0.60f, -2.14f, -2.04f);
        Box(2, 0.95f, -0.28f, -0.05f, 2.10f, 2.28f);                                // bumpers
        Box(2, 0.95f, -0.28f, -0.05f, -2.28f, -2.10f);
        Box(2, 0.70f, 0.02f, 0.22f, 2.14f, 2.18f);                                  // grille
    }

    void Tank()
    {
        Box(0, 1.10f, -0.62f, 0.0f, -3.45f, 3.0f, 1.10f, -3.6f, 3.65f);                  // lower hull
        Box(0, 1.10f, 0.0f, 0.50f, -3.6f, 3.65f, 1.10f, -3.6f, 1.75f);                   // sloped front
        Box(0, 0.36f, 0.06f, 0.46f, -3.5f, 2.9f, x: -1.42f);                             // over the tracks
        Box(0, 0.36f, 0.06f, 0.46f, -3.5f, 2.9f, x: 1.42f);
        Box(0, 0.035f, -0.35f, 0.30f, -3.1f, 2.6f, x: -1.82f);                           // side skirts
        Box(0, 0.035f, -0.35f, 0.30f, -3.1f, 2.6f, x: 1.82f);
        Box(2, 0.85f, 0.50f, 0.55f, -3.4f, -1.9f);                                       // engine grille
        Box(2, 0.14f, 0.05f, 0.25f, -3.72f, -3.58f, x: -0.75f);                          // exhausts
        Box(2, 0.14f, 0.05f, 0.25f, -3.72f, -3.58f, x: 0.75f);
        Box(1, 0.10f, 0.14f, 0.28f, 3.0f, 3.3f, x: -0.85f);                              // lamps
        Box(1, 0.10f, 0.14f, 0.28f, 3.0f, 3.3f, x: 0.85f);
    }

    void SportsCar()
    {
        Box(0, 0.95f, -0.28f, 0.12f, -2.15f, 2.2f, 0.90f, -2.1f, 1.9f);
        Box(0, 0.86f, 0.12f, 0.30f, -2.0f, 1.2f, 0.80f, -1.9f, 0.6f);
        Box(1, 0.80f, 0.28f, 0.66f, -1.45f, 0.75f, 0.58f, -0.75f, 0.05f);
        Box(0, 0.58f, 0.66f, 0.69f, -0.78f, 0.06f);
        Box(0, 0.90f, 0.48f, 0.53f, -2.15f, -1.85f);                                // wing
        Box(2, 0.05f, 0.25f, 0.48f, -2.05f, -1.92f, x: -0.6f);
        Box(2, 0.05f, 0.25f, 0.48f, -2.05f, -1.92f, x: 0.6f);
        Box(2, 0.97f, -0.30f, -0.18f, -2.2f, 2.3f);                                 // dark skirt
    }

    void Wheel()
    {
        const int n = 18;
        const float w = 0.14f;
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.PI * 2 / n, a1 = (i + 1) * Mathf.PI * 2 / n;
            Vector3 p0 = new Vector3(0, Mathf.Cos(a0), Mathf.Sin(a0)) * wheelRadius, p1 = new Vector3(0, Mathf.Cos(a1), Mathf.Sin(a1)) * wheelRadius;
            Vector3 r = Vector3.right * w;
            Quad(2, p0 - r, p1 - r, p1 + r, p0 + r);
            int hub = i % 3 == 0 ? 2 : 0;
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 c = r * s, q0 = p0 * 0.62f + c, q1 = p1 * 0.62f + c;
                if (s > 0) { Quad(2, p0 + c, p1 + c, q1, q0); Quad(hub, q0, q1, c, c); }
                else { Quad(2, q0, q1, p1 + c, p0 + c); Quad(hub, c, c, q1, q0); }
            }
        }
    }

    // Hull from stations along the length: z, half width at deck, half width at waterline, deck height, keel depth
    void Hull(float[][] st)
    {
        Vector3[] Ring(float[] s) => new[]
        {
            new Vector3(0, -s[4], s[0]), new Vector3(-s[2] * 0.75f, -s[4] * 0.75f, s[0]), new Vector3(-s[2], 0, s[0]), new Vector3(-s[1], s[3], s[0]),
            new Vector3(s[1], s[3], s[0]), new Vector3(s[2], 0, s[0]), new Vector3(s[2] * 0.75f, -s[4] * 0.75f, s[0])
        };
        for (int i = 0; i < st.Length - 1; i++)
        {
            var a = Ring(st[i]); var b = Ring(st[i + 1]);       // a is further back
            for (int k = 0; k < 7; k++)
            {
                int k1 = (k + 1) % 7;
                Quad(k == 0 || k == 6 ? 2 : 0, b[k], b[k1], a[k1], a[k]);
            }
        }
        var back = Ring(st[0]);
        for (int k = 1; k < 6; k++) Quad(0, back[0], back[k], back[k + 1], back[k + 1]);
    }

    void PatrolBoat()
    {
        Hull(new[]
        {
            new[] { -11f, 2.6f, 2.4f, 1.5f, 0.9f }, new[] { -4f, 2.9f, 2.6f, 1.6f, 1.2f }, new[] { 3f, 2.8f, 2.2f, 1.9f, 1.2f },
            new[] { 8f, 1.9f, 1.0f, 2.3f, 0.9f }, new[] { 11.5f, 0.1f, 0.05f, 2.7f, 0.2f }
        });
        Box(0, 1.9f, 1.4f, 3.0f, -4.5f, 3.2f, 1.75f, -4.4f, 2.6f);
        Box(1, 1.76f, 3.0f, 3.7f, -1.5f, 2.6f, 1.5f, -1.4f, 1.9f);
        Box(0, 1.6f, 3.7f, 3.85f, -1.8f, 2.1f);
        Box(2, 0.08f, 3.85f, 6.4f, -0.9f, -0.7f);                       // mast
        Box(2, 0.9f, 5.2f, 5.35f, -0.95f, -0.65f);
        Box(0, 0.75f, 1.7f, 2.35f, 4.9f, 6.5f, 0.65f, 5.0f, 6.4f);      // gun base
    }

    void Frigate()
    {
        Hull(new[]
        {
            new[] { -55f, 5.6f, 5.2f, 5.0f, 2.2f }, new[] { -35f, 6.8f, 6.5f, 5.0f, 4.3f }, new[] { 0f, 7.0f, 6.9f, 5.2f, 4.5f },
            new[] { 25f, 6.4f, 5.2f, 6.0f, 4.5f }, new[] { 43f, 3.8f, 2.0f, 7.2f, 4.0f }, new[] { 56f, 0.15f, 0.05f, 8.6f, 0.8f }
        });
        Box(0, 5.8f, 5.0f, 10.5f, -8f, 19f, 5.2f, -7.5f, 17.5f);         // bridge block
        Box(1, 5.0f, 10.5f, 12.3f, 9f, 17.3f, 4.6f, 9f, 16.2f);
        Box(0, 5.2f, 12.3f, 12.8f, 8.5f, 16.5f);
        Box(0, 5.4f, 4.8f, 9.6f, -34f, -13f, 4.8f, -33f, -13.5f);        // hangar
        Box(0, 2.6f, 9.5f, 14.5f, -12f, -5f, 1.9f, -11f, -5.8f);         // funnel
        Box(2, 1.9f, 14.5f, 14.9f, -11f, -5.8f);
        Box(0, 1.3f, 12.3f, 24f, 4f, 8f, 0.4f, 5.4f, 6.6f);              // mast
        Box(2, 3.2f, 19f, 19.5f, 5.6f, 6.4f);
        Box(2, 2.4f, 22f, 22.4f, 5.7f, 6.3f);
        Box(0, 2.4f, 5.6f, 6.9f, 28.7f, 33.7f);                          // gun base
        Box(2, 2.6f, 5.6f, 6.5f, 21.5f, 26f);                            // missile cells
        Box(2, 4.6f, 5.02f, 5.10f, -53f, -36f);                          // helicopter deck
    }
}
