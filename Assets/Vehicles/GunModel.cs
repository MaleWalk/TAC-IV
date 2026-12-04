using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Builds shapes out of bars, tubes and plates. Each surface has its own corners, so edges stay sharp.
public class ShapeMaker
{
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<int>[] parts;

    public ShapeMaker(int materials)
    {
        parts = new List<int>[materials];
        for (int i = 0; i < materials; i++) parts[i] = new List<int>();
    }

    // A flat shape with three or more corners, facing away from `inside`.
    void Face(int m, Vector3 inside, params Vector3[] p)
    {
        Vector3 n = Vector3.zero;
        for (int i = 1; i < p.Length - 1; i++) n += Vector3.Cross(p[i] - p[0], p[i + 1] - p[0]);
        bool flip = Vector3.Dot(n, p[0] - inside) < 0f;
        int s = verts.Count;
        verts.AddRange(p);
        for (int i = 1; i < p.Length - 1; i++) { parts[m].Add(s); parts[m].Add(s + (flip ? i + 1 : i)); parts[m].Add(s + (flip ? i : i + 1)); }
    }

    // Two rings with the same number of corners, joined and closed.
    void Join(int m, Vector3[] a, Vector3[] b)
    {
        Vector3 mid = Vector3.zero;
        foreach (var p in a) mid += p;
        foreach (var p in b) mid += p;
        mid /= a.Length * 2;
        for (int i = 0; i < a.Length; i++)
        {
            int j = (i + 1) % a.Length;
            Face(m, mid, a[i], a[j], b[j], b[i]);
        }
        Face(m, mid, a);
        Face(m, mid, b);
    }

    static Vector3[] Outline(float x, float y, float w, float h, float z, float c)
    {
        float r = w * 0.5f, t = h * 0.5f;
        c = Mathf.Min(c, Mathf.Min(r, t) * 0.98f);
        return new[]
        {
            new Vector3(x - r + c, y - t, z), new Vector3(x + r - c, y - t, z), new Vector3(x + r, y - t + c, z), new Vector3(x + r, y + t - c, z),
            new Vector3(x + r - c, y + t, z), new Vector3(x - r + c, y + t, z), new Vector3(x - r, y + t - c, z), new Vector3(x - r, y - t + c, z)
        };
    }

    // Bar along z with cut corners. w, h = size.
    public void Bar(int m, float x, float y, float w, float h, float z0, float z1, float cut = 0.003f) =>
        Join(m, Outline(x, y, w, h, z0, cut), Outline(x, y, w, h, z1, cut));

    // Bar that changes size and height from one end to the other.
    public void Taper(int m, float x, float y0, float w0, float h0, float z0, float y1, float w1, float h1, float z1, float cut = 0.003f) =>
        Join(m, Outline(x, y0, w0, h0, z0, cut), Outline(x, y1, w1, h1, z1, cut));

    static Vector3[] Ring(Vector3 at, Vector3 side, Vector3 up, float r, int n)
    {
        var p = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float a = (i + 0.5f) * Mathf.PI * 2f / n;
            p[i] = at + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * r;
        }
        return p;
    }

    // Round bar between two points, with its own thickness at each end.
    public void Rod(int m, Vector3 a, Vector3 b, float r0, float r1, int n = 12)
    {
        Vector3 d = (b - a).normalized, side = Vector3.Cross(Mathf.Abs(d.y) > 0.9f ? Vector3.forward : Vector3.up, d).normalized, up = Vector3.Cross(d, side);
        Join(m, Ring(a, side, up, r0, n), Ring(b, side, up, r1, n));
    }

    public void Tube(int m, float x, float y, float z0, float z1, float r0, float r1 = -1f, int n = 12) =>
        Rod(m, new Vector3(x, y, z0), new Vector3(x, y, z1), r0, r1 < 0f ? r0 : r1, n);

    // Open pipe you can look through.
    public void Pipe(int m, float x, float y, float z0, float z1, float outer, float inner, int n = 20)
    {
        Vector3 a = new Vector3(x, y, z0), b = new Vector3(x, y, z1);
        var oa = Ring(a, Vector3.right, Vector3.up, outer, n); var ob = Ring(b, Vector3.right, Vector3.up, outer, n);
        var ia = Ring(a, Vector3.right, Vector3.up, inner, n); var ib = Ring(b, Vector3.right, Vector3.up, inner, n);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector3 mid = (oa[i] + oa[j] + ib[i] + ib[j]) * 0.25f;
            Face(m, (a + b) * 0.5f, oa[i], oa[j], ob[j], ob[i]);
            Face(m, mid + (mid - (a + b) * 0.5f) * 2f, ia[i], ia[j], ib[j], ib[i]);
            Face(m, b, oa[i], oa[j], ia[j], ia[i]);
            Face(m, a, ob[i], ob[j], ib[j], ib[i]);
        }
    }

    // Side outline given as z, y pairs (no dents), made `half` wide to both sides.
    public void Plate(int m, float x, float half, params float[] zy)
    {
        int n = zy.Length / 2;
        Vector3[] a = new Vector3[n], b = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            a[i] = new Vector3(x - half, zy[i * 2 + 1], zy[i * 2]);
            b[i] = new Vector3(x + half, zy[i * 2 + 1], zy[i * 2]);
        }
        Join(m, a, b);
    }

    public Mesh Finish(string name, bool soft = false)
    {
        var mesh = new Mesh { name = name, subMeshCount = parts.Length };
        mesh.SetVertices(verts);
        for (int i = 0; i < parts.Length; i++) mesh.SetTriangles(parts[i], i);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}

// A hand-held gun with moving parts, and where the hands go while firing and reloading.
// Guns point along +z. The grip is near the origin. 0 rifle, 1 machine gun, 2 sniper, 3 rocket launcher.
public class GunModel
{
    const int Metal = 0, Cover = 1, Detail = 2;

    // How the gun and the hands are held at one moment. Hands are in the gun's own space.
    public struct Pose { public Vector3 shift, turn, left, right; }

    public readonly Transform root;
    public readonly int kind;
    public Vector3 Muzzle { get; private set; }
    public Vector3 Eject { get; private set; }
    public Vector3 Sight { get; private set; }          // what the eye lines up with
    public Vector3 Grip { get; private set; }
    public Vector3 Fore { get; private set; }
    public bool HasRedDot => kind == 0;

    Vector3 magHold, boltHold, coverHold;
    Transform mag, bolt, lid;
    Vector3 magAt, boltAt, lidAt;
    readonly List<Renderer> renderers;

    static readonly Dictionary<string, Material> paints = new Dictionary<string, Material>();
    static readonly Mesh[][] shared = new Mesh[4][];

    public static Material Paint(Material like, string name, float r, float g, float b, float metal, float smooth)
    {
        if (paints.TryGetValue(name, out var m) && m) return m;
        m = new Material(like) { name = name };
        m.SetColor("_BaseColor", new Color(r, g, b));
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        paints[name] = m;
        return m;
    }

    public GunModel(Transform parent, Material like, int kind, List<Renderer> list = null)
    {
        this.kind = kind;
        renderers = list;
        root = new GameObject("Gun model").transform;
        root.SetParent(parent, false);
        Material metal = Paint(like, "Gun metal", 0.175f, 0.18f, 0.195f, 0.35f, 0.5f);
        Material cover = kind == 0 ? Paint(like, "Gun tan", 0.47f, 0.40f, 0.29f, 0f, 0.28f)
            : kind == 1 ? Paint(like, "Gun black", 0.135f, 0.135f, 0.14f, 0f, 0.3f)
            : kind == 2 ? Paint(like, "Gun green", 0.29f, 0.32f, 0.20f, 0f, 0.25f)
            : Paint(like, "Gun wood", 0.40f, 0.25f, 0.13f, 0f, 0.42f);
        Material detail = kind == 1 ? Paint(like, "Brass", 0.72f, 0.54f, 0.22f, 0.4f, 0.6f)
            : kind == 3 ? Paint(like, "Rocket green", 0.27f, 0.32f, 0.17f, 0.05f, 0.35f)
            : Paint(like, "Gun dark", 0.085f, 0.087f, 0.092f, 0.1f, 0.35f);
        var mats = new[] { metal, cover, detail };
        Layout();
        var m = shared[kind];
        if (m == null || !m[0]) shared[kind] = m = Build();
        Part("Body", m[0], Vector3.zero, mats);
        mag = Part("Magazine", m[1], magAt, mats);
        bolt = Part("Bolt", m[2], boltAt, mats);
        if (m[3]) lid = Part("Lid", m[3], lidAt, mats);
    }

    Transform Part(string name, Mesh mesh, Vector3 at, Material[] mats)
    {
        var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        g.transform.SetParent(root, false);
        g.transform.localPosition = at;
        g.GetComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.GetComponent<MeshRenderer>();
        r.sharedMaterials = mats;
        renderers?.Add(r);
        return g.transform;
    }

    public void NoShadows()
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
    }

    void Layout()
    {
        Grip = new Vector3(0, -0.03f, -0.02f);
        switch (kind)
        {
            case 0:
                Muzzle = new Vector3(0, 0.075f, 0.68f); Eject = new Vector3(0.03f, 0.085f, 0.10f); Sight = new Vector3(0, 0.150f, 0.075f);
                Fore = new Vector3(0, 0.045f, 0.36f);
                magAt = new Vector3(0, 0.01f, 0.12f); magHold = new Vector3(0, -0.09f, 0.14f);
                boltAt = new Vector3(0, 0.102f, -0.05f); boltHold = new Vector3(-0.03f, 0.10f, -0.06f);
                break;
            case 1:
                Muzzle = new Vector3(0, 0.075f, 0.94f); Eject = new Vector3(0.04f, 0.06f, 0.10f); Sight = new Vector3(0, 0.150f, -0.07f);
                Fore = new Vector3(0, 0.020f, 0.36f);
                magAt = new Vector3(-0.03f, -0.005f, 0.13f); magHold = new Vector3(-0.07f, -0.10f, 0.13f);
                boltAt = new Vector3(0.036f, 0.075f, 0.12f); boltHold = new Vector3(0.06f, 0.075f, 0.12f);
                lidAt = new Vector3(0, 0.108f, 0.22f); coverHold = new Vector3(0, 0.13f, 0.02f);
                break;
            case 2:
                Muzzle = new Vector3(0, 0.075f, 1.02f); Eject = new Vector3(0.03f, 0.085f, 0.06f); Sight = new Vector3(0, 0.152f, -0.12f);
                Fore = new Vector3(0, 0.018f, 0.36f);
                magAt = new Vector3(0, 0.02f, 0.14f); magHold = new Vector3(0, -0.05f, 0.14f);
                boltAt = new Vector3(0, 0.075f, -0.03f); boltHold = new Vector3(0.065f, 0.055f, -0.03f);
                break;
            default:
                Muzzle = new Vector3(0, 0.11f, 0.86f); Eject = new Vector3(0, 0.11f, -0.7f); Sight = new Vector3(-0.075f, 0.185f, 0.02f);
                Fore = new Vector3(0, 0.0f, 0.20f);
                magAt = new Vector3(0, 0.11f, 0.40f); magHold = new Vector3(0, 0.06f, 0.52f);
                boltAt = new Vector3(0, 0.07f, -0.07f);
                break;
        }
    }

    Mesh[] Build()
    {
        ShapeMaker b = new ShapeMaker(3), m = new ShapeMaker(3), o = new ShapeMaker(3), l = null;
        switch (kind)
        {
            case 0: Rifle(b, m, o); break;
            case 1: l = new ShapeMaker(3); MachineGun(b, m, o, l); break;
            case 2: Sniper(b, m, o); break;
            default: Rocket(b, m, o); break;
        }
        return new[] { b.Finish("Gun body"), m.Finish("Magazine"), o.Finish("Bolt"), l?.Finish("Lid") };
    }

    static void PistolGrip(ShapeMaker b, int m, float back = 0f)
    {
        b.Plate(m, 0, 0.0155f, -0.045f + back, 0.028f, 0.004f + back, 0.028f, -0.012f + back, -0.088f, -0.056f + back, -0.082f);
        b.Plate(m, 0, 0.0185f, -0.050f + back, -0.015f, -0.006f + back, -0.015f, -0.014f + back, -0.060f, -0.058f + back, -0.060f);
        b.Bar(Metal, 0, -0.012f, 0.009f, 0.004f, -0.002f, 0.066f, 0.001f);                // trigger guard
        b.Plate(Metal, 0, 0.0045f, 0.062f, 0.028f, 0.066f, 0.028f, 0.068f, -0.012f, 0.062f, -0.012f);
        b.Plate(Metal, 0, 0.003f, 0.020f, 0.026f, 0.028f, 0.026f, 0.034f, 0.0f, 0.029f, -0.002f);
    }

    static void Rail(ShapeMaker b, float y, float z0, float z1)
    {
        b.Bar(Metal, 0, y, 0.020f, 0.006f, z0, z1, 0.002f);
        for (float z = z0 + 0.004f; z < z1 - 0.008f; z += 0.016f) b.Bar(Metal, 0, y + 0.0045f, 0.021f, 0.005f, z, z + 0.009f, 0.001f);
    }

    void Rifle(ShapeMaker b, ShapeMaker m, ShapeMaker o)
    {
        b.Bar(Metal, 0, 0.080f, 0.042f, 0.046f, -0.06f, 0.205f, 0.009f);                  // upper half
        b.Plate(Metal, 0, 0.0175f, -0.06f, 0.06f, 0.175f, 0.06f, 0.178f, 0.026f, 0.155f, 0.012f, 0.082f, 0.012f, 0.06f, 0.026f, -0.045f, 0.024f);
        b.Plate(Metal, 0, 0.0195f, 0.078f, 0.05f, 0.172f, 0.05f, 0.174f, -0.012f, 0.080f, -0.012f);      // magazine well
        b.Bar(Detail, 0.0205f, 0.085f, 0.004f, 0.020f, 0.07f, 0.135f, 0.001f);            // ejection port
        b.Rod(Metal, new Vector3(0.021f, 0.085f, 0.035f), new Vector3(0.031f, 0.085f, 0.025f), 0.007f, 0.007f, 8);       // forward assist
        b.Bar(Metal, -0.019f, 0.048f, 0.006f, 0.010f, -0.012f, 0.012f, 0.002f);           // switches
        b.Bar(Metal, 0.019f, 0.048f, 0.006f, 0.010f, 0.045f, 0.065f, 0.002f);
        Rail(b, 0.106f, -0.055f, 0.48f);
        // Hand guard with slots
        b.Bar(Cover, 0, 0.076f, 0.048f, 0.054f, 0.205f, 0.485f, 0.014f);
        for (int i = 0; i < 5; i++)
        {
            float z = 0.232f + i * 0.048f;
            b.Bar(Detail, 0, 0.083f, 0.0495f, 0.009f, z, z + 0.032f, 0.002f);
            b.Bar(Detail, 0, 0.066f, 0.0495f, 0.007f, z, z + 0.032f, 0.002f);
        }
        b.Plate(Detail, 0, 0.011f, 0.335f, 0.05f, 0.395f, 0.05f, 0.365f, 0.012f, 0.345f, 0.012f);       // hand stop
        // Barrel
        b.Tube(Metal, 0, 0.076f, 0.485f, 0.62f, 0.0095f, 0.0085f);
        b.Tube(Metal, 0, 0.076f, 0.525f, 0.55f, 0.015f);
        b.Tube(Metal, 0, 0.076f, 0.615f, 0.625f, 0.0125f);
        for (int i = 0; i < 3; i++) b.Tube(Metal, 0, 0.076f, 0.628f + i * 0.017f, 0.640f + i * 0.017f, 0.0135f);
        b.Tube(Detail, 0, 0.076f, 0.62f, 0.68f, 0.010f);
        // Stock
        b.Tube(Metal, 0, 0.080f, -0.255f, -0.06f, 0.0155f);
        b.Tube(Metal, 0, 0.080f, -0.075f, -0.06f, 0.021f);
        b.Plate(Cover, 0, 0.0185f, -0.285f, 0.106f, -0.135f, 0.102f, -0.135f, 0.062f, -0.285f, 0.055f);
        b.Plate(Cover, 0, 0.0165f, -0.285f, 0.07f, -0.165f, 0.066f, -0.215f, 0.028f, -0.285f, -0.035f);
        b.Bar(Detail, 0, 0.034f, 0.039f, 0.145f, -0.298f, -0.284f, 0.008f);
        PistolGrip(b, Cover);
        // Red dot sight: a frame you look through
        b.Bar(Detail, 0, 0.119f, 0.030f, 0.014f, 0.035f, 0.105f, 0.004f);
        b.Bar(Detail, 0, 0.130f, 0.044f, 0.008f, 0.050f, 0.100f, 0.003f);
        b.Bar(Detail, -0.0205f, 0.150f, 0.004f, 0.044f, 0.058f, 0.094f, 0.0015f);
        b.Bar(Detail, 0.0205f, 0.150f, 0.004f, 0.044f, 0.058f, 0.094f, 0.0015f);
        b.Bar(Detail, 0, 0.172f, 0.045f, 0.004f, 0.056f, 0.096f, 0.0015f);
        b.Rod(Detail, new Vector3(0.022f, 0.122f, 0.07f), new Vector3(0.030f, 0.122f, 0.07f), 0.007f, 0.007f, 8);
        // Folded front sight
        b.Bar(Metal, 0, 0.116f, 0.018f, 0.010f, 0.43f, 0.465f, 0.002f);

        // Curved magazine
        for (int i = 0; i < 4; i++)
        {
            float y0 = -i * 0.042f, y1 = y0 - 0.042f, z0 = i * i * 0.0030f, z1 = (i + 1) * (i + 1) * 0.0030f;
            m.Plate(Detail, 0, 0.0125f, -0.032f + z0, y0 + 0.03f, 0.032f + z0, y0 + 0.03f, 0.032f + z1, y1 + 0.03f, -0.032f + z1, y1 + 0.03f);
            m.Plate(Detail, 0, 0.0140f, -0.026f + z0, y0 + 0.018f, -0.012f + z0, y0 + 0.018f, -0.012f + z1, y1 + 0.034f, -0.026f + z1, y1 + 0.034f);
        }
        m.Plate(Detail, 0, 0.0155f, 0.012f, -0.132f, 0.084f, -0.132f, 0.086f, -0.146f, 0.014f, -0.146f);
        m.Plate(Metal, 0, 0.005f, -0.02f, 0.035f, 0.026f, 0.035f, 0.028f, 0.028f, -0.02f, 0.028f);
        // Charging handle
        o.Bar(Metal, 0, 0, 0.018f, 0.008f, -0.02f, 0.05f, 0.002f);
        o.Bar(Metal, 0, 0, 0.042f, 0.009f, -0.022f, -0.008f, 0.003f);
    }

    void MachineGun(ShapeMaker b, ShapeMaker m, ShapeMaker o, ShapeMaker l)
    {
        b.Bar(Metal, 0, 0.066f, 0.062f, 0.070f, -0.10f, 0.255f, 0.006f);
        b.Bar(Metal, 0, 0.030f, 0.050f, 0.016f, -0.06f, 0.24f, 0.004f);
        b.Bar(Metal, -0.036f, 0.085f, 0.016f, 0.034f, 0.05f, 0.22f, 0.004f);               // feed tray
        b.Bar(Detail, 0, 0.1015f, 0.044f, 0.004f, 0.06f, 0.19f, 0.001f);
        for (int i = 0; i < 4; i++) b.Tube(Metal, 0.0315f, 0.05f, -0.07f + i * 0.08f, -0.062f + i * 0.08f, 0.004f, -1f, 6);
        // Barrel with cooling holes
        b.Pipe(Metal, 0, 0.075f, 0.255f, 0.56f, 0.027f, 0.024f, 14);
        for (int i = 0; i < 6; i++)
            for (int k = 0; k < 4; k++)
            {
                float a = Mathf.PI * (0.25f + k * 0.5f), x = Mathf.Cos(a) * 0.0245f, y = 0.075f + Mathf.Sin(a) * 0.0245f;
                b.Tube(Cover, x, y, 0.28f + i * 0.046f, 0.305f + i * 0.046f, 0.006f, -1f, 6);
            }
        b.Tube(Metal, 0, 0.075f, 0.25f, 0.86f, 0.0125f, 0.0115f);
        b.Tube(Metal, 0, 0.040f, 0.255f, 0.60f, 0.009f);                                   // gas tube
        b.Bar(Metal, 0, 0.06f, 0.026f, 0.055f, 0.585f, 0.615f, 0.006f);
        b.Tube(Metal, 0, 0.075f, 0.86f, 0.94f, 0.0125f, 0.019f);
        // Carry handle, to the side so it doesn't block the sights
        b.Rod(Metal, new Vector3(0.02f, 0.09f, 0.30f), new Vector3(0.062f, 0.125f, 0.30f), 0.006f, 0.006f, 8);
        b.Tube(Cover, 0.062f, 0.125f, 0.28f, 0.41f, 0.012f, -1f, 10);
        // Hand guard below
        b.Bar(Cover, 0, 0.022f, 0.058f, 0.030f, 0.255f, 0.47f, 0.010f);
        for (int i = 0; i < 5; i++) b.Bar(Metal, 0, 0.010f, 0.050f, 0.008f, 0.275f + i * 0.04f, 0.293f + i * 0.04f, 0.003f);
        // Folded legs
        for (int s = -1; s <= 1; s += 2)
        {
            b.Rod(Metal, new Vector3(s * 0.020f, 0.045f, 0.62f), new Vector3(s * 0.036f, 0.022f, 0.34f), 0.008f, 0.007f, 8);
            b.Rod(Metal, new Vector3(s * 0.036f, 0.022f, 0.35f), new Vector3(s * 0.040f, 0.010f, 0.31f), 0.012f, 0.008f, 8);
        }
        // Stock
        b.Plate(Cover, 0, 0.022f, -0.36f, 0.105f, -0.10f, 0.098f, -0.10f, 0.035f, -0.20f, 0.018f, -0.36f, -0.045f);
        b.Bar(Detail, 0, 0.03f, 0.046f, 0.03f, -0.30f, -0.29f, 0.006f);
        b.Bar(Cover, 0, 0.030f, 0.050f, 0.160f, -0.375f, -0.358f, 0.010f);
        PistolGrip(b, Cover, -0.01f);
        // Sights: a ring at the back, a post with ears in front
        b.Bar(Metal, 0, 0.112f, 0.030f, 0.026f, -0.085f, -0.058f, 0.003f);
        b.Pipe(Metal, 0, 0.150f, -0.076f, -0.066f, 0.0165f, 0.0105f, 20);
        b.Bar(Metal, 0, 0.129f, 0.012f, 0.014f, -0.077f, -0.065f, 0.002f);
        b.Bar(Metal, 0, 0.104f, 0.022f, 0.040f, 0.815f, 0.842f, 0.004f);
        b.Bar(Metal, 0, 0.1365f, 0.0042f, 0.027f, 0.826f, 0.832f, 0.001f);
        for (int s = -1; s <= 1; s += 2) b.Taper(Metal, s * 0.0155f, 0.120f, 0.004f, 0.030f, 0.82f, 0.140f, 0.004f, 0.040f, 0.84f, 0.001f);

        // Ammunition box and belt
        m.Bar(Cover, -0.035f, -0.070f, 0.105f, 0.130f, -0.07f, 0.075f, 0.012f);
        m.Bar(Metal, -0.035f, -0.006f, 0.085f, 0.012f, -0.055f, 0.06f, 0.004f);
        for (int i = 0; i < 3; i++) m.Bar(Metal, -0.035f, -0.05f - i * 0.03f, 0.108f, 0.005f, -0.05f, 0.055f, 0.002f);
        for (int i = 0; i < 9; i++)
        {
            float t = i / 8f, x = -0.072f + t * 0.095f, y = -0.005f + Mathf.Sin(t * Mathf.PI * 0.62f) * 0.112f;
            m.Tube(Detail, x, y, -0.045f, 0.000f, 0.0056f, -1f, 8);
            m.Tube(Detail, x, y, 0.000f, 0.022f, 0.0056f, 0.0015f, 8);
            m.Bar(Metal, x, y, 0.0125f, 0.0125f, -0.034f, -0.020f, 0.003f);
        }
        // Handle on the right side
        o.Tube(Metal, 0, 0, -0.012f, 0.012f, 0.006f, -1f, 8);
        o.Rod(Metal, Vector3.zero, new Vector3(0.036f, 0.002f, 0), 0.006f, 0.008f, 8);
        // Feed cover, hinged at its front edge
        l.Bar(Metal, 0, 0.008f, 0.058f, 0.022f, -0.215f, 0.005f, 0.007f);
        l.Bar(Metal, 0, 0.021f, 0.030f, 0.008f, -0.19f, -0.05f, 0.003f);
        l.Bar(Detail, 0, 0.010f, 0.030f, 0.012f, -0.225f, -0.213f, 0.003f);
    }

    void Sniper(ShapeMaker b, ShapeMaker m, ShapeMaker o)
    {
        // Frame
        b.Bar(Cover, 0, 0.042f, 0.050f, 0.040f, -0.06f, 0.50f, 0.012f);
        b.Bar(Cover, 0, 0.046f, 0.056f, 0.028f, 0.20f, 0.49f, 0.008f);
        for (int i = 0; i < 5; i++) b.Bar(Detail, 0, 0.047f, 0.0575f, 0.010f, 0.225f + i * 0.052f, 0.258f + i * 0.052f, 0.003f);
        b.Plate(Cover, 0, 0.024f, -0.20f, 0.055f, -0.05f, 0.062f, -0.05f, 0.025f, -0.20f, 0.018f);
        b.Plate(Cover, 0, 0.022f, -0.36f, 0.075f, -0.19f, 0.058f, -0.19f, 0.018f, -0.25f, 0.005f, -0.36f, -0.055f);
        b.Bar(Cover, 0, 0.092f, 0.036f, 0.028f, -0.34f, -0.18f, 0.012f);                   // cheek rest
        b.Tube(Metal, 0.010f, 0.072f, -0.30f, -0.285f, 0.005f);
        b.Bar(Detail, 0, 0.015f, 0.044f, 0.155f, -0.378f, -0.358f, 0.010f);
        b.Bar(Detail, 0, 0.015f, 0.044f, 0.145f, -0.392f, -0.380f, 0.010f);
        PistolGrip(b, Cover, -0.005f);
        // Receiver and barrel
        b.Tube(Metal, 0, 0.075f, -0.07f, 0.22f, 0.0185f, 0.020f, 16);
        b.Bar(Detail, 0.012f, 0.082f, 0.016f, 0.018f, 0.015f, 0.105f, 0.003f);
        b.Tube(Metal, 0, 0.075f, 0.22f, 0.48f, 0.017f, 0.0145f, 16);
        b.Tube(Metal, 0, 0.075f, 0.48f, 0.91f, 0.0145f, 0.0115f, 16);
        b.Tube(Metal, 0, 0.075f, 0.905f, 0.925f, 0.015f);
        for (int i = 0; i < 3; i++) b.Bar(Metal, 0, 0.075f, 0.040f, 0.026f, 0.932f + i * 0.030f, 0.952f + i * 0.030f, 0.007f);
        b.Tube(Detail, 0, 0.075f, 0.92f, 1.02f, 0.0115f);
        Rail(b, 0.100f, -0.065f, 0.21f);
        // Scope
        b.Tube(Detail, 0, 0.152f, -0.055f, 0.195f, 0.0160f, -1f, 20);
        b.Tube(Detail, 0, 0.152f, 0.185f, 0.225f, 0.0160f, 0.0285f, 20);
        b.Pipe(Detail, 0, 0.152f, 0.225f, 0.315f, 0.0285f, 0.0255f, 20);
        b.Tube(Metal, 0, 0.152f, 0.222f, 0.232f, 0.0255f, -1f, 20);
        b.Tube(Detail, 0, 0.152f, -0.085f, -0.055f, 0.0215f, 0.0160f, 20);
        b.Pipe(Detail, 0, 0.152f, -0.135f, -0.085f, 0.0225f, 0.0195f, 20);
        b.Tube(Metal, 0, 0.152f, -0.092f, -0.085f, 0.0195f, -1f, 20);
        b.Tube(Detail, 0, 0.152f, -0.050f, -0.030f, 0.0190f, -1f, 16);                      // zoom ring
        b.Rod(Detail, new Vector3(0, 0.152f, 0.065f), new Vector3(0, 0.192f, 0.065f), 0.0125f, 0.0125f, 12);             // knobs
        b.Rod(Detail, new Vector3(0, 0.152f, 0.065f), new Vector3(0.040f, 0.152f, 0.065f), 0.0125f, 0.0125f, 12);
        b.Rod(Detail, new Vector3(0, 0.152f, 0.065f), new Vector3(-0.036f, 0.152f, 0.065f), 0.0115f, 0.0115f, 12);
        for (int i = 0; i < 2; i++)
        {
            float z = -0.010f + i * 0.140f;
            b.Bar(Metal, 0, 0.114f, 0.030f, 0.014f, z, z + 0.022f, 0.003f);
            b.Bar(Metal, 0, 0.130f, 0.018f, 0.020f, z + 0.002f, z + 0.020f, 0.003f);
            b.Pipe(Metal, 0, 0.152f, z, z + 0.022f, 0.0200f, 0.0155f, 16);
        }
        // Folded legs
        b.Bar(Metal, 0, 0.018f, 0.040f, 0.014f, 0.455f, 0.49f, 0.004f);
        for (int s = -1; s <= 1; s += 2) b.Rod(Metal, new Vector3(s * 0.022f, 0.016f, 0.47f), new Vector3(s * 0.026f, 0.012f, 0.27f), 0.0075f, 0.0065f, 8);

        m.Plate(Detail, 0, 0.014f, -0.045f, 0.01f, 0.045f, 0.01f, 0.048f, -0.075f, -0.038f, -0.075f);
        m.Plate(Detail, 0, 0.017f, -0.042f, -0.070f, 0.052f, -0.070f, 0.052f, -0.084f, -0.040f, -0.084f);

        o.Tube(Metal, 0, 0, -0.065f, 0.03f, 0.0125f, -1f, 12);
        o.Tube(Detail, 0, 0, -0.085f, -0.062f, 0.0145f, 0.011f, 12);
        o.Rod(Metal, new Vector3(0.008f, 0, 0), new Vector3(0.052f, -0.018f, -0.004f), 0.0055f, 0.0050f, 8);
        o.Rod(Detail, new Vector3(0.048f, -0.016f, -0.004f), new Vector3(0.076f, -0.028f, -0.006f), 0.010f, 0.011f, 10);
    }

    void Rocket(ShapeMaker b, ShapeMaker m, ShapeMaker o)
    {
        b.Pipe(Metal, 0, 0.11f, -0.50f, 0.40f, 0.0230f, 0.0205f, 20);
        b.Tube(Metal, 0, 0.11f, 0.375f, 0.405f, 0.0275f, -1f, 16);
        b.Pipe(Metal, 0, 0.11f, -0.56f, -0.50f, 0.0320f, 0.0240f, 20);
        b.Tube(Metal, 0, 0.11f, -0.62f, -0.56f, 0.0520f, 0.0300f, 20);
        b.Tube(Detail, 0, 0.11f, -0.625f, -0.615f, 0.0440f, 0.0440f, 20);
        b.Tube(Cover, 0, 0.11f, -0.36f, -0.10f, 0.0370f, 0.0370f, 18);                      // wooden heat guard
        b.Tube(Cover, 0, 0.11f, -0.38f, -0.36f, 0.0300f, 0.0370f, 18);
        b.Tube(Cover, 0, 0.11f, -0.10f, -0.08f, 0.0370f, 0.0300f, 18);
        foreach (float z in new[] { -0.33f, -0.23f, -0.13f }) b.Tube(Metal, 0, 0.11f, z, z + 0.008f, 0.0380f, -1f, 18);
        b.Tube(Metal, 0, 0.11f, 0.02f, 0.03f, 0.0270f, -1f, 16);
        b.Tube(Metal, 0, 0.11f, 0.23f, 0.24f, 0.0270f, -1f, 16);
        b.Bar(Metal, 0, 0.062f, 0.028f, 0.060f, -0.06f, 0.075f, 0.006f);                    // trigger housing
        PistolGrip(b, Cover);
        b.Bar(Metal, 0, 0.070f, 0.024f, 0.036f, 0.175f, 0.215f, 0.005f);
        b.Plate(Cover, 0, 0.0165f, 0.170f, 0.055f, 0.222f, 0.055f, 0.206f, -0.045f, 0.166f, -0.045f);
        // Optical sight on the left
        b.Bar(Metal, -0.036f, 0.125f, 0.036f, 0.018f, 0.01f, 0.08f, 0.004f);
        b.Bar(Detail, -0.075f, 0.160f, 0.042f, 0.062f, -0.02f, 0.10f, 0.010f);
        b.Tube(Detail, -0.075f, 0.185f, -0.075f, -0.02f, 0.0180f, 0.0150f, 16);
        b.Pipe(Detail, -0.075f, 0.185f, -0.11f, -0.075f, 0.0225f, 0.0170f, 16);
        b.Pipe(Detail, -0.075f, 0.185f, 0.10f, 0.135f, 0.0185f, 0.0150f, 16);
        // Spare iron sights
        b.Bar(Metal, 0, 0.146f, 0.006f, 0.030f, 0.23f, 0.242f, 0.001f);
        b.Bar(Metal, 0, 0.146f, 0.014f, 0.030f, -0.05f, -0.042f, 0.002f);

        // Rocket: motor inside the tube, warhead in front
        m.Tube(Metal, 0, 0, -0.30f, 0.02f, 0.0185f, -1f, 12);
        m.Tube(Detail, 0, 0, 0.005f, 0.06f, 0.0190f, 0.0230f, 16);
        m.Tube(Detail, 0, 0, 0.06f, 0.14f, 0.0230f, 0.0430f, 18);
        m.Tube(Detail, 0, 0, 0.14f, 0.21f, 0.0430f, 0.0430f, 18);
        m.Tube(Metal, 0, 0, 0.168f, 0.178f, 0.0442f, -1f, 18);
        m.Tube(Detail, 0, 0, 0.21f, 0.37f, 0.0430f, 0.0170f, 18);
        m.Tube(Metal, 0, 0, 0.37f, 0.42f, 0.0150f, 0.0090f, 12);

        o.Plate(Metal, 0, 0.005f, -0.012f, 0.0f, 0.004f, 0.0f, -0.010f, 0.022f, -0.022f, 0.018f);           // hammer
    }

    // How hands are turned on a gun, and which spot of the hand holds on.
    public static readonly Quaternion LeftTurn = Quaternion.Euler(0, 42, 90), RightTurn = Quaternion.Euler(-18, -6, 8);
    public static readonly Vector3 LeftPalm = new Vector3(0.030f, 0, 0.035f), RightPalm = new Vector3(-0.030f, 0, 0.040f);

    // When to click during a reload (0..1), so it sounds right.
    public static readonly float[][] Clicks = { new[] { 0.19f, 0.60f, 0.82f, 0.86f }, new[] { 0.13f, 0.29f, 0.58f, 0.73f, 0.90f, 0.94f }, new[] { 0.17f, 0.55f, 0.73f, 0.85f }, new[] { 0.47f, 0.67f, 0.88f } };

    // Smooth steps through a list of (time, value).
    // Keys along a path. One version for each number of keys: a list would leave garbage behind every frame.
    static Vector3 Path(float t, (float, Vector3) a, (float, Vector3) b) { System.Span<(float t, Vector3 v)> k = stackalloc (float t, Vector3 v)[] { a, b }; return Along(t, k); }
    static Vector3 Path(float t, (float, Vector3) a, (float, Vector3) b, (float, Vector3) c) { System.Span<(float t, Vector3 v)> k = stackalloc (float t, Vector3 v)[] { a, b, c }; return Along(t, k); }
    static Vector3 Path(float t, (float, Vector3) a, (float, Vector3) b, (float, Vector3) c, (float, Vector3) d) { System.Span<(float t, Vector3 v)> k = stackalloc (float t, Vector3 v)[] { a, b, c, d }; return Along(t, k); }
    static Vector3 Path(float t, (float, Vector3) a, (float, Vector3) b, (float, Vector3) c, (float, Vector3) d, (float, Vector3) e) { System.Span<(float t, Vector3 v)> k = stackalloc (float t, Vector3 v)[] { a, b, c, d, e }; return Along(t, k); }
    static Vector3 Path(float t, (float, Vector3) a, (float, Vector3) b, (float, Vector3) c, (float, Vector3) d, (float, Vector3) e, (float, Vector3) f) { System.Span<(float t, Vector3 v)> k = stackalloc (float t, Vector3 v)[] { a, b, c, d, e, f }; return Along(t, k); }
    static Vector3 Path(float t, (float, Vector3) a, (float, Vector3) b, (float, Vector3) c, (float, Vector3) d, (float, Vector3) e, (float, Vector3) f, (float, Vector3) g) { System.Span<(float t, Vector3 v)> k = stackalloc (float t, Vector3 v)[] { a, b, c, d, e, f, g }; return Along(t, k); }
    static float Path(float t, (float, float) a, (float, float) b) { System.Span<(float t, float v)> k = stackalloc (float t, float v)[] { a, b }; return Along(t, k); }
    static float Path(float t, (float, float) a, (float, float) b, (float, float) c) { System.Span<(float t, float v)> k = stackalloc (float t, float v)[] { a, b, c }; return Along(t, k); }
    static float Path(float t, (float, float) a, (float, float) b, (float, float) c, (float, float) d) { System.Span<(float t, float v)> k = stackalloc (float t, float v)[] { a, b, c, d }; return Along(t, k); }
    static float Path(float t, (float, float) a, (float, float) b, (float, float) c, (float, float) d, (float, float) e) { System.Span<(float t, float v)> k = stackalloc (float t, float v)[] { a, b, c, d, e }; return Along(t, k); }

    static Vector3 Along(float t, System.ReadOnlySpan<(float t, Vector3 v)> k)
    {
        if (t <= k[0].t) return k[0].v;
        for (int i = 1; i < k.Length; i++)
            if (t < k[i].t)
            {
                float f = (t - k[i - 1].t) / (k[i].t - k[i - 1].t);
                return Vector3.LerpUnclamped(k[i - 1].v, k[i].v, f * f * (3f - 2f * f));
            }
        return k[k.Length - 1].v;
    }

    static float Along(float t, System.ReadOnlySpan<(float t, float v)> k)
    {
        if (t <= k[0].t) return k[0].v;
        for (int i = 1; i < k.Length; i++)
            if (t < k[i].t)
            {
                float f = (t - k[i - 1].t) / (k[i].t - k[i - 1].t);
                return Mathf.LerpUnclamped(k[i - 1].v, k[i].v, f * f * (3f - 2f * f));
            }
        return k[k.Length - 1].v;
    }

    // reload = 0..1 while reloading, otherwise -1. sinceShot = seconds since the last shot.
    public Pose Animate(float reload, float sinceShot, int rounds)
    {
        var p = new Pose { left = Fore, right = Grip };
        Vector3 magMove = Vector3.zero, magTurn = Vector3.zero, boltMove = Vector3.zero, boltTurn = Vector3.zero;
        float open = 0f;
        bool showMag = true;
        bool busy = reload >= 0f;
        float t = reload;

        // Parts that move with every shot
        if (kind == 0 && !busy) boltMove.z = 0f;
        if (kind == 1 && !busy) boltMove.z = -0.05f * Mathf.Clamp01(1f - sinceShot / 0.06f);
        if (kind == 2 && !busy && rounds > 0 && sinceShot < 1.1f)
        {
            // Work the bolt by hand: up, back, forward, down
            float s = sinceShot;
            p.right = Path(s, (0.22f, Grip), (0.36f, boltHold), (0.46f, boltHold + new Vector3(0.0f, 0.05f, 0)), (0.62f, boltHold + new Vector3(0f, 0.05f, -0.10f)), (0.80f, boltHold + new Vector3(0f, 0.05f, 0)), (0.90f, boltHold), (1.06f, Grip));
            boltTurn.z = Path(s, (0.36f, 0f), (0.46f, 62f), (0.80f, 62f), (0.90f, 0f));
            boltMove.z = Path(s, (0.46f, 0f), (0.62f, -0.10f), (0.66f, -0.10f), (0.80f, 0f));
            p.turn = Path(s, (0.2f, Vector3.zero), (0.45f, new Vector3(0, 0, -7)), (0.8f, new Vector3(1.5f, 0, -7)), (1.0f, Vector3.zero));
        }
        if (kind == 3) showMag = busy ? false : rounds > 0;

        if (busy)
        {
            Vector3 pocket = new Vector3(-0.10f, -0.48f, 0.02f);
            switch (kind)
            {
                case 0:
                    p.turn = Path(t, (0f, Vector3.zero), (0.14f, new Vector3(-16, 16, -24)), (0.64f, new Vector3(-18, 17, -28)), (0.74f, new Vector3(-6, -4, -14)), (0.87f, new Vector3(-5, -3, -12)), (1f, Vector3.zero));
                    p.shift = Path(t, (0f, Vector3.zero), (0.14f, new Vector3(-0.02f, 0.01f, -0.02f)), (0.60f, new Vector3(-0.02f, 0.01f, -0.02f)), (0.64f, new Vector3(-0.02f, 0.025f, -0.02f)), (0.72f, Vector3.zero));
                    magMove = t < 0.40f ? Path(t, (0.17f, Vector3.zero), (0.27f, new Vector3(0, -0.14f, -0.02f)), (0.38f, pocket)) : Path(t, (0.42f, pocket), (0.54f, new Vector3(0, -0.13f, -0.03f)), (0.62f, Vector3.zero));
                    magTurn = t < 0.40f ? Path(t, (0.20f, Vector3.zero), (0.38f, new Vector3(25, 0, 20))) : Path(t, (0.42f, new Vector3(25, 0, 20)), (0.55f, new Vector3(-9, 0, 0)), (0.62f, Vector3.zero));
                    p.left = t < 0.64f ? Path(t, (0f, Fore), (0.15f, magHold), (1f, magHold)) + (t > 0.15f ? magMove : Vector3.zero)
                        : Path(t, (0.64f, magHold), (0.74f, boltHold), (0.77f, boltHold), (0.82f, boltHold + Vector3.back * 0.075f), (0.86f, boltHold), (0.97f, Fore));
                    boltMove.z = Path(t, (0.77f, 0f), (0.82f, -0.075f), (0.835f, -0.075f), (0.86f, 0f));
                    break;
                case 1:
                    p.turn = Path(t, (0f, Vector3.zero), (0.08f, new Vector3(-10, 16, -12)), (0.80f, new Vector3(-11, 17, -14)), (0.86f, new Vector3(-6, -2, -10)), (0.94f, new Vector3(-6, -2, -10)), (1f, Vector3.zero));
                    p.shift = Path(t, (0f, Vector3.zero), (0.08f, new Vector3(-0.03f, 0.0f, 0.02f)), (0.82f, new Vector3(-0.03f, 0.0f, 0.02f)), (1f, Vector3.zero));
                    open = Path(t, (0.12f, 0f), (0.20f, 62f), (0.68f, 62f), (0.74f, 0f));
                    magMove = t < 0.42f ? Path(t, (0.28f, Vector3.zero), (0.34f, new Vector3(-0.10f, -0.06f, 0)), (0.42f, pocket)) : Path(t, (0.44f, pocket), (0.54f, new Vector3(-0.09f, -0.07f, 0)), (0.60f, Vector3.zero));
                    magTurn = t < 0.42f ? Path(t, (0.30f, Vector3.zero), (0.42f, new Vector3(0, 0, -35))) : Path(t, (0.44f, new Vector3(0, 0, -35)), (0.56f, Vector3.zero));
                    Vector3 lidHand = coverHold + new Vector3(0, Mathf.Sin(open * Mathf.Deg2Rad) * 0.20f, (1f - Mathf.Cos(open * Mathf.Deg2Rad)) * 0.20f);
                    if (t < 0.22f) p.left = t < 0.12f ? Path(t, (0f, Fore), (0.11f, coverHold)) : lidHand;
                    else if (t < 0.62f) p.left = t < 0.28f ? Path(t, (0.22f, coverHold + new Vector3(0, 0.17f, 0.10f)), (0.28f, magHold)) : magHold + magMove;
                    else if (t < 0.75f) p.left = t < 0.68f ? Path(t, (0.62f, magHold), (0.65f, new Vector3(-0.03f, 0.13f, 0.12f)), (0.68f, coverHold + new Vector3(0, 0.17f, 0.10f))) : lidHand;
                    else p.left = Path(t, (0.75f, coverHold), (0.84f, Fore));
                    p.right = Path(t, (0.80f, Grip), (0.86f, boltHold), (0.90f, boltHold + Vector3.back * 0.11f), (0.94f, boltHold), (0.99f, Grip));
                    boltMove.z = Path(t, (0.86f, 0f), (0.90f, -0.11f), (0.94f, 0f));
                    break;
                case 2:
                    p.turn = Path(t, (0f, Vector3.zero), (0.12f, new Vector3(-13, 14, -22)), (0.58f, new Vector3(-14, 15, -24)), (0.68f, new Vector3(-3, 0, -8)), (0.92f, new Vector3(-3, 0, -8)), (1f, Vector3.zero));
                    p.shift = Path(t, (0f, Vector3.zero), (0.12f, new Vector3(-0.02f, 0, 0)), (0.56f, new Vector3(-0.02f, 0, 0)), (0.59f, new Vector3(-0.02f, 0.015f, 0)), (0.68f, Vector3.zero));
                    magMove = t < 0.36f ? Path(t, (0.15f, Vector3.zero), (0.24f, new Vector3(0, -0.10f, 0)), (0.35f, pocket)) : Path(t, (0.38f, pocket), (0.50f, new Vector3(0, -0.10f, -0.01f)), (0.57f, Vector3.zero));
                    magTurn = t < 0.36f ? Path(t, (0.2f, Vector3.zero), (0.35f, new Vector3(20, 0, 20))) : Path(t, (0.38f, new Vector3(20, 0, 20)), (0.50f, Vector3.zero));
                    p.left = t < 0.58f ? Path(t, (0f, Fore), (0.13f, magHold), (1f, magHold)) + (t > 0.13f ? magMove : Vector3.zero) : Path(t, (0.58f, magHold), (0.70f, Fore));
                    p.right = Path(t, (0.62f, Grip), (0.69f, boltHold), (0.73f, boltHold + new Vector3(0, 0.05f, 0)), (0.79f, boltHold + new Vector3(0, 0.05f, -0.10f)), (0.85f, boltHold + new Vector3(0, 0.05f, 0)), (0.89f, boltHold), (0.96f, Grip));
                    boltTurn.z = Path(t, (0.69f, 0f), (0.73f, 62f), (0.85f, 62f), (0.89f, 0f));
                    boltMove.z = Path(t, (0.73f, 0f), (0.79f, -0.10f), (0.81f, -0.10f), (0.85f, 0f));
                    break;
                default:
                    p.turn = Path(t, (0f, Vector3.zero), (0.16f, new Vector3(-10, -22, 0)), (0.78f, new Vector3(-10, -24, 0)), (0.95f, Vector3.zero));
                    p.shift = Path(t, (0f, Vector3.zero), (0.16f, new Vector3(0.02f, -0.06f, -0.12f)), (0.78f, new Vector3(0.02f, -0.06f, -0.12f)), (0.95f, Vector3.zero));
                    showMag = t > 0.24f;
                    magMove = Path(t, (0.24f, new Vector3(-0.28f, -0.50f, 0.10f)), (0.46f, new Vector3(0.0f, 0.0f, 0.36f)), (0.50f, new Vector3(0.0f, 0.0f, 0.36f)), (0.68f, Vector3.zero));
                    magTurn = Path(t, (0.24f, new Vector3(-30, 30, 0)), (0.46f, Vector3.zero));
                    p.left = t < 0.24f ? Path(t, (0f, Fore), (0.22f, magHold + new Vector3(-0.28f, -0.50f, 0.10f))) : t < 0.70f ? magHold + magMove : Path(t, (0.70f, magHold), (0.86f, Fore));
                    boltTurn.x = Path(t, (0.84f, 0f), (0.90f, 40f), (1f, 40f));
                    break;
            }
        }
        mag.localPosition = magAt + magMove;
        mag.localRotation = Quaternion.Euler(magTurn);
        if (mag.gameObject.activeSelf != showMag) mag.gameObject.SetActive(showMag);
        bolt.localPosition = boltAt + boltMove;
        bolt.localRotation = Quaternion.Euler(boltTurn);
        if (lid) lid.localRotation = Quaternion.Euler(open, 0, 0);
        return p;
    }
}

// An arm that bends at the elbow so its hand reaches a point.
public class ArmModel
{
    readonly Transform upper, lower, hand;
    readonly float upperLength, lowerLength;
    static Mesh limb, rightHand, leftHand;

    public ArmModel(Transform parent, Material sleeve, Material glove, bool right, float upperLength, float lowerLength, float width, List<Renderer> list = null)
    {
        this.upperLength = upperLength;
        this.lowerLength = lowerLength;
        if (!limb)
        {
            var s = new MeshMaker();
            s.Lathe(0, Vector3.zero, Vector3.forward, 16, -0.09f, 0.0f, -0.085f, 0.20f, -0.06f, 0.36f, 0f, 0.47f, 0.10f, 0.50f, 0.22f, 0.54f, 0.30f, 0.51f, 0.36f, 0.55f, 0.44f, 0.52f, 0.50f, 0.56f, 0.60f, 0.52f, 0.66f, 0.55f, 0.74f, 0.49f, 0.80f, 0.51f, 0.90f, 0.45f, 0.96f, 0.46f, 1.02f, 0.43f, 1.05f, 0.30f, 1.06f, 0f);
            limb = s.Finish("Arm", 1, 60f);
            rightHand = Hand(1f);
            leftHand = Hand(-1f);
        }
        upper = Make(parent, limb, sleeve, list);
        lower = Make(parent, limb, sleeve, list);
        hand = Make(parent, right ? rightHand : leftHand, glove, list);
        upper.localScale = new Vector3(width, width, upperLength);
        lower.localScale = new Vector3(width * 0.8f, width * 0.8f, lowerLength);
    }

    // A closed hand. z = towards the knuckles, the fingers curl to the inside (x).
    static Mesh Hand(float s)
    {
        var h = new ShapeMaker(1);
        h.Taper(0, 0, 0, 0.034f, 0.062f, -0.045f, 0, 0.032f, 0.082f, 0.045f, 0.012f);
        h.Tube(0, 0, 0, -0.085f, -0.035f, 0.030f, 0.027f, 12);                                  // cuff
        for (int i = 0; i < 4; i++)
        {
            float y = 0.031f - i * 0.0205f;
            h.Rod(0, new Vector3(0, y, 0.040f), new Vector3(-s * 0.028f, y, 0.062f), 0.0105f, 0.0105f, 8);
            h.Rod(0, new Vector3(-s * 0.026f, y, 0.063f), new Vector3(-s * 0.052f, y, 0.040f), 0.0105f, 0.0095f, 8);
            h.Rod(0, new Vector3(-s * 0.051f, y, 0.042f), new Vector3(-s * 0.046f, y, 0.014f), 0.0095f, 0.0085f, 8);
        }
        h.Rod(0, new Vector3(-s * 0.006f, 0.030f, -0.02f), new Vector3(-s * 0.034f, 0.048f, 0.012f), 0.0125f, 0.0115f, 8);
        h.Rod(0, new Vector3(-s * 0.034f, 0.048f, 0.010f), new Vector3(-s * 0.050f, 0.046f, 0.040f), 0.0115f, 0.0095f, 8);
        return h.Finish("Hand");
    }

    static Transform Make(Transform parent, Mesh m, Material mat, List<Renderer> list)
    {
        var g = new GameObject("Arm", typeof(MeshFilter), typeof(MeshRenderer));
        g.transform.SetParent(parent, false);
        g.GetComponent<MeshFilter>().sharedMesh = m;
        var r = g.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        list?.Add(r);
        return g.transform;
    }

    public void NoShadows()
    {
        foreach (var t in new[] { upper, lower, hand }) t.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    public void Show(bool on)
    {
        foreach (var t in new[] { upper, lower, hand }) if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
    }

    // All in world space. bend = the way the elbow points.
    public void Reach(Vector3 shoulder, Vector3 target, Vector3 bend, Quaternion handTurn)
    {
        Vector3 wrist = target - handTurn * new Vector3(0, 0, 0.06f), d = wrist - shoulder;
        float a = upperLength, b = lowerLength, len = Mathf.Max(d.magnitude, 0.05f);
        if (len > (a + b) * 0.995f) { float k = len / (a + b) * 1.006f; a *= k; b *= k; }          // a little stretch is better than a gap
        Vector3 f = d / len, side = Vector3.ProjectOnPlane(bend, f).normalized;
        float along = (a * a - b * b + len * len) / (2f * len), off = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        Vector3 elbow = shoulder + f * along + side * off;
        Place(upper, shoulder, elbow);
        Place(lower, elbow, wrist);
        hand.SetPositionAndRotation(target, handTurn);
    }

    static void Place(Transform t, Vector3 a, Vector3 b)
    {
        t.SetPositionAndRotation(a, Quaternion.LookRotation(b - a));
        var s = t.localScale;
        s.z = Vector3.Distance(a, b);
        t.localScale = s;
    }
}
