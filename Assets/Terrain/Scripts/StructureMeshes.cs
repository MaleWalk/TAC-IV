using System.Collections.Generic;
using UnityEngine;

// Shapes for buildings, bridges, pylons and poles, built in code.
// A corner = unit * size + offset, so one shape fits buildings of any size.
public class StructureMeshes
{
    public struct Part { public Vector4 unit, offset, normal; }       // unit.w = material, offset.w = share of the roof height
    public enum Shape { Gable, Flat, Spire, Pylon, Pole, Bridge, Box, BoxShade, Deck, Pillar, Wall, Rail, Lamp, Gantry, Tunnel, NoiseWall, Count }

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
            case Shape.Pylon: m.Pylon(); break;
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
    void Beam(int mat, Vector3 a, Vector3 b, float width)
    {
        Vector3 d = (b - a).normalized;
        Vector3 x = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(d, x);
        for (int k = 0; k < 2; k++)
        {
            Vector3 w = (k == 0 ? x : y) * width * 0.5f, n = k == 0 ? y : x;
            Vector4 z = U(0, 0, 0);
            Quad(mat, n, z, a - w, z, a + w, z, b + w, z, b - w);
        }
    }

    public const float PylonTop = 40f;
    public static readonly float[] ArmHeight = { 25.6f, 31f, 36.4f };
    public static readonly float[] ArmLength = { 7.5f, 6f, 4.5f };
    public const float InsulatorLength = 1.6f;

    void Pylon()
    {
        float Half(float y) => y < 24f ? Mathf.Lerp(3.4f, 1.1f, y / 24f) : Mathf.Lerp(1.1f, 0.35f, (y - 24f) / 16f);
        Vector3 Leg(int k, float y) => new Vector3((k == 0 || k == 3 ? -1 : 1) * Half(y), y, (k < 2 ? -1 : 1) * Half(y));
        float[] levels = { -3f, 0f, 6.5f, 12f, 16.5f, 20.5f, 24f, 27f, 31f, 35f, 38f, PylonTop };
        for (int i = 1; i < levels.Length; i++)
            for (int k = 0; k < 4; k++)
            {
                float y0 = levels[i - 1], y1 = levels[i];
                Beam(Steel, Leg(k, y0), Leg(k, y1), 0.22f);
                if (i < 2) continue;
                Beam(Steel, Leg(k, y0), Leg((k + 1) % 4, y1), 0.12f);
                Beam(Steel, Leg((k + 1) % 4, y0), Leg(k, y1), 0.12f);
                if (i % 2 == 0) Beam(Steel, Leg(k, y1), Leg((k + 1) % 4, y1), 0.12f);
            }
        for (int a = 0; a < 3; a++)
            for (int s = -1; s <= 1; s += 2)
            {
                float y = ArmHeight[a], h = Half(y);
                var tip = new Vector3(s * ArmLength[a], y, 0);
                for (int z = -1; z <= 1; z += 2)
                {
                    Beam(Steel, new Vector3(s * h, y, z * h), tip, 0.16f);
                    Beam(Steel, new Vector3(s * h, y + 1.8f, z * h), tip, 0.13f);
                    Beam(Steel, new Vector3(s * h, y, z * h), Vector3.Lerp(new Vector3(s * h, y + 1.8f, z * h), tip, 0.4f), 0.09f);
                }
                Beam(Insulator, tip, tip + Vector3.down * InsulatorLength, 0.2f);
            }
    }

    public const float PoleTop = 8.7f, PoleArm = 0.95f;

    void Pole()
    {
        Box(Wood, U(0, 0, 0), new Vector3(-0.14f, -3f, -0.14f), new Vector3(0.14f, 9f, 0.14f), 0, 0);
        Box(Wood, U(0, 0, 0), new Vector3(-1.1f, 8.25f, -0.08f), new Vector3(1.1f, 8.42f, 0.08f), 0, 0);
        for (int k = -1; k <= 1; k += 2)
            Box(Insulator, U(0, 0, 0), new Vector3(k * PoleArm - 0.06f, 8.4f, -0.06f), new Vector3(k * PoleArm + 0.06f, PoleTop, 0.06f), 0, 0);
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
