using System.Collections.Generic;
using UnityEngine;

// Shapes for buildings, bridges, pylons and poles, built in code.
// A corner = unit * size + offset, so one shape fits buildings of any size.
public class StructureMeshes
{
    public struct Part { public Vector4 unit, offset, normal; }       // unit.w = material, offset.w = share of the roof height
    public enum Shape { Gable, Flat, Spire, Pylon, Pole, Bridge, Count }

    const int Wall = 0, Roof = 1, Steel = 2, Wood = 3, Concrete = 4, Tarmac = 5, Insulator = 6, Brick = 7;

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
