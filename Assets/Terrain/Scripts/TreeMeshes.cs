using System.Collections.Generic;
using UnityEngine;

public enum TreeKind { Oak, Birch, Pine, Spruce, Palm, Acacia, Cactus, Shrub }

// Builds simple tree shapes in code. Three detail levels: 0 = near, 1 = middle, 2 = far.
// All kinds share one buffer, padded to the same length, so one draw call can show every kind.
public static class TreeMeshes
{
    public const int Kinds = 8;

    // w of pos = brightness variation, w of normal = colour: kind * 2 (leaf) or kind * 2 + 1 (trunk)
    public struct Vert { public Vector4 pos, normal; }

    public static Vert[] Build(int lod, out int vertsPerTree)
    {
        var all = new List<Vert>[Kinds];
        vertsPerTree = 0;
        for (int k = 0; k < Kinds; k++)
        {
            all[k] = new Builder(k, lod).Make();
            vertsPerTree = Mathf.Max(vertsPerTree, all[k].Count);
        }
        var result = new Vert[vertsPerTree * Kinds];
        for (int k = 0; k < Kinds; k++) all[k].CopyTo(result, k * vertsPerTree);   // the rest stays zero = invisible
        return result;
    }

    class Builder
    {
        readonly int kind, lod;
        readonly List<Vert> v = new List<Vert>();
        readonly System.Random rng;

        public Builder(int kind, int lod) { this.kind = kind; this.lod = lod; rng = new System.Random(kind * 7 + 3); }

        float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        public List<Vert> Make()
        {
            switch ((TreeKind)kind)
            {
                case TreeKind.Oak: Leafy(13, 5.2f, 4.2f, 0.45f); break;
                case TreeKind.Birch: Leafy(15, 3.2f, 5.2f, 0.28f); break;
                case TreeKind.Pine: Cones(17, 3.6f, 4, 0.3f); break;
                case TreeKind.Spruce: Cones(22, 3.0f, 6, 0.12f); break;
                case TreeKind.Palm: Palm(); break;
                case TreeKind.Acacia: Acacia(); break;
                case TreeKind.Cactus: Cactus(); break;
                case TreeKind.Shrub: Blob(new Vector3(0, 0.8f, 0), new Vector3(1.6f, 1.1f, 1.5f)); break;
            }
            return v;
        }

        void Leafy(float height, float width, float crown, float trunk)
        {
            if (lod < 2) Tube(Vector3.zero, Vector3.up * height * 0.6f, trunk, trunk * 0.6f);
            float y = height - crown;
            int blobs = lod == 0 ? 6 : lod == 1 ? 2 : 1;
            if (blobs == 1) { Blob(new Vector3(0, y * 0.95f, 0), new Vector3(width, crown * 1.1f, width)); return; }
            for (int i = 0; i < blobs; i++)
            {
                float a = i * 2.4f, d = i == 0 ? 0 : width * 0.45f, s = (i == 0 ? 0.75f : R(0.5f, 0.68f)) * (lod == 1 ? 1.2f : 1f);
                Blob(new Vector3(Mathf.Cos(a) * d, y + (i == 0 ? crown * 0.25f : R(-0.3f, 0.3f) * crown), Mathf.Sin(a) * d),
                     new Vector3(width * s, crown * s, width * s));
            }
        }

        void Cones(float height, float width, int layers, float bare)
        {
            if (lod < 2) Tube(Vector3.zero, Vector3.up * height * 0.7f, 0.35f, 0.15f);
            if (lod > 0) layers = lod == 1 ? 2 : 1;
            float bottom = height * bare;
            for (int i = 0; i < layers; i++)
            {
                float f = i / (float)layers;
                float y0 = Mathf.Lerp(bottom, height, f);
                float y1 = Mathf.Min(height, y0 + (height - bottom) / layers * 1.6f);
                Cone(y0, y1, width * (1 - f * 0.8f));
            }
        }

        void Palm()
        {
            var top = new Vector3(1.2f, 11, 0.4f);
            if (lod < 2)
            {
                var midPoint = new Vector3(0.35f, 5.5f, 0.1f);
                Tube(Vector3.zero, midPoint, 0.3f, 0.24f);
                Tube(midPoint, top, 0.24f, 0.18f);
            }
            int fronds = lod == 0 ? 11 : lod == 1 ? 7 : 4;
            for (int i = 0; i < fronds; i++)
            {
                float a = i * Mathf.PI * 2 / fronds;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var side = new Vector3(-dir.z, 0, dir.x) * (lod == 2 ? 1.4f : 0.6f);
                Vector3 mid = top + dir * 2.2f + Vector3.up * 0.7f, tip = top + dir * 4.3f - Vector3.up * 1.0f;
                Tri(top, mid + side, mid - side, Vector3.up, 0, 0.9f);
                Tri(mid - side, mid + side, tip, (Vector3.up + dir * 0.5f).normalized, 0, 1.05f);
            }
        }

        void Acacia()
        {
            if (lod < 2)
            {
                Tube(Vector3.zero, new Vector3(0.2f, 3.5f, 0), 0.3f, 0.22f);
                Tube(new Vector3(0.2f, 3.5f, 0), new Vector3(1.8f, 6.2f, 0.5f), 0.2f, 0.1f);
                Tube(new Vector3(0.2f, 3.5f, 0), new Vector3(-1.5f, 6.2f, -0.6f), 0.2f, 0.1f);
            }
            if (lod == 0)
            {
                Blob(new Vector3(1.8f, 6.6f, 0.5f), new Vector3(3.0f, 0.9f, 2.8f));
                Blob(new Vector3(-1.5f, 6.4f, -0.6f), new Vector3(2.9f, 0.8f, 2.7f));
                Blob(new Vector3(0.2f, 7.0f, 0.2f), new Vector3(2.4f, 0.7f, 2.4f));
            }
            else Blob(new Vector3(0, 6.6f, 0), new Vector3(4.4f, 1.0f, 4.0f));
        }

        void Cactus()
        {
            Tube(Vector3.zero, Vector3.up * 4.5f, 0.35f, 0.28f, 0);
            if (lod > 0) return;
            Tube(new Vector3(0, 1.8f, 0), new Vector3(1.0f, 2.0f, 0), 0.22f, 0.22f, 0);
            Tube(new Vector3(1.0f, 1.9f, 0), new Vector3(1.0f, 3.5f, 0), 0.22f, 0.18f, 0);
            Tube(new Vector3(0, 2.4f, 0), new Vector3(-0.9f, 2.6f, 0.1f), 0.2f, 0.2f, 0);
            Tube(new Vector3(-0.9f, 2.5f, 0.1f), new Vector3(-0.9f, 3.8f, 0.1f), 0.2f, 0.17f, 0);
        }

        void Add(Vector3 p, Vector3 n, int part, float shade) =>
            v.Add(new Vert { pos = new Vector4(p.x, p.y, p.z, shade), normal = new Vector4(n.x, n.y, n.z, kind * 2 + part) });

        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, int part, float shade)
        {
            Add(a, n, part, shade); Add(b, n, part, shade); Add(c, n, part, shade);
        }

        void Tube(Vector3 a, Vector3 b, float ra, float rb, int part = 1)
        {
            int n = lod == 0 ? 6 : 3;
            Vector3 axis = (b - a).normalized;
            Vector3 s = Vector3.Cross(axis, Mathf.Abs(axis.x) < 0.9f ? Vector3.right : Vector3.forward).normalized, t = Vector3.Cross(axis, s);
            for (int i = 0; i < n; i++)
            {
                float u0 = i * Mathf.PI * 2 / n, u1 = (i + 1) * Mathf.PI * 2 / n;
                Vector3 n0 = s * Mathf.Cos(u0) + t * Mathf.Sin(u0), n1 = s * Mathf.Cos(u1) + t * Mathf.Sin(u1);
                Vector3 p0 = a + n0 * ra, p1 = a + n1 * ra, p2 = b + n0 * rb, p3 = b + n1 * rb;
                Add(p0, n0, part, 0.9f); Add(p2, n0, part, 1); Add(p1, n1, part, 0.9f);
                Add(p1, n1, part, 0.9f); Add(p2, n0, part, 1); Add(p3, n1, part, 1);
                Add(b, axis, part, 1); Add(p3, axis, part, 1); Add(p2, axis, part, 1);
            }
        }

        void Cone(float y0, float y1, float r)
        {
            int n = lod == 0 ? 9 : lod == 1 ? 6 : 4;
            var tip = new Vector3(0, y1, 0);
            if (lod == 0)
            {
                // Drooping branches
                for (int i = 0; i < 46; i++)
                {
                    float f = Mathf.Sqrt((i + 0.5f) / 46f), a = i * 2.39996f;
                    var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Vector3 p = new Vector3(0, Mathf.Lerp(y1, y0, f), 0) + d * (r * f * 0.72f);
                    LeafCard(p, (d + Vector3.down * R(0.25f, 0.6f)).normalized, new Vector3(-d.z, 0, d.x), Mathf.Lerp(0.5f, 1.15f, f), (d + Vector3.up * 0.7f).normalized, Mathf.Lerp(1.12f, 0.82f, f) + R(-0.1f, 0.1f));
                }
                r *= 0.82f;
            }
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2 / n, a1 = (i + 1) * Mathf.PI * 2 / n;
                float r0 = r * (i % 2 == 0 ? 1f : 0.82f), r1 = r * ((i + 1) % n % 2 == 0 ? 1f : 0.82f);
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Vector3 p0 = d0 * r0 + Vector3.up * y0, p1 = d1 * r1 + Vector3.up * y0;
                Add(p0, (d0 + Vector3.up * 0.5f).normalized, 0, 0.75f);
                Add(tip, Vector3.up, 0, 1.15f);
                Add(p1, (d1 + Vector3.up * 0.5f).normalized, 0, 0.75f);
            }
        }

        // Clusters of leaves sticking out of a ball.
        void Leaves(Vector3 c, Vector3 size)
        {
            float area = Mathf.Pow(size.x * size.y * size.z, 2f / 3f);
            int n = (int)Mathf.Clamp(area * 22f, 90, 240);
            float leaf = Mathf.Sqrt(area / n) * 1.75f;
            for (int i = 0; i < n; i++)
            {
                // Evenly spread directions
                float y = 1f - 2f * (i + 0.5f) / n, r = Mathf.Sqrt(1f - y * y), a = i * 2.39996f;
                var d = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                Vector3 p = c + Vector3.Scale(d, size) * R(0.80f, 0.97f);
                var any = new Vector3(R(-1, 1), R(-1, 1), R(-1, 1));
                Vector3 along = (Vector3.Cross(d, any).normalized + d * R(0.05f, 0.45f)).normalized, across = Vector3.Cross(along, d + any * 0.5f).normalized;
                LeafCard(p, along, across, leaf * R(0.8f, 1.25f), (d + Vector3.up * 0.2f).normalized, 0.8f + 0.22f * d.y + R(-0.12f, 0.14f));
            }
        }

        void LeafCard(Vector3 p, Vector3 along, Vector3 across, float s, Vector3 n, float shade)
        {
            Vector3 a = p - along * s * 0.3f, b = p + along * s * 0.25f - across * s * 0.42f, c = p + along * s * 0.95f, d = p + along * s * 0.25f + across * s * 0.42f;
            Tri(a, b, c, n, 0, shade);
            Tri(a, c, d, n, 0, shade * 0.93f);
        }

        static readonly Vector3[] Octa = { Vector3.up, Vector3.down, Vector3.right, Vector3.forward, Vector3.left, Vector3.back };

        // Bumpy ball made from a subdivided octahedron.
        void Blob(Vector3 c, Vector3 size)
        {
            int splits = lod == 2 ? 0 : 1;
            if (lod == 0) { Leaves(c, size); size *= 0.8f; }
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = Octa[2 + i], b = Octa[2 + (i + 1) % 4];
                Split(c, size, a, Octa[0], b, splits);
                Split(c, size, b, Octa[1], a, splits);
            }
        }

        void Split(Vector3 c, Vector3 s, Vector3 a, Vector3 b, Vector3 d, int depth)
        {
            if (depth > 0)
            {
                Vector3 ab = (a + b).normalized, bd = (b + d).normalized, da = (d + a).normalized;
                Split(c, s, a, ab, da, depth - 1); Split(c, s, ab, b, bd, depth - 1);
                Split(c, s, da, bd, d, depth - 1); Split(c, s, ab, bd, da, depth - 1);
                return;
            }
            Ball(c, s, a); Ball(c, s, b); Ball(c, s, d);
        }

        void Ball(Vector3 c, Vector3 s, Vector3 d)
        {
            float bump = lod == 2 ? 1f : 1f + 0.14f * Mathf.Sin(d.x * 7 + c.x * 3) * Mathf.Sin(d.y * 8 + c.y) * Mathf.Cos(d.z * 6 + c.z * 2);
            Add(c + Vector3.Scale(d, s) * bump, d, 0, 0.85f + 0.2f * d.y + (bump - 1f));
        }
    }
}
