using System.Collections.Generic;
using UnityEngine;

// Rock shapes made in code: four with edges, four made round by water. Size about 1. Four detail levels, all from the same shape.
public static class RockMeshes
{
    public const int Shapes = 8, Lods = 4;
    public struct Vert { public Vector3 pos, normal; }

    public static Vert[] Build(int lod, out int perRock)
    {
        Sphere(Lods - 1 - lod, out var dirs, out var tris);
        perRock = tris.Count;
        var result = new Vert[perRock * Shapes];
        for (int s = 0; s < Shapes; s++)
        {
            var shape = new Shape(s);
            var verts = new Vert[dirs.Count];
            for (int i = 0; i < verts.Length; i++) verts[i] = new Vert { pos = shape.At(dirs[i]), normal = shape.Normal(dirs[i]) };
            for (int i = 0; i < perRock; i++) result[s * perRock + i] = verts[tris[i]];
        }
        return result;
    }

    class Shape
    {
        readonly Vector3[] planes;
        readonly float[] far;
        readonly Vector3 stretch;
        readonly float soft, bumps;
        readonly int seed;

        public Shape(int s)
        {
            seed = s * 131 + 7;
            var rng = new System.Random(seed);
            float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
            bool round = s >= 4;
            int n = round ? 9 : 13;
            planes = new Vector3[n];
            far = new float[n];
            for (int i = 0; i < n; i++)
            {
                // Directions spread over the ball, a little moved
                float y = 1f - (i + 0.5f) * 2f / n, a = i * 2.39996f + R(-0.4f, 0.4f), r = Mathf.Sqrt(1f - y * y);
                planes[i] = new Vector3(Mathf.Cos(a) * r + R(-0.2f, 0.2f), y + R(-0.2f, 0.2f), Mathf.Sin(a) * r + R(-0.2f, 0.2f)).normalized;
                far[i] = round ? R(0.80f, 0.95f) : R(0.58f, 0.90f);
            }
            soft = round ? 6f : 18f;                  // how sharp the edges are
            bumps = round ? 0.035f : 0.05f;
            stretch = new Vector3(R(0.95f, 1.1f), round ? R(0.58f, 0.78f) : R(0.62f, 0.90f), R(0.72f, 0.95f)) * 0.56f;
        }

        public Vector3 At(Vector3 d)
        {
            float sum = 0f;
            for (int i = 0; i < planes.Length; i++)
            {
                float k = Vector3.Dot(d, planes[i]);
                if (k > 0.02f) sum += Mathf.Pow(k / far[i], soft);
            }
            float r = Mathf.Pow(sum + 1f, -1f / soft);      // the 1 = a ball around all of it
            r *= 1f + bumps * (Noise(d * 2.6f) + 0.5f * Noise(d * 6.1f));
            return Vector3.Scale(d * r, stretch);
        }

        public Vector3 Normal(Vector3 d)
        {
            Vector3 a = Vector3.Cross(d, Mathf.Abs(d.y) < 0.9f ? Vector3.up : Vector3.right).normalized, b = Vector3.Cross(d, a);
            const float e = 0.07f;
            Vector3 n = Vector3.Cross(At((d + b * e).normalized) - At((d - b * e).normalized), At((d + a * e).normalized) - At((d - a * e).normalized));
            return (Vector3.Dot(n, d) < 0f ? -n : n).normalized;
        }

        float Hash(int x, int y, int z)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683 + seed * 2147483);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFu) / 32767.5f - 1f;
        }

        float Noise(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy); fz = fz * fz * (3f - 2f * fz);
            float At(int i, int j, int k) => Hash(x + i, y + j, z + k);
            return Mathf.Lerp(
                Mathf.Lerp(Mathf.Lerp(At(0, 0, 0), At(1, 0, 0), fx), Mathf.Lerp(At(0, 1, 0), At(1, 1, 0), fx), fy),
                Mathf.Lerp(Mathf.Lerp(At(0, 0, 1), At(1, 0, 1), fx), Mathf.Lerp(At(0, 1, 1), At(1, 1, 1), fx), fy), fz);
        }
    }

    // A ball of triangles: 20 faces, cut into four each time.
    static void Sphere(int cuts, out List<Vector3> v, out List<int> t)
    {
        float g = (1f + Mathf.Sqrt(5f)) / 2f;
        v = new List<Vector3>
        {
            new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
            new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
            new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1)
        };
        for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
        t = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
        };
        for (int c = 0; c < cuts; c++)
        {
            var middle = new Dictionary<long, int>();
            var verts = v;
            int Half(int a, int b)
            {
                long key = a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
                if (middle.TryGetValue(key, out int i)) return i;
                verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                return middle[key] = verts.Count - 1;
            }
            var next = new List<int>(t.Count * 4);
            for (int i = 0; i < t.Count; i += 3)
            {
                int a = t[i], b = t[i + 1], d = t[i + 2], ab = Half(a, b), bd = Half(b, d), da = Half(d, a);
                next.AddRange(new[] { a, ab, da, b, bd, ab, d, da, bd, ab, bd, da });
            }
            t = next;
        }
        // Unity draws clockwise triangles
        for (int i = 0; i < t.Count; i += 3)
        {
            Vector3 n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
            if (Vector3.Dot(n, v[t[i]]) < 0f) { int x = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = x; }
        }
    }
}
