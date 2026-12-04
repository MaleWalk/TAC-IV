using System.Collections.Generic;
using UnityEngine;
using Slice = PlantTextures.Slice;

public enum TreeKind { Oak, Birch, Pine, Spruce, Palm, Acacia, Cactus, Shrub }

// Builds tree shapes in code: trunk, branches, and cards with a picture of a leafy twig.
// Four detail levels: 0 = close, 1 = near, 2 = middle, 3 = far. Two shapes of every kind.
// All kinds share one buffer, padded to the same length, so one draw call can show every kind.
public static class TreeMeshes
{
    public const int Kinds = 8, Variants = 2, Lods = 4;

    // w of pos = brightness, w of normal = colour: kind * 2 (leaf) or kind * 2 + 1 (trunk)
    // uv: xy = place in the picture, z = picture number (-1 = none), w = how much it moves in the wind
    public struct Vert { public Vector4 pos, normal, uv; }

    public static Vert[] Build(int lod, out int vertsPerTree)
    {
        const int total = Kinds * Variants;
        var all = new List<Vert>[total];
        vertsPerTree = 0;
        for (int k = 0; k < total; k++)
        {
            all[k] = new Builder(k % Kinds, k / Kinds, lod).Make();
            vertsPerTree = Mathf.Max(vertsPerTree, all[k].Count);
        }
        var result = new Vert[vertsPerTree * total];
        for (int k = 0; k < total; k++) all[k].CopyTo(result, k * vertsPerTree);   // the rest stays zero = invisible
        return result;
    }

    class Builder
    {
        readonly int kind, lod;
        readonly List<Vert> v = new List<Vert>();
        readonly System.Random rng;
        Vector3 middle, reach;                      // crown, for soft shading

        public Builder(int kind, int variant, int lod) { this.kind = kind; this.lod = lod; rng = new System.Random(kind * 7 + 3 + variant * 101); }

        float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
        Vector3 Any() { Vector3 d; do d = new Vector3(R(-1, 1), R(-1, 1), R(-1, 1)); while (d.sqrMagnitude > 1f || d.sqrMagnitude < 0.01f); return d.normalized; }

        public List<Vert> Make()
        {
            switch ((TreeKind)kind)
            {
                case TreeKind.Oak: Leafy(13, 5.0f, 4.3f, 0.40f, 9, 125, 5, 1.2f, Slice.Oak, Slice.Bark); break;
                case TreeKind.Birch: Leafy(15, 3.0f, 5.4f, 0.22f, 10, 115, 5, 1.0f, Slice.Birch, Slice.BirchBark); break;
                case TreeKind.Pine: Conifer(17, 3.4f, 10, 5, 0.32f, 0.26f, Slice.Pine); break;
                case TreeKind.Spruce: Conifer(22, 3.3f, 17, 6, 0.08f, 0.28f, Slice.Spruce); break;
                case TreeKind.Palm: Palm(); break;
                case TreeKind.Acacia: Leafy(7.6f, 4.3f, 1.25f, 0.28f, 8, 110, 4, 1.0f, Slice.Acacia, Slice.Bark); break;
                case TreeKind.Cactus: Cactus(); break;
                case TreeKind.Shrub: Leafy(2.1f, 1.6f, 1.15f, 0.07f, 7, 60, 4, 0.55f, Slice.Shrub, Slice.Bark); break;
            }
            return v;
        }

        // A round crown: limbs grow from the trunk to the crown, twigs with leaves stick out of it.
        void Leafy(float height, float width, float crown, float trunk, int limbs, int clusters, int cards, float size, Slice leaf, Slice bark)
        {
            float y = height - crown;
            middle = new Vector3(0, y, 0); reach = new Vector3(width, crown, width);
            bool shrub = height < 3f;
            float fork = shrub ? 0.1f : Mathf.Max(height * 0.22f, (y - crown) * 0.75f);
            if (lod == 3) { Blob(middle, reach * 0.93f); return; }
            float lean = R(-0.05f, 0.05f) * height;
            Vector3 b = new Vector3(lean * 0.4f, fork, R(-0.02f, 0.02f) * height), top = new Vector3(lean, y + crown * 0.45f, 0);
            if (!shrub) { Trunk(Vector3.zero, b, trunk * 1.25f, trunk * 0.9f, bark, true); Trunk(b, top, trunk * 0.9f, trunk * 0.2f, bark); }
            for (int i = 0; i < limbs; i++)
            {
                float an = i * 2.39996f + R(-0.3f, 0.3f), f = (i + 0.5f) / limbs;
                Vector3 d = new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an));
                Vector3 p0 = Vector3.Lerp(b, top, f * 0.75f), p2 = middle + Vector3.Scale(d * R(0.45f, 0.58f) + Vector3.up * Mathf.Lerp(-0.2f, 0.6f, f), reach);
                Vector3 p1 = Vector3.Lerp(p0, p2, 0.5f) + Vector3.down * (shrub ? 0f : 0.06f * width) + Any() * (0.05f * width);
                float r0 = trunk * Mathf.Lerp(0.5f, 0.28f, f);
                if (lod < 2) { Trunk(p0, p1, r0, r0 * 0.65f, bark); Trunk(p1, p2, r0 * 0.65f, r0 * 0.2f, bark); }
                for (int k = 0; k < 2; k++)
                {
                    Vector3 q = p1 + Vector3.Scale((d + Any() * 0.9f).normalized, reach) * 0.38f;
                    Vector3 e = q - middle; e = new Vector3(e.x / reach.x, e.y / reach.y, e.z / reach.z);
                    q = middle + Vector3.Scale(e * Mathf.Min(1f, 0.62f / Mathf.Max(e.magnitude, 0.01f)), reach);      // stay inside the leaves
                    if (lod == 0) Trunk(p1, q, r0 * 0.4f, r0 * 0.12f, bark);
                }
            }
            int skip = lod == 0 ? 1 : lod == 1 ? 4 : 15;
            float grow = lod == 0 ? 1f : lod == 1 ? 1.65f : 2.7f;
            for (int c = 0; c < clusters; c++)
            {
                float cy = 1f - 2f * (c + 0.5f) / clusters, cr = Mathf.Sqrt(1f - cy * cy), an = c * 2.39996f;
                Vector3 d = new Vector3(Mathf.Cos(an) * cr, cy, Mathf.Sin(an) * cr);
                float lump = 0.86f + 0.16f * Mathf.Sin(d.x * 5f + kind) * Mathf.Sin(d.z * 5f + 1f + kind * 2f) + R(-0.05f, 0.05f);   // uneven outline
                float deep = c % 4 == 3 ? R(0.35f, 0.6f) : R(0.72f, 0.92f);
                Vector3 p = middle + Vector3.Scale(d, reach) * (deep * lump);
                for (int k = 0; k < cards; k++)
                {
                    Vector3 any = Any(), spot = p + Any() * (size * 0.35f);
                    float s = size * R(0.8f, 1.2f) * grow;
                    if ((c * cards + k) % skip != 0) continue;
                    Vector3 along = (d * 0.75f + any * 0.8f + Vector3.up * (leaf == Slice.Birch ? -0.45f : 0.1f)).normalized;
                    Card(spot - along * (s * 0.35f), along, Vector3.Cross(along, any + d * 0.3f + Vector3.one * 0.01f).normalized, s, s, leaf, 1f);
                }
            }
        }

        void Conifer(float height, float width, int whorls, int around, float bare, float trunk, Slice leaf)
        {
            middle = new Vector3(0, height * 0.5f, 0); reach = new Vector3(width, height * 0.6f, width);
            bool pine = leaf == Slice.Pine;
            float bottom = height * bare;
            if (lod == 3)
            {
                Cone(bottom, Mathf.Lerp(bottom, height, 0.65f), width * 0.85f); Cone(Mathf.Lerp(bottom, height, 0.35f), height, width * 0.6f);
                return;
            }
            Trunk(Vector3.zero, Vector3.up * height * 0.35f, trunk * 1.2f, trunk * 0.8f, Slice.PineBark, true);
            Trunk(Vector3.up * height * 0.35f, Vector3.up * height * 0.97f, trunk * 0.8f, 0.02f, Slice.PineBark);
            int every = lod == 2 ? 2 : 1;
            for (int w = 0; w < whorls; w++)
            {
                float f = w / (float)whorls, yy = Mathf.Lerp(bottom, height * 0.98f, f);
                float len = pine ? width * Mathf.Sqrt(Mathf.Clamp01(1.05f - f)) * R(0.75f, 1.05f) : width * (1.04f - f) * R(0.88f, 1.08f);
                len = Mathf.Max(len, 0.5f);
                int n = lod == 2 ? Mathf.Max(3, around - 2) : around;
                for (int i = 0; i < n; i++)
                {
                    float an = (i + 0.5f * (w % 2)) * Mathf.PI * 2f / n + R(-0.25f, 0.25f) + w * 0.7f, l = len * R(0.8f, 1.1f), drop = pine ? R(-0.1f, 0.35f) : R(-0.42f, -0.18f);
                    float rise = R(-0.2f, 0.2f);
                    if (w % every != 0) continue;
                    Vector3 d = new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)), side = new Vector3(-d.z, 0, d.x);
                    Vector3 along = (d + Vector3.up * drop).normalized, root = new Vector3(0, yy + rise, 0);
                    float wide = pine ? Mathf.Max(l * 0.85f, 1.3f) : Mathf.Max(l * 0.78f, 0.6f);
                    if (lod > 0) wide *= lod == 2 ? 1.75f : 1.2f;
                    if (lod == 0 && pine) Trunk(root, root + along * l * 0.6f, 0.07f, 0.03f, Slice.PineBark);
                    Vector3 start = root + along * (pine ? l * 0.15f : 0f), up = Vector3.Cross(side, along);
                    // Two cards make a shallow roof shape
                    Card(start, along, (side + up * 0.35f).normalized, l, wide, leaf, 1f);
                    if (lod < 2) Card(start, (along + Vector3.down * 0.12f).normalized, (side * 0.35f - up).normalized, l * 0.95f, wide * 0.77f, leaf, 1f);
                    else if (i % 2 == 0) Card(start, along, up, l, wide * 0.8f, leaf, 1f);
                    if (pine && lod < 2)
                    {
                        Vector3 tip = root + along * l * 0.62f;
                        Card(tip, (along + Vector3.up * 0.9f).normalized, side, l * 0.55f, wide * 0.7f, leaf, 1f);
                        if (lod == 0) Card(tip, (along * 0.3f + Vector3.up).normalized, d, l * 0.5f, wide * 0.6f, leaf, 1f);
                    }
                }
            }
            for (int i = 0; i < 3; i++)                  // the top
            {
                float an = i * 2.1f;
                Card(new Vector3(0, height * 0.9f, 0), Vector3.up, new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)), height * 0.115f, pine ? 1.6f : 0.8f, leaf, 1f);
            }
        }

        void Palm()
        {
            Vector3 top = new Vector3(1.2f, 10.6f, 0.4f);
            middle = top + Vector3.down * 1.5f; reach = new Vector3(4.2f, 2.6f, 4.2f);
            if (lod < 3)
            {
                int parts = lod == 0 ? 5 : 2;
                Vector3 At(float f) => new Vector3(top.x * f * f, top.y * f, top.z * f * f);
                for (int i = 0; i < parts; i++)
                {
                    float f0 = i / (float)parts, f1 = (i + 1f) / parts;
                    Trunk(At(f0), At(f1), Mathf.Lerp(0.30f, 0.17f, f0), Mathf.Lerp(0.30f, 0.17f, f1), Slice.PalmBark, i == 0);
                }
            }
            int fronds = lod == 0 ? 26 : lod == 1 ? 18 : lod == 2 ? 11 : 4, steps = lod == 0 ? 6 : lod == 1 ? 4 : lod == 2 ? 2 : 1;
            for (int i = 0; i < fronds; i++)
            {
                float f = (i + 0.5f) / fronds, a = i * 2.39996f + R(-0.2f, 0.2f);
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), side = new Vector3(-d.z, 0, d.x);
                // Young leaves stand up in the middle, old ones hang
                float start = Mathf.Lerp(75f, -12f, f) * Mathf.Deg2Rad, bend = Mathf.Lerp(80f, 70f, f) * Mathf.Deg2Rad, len = R(3.6f, 4.4f), half = lod == 3 ? 1.4f : lod == 2 ? 0.95f : 0.8f;
                Vector3 p = top;
                for (int k = 0; k < steps; k++)
                {
                    float f0 = k / (float)steps, f1 = (k + 1f) / steps, an = start - bend * (f0 + f1) * 0.5f;
                    Vector3 dir = d * Mathf.Cos(an) + Vector3.up * Mathf.Sin(an), up = Vector3.Cross(dir, side); if (up.y < 0) up = -up;
                    Vector3 q = p + dir * (len / steps);
                    if (lod == 0)
                    {
                        // Leaflets hang a little on both sides
                        Quad(p, q, side * half - up * half * 0.35f, 0.5f, 1f, f0, f1, up + side * 0.3f, Slice.Palm);
                        Quad(p, q, -side * half - up * half * 0.35f, 0.5f, 0f, f0, f1, up - side * 0.3f, Slice.Palm);
                    }
                    else Quad(p - side * half, q - side * half, side * half * 2f, 0f, 1f, f0, f1, up, Slice.Palm);
                    p = q;
                }
            }
        }

        void Cactus()
        {
            middle = Vector3.up * 2f; reach = new Vector3(1.5f, 3f, 1.5f);
            void Arm(Vector3 a, Vector3 b, float ra, float rb) => Trunk(a, b, ra, rb, Slice.Cactus, false, 0);
            Arm(Vector3.zero, Vector3.up * 4.2f, 0.33f, 0.31f); Arm(Vector3.up * 4.2f, Vector3.up * 4.55f, 0.31f, 0.1f);
            if (lod > 1) return;
            Arm(new Vector3(0, 1.8f, 0), new Vector3(1.0f, 2.0f, 0), 0.2f, 0.22f);
            Arm(new Vector3(1.0f, 1.9f, 0), new Vector3(1.0f, 3.5f, 0), 0.22f, 0.18f);
            Arm(new Vector3(0, 2.4f, 0), new Vector3(-0.9f, 2.6f, 0.1f), 0.18f, 0.2f);
            Arm(new Vector3(-0.9f, 2.5f, 0.1f), new Vector3(-0.9f, 3.8f, 0.1f), 0.2f, 0.17f);
        }

        void Add(Vector3 p, Vector3 n, int part, float shade, float u, float w, float slice, float flutter) =>
            v.Add(new Vert { pos = new Vector4(p.x, p.y, p.z, shade), normal = new Vector4(n.x, n.y, n.z, kind * 2 + part), uv = new Vector4(u, w, slice, flutter) });

        // Leaves are lit as part of a round crown, and darker deep inside it.
        void Leaf(Vector3 p, Vector3 n, float u, float w, Slice s, float flutter)
        {
            Vector3 q = p - middle; q = new Vector3(q.x / reach.x, q.y / reach.y, q.z / reach.z);
            float depth = Mathf.Clamp01(q.magnitude);
            float shade = Mathf.Lerp(0.5f, 1.05f, depth * depth) * Mathf.Lerp(0.82f, 1.06f, Mathf.Clamp01(q.y * 0.5f + 0.5f));
            Vector3 crown = new Vector3(q.x / reach.x, q.y / reach.y, q.z / reach.z).normalized;
            Add(p, (crown + n * 0.35f + Vector3.up * 0.2f).normalized, 0, shade, u, w, (float)s, flutter);
        }

        void Card(Vector3 root, Vector3 along, Vector3 side, float length, float width, Slice s, float flutter)
        {
            Vector3 x = side * (width * 0.5f), t = root + along * length, n = Vector3.Cross(side, along);
            if (Vector3.Dot(n, root - middle + Vector3.up) < 0f) n = -n;
            Leaf(root - x, n, 0, 0.005f, s, 0.15f); Leaf(t - x, n, 0, 0.995f, s, flutter); Leaf(root + x, n, 1, 0.005f, s, 0.15f);
            Leaf(root + x, n, 1, 0.005f, s, 0.15f); Leaf(t - x, n, 0, 0.995f, s, flutter); Leaf(t + x, n, 1, 0.995f, s, flutter);
        }

        void Quad(Vector3 a, Vector3 b, Vector3 off, float u0, float u1, float v0, float v1, Vector3 n, Slice s)
        {
            v0 = Mathf.Lerp(0.01f, 0.99f, v0); v1 = Mathf.Lerp(0.01f, 0.99f, v1); n.Normalize();
            Leaf(a, n, u0, v0, s, v0); Leaf(b, n, u0, v1, s, v1); Leaf(a + off, n, u1, v0, s, v0);
            Leaf(a + off, n, u1, v0, s, v0); Leaf(b, n, u0, v1, s, v1); Leaf(b + off, n, u1, v1, s, v1);
        }

        void Trunk(Vector3 a, Vector3 b, float ra, float rb, Slice bark, bool roots = false, int part = 1)
        {
            int n = lod == 0 ? (ra > 0.12f ? 9 : ra > 0.05f ? 5 : 3) : lod == 1 ? (ra > 0.12f ? 5 : 3) : 3;
            Vector3 axis = b - a; float len = axis.magnitude;
            if (len < 1e-3f) return;
            axis /= len;
            Vector3 s = Vector3.Cross(axis, Mathf.Abs(axis.x) < 0.9f ? Vector3.right : Vector3.forward).normalized, t = Vector3.Cross(axis, s);
            float wraps = Mathf.Max(1f, Mathf.Round(ra * 4f)), v0 = a.y / 1.6f, v1 = v0 + len / 1.6f;
            void Ring(Vector3 c0, Vector3 c1, float r0, float r1, float w0, float w1, float shade0, float shade1, bool flare)
            {
                for (int i = 0; i < n; i++)
                {
                    float u0 = i * Mathf.PI * 2 / n, u1 = (i + 1) * Mathf.PI * 2 / n;
                    Vector3 n0 = s * Mathf.Cos(u0) + t * Mathf.Sin(u0), n1 = s * Mathf.Cos(u1) + t * Mathf.Sin(u1);
                    float f0 = flare ? r0 * (1f + 0.3f * Mathf.Cos(u0 * 4f)) : r0, f1 = flare ? r0 * (1f + 0.3f * Mathf.Cos(u1 * 4f)) : r0;
                    Vector3 p0 = c0 + n0 * f0, p1 = c0 + n1 * f1, p2 = c1 + n0 * r1, p3 = c1 + n1 * r1;
                    float x0 = wraps * i / n, x1 = wraps * (i + 1) / n, k = (float)bark;
                    Add(p0, n0, part, shade0, x0, w0, k, 0); Add(p2, n0, part, shade1, x0, w1, k, 0); Add(p1, n1, part, shade0, x1, w0, k, 0);
                    Add(p1, n1, part, shade0, x1, w0, k, 0); Add(p2, n0, part, shade1, x0, w1, k, 0); Add(p3, n1, part, shade1, x1, w1, k, 0);
                }
            }
            if (roots && lod == 0)                       // wider at the ground
            {
                float up = Mathf.Min(0.9f, len * 0.4f), f = up / len, r = Mathf.Lerp(ra, rb, f), w = Mathf.Lerp(v0, v1, f);
                Vector3 m = a + axis * up;
                Ring(a, m, ra * 1.55f, r, v0, w, 0.6f, 0.95f, true);
                Ring(m, b, r, rb, w, v1, 0.95f, 0.85f, false);
            }
            else Ring(a, b, ra, rb, v0, v1, roots ? 0.7f : 0.85f, 0.75f, false);
        }

        // Far shapes, without pictures
        void Cone(float y0, float y1, float r)
        {
            for (int i = 0; i < 4; i++)
            {
                float a0 = i * Mathf.PI * 0.5f, a1 = a0 + Mathf.PI * 0.5f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Add(d0 * r + Vector3.up * y0, (d0 + Vector3.up * 0.5f).normalized, 0, 0.6f, 0, 0, -1, 0);
                Add(Vector3.up * y1, Vector3.up, 0, 0.95f, 0, 0, -1, 0);
                Add(d1 * r + Vector3.up * y0, (d1 + Vector3.up * 0.5f).normalized, 0, 0.6f, 0, 0, -1, 0);
            }
        }

        static readonly Vector3[] Octa = { Vector3.up, Vector3.down, Vector3.right, Vector3.forward, Vector3.left, Vector3.back };

        void Blob(Vector3 c, Vector3 size)
        {
            void Ball(Vector3 d) => Add(c + Vector3.Scale(d, size), d, 0, 0.74f + 0.2f * d.y, 0, 0, -1, 0);
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = Octa[2 + i], b = Octa[2 + (i + 1) % 4];
                Ball(a); Ball(Octa[0]); Ball(b);
                Ball(b); Ball(Octa[1]); Ball(a);
            }
        }
    }
}
