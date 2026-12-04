using System.Collections.Generic;
using UnityEngine;

// Shapes for buildings, bridges, pylons and poles, built in code.
// A corner = unit * size + offset, so one shape fits buildings of any size.
public class StructureMeshes
{
    public struct Part { public Vector4 unit, offset, normal; }       // unit.w = material, offset.w = share of the roof height
    // The Rods and Far shapes are thin strips for far away (see Wires.shader): two corners for every rod.
    public enum Shape
    {
        Gable, Flat, Spire, Pylon, Pole, Bridge, Box, BoxShade, Deck, Pillar, Wall, Rail, Lamp, Gantry, Tunnel, NoiseWall, Pylon2, Tube, StreetPole, Transformer, Frame,
        PylonRods, Pylon2Rods, PylonFar, Pylon2Far, TubeRods, PoleRods, LampRods, FrameRods, Count, Rubble, Block
    }

    const int Wall = 0, Roof = 1, Steel = 2, Wood = 3, Concrete = 4, Tarmac = 5, Insulator = 6, Brick = 7, SignFace = 8, Lining = 9, Panel = 10, Light = 11;

    readonly List<Part> parts = new List<Part>();

    public static Part[] Build(Shape s)
    {
        var m = new StructureMeshes();
        switch (s)
        {
            case Shape.Gable: m.Walls(); m.GableRoof(); break;
            case Shape.Flat: m.Walls(); m.FlatRoof(); break;
            case Shape.Spire: m.Walls(); m.SpireRoof(); break;
            case Shape.Pylon: m.Lattice(Pylons.Big); m.Angles(); break;
            case Shape.Pylon2: m.Lattice(Pylons.Middle); m.Angles(); break;
            case Shape.PylonRods: m.Lattice(Pylons.Big); m.Strips(false); break;
            case Shape.Pylon2Rods: m.Lattice(Pylons.Middle); m.Strips(false); break;
            case Shape.PylonFar: m.Lattice(Pylons.Big); m.Strips(true); break;
            case Shape.Pylon2Far: m.Lattice(Pylons.Middle); m.Strips(true); break;
            case Shape.Tube: m.Tube(); break;
            case Shape.TubeRods: m.TubeRods(); m.Strips(false); break;
            case Shape.StreetPole: m.StreetPole(); break;
            case Shape.Transformer: m.Transformer(); break;
            case Shape.Frame: m.FrameRods(); m.Angles(); break;
            case Shape.FrameRods: m.FrameRods(); m.Strips(false); break;
            case Shape.PoleRods: m.PoleRods(); m.Strips(false); break;
            case Shape.LampRods: m.LampRods(); m.Strips(false); break;
            case Shape.Pole: m.Pole(); break;
            case Shape.Bridge: m.Bridge(); break;
            case Shape.Box: case Shape.BoxShade: m.Walls(); m.PlainRoof(); break;
            case Shape.Deck: m.Deck(); break;
            case Shape.Pillar: m.Pillar(); break;
            case Shape.Wall: m.Barrier(); break;
            case Shape.Rail: m.Rail(); break;
            case Shape.Lamp: m.Lamp(); break;
            case Shape.Gantry: m.Gantry(); break;
            case Shape.Tunnel: m.Tunnel(); break;
            case Shape.NoiseWall: m.NoiseWall(); break;
            case Shape.Rubble: m.Rubble(); break;
            case Shape.Block: m.Block(); break;
        }
        return m.parts.ToArray();
    }

    void Quad(int mat, Vector3 n, Vector4 ua, Vector4 oa, Vector4 ub, Vector4 ob, Vector4 uc, Vector4 oc, Vector4 ud, Vector4 od)
    {
        V(mat, n, ua, oa); V(mat, n, ub, ob); V(mat, n, uc, oc);
        V(mat, n, ua, oa); V(mat, n, uc, oc); V(mat, n, ud, od);
    }

    void V(int mat, Vector3 n, Vector4 u, Vector4 o)
    {
        u.w = mat;
        parts.Add(new Part { unit = u, offset = o, normal = n });
    }

    static Vector4 U(float x, float y, float z) => new Vector4(x, y, z, 0);
    static Vector4 O(float x, float y, float z, float roof = 0) => new Vector4(x, y, z, roof);

    // A box that stands on the ground.
    void Block()
    {
        for (int s = -1; s <= 1; s += 2)
        {
            Vector4 o = O(0, 0, 0);
            float y = s < 0 ? 0 : 1;
            Quad(Concrete, new Vector3(s, 0, 0), U(s, 0, -1), o, U(s, 1, -1), o, U(s, 1, 1), o, U(s, 0, 1), o);
            Quad(Concrete, new Vector3(0, 0, s), U(-1, 0, s), o, U(-1, 1, s), o, U(1, 1, s), o, U(1, 0, s), o);
            Quad(Concrete, new Vector3(0, s, 0), U(-1, y, -1), o, U(-1, y, 1), o, U(1, y, 1), o, U(1, y, -1), o);
        }
    }

    const int Heaped = 12;

    // A fallen building: an uneven heap with slabs and beams sticking out.
    void Rubble()
    {
        const int n = 14;
        var r = new System.Random(11);
        float R() => (float)r.NextDouble();
        var h = new Vector3[n + 1, n + 1];
        for (int z = 0; z <= n; z++)
            for (int x = 0; x <= n; x++)
            {
                float u = x * 2f / n - 1f, v = z * 2f / n - 1f, edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                bool rim = x == 0 || z == 0 || x == n || z == n;
                h[x, z] = rim ? new Vector3(u, -0.4f, v) : new Vector3(u + (R() - 0.5f) * 0.9f / n, Mathf.Pow(1f - edge, 0.45f) * (0.45f + 0.55f * R()), v + (R() - 0.5f) * 0.9f / n);
            }
        void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 N = Vector3.Cross(b - a, c - a).normalized;
            if (N.y < 0) N = -N;
            N = new Vector3(N.x, N.y * 1.6f, N.z).normalized;
            foreach (var p in new[] { a, b, c }) V(Heaped, N, U(p.x, p.y, p.z), O(0, 0, 0));
        }
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                Tri(h[x, z], h[x, z + 1], h[x + 1, z + 1]);
                Tri(h[x, z], h[x + 1, z + 1], h[x + 1, z]);
            }
        for (int i = 0; i < 70; i++)
        {
            float u = R() * 1.9f - 0.95f, v = R() * 1.9f - 0.95f, edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
            float y = Mathf.Pow(Mathf.Max(1f - edge, 0f), 0.45f) * 0.6f;
            bool beam = i % 5 == 0;
            Vector3 half = beam ? new Vector3(0.10f, 0.10f, 0.9f + R() * 1.2f) : new Vector3(0.25f + R() * 0.8f, 0.10f + R() * 0.15f, 0.25f + R() * 0.8f);
            Quaternion q = Quaternion.Euler((R() - 0.5f) * 90f, R() * 360f, (R() - 0.5f) * 80f);
            Slab(beam ? Steel : i % 3 == 0 ? Heaped : Concrete, U(u, y, v), q, half);
        }
    }

    // A turned box, in metres, around an anchor point.
    void Slab(int mat, Vector4 u, Quaternion q, Vector3 half)
    {
        for (int f = 0; f < 6; f++)
        {
            int axis = f / 2, p = (axis + 1) % 3, k = (axis + 2) % 3;
            Vector3 n = Vector3.zero; n[axis] = f % 2 == 0 ? -1 : 1;
            Vector4 C(int a, int b) { Vector3 v = Vector3.zero; v[axis] = n[axis] * half[axis]; v[p] = a * half[p]; v[k] = b * half[k]; v = q * v; return O(v.x, v.y, v.z); }
            Quad(mat, q * n, u, C(-1, -1), u, C(1, -1), u, C(1, 1), u, C(-1, 1));
        }
    }

    // Walls reach 6 m into the ground so nothing floats on a slope.
    void Walls()
    {
        Vector4 d = O(0, -6, 0), o = O(0, 0, 0);
        for (int s = -1; s <= 1; s += 2)
        {
            Quad(Wall, new Vector3(s, 0, 0), U(s, 0, -1), d, U(s, 1, -1), o, U(s, 1, 1), o, U(s, 0, 1), d);
            Quad(Wall, new Vector3(0, 0, s), U(-1, 0, s), d, U(-1, 1, s), o, U(1, 1, s), o, U(1, 0, s), d);
        }
    }

    void GableRoof()
    {
        for (int s = -1; s <= 1; s += 2)
        {
            V(Wall, new Vector3(0, 0, s), U(-1, 1, s), O(0, 0, 0)); V(Wall, new Vector3(0, 0, s), U(0, 1, s), O(0, 0, 0, 1)); V(Wall, new Vector3(0, 0, s), U(1, 1, s), O(0, 0, 0));
            // Overhanging slope, with a thin edge
            Vector3 n = new Vector3(s, 1, 0);
            Vector4 low = O(s * 0.5f, -0.1f, 0), top = O(0, 0.15f, 0, 1);
            Quad(Roof, n, U(s, 1, -1), low + O(0, 0, -0.5f), U(0, 1, -1), top + O(0, 0, -0.5f), U(0, 1, 1), top + O(0, 0, 0.5f), U(s, 1, 1), low + O(0, 0, 0.5f));
            Quad(Roof, new Vector3(0, 1, 0), U(s, 1, -1), low + O(0, 0, -0.5f), U(s, 1, 1), low + O(0, 0, 0.5f), U(s, 1, 1), low + O(0, -0.22f, 0.5f), U(s, 1, -1), low + O(0, -0.22f, -0.5f));
        }
        // Chimney
        Box(Brick, U(0.4f, 1, 0.45f), new Vector3(-0.4f, 0, -0.4f), new Vector3(0.4f, 0.9f, 0.4f), 0f, 1f);
    }

    void FlatRoof()
    {
        Vector4 o = O(0, 0, 0);
        Quad(Roof, Vector3.up, U(-1, 1, -1), o, U(-1, 1, 1), o, U(1, 1, 1), o, U(1, 1, -1), o);
        // Low wall around the edge, stair house and machines
        for (int s = -1; s <= 1; s += 2)
        {
            EdgeBox(s, true); EdgeBox(s, false);
        }
        Box(Concrete, U(0.15f, 1, 0.2f), new Vector3(-2f, 0, -2.5f), new Vector3(2f, 2.4f, 2.5f), 0, 0);
        Box(Steel, U(-0.4f, 1, -0.35f), new Vector3(-0.9f, 0, -0.9f), new Vector3(0.9f, 1.2f, 0.9f), 0, 0);
    }

    void EdgeBox(int s, bool x)
    {
        Vector4 at(float a, float y, float inner) => x ? O(-s * inner, y, 0) : O(0, y, -s * inner);
        Vector4 un(float a) => x ? U(s, 1, a) : U(a, 1, s);
        Vector3 n = x ? new Vector3(s, 0, 0) : new Vector3(0, 0, s);
        Quad(Concrete, n, un(-1), at(0, -0.1f, -0.06f), un(-1), at(0, 0.8f, -0.06f), un(1), at(0, 0.8f, -0.06f), un(1), at(0, -0.1f, -0.06f));
        Quad(Concrete, Vector3.up, un(-1), at(0, 0.8f, -0.06f), un(-1), at(0, 0.8f, 0.25f), un(1), at(0, 0.8f, 0.25f), un(1), at(0, 0.8f, -0.06f));
        Quad(Concrete, -n, un(-1), at(0, 0, 0.25f), un(-1), at(0, 0.8f, 0.25f), un(1), at(0, 0.8f, 0.25f), un(1), at(0, 0, 0.25f));
    }

    void SpireRoof()
    {
        Vector4 top = O(0, 0, 0, 1);
        for (int s = -1; s <= 1; s += 2)
        {
            V(Roof, new Vector3(s, 1, 0), U(s, 1, -1), O(0, 0, 0)); V(Roof, new Vector3(s, 1, 0), U(0, 1, 0), top); V(Roof, new Vector3(s, 1, 0), U(s, 1, 1), O(0, 0, 0));
            V(Roof, new Vector3(0, 1, s), U(-1, 1, s), O(0, 0, 0)); V(Roof, new Vector3(0, 1, s), U(0, 1, 0), top); V(Roof, new Vector3(0, 1, s), U(1, 1, s), O(0, 0, 0));
        }
    }

    // Box in metres around an anchor point. roofLow/roofHigh lift its bottom/top by part of the roof height.
    void Box(int mat, Vector4 u, Vector3 a, Vector3 b, float roofLow, float roofHigh)
    {
        for (int f = 0; f < 6; f++)
        {
            int axis = f / 2, s = f % 2;
            Vector3 n = Vector3.zero; n[axis] = s == 0 ? -1 : 1;
            int p = (axis + 1) % 3, q = (axis + 2) % 3;
            var c = new Vector4[4];
            for (int k = 0; k < 4; k++)
            {
                Vector3 v = Vector3.zero;
                v[axis] = s == 0 ? a[axis] : b[axis];
                v[p] = k == 0 || k == 3 ? a[p] : b[p];
                v[q] = k < 2 ? a[q] : b[q];
                c[k] = O(v.x, v.y, v.z, v.y > (a.y + b.y) * 0.5f ? roofHigh : roofLow);
            }
            Quad(mat, n, u, c[0], u, c[1], u, c[2], u, c[3]);
        }
    }

    // Straight beam: two crossed strips.
    // --- Thin things: solid angle iron close by, soft strips that never flicker further away ---

    // From u*size+o to u*size+o. far = also drawn from far away, and then this wide.
    struct Rod { public int mat; public Vector3 ua, oa, ub, ob, outward; public float wide, far; }
    readonly List<Rod> rods = new List<Rod>();

    void Add(int mat, Vector3 a, Vector3 b, float wide, float far = 0f, Vector3 outward = default) => rods.Add(new Rod { mat = mat, ua = a, ub = b, wide = wide, far = far, outward = outward });
    void AddMetres(int mat, Vector3 ua, Vector3 oa, Vector3 ub, Vector3 ob, float wide, float far = 0f) => rods.Add(new Rod { mat = mat, ua = ua, oa = oa, ub = ub, ob = ob, wide = wide, far = far });

    // Every rod as an L of two plates.
    void Angles()
    {
        foreach (var r in rods)
        {
            if (r.mat == Insulator) { Discs(r); continue; }
            Vector3 d = (r.ub * 40f + r.ob - r.ua * 40f - r.oa).normalized;
            Vector3 x = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(d, x);
            if (r.outward != Vector3.zero)                          // the corner of a leg points away from the tower
            {
                x = Vector3.Cross(d, new Vector3(r.outward.x, 0, 0)).normalized; y = Vector3.Cross(d, new Vector3(0, 0, r.outward.z)).normalized;
                if (Vector3.Dot(x, r.outward) > 0f) x = -x;
                if (Vector3.Dot(y, r.outward) > 0f) y = -y;
            }
            for (int k = 0; k < 2; k++)
            {
                Vector3 w = (k == 0 ? x : y) * r.wide, n = k == 0 ? y : x;
                Quad(r.mat, n, r.ua, r.oa, r.ua, r.oa + w, r.ub, r.ob + w, r.ub, r.ob);
            }
        }
    }

    // A string of porcelain discs.
    void Discs(Rod r)
    {
        Vector3 a = r.oa, b = r.ob;
        int n = Mathf.Max(3, Mathf.RoundToInt((b - a).magnitude / 0.22f));
        Vector3 d = (b - a) / n, x = Vector3.Cross(d, Mathf.Abs(d.normalized.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(d, x).normalized;
        for (int i = 0; i < n; i++)
        {
            Vector3 top = a + d * i, low = a + d * (i + 0.62f);
            for (int k = 0; k < 6; k++)
            {
                float p = k * Mathf.PI / 3f, q = p + Mathf.PI / 3f;
                Vector3 u = x * Mathf.Cos(p) + y * Mathf.Sin(p), v = x * Mathf.Cos(q) + y * Mathf.Sin(q), side = (u + v).normalized;
                Quad(Insulator, side, r.ua, top + u * 0.03f, r.ua, top + v * 0.03f, r.ua, low + v * r.wide * 0.5f, r.ua, low + u * r.wide * 0.5f);
                Quad(Insulator, d.normalized, r.ua, low + u * r.wide * 0.5f, r.ua, low + v * r.wide * 0.5f, r.ua, top + d + v * 0.03f, r.ua, top + d + u * 0.03f);
            }
        }
    }

    // For the strips: two corners per rod. normal.x = half the width.
    void Strips(bool far)
    {
        foreach (var r in rods)
        {
            if (far && r.far <= 0f) continue;
            float wide = (far ? r.far : r.wide) * 0.5f;
            V(r.mat, new Vector3(wide, 0, 0), r.ua, r.oa);
            V(r.mat, new Vector3(wide, 0, 0), r.ub, r.ob);
        }
    }

    // A steel tower. Everything in shares of its height.
    void Lattice(int kind)
    {
        bool big = kind == Pylons.Big;
        float foot = big ? 0.078f : 0.074f, waist = big ? 0.020f : 0.021f, at = Pylons.ArmY(kind, 0) - 0.05f, top = big ? 0.945f : 0.90f;
        float Half(float y) => y < at ? Mathf.Lerp(foot, waist, y / at) : Mathf.Lerp(waist, waist * 0.62f, (y - at) / (1f - at));
        Vector3 Leg(int k, float y) => new Vector3((k == 0 || k == 3 ? -1 : 1) * Half(y), y, (k < 2 ? -1 : 1) * Half(y));
        var levels = new List<float> { 0f };
        while (levels[levels.Count - 1] < at - 0.03f) levels.Add(Mathf.Min(levels[levels.Count - 1] + Mathf.Max(Half(levels[levels.Count - 1]) * 1.75f, 0.048f), at));
        levels[levels.Count - 1] = at;
        for (int k = 0; k < 3; k++)
        {
            levels.Add(Pylons.ArmY(kind, k));
            levels.Add(Pylons.ArmY(kind, k) + 0.045f);
            if (k < 2) levels.Add((Pylons.ArmY(kind, k) + 0.045f + Pylons.ArmY(kind, k + 1)) * 0.5f);
        }
        levels.RemoveAll(y => y > top - 0.005f);
        levels.Add(top);
        for (int k = 0; k < 4; k++)
        {
            Vector3 f = Leg(k, 0f), o = new Vector3(Mathf.Sign(f.x), 0, Mathf.Sign(f.z));
            AddMetres(Concrete, f, new Vector3(0, -2.5f, 0), f, new Vector3(0, 0.45f, 0), 0.9f);                 // footing
            Add(Steel, f, Leg(k, at), 0.26f, 0.42f, o);
            Add(Steel, Leg(k, at), Leg(k, top), 0.20f, 0.34f, o);
        }
        for (int i = 1; i < levels.Count; i++)
        {
            float y0 = levels[i - 1], y1 = levels[i];
            bool low = y0 < at - 0.001f;
            for (int k = 0; k < 4; k++)
            {
                int n = (k + 1) % 4;
                if (low)
                {
                    // K shapes, with smaller pieces inside the big ones
                    Vector3 mid = (Leg(k, y1) + Leg(n, y1)) * 0.5f, a = (Leg(k, y0) + mid) * 0.5f, b = (Leg(n, y0) + mid) * 0.5f;
                    Add(Steel, Leg(k, y0), mid, 0.13f, 0.16f);
                    Add(Steel, Leg(n, y0), mid, 0.13f, 0.16f);
                    Add(Steel, Leg(k, y1), Leg(n, y1), 0.12f, i % 2 == 0 ? 0.14f : 0f);
                    if (y1 - y0 > 0.07f)
                    {
                        Add(Steel, a, (Leg(k, y0) + Leg(k, y1)) * 0.5f, 0.07f);
                        Add(Steel, b, (Leg(n, y0) + Leg(n, y1)) * 0.5f, 0.07f);
                        Add(Steel, a, Leg(k, y1), 0.07f);
                        Add(Steel, b, Leg(n, y1), 0.07f);
                    }
                }
                else
                {
                    Add(Steel, Leg(k, y0), Leg(n, y1), 0.10f, 0.13f);
                    Add(Steel, Leg(n, y0), Leg(k, y1), 0.10f, 0.13f);
                    Add(Steel, Leg(k, y1), Leg(n, y1), 0.09f);
                }
            }
        }
        for (int a = 0; a < 3; a++)
            for (int s = -1; s <= 1; s += 2)
            {
                float y = Pylons.ArmY(kind, a), h = Half(y), up = Half(y + 0.045f), len = Pylons.ArmX(kind, a);
                var tip = new Vector3(s * len, y, 0);
                Add(Steel, new Vector3(s * h, y, 0), tip, 0.10f, 0.30f);
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 lo = new Vector3(s * h, y, z * h), hi = new Vector3(s * up, y + 0.045f, z * up);
                    Add(Steel, lo, tip, 0.15f);
                    Add(Steel, hi, tip, 0.13f, z < 0 ? 0.20f : 0f);
                    for (int j = 1; j < 4; j++)
                    {
                        float t = j / 4f, u = (j - 1) / 4f;
                        Add(Steel, Vector3.Lerp(lo, tip, t), Vector3.Lerp(hi, tip, t), 0.07f);
                        Add(Steel, Vector3.Lerp(hi, tip, u), Vector3.Lerp(lo, tip, t), 0.07f);
                    }
                }
                for (int j = 0; j < 4; j++)
                {
                    float t = j / 4f, u = (j + 1) / 4f;
                    Add(Steel, Vector3.Lerp(new Vector3(s * h, y, h), tip, t), Vector3.Lerp(new Vector3(s * h, y, -h), tip, u), 0.06f);
                }
                AddMetres(Insulator, tip, Vector3.zero, tip, Vector3.down * Pylons.Insulator(kind), big ? 0.34f : 0.28f, 0.2f);
            }
        // The top: a point, or a bar for two earth wires
        for (int k = 0; k < 4; k++) Add(Steel, Leg(k, top), new Vector3(0, 1f, 0), 0.12f, k == 0 ? 0.25f : 0f);
        if (!big) return;
        for (int s = -1; s <= 1; s += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                var tip = new Vector3(s * 0.085f, 0.985f, 0);
                Add(Steel, new Vector3(s * Half(top), top, z * Half(top)), tip, 0.11f, z < 0 ? 0.2f : 0f);
                Add(Steel, new Vector3(0, 0.99f, 0), tip, 0.09f, z < 0 ? 0.16f : 0f);
            }
    }

    // A round or tapered post: rings of (share of the height, metres up, radius).
    void Post(int mat, int sides, params float[] rings)
    {
        for (int i = 3; i < rings.Length; i += 3)
            for (int k = 0; k < sides; k++)
            {
                float p = k * 2f * Mathf.PI / sides, q = (k + 1) * 2f * Mathf.PI / sides, r0 = rings[i - 1], r1 = rings[i + 2];
                Vector3 u = new Vector3(Mathf.Cos(p), 0, Mathf.Sin(p)), v = new Vector3(Mathf.Cos(q), 0, Mathf.Sin(q));
                Vector3 lo = Vector3.up * rings[i - 2], hi = Vector3.up * rings[i + 1];
                Vector4 a = U(0, rings[i - 3], 0), b = U(0, rings[i], 0);
                if (r0 < 1e-3f) { V(mat, Vector3.down, a, lo); V(mat, Vector3.down, b, hi + u * r1); V(mat, Vector3.down, b, hi + v * r1); continue; }
                if (r1 < 1e-3f) { V(mat, Vector3.up, a, lo + u * r0); V(mat, Vector3.up, a, lo + v * r0); V(mat, Vector3.up, b, hi); continue; }
                // Smooth: every corner has its own normal
                V(mat, u, a, lo + u * r0); V(mat, v, a, lo + v * r0); V(mat, v, b, hi + v * r1);
                V(mat, u, a, lo + u * r0); V(mat, v, b, hi + v * r1); V(mat, u, b, hi + u * r1);
            }
    }

    // Steel pole used in cities.
    void Tube()
    {
        Post(Concrete, 12, 0, -2f, 0.95f, 0, 0.35f, 0.95f, 0, 0.35f, 0f);
        Post(Steel, 12, 0, 0.3f, 0.56f, 0.5f, 0, 0.40f, 0.98f, 0, 0.20f, 1f, 0, 0f);
        TubeRods();
        rods.RemoveAll(r => r.ua.x == 0f && r.ub.x == 0f);
        Angles();
    }

    void TubeRods()
    {
        Add(Steel, Vector3.zero, new Vector3(0, 0.5f, 0), 0.95f);
        Add(Steel, new Vector3(0, 0.5f, 0), Vector3.up, 0.6f);
        for (int a = 0; a < 3; a++)
            for (int s = -1; s <= 1; s += 2)
            {
                float y = Pylons.ArmY(Pylons.Tube, a), x = s * Pylons.ArmX(Pylons.Tube, a);
                for (int k = -1; k <= 1; k += 2) Add(Steel, new Vector3(s * 0.006f, y - 0.012f, k * 0.004f), new Vector3(x, y, 0), 0.16f);
                AddMetres(Insulator, new Vector3(x, y, 0), Vector3.zero, new Vector3(x, y, 0), Vector3.down * Pylons.Insulator(Pylons.Tube), 0.24f);
            }
    }

    // Round concrete street pole, as in Taiwan: yellow and black band, three wires on top, telephone lines lower down.
    void StreetPole()
    {
        Post(Concrete, 10, 0, -2f, 0.19f, 0, 0, 0.185f, 1f, 0, 0.11f, 1f, 0.02f, 0f);
        Box(Steel, U(0, 1, 0), new Vector3(-1.12f, -0.17f, 0.10f), new Vector3(1.12f, -0.08f, 0.18f), 0, 0);
        for (int s = -1; s <= 1; s += 2)
            Quad(Steel, Vector3.forward, U(0, 1, 0), O(0, -0.75f, 0.14f), U(0, 1, 0), O(0, -0.68f, 0.14f), U(0, 1, 0), O(s * 0.75f, -0.12f, 0.14f), U(0, 1, 0), O(s * 0.75f, -0.17f, 0.14f));
        for (int k = -1; k <= 1; k++)
        {
            Vector3 o = new Vector3(k * 1.02f, k == 0 ? 0f : -0.08f, k == 0 ? 0f : 0.14f);
            rods.Add(new Rod { mat = Insulator, ua = Vector3.up, ub = Vector3.up, oa = o, ob = o + Vector3.up * 0.22f, wide = 0.16f });
        }
        Box(Steel, U(0, 0.76f, 0), new Vector3(0.10f, -0.03f, -0.03f), new Vector3(0.18f, 0.03f, 0.03f), 0, 0);
        Box(Steel, U(0, 0.55f, 0), new Vector3(0.12f, -0.10f, -0.06f), new Vector3(0.24f, 0.10f, 0.06f), 0, 0);
        for (int i = 0; i < 9; i++)                                                     // steps
            Box(Steel, U(0, 0.36f + i * 0.065f, 0), new Vector3(i % 2 == 0 ? 0.1f : -0.30f, -0.012f, -0.012f), new Vector3(i % 2 == 0 ? 0.30f : -0.1f, 0.012f, 0.012f), 0, 0);
        Angles();
    }

    void Transformer()
    {
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 at = new Vector3(s * 0.52f, 0, 0.05f);
            int from = parts.Count;
            Post(Steel, 12, 0.62f, 0, 0f, 0.62f, 0.02f, 0.29f, 0.62f, 1.0f, 0.29f, 0.62f, 1.10f, 0.20f, 0.62f, 1.12f, 0f);
            for (int i = from; i < parts.Count; i++) { var p = parts[i]; p.offset += (Vector4)at; parts[i] = p; }
            Vector3 pin = at + Vector3.up * 1.1f;
            rods.Add(new Rod { mat = Insulator, ua = new Vector3(0, 0.62f, 0), ub = new Vector3(0, 0.62f, 0), oa = pin, ob = pin + Vector3.up * 0.3f, wide = 0.12f });
        }
        Box(Steel, U(0, 0.62f, 0), new Vector3(-0.8f, -0.10f, -0.06f), new Vector3(0.8f, 0f, 0.16f), 0, 0);
        Angles();
    }

    void PoleRods()
    {
        Add(Concrete, Vector3.zero, Vector3.up, 0.30f);
        AddMetres(Steel, Vector3.up, new Vector3(-1.1f, -0.12f, 0), Vector3.up, new Vector3(1.1f, -0.12f, 0), 0.10f);
        for (int k = -1; k <= 1; k++) AddMetres(Insulator, Vector3.up, new Vector3(k * 1.02f, -0.1f, 0), Vector3.up, new Vector3(k * 1.02f, 0.14f, 0), 0.12f);
    }

    // Two legs and a bar, where a line enters a substation.
    void FrameRods()
    {
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 foot = new Vector3(s * 0.5f, 0, 0), head = new Vector3(s * 0.5f, 1f, 0);
            for (int k = 0; k < 4; k++)
            {
                Vector3 o = new Vector3(k % 2 == 0 ? -0.03f : 0.03f, 0, k < 2 ? -0.03f : 0.03f);
                Add(Steel, foot + o - Vector3.up * 0.06f, head + o * 0.5f, 0.14f, 0, new Vector3(Mathf.Sign(o.x), 0, Mathf.Sign(o.z)));
                for (int j = 0; j < 8; j++)
                {
                    Vector3 p = k == 0 ? new Vector3(0.03f, 0, -0.03f) : k == 1 ? new Vector3(0.03f, 0, 0.03f) : k == 2 ? new Vector3(-0.03f, 0, -0.03f) : new Vector3(-0.03f, 0, 0.03f);
                    Add(Steel, Vector3.Lerp(foot + o, head + o * 0.5f, j / 8f), Vector3.Lerp(foot + p, head + p * 0.5f, (j + 1) / 8f), 0.06f);
                }
            }
            Add(Steel, head, head + Vector3.up * 0.12f, 0.1f);
        }
        for (int k = 0; k < 4; k++)
        {
            Vector3 o = new Vector3(0, k % 2 == 0 ? -0.03f : 0.03f, k < 2 ? -0.03f : 0.03f);
            Add(Steel, new Vector3(-0.5f, 0.98f, 0) + o, new Vector3(0.5f, 0.98f, 0) + o, 0.12f);
            for (int j = 0; j < 12; j++)
                Add(Steel, new Vector3(-0.5f + j / 12f, 0.98f + (k % 2 == 0 ? -0.03f : 0.03f), k < 2 ? -0.03f : 0.03f), new Vector3(-0.5f + (j + 1) / 12f, 0.98f + (k < 2 ? 0.03f : -0.03f), k % 2 == 0 ? 0.03f : -0.03f), 0.06f);
        }
        for (int w = 0; w < 6; w++)
        {
            float x = ((w & 1) == 0 ? -1f : 1f) * (0.12f + 0.16f * (w / 2));
            AddMetres(Insulator, new Vector3(x, 0.96f, 0), Vector3.zero, new Vector3(x, 0.96f, 0), Vector3.down * 0.9f, 0.24f);
        }
    }

    void LampRods()
    {
        Add(Steel, Vector3.zero, Vector3.up, 0.18f);
        AddMetres(Steel, Vector3.up, new Vector3(0, -0.05f, 0), Vector3.up, new Vector3(-2.3f, 0.45f, 0), 0.10f);
        AddMetres(Steel, Vector3.up, new Vector3(-2.2f, 0.48f, 0), Vector3.up, new Vector3(-3.0f, 0.48f, 0), 0.2f);
    }

    void Pole()
    {
        Box(Wood, U(0, 0, 0), new Vector3(-0.14f, -3f, -0.14f), new Vector3(0.14f, 9f, 0.14f), 0, 0);
        Box(Wood, U(0, 0, 0), new Vector3(-1.1f, 8.25f, -0.08f), new Vector3(1.1f, 8.42f, 0.08f), 0, 0);
        for (int k = -1; k <= 1; k += 2)
            Box(Insulator, U(0, 0, 0), new Vector3(k * 0.95f - 0.06f, 8.4f, -0.06f), new Vector3(k * 0.95f + 0.06f, 8.7f, 0.06f), 0, 0);
        Box(Insulator, U(0, 0, 0), new Vector3(-0.06f, 9f, -0.06f), new Vector3(0.06f, 9.2f, 0.06f), 0, 0);
    }

    // --- Parts of real roads ---

    void PlainRoof()
    {
        Vector4 o = O(0, 0, 0);
        Quad(Roof, Vector3.up, U(-1, 1, -1), o, U(-1, 1, 1), o, U(1, 1, 1), o, U(1, 1, -1), o);
    }

    // Strip along the road: from point a to b of the cross section. x is a share of the half width plus metres.
    void Strip(int mat, Vector3 n, float ux0, float x0, float y0, float ux1, float x1, float y1, float uy0 = 0, float uy1 = 0) =>
        Quad(mat, n, U(ux0, uy0, -1), O(x0, y0, 0), U(ux0, uy0, 1), O(x0, y0, 0), U(ux1, uy1, 1), O(x1, y1, 0), U(ux1, uy1, -1), O(x1, y1, 0));

    void Deck()
    {
        Strip(Tarmac, Vector3.up, -1, 0, 0, 1, 0, 0);
        for (int s = -1; s <= 1; s += 2)
        {
            Strip(Concrete, new Vector3(s, 0, 0), s, s * 0.1f, 0.12f, s, s * 0.1f, -0.45f);                           // edge
            Strip(Concrete, Vector3.up, s, 0, 0.12f, s, s * 0.1f, 0.12f);
            Strip(Concrete, new Vector3(0, -1, 0), s, s * 0.1f, -0.45f, s * 0.62f, 0, -0.75f);                         // wing
            Strip(Concrete, new Vector3(s, -0.3f, 0), s * 0.62f, 0, -0.75f, s * 0.52f, 0, -1.55f);                     // girder
        }
        Strip(Concrete, Vector3.down, -0.52f, 0, -1.55f, 0.52f, 0, -1.55f);
        for (int s = -1; s <= 1; s += 2)
            Quad(Concrete, new Vector3(0, 0, s), U(-0.6f, 0, s), O(0, -0.3f, 0), U(0.6f, 0, s), O(0, -0.3f, 0), U(0.52f, 0, s), O(0, -1.55f, 0), U(-0.52f, 0, s), O(0, -1.55f, 0));
    }

    // Height = from the ground to the underside of the bridge.
    void Pillar()
    {
        Box2(new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(-1.1f, -2f, -0.8f), new Vector3(1.1f, 0f, 0.8f));
        Box2(new Vector3(-0.55f, 1, 0), new Vector3(0.55f, 1, 0), new Vector3(-0.3f, -1.3f, -0.95f), new Vector3(0.3f, 0.02f, 0.95f));
    }

    // Box between two anchors, plus metres.
    void Box2(Vector3 ua, Vector3 ub, Vector3 a, Vector3 b)
    {
        for (int f = 0; f < 6; f++)
        {
            int axis = f / 2, s = f % 2, p = (axis + 1) % 3, q = (axis + 2) % 3;
            Vector3 n = Vector3.zero; n[axis] = s == 0 ? -1 : 1;
            var u = new Vector4[4]; var o = new Vector4[4];
            for (int k = 0; k < 4; k++)
            {
                Vector3 uu = Vector3.zero, oo = Vector3.zero;
                bool P = k == 1 || k == 2, Q = k >= 2;
                uu[axis] = s == 0 ? ua[axis] : ub[axis]; oo[axis] = s == 0 ? a[axis] : b[axis];
                uu[p] = P ? ub[p] : ua[p]; oo[p] = P ? b[p] : a[p];
                uu[q] = Q ? ub[q] : ua[q]; oo[q] = Q ? b[q] : a[q];
                u[k] = U(uu.x, uu.y, uu.z); o[k] = O(oo.x, oo.y, oo.z);
            }
            Quad(Concrete, n, u[0], o[0], u[1], o[1], u[2], o[2], u[3], o[3]);
        }
    }

    // Concrete barrier, wide at the bottom.
    void Barrier()
    {
        for (int s = -1; s <= 1; s += 2)
        {
            Strip(Concrete, new Vector3(s, 0.15f, 0), 0, s * 0.30f, -0.5f, 0, s * 0.28f, 0.08f);
            Strip(Concrete, new Vector3(s, 0.7f, 0), 0, s * 0.28f, 0.08f, 0, s * 0.14f, 0.33f);
            Strip(Concrete, new Vector3(s, 0.1f, 0), 0, s * 0.14f, 0.33f, 0, s * 0.10f, 0.92f);
        }
        Strip(Concrete, Vector3.up, 0, -0.10f, 0.92f, 0, 0.10f, 0.92f);
    }

    // Steel rail on posts. The road is on the left (-x).
    void Rail()
    {
        Vector3 n = Vector3.left;
        Strip(Steel, new Vector3(-1, 0.6f, 0), 0, -0.02f, 0.78f, 0, -0.10f, 0.71f);
        Strip(Steel, new Vector3(-1, -0.6f, 0), 0, -0.10f, 0.71f, 0, -0.03f, 0.62f);
        Strip(Steel, new Vector3(-1, 0.6f, 0), 0, -0.03f, 0.62f, 0, -0.10f, 0.54f);
        Strip(Steel, new Vector3(-1, -0.6f, 0), 0, -0.10f, 0.54f, 0, -0.02f, 0.47f);
        Strip(Steel, Vector3.right, 0, -0.01f, 0.78f, 0, -0.01f, 0.47f);
        for (int k = 0; k < 8; k++) Box(Steel, U(0, 0, -0.875f + k * 0.25f), new Vector3(0f, -0.8f, -0.06f), new Vector3(0.12f, 0.74f, 0.06f), 0, 0);
    }

    // Height = of the pole. The arm reaches left, over the road.
    void Lamp()
    {
        Box(Steel, U(0, 0, 0), new Vector3(-0.15f, -1f, -0.15f), new Vector3(0.15f, 0.6f, 0.15f), 0, 0);
        for (int f = 0; f < 4; f++)
        {
            float a = f * Mathf.PI / 2, b = a + Mathf.PI / 2, r0 = 0.11f, r1 = 0.07f;
            Vector3 p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), q = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
            Quad(Steel, (p + q).normalized, U(0, 0, 0), p * r0, U(0, 0, 0), q * r0, U(0, 1, 0), q * r1, U(0, 1, 0), p * r1);
        }
        for (int k = 0; k < 2; k++)
        {
            Vector3 w = k == 0 ? new Vector3(0, 0, 0.05f) : new Vector3(0, 0.05f, 0);
            Vector3 a = new Vector3(0, -0.05f, 0), b = new Vector3(-2.3f, 0.45f, 0);
            Quad(Steel, k == 0 ? Vector3.up : Vector3.forward, U(0, 1, 0), a - w, U(0, 1, 0), a + w, U(0, 1, 0), b + w, U(0, 1, 0), b - w);
        }
        Box(Steel, U(0, 1, 0), new Vector3(-3.0f, 0.42f, -0.16f), new Vector3(-2.2f, 0.54f, 0.16f), 0, 0);
        Box(Light, U(0, 1, 0), new Vector3(-2.95f, 0.39f, -0.13f), new Vector3(-2.3f, 0.42f, 0.13f), 0, 0);
    }

    public const float SignWidth = 6.4f, SignTall = 2.0f;

    // Frame over the road. Size x = half the width between the posts; height = underside of the beam.
    void Gantry()
    {
        for (int s = -1; s <= 1; s += 2)
            for (int z = -1; z <= 1; z += 2)
                Box(Steel, U(s, 0, 0), new Vector3(-0.12f, -1.5f, z * 0.4f - 0.12f), new Vector3(0.12f, 8.1f, z * 0.4f + 0.12f), 0, 0);
        for (int z = -1; z <= 1; z += 2)
            for (int y = 0; y < 2; y++)
                Quad(Steel, new Vector3(0, 0, z), U(-1, 1, 0), O(0, y * 1.6f, z * 0.4f), U(-1, 1, 0), O(0, y * 1.6f + 0.16f, z * 0.4f), U(1, 1, 0), O(0, y * 1.6f + 0.16f, z * 0.4f), U(1, 1, 0), O(0, y * 1.6f, z * 0.4f));
        for (int k = -6; k < 6; k++)
            for (int z = -1; z <= 1; z += 2)
            {
                bool up = (k & 1) == 0;
                Vector4 a = U(k / 6f, 1, 0), b = U((k + 1) / 6f, 1, 0);
                Vector4 w = O(0.07f, 0, 0), lo = O(0, 0.08f, z * 0.4f), hi = O(0, 1.68f, z * 0.4f);
                Vector4 p = up ? lo : hi, q = up ? hi : lo;
                Quad(Steel, new Vector3(0, 0, z), a, p - w, a, p + w, b, q + w, b, q - w);
            }
        float x1 = -1.0f, x0 = x1 - SignWidth, y0 = -0.1f, y1 = y0 + SignTall;
        Vector4 c(float x, float y, float z) => O(x, y, z);
        Vector4 r = U(1, 1, 0);
        Quad(SignFace, Vector3.back, r, c(x0, y0, -0.62f), r, c(x0, y1, -0.62f), r, c(x1, y1, -0.62f), r, c(x1, y0, -0.62f));
        Quad(Steel, Vector3.forward, r, c(x0, y0, -0.58f), r, c(x0, y1, -0.58f), r, c(x1, y1, -0.58f), r, c(x1, y0, -0.58f));
    }

    // Tube: road, walls, arched roof, and a concrete shell outside.
    void Tunnel()
    {
        Strip(Tarmac, Vector3.up, -1, 0, 0, 1, 0, 0);
        for (int s = -1; s <= 1; s += 2)
        {
            Strip(Lining, new Vector3(-s, 0, 0), s, 0, -0.1f, s, 0, 3.4f);
            Strip(Lining, new Vector3(-s, -0.8f, 0), s, 0, 3.4f, s * 0.72f, 0, 4.6f);
            Strip(Lining, new Vector3(-s * 0.2f, -1, 0), s * 0.72f, 0, 4.6f, 0, 0, 5.1f);
            Strip(Concrete, new Vector3(s, 0, 0), s, s * 0.5f, -1.5f, s, s * 0.5f, 5.4f);
            Strip(Concrete, Vector3.up, s, s * 0.5f, 5.4f, 0, 0, 5.4f);
            for (int z = -1; z <= 1; z += 2)                                  // rim at the ends
            {
                Vector3 n = new Vector3(0, 0, z);
                Quad(Concrete, n, U(s, 0, z), O(0, -1, 0), U(s, 0, z), O(0, 3.4f, 0), U(s, 0, z), O(s * 0.5f, 3.4f, 0), U(s, 0, z), O(s * 0.5f, -1, 0));
                Quad(Concrete, n, U(s, 0, z), O(0, 3.4f, 0), U(s * 0.72f, 0, z), O(0, 4.6f, 0), U(s * 0.72f, 0, z), O(0, 5.4f, 0), U(s, 0, z), O(s * 0.5f, 5.4f, 0));
                Quad(Concrete, n, U(s, 0, z), O(0, 3.4f, 0), U(s, 0, z), O(s * 0.5f, 5.4f, 0), U(s, 0, z), O(s * 0.5f, 3.4f, 0), U(s, 0, z), O(0, 3.4f, 0));
                Quad(Concrete, n, U(s * 0.72f, 0, z), O(0, 4.6f, 0), U(0, 0, z), O(0, 5.1f, 0), U(0, 0, z), O(0, 5.4f, 0), U(s * 0.72f, 0, z), O(0, 5.4f, 0));
            }
        }
        Strip(Concrete, Vector3.down, -1, -0.5f, -1.5f, 1, 0.5f, -1.5f);
    }

    void NoiseWall()
    {
        for (int s = -1; s <= 1; s += 2) Strip(Panel, new Vector3(s, 0, 0), 0, s * 0.05f, 0, 0, s * 0.05f, 0, 0, 1);
        Strip(Steel, Vector3.up, 0, -0.05f, 0, 0, 0.05f, 0, 1, 1);
    }

    // One piece of bridge. Size x = half width of the deck, size z = half length.
    void Bridge()
    {
        Vector4 o = O(0, 0, 0);
        Quad(Tarmac, Vector3.up, U(-1, 0, -1), o, U(-1, 0, 1), o, U(1, 0, 1), o, U(1, 0, -1), o);
        Vector4 d = O(0, -1.1f, 0);
        Quad(Concrete, Vector3.down, U(-1, 0, -1), d, U(-1, 0, 1), d, U(1, 0, 1), d, U(1, 0, -1), d);
        for (int s = -1; s <= 1; s += 2)
        {
            Vector3 n = new Vector3(s, 0, 0);
            Vector4 low = O(s * 0.3f, -1.1f, 0), high = O(s * 0.3f, 0.95f, 0), inner = O(0, 0.95f, 0);
            Quad(Concrete, n, U(s, 0, -1), low, U(s, 0, -1), high, U(s, 0, 1), high, U(s, 0, 1), low);
            Quad(Concrete, Vector3.up, U(s, 0, -1), high, U(s, 0, -1), inner, U(s, 0, 1), inner, U(s, 0, 1), high);
            Quad(Concrete, -n, U(s, 0, -1), o, U(s, 0, -1), inner, U(s, 0, 1), inner, U(s, 0, 1), o);
        }
        // Pillar under the start
        Box(Concrete, U(0, 0, -1), new Vector3(-3.6f, -2f, -0.8f), new Vector3(3.6f, -1.1f, 0.8f), 0, 0);
        Box(Concrete, U(0, 0, -1), new Vector3(-1.6f, -24f, -0.6f), new Vector3(1.6f, -2f, 0.6f), 0, 0);
    }
}
