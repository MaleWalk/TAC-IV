using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Builds detailed shapes in code. Closed shapes face outward by themselves,
// and Finish makes curved surfaces smooth while real edges stay sharp.
public class MeshMaker
{
    readonly List<Vector3> v = new List<Vector3>();          // three corners per triangle
    readonly List<int> part = new List<int>(), group = new List<int>();
    int shapeNumber;

    void Tri(int p, Vector3 a, Vector3 b, Vector3 c)
    {
        if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-16f) return;
        v.Add(a); v.Add(b); v.Add(c);
        part.Add(p); group.Add(shapeNumber);
    }

    void Quad(int p, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(p, a, b, c); Tri(p, a, c, d); }

    int Begin() { shapeNumber++; return v.Count; }

    // Flat piece that can be seen from both sides
    public void Sheet(int p, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Begin(); Quad(p, a, b, c, d); Begin(); Quad(p, d, c, b, a); }

    // Turns a shape right side out
    void End(int from)
    {
        if (v.Count == from) return;
        Vector3 mid = Vector3.zero;
        for (int i = from; i < v.Count; i++) mid += v[i];
        mid /= v.Count - from;
        double volume = 0;
        for (int i = from; i < v.Count; i += 3) volume += Vector3.Dot(v[i] - mid, Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]));
        if (volume >= 0) return;
        for (int i = from; i < v.Count; i += 3) (v[i + 1], v[i + 2]) = (v[i + 2], v[i + 1]);
    }

    // Draws the same things again on the other side (x turned round)
    public void Mirror(Action draw)
    {
        int from = v.Count;
        draw();
        int to = v.Count;
        var other = new Dictionary<int, int>();
        for (int i = from; i < to; i += 3)
        {
            int g = group[i / 3];
            if (!other.TryGetValue(g, out int n)) other[g] = n = ++shapeNumber;
            v.Add(Flip(v[i])); v.Add(Flip(v[i + 2])); v.Add(Flip(v[i + 1]));
            part.Add(part[i / 3]); group.Add(n);
        }
        static Vector3 Flip(Vector3 p) => new Vector3(-p.x, p.y, p.z);
    }

    // Skin over rings that all have the same number of corners
    public void Loft(int p, IList<Vector3[]> rings, bool caps = true, Func<int, int, int> partAt = null)
    {
        int from = Begin(), n = rings[0].Length;
        for (int i = 0; i < rings.Count - 1; i++)
            for (int j = 0; j < n; j++)
            {
                int k = (j + 1) % n;
                Quad(partAt != null ? partAt(i, j) : p, rings[i][j], rings[i][k], rings[i + 1][k], rings[i + 1][j]);
            }
        if (caps)
            for (int e = 0; e < 2; e++)
            {
                var r = rings[e * (rings.Count - 1)];
                Vector3 c = Vector3.zero;
                foreach (var q in r) c += q;
                c /= n;
                for (int j = 0; j < n; j++)
                    if (e == 0) Tri(p, r[(j + 1) % n], r[j], c); else Tri(p, r[j], r[(j + 1) % n], c);
            }
        End(from);
    }

    // Open surface through rows of points. part < 0 leaves a hole. Rows back to front and columns left to right face up.
    public void Grid(Vector3[,] q, Func<int, int, int> partAt, bool flip = false)
    {
        Begin();
        for (int i = 0; i < q.GetLength(0) - 1; i++)
            for (int j = 0; j < q.GetLength(1) - 1; j++)
            {
                int p = partAt(i, j);
                if (p < 0) continue;
                if (flip) Quad(p, q[i, j], q[i, j + 1], q[i + 1, j + 1], q[i + 1, j]); else Quad(p, q[i, j], q[i + 1, j], q[i + 1, j + 1], q[i, j + 1]);
            }
    }

    // Rounded rectangle
    public static Vector3[] Rect(Vector3 c, Vector3 right, Vector3 up, float hw, float hh, float r, int n = 1)
    {
        r = Mathf.Min(r, Mathf.Min(hw, hh) * 0.999f);
        var p = new Vector3[(n + 1) * 4];
        for (int q = 0; q < 4; q++)
            for (int i = 0; i <= n; i++)
            {
                float a = (q + i / (float)n) * Mathf.PI * 0.5f;
                float x = (q == 0 || q == 3 ? 1 : -1) * (hw - r) + Mathf.Cos(a) * r, y = (q < 2 ? 1 : -1) * (hh - r) + Mathf.Sin(a) * r;
                p[q * (n + 1) + i] = c + right * x + up * y;
            }
        return p;
    }

    // Oval; power 2 = ellipse, higher = squarer
    public static Vector3[] Oval(Vector3 c, Vector3 right, Vector3 up, float hw, float hh, int n = 20, float power = 2f)
    {
        var p = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2 / n, x = Mathf.Cos(a), y = Mathf.Sin(a);
            p[i] = c + right * (Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), 2f / power) * hw) + up * (Mathf.Sign(y) * Mathf.Pow(Mathf.Abs(y), 2f / power) * hh);
        }
        return p;
    }

    // Box with cut edges
    public void Box(int p, Vector3 c, Vector3 size, float cut = 0.015f) => Box(p, c, size, Quaternion.identity, cut);

    public void Box(int p, Vector3 c, Vector3 size, Quaternion turn, float cut = 0.015f)
    {
        Vector3 h = size * 0.5f;
        cut = Mathf.Min(cut, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.6f);
        Vector3 r = turn * Vector3.right, u = turn * Vector3.up, f = turn * Vector3.forward;
        Loft(p, new[]
        {
            Rect(c - f * h.z, r, u, h.x - cut, h.y - cut, cut), Rect(c - f * (h.z - cut), r, u, h.x, h.y, cut),
            Rect(c + f * (h.z - cut), r, u, h.x, h.y, cut), Rect(c + f * h.z, r, u, h.x - cut, h.y - cut, cut)
        });
    }

    // Block standing on y0 with its own bottom and top rectangles. b0/f0 = back and front at the bottom, b1/f1 at the top.
    public void Block(int p, float x, float y0, float hw0, float b0, float f0, float y1, float hw1, float b1, float f1, float round = 0.03f, int n = 2)
    {
        Vector3[] R(float y, float hw, float b, float f, float r) => Rect(new Vector3(x, y, (b + f) * 0.5f), Vector3.right, Vector3.forward, hw, (f - b) * 0.5f, r, n);
        float e = Mathf.Min(round * 0.6f, (y1 - y0) * 0.4f), t = 1f - e / (y1 - y0);
        Loft(p, new[]
        {
            R(y0, hw0, b0, f0, round),
            R(y1 - e, Mathf.Lerp(hw0, hw1, t), Mathf.Lerp(b0, b1, t), Mathf.Lerp(f0, f1, t), round),
            R(y1 - e * 0.3f, hw1 - e * 0.3f, b1 + e * 0.3f, f1 - e * 0.3f, round),
            R(y1, hw1 - e, b1 + e, f1 - e, round)
        });
    }

    // Spun shape. q = pairs: distance along the axis, radius
    public void Lathe(int p, Vector3 at, Vector3 axis, int n, params float[] q)
    {
        axis = axis.normalized;
        Vector3 r = Vector3.Cross(Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up, axis).normalized, u = Vector3.Cross(axis, r);
        var rings = new List<Vector3[]>();
        for (int i = 0; i < q.Length / 2; i++) rings.Add(Oval(at + axis * q[i * 2], r, u, q[i * 2 + 1], q[i * 2 + 1], n));
        Loft(p, rings, false);
    }

    public void Rod(int p, Vector3 a, Vector3 b, float r0, float r1 = -1f, int n = 12)
    {
        if (r1 < 0) r1 = r0;
        Lathe(p, a, b - a, n, 0, 0, 0, r0, (b - a).magnitude, r1, (b - a).magnitude, 0);
    }

    // Bent bar through some points
    public void Bar(int p, float r, int n, params Vector3[] q)
    {
        for (int i = 0; i < q.Length - 1; i++)
        {
            Vector3 d = (q[i + 1] - q[i]).normalized * (r * 0.5f);
            Rod(p, q[i] - (i > 0 ? d : Vector3.zero), q[i + 1] + (i < q.Length - 2 ? d : Vector3.zero), r, r, n);
        }
    }

    public void Ball(int p, Vector3 c, Vector3 half, int n = 16)
    {
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= n / 2; i++)
        {
            float a = i * Mathf.PI * 2 / n;
            rings.Add(Oval(c + Vector3.up * (-Mathf.Cos(a) * half.y), Vector3.right, Vector3.forward, Mathf.Sin(a) * half.x, Mathf.Sin(a) * half.z, n));
        }
        Loft(p, rings, false);
    }

    // Flat outline pushed along a direction
    public void Extrude(int p, Vector3 along, params Vector3[] o)
    {
        int from = Begin(), n = o.Length;
        Vector3 normal = Vector3.zero;
        for (int i = 0; i < n; i++) normal += Vector3.Cross(o[i], o[(i + 1) % n]);
        var left = new List<int>();
        for (int i = 0; i < n; i++) left.Add(i);
        bool turned = Vector3.Dot(normal, along) < 0f;
        // Cut off one ear at a time
        int tries = 0;
        while (left.Count > 2 && tries < left.Count)
        {
            int m = left.Count, i0 = left[tries % m], i1 = left[(tries + 1) % m], i2 = left[(tries + 2) % m];
            Vector3 a = o[i0], b = o[i1], c = o[i2];
            bool ear = Vector3.Dot(Vector3.Cross(b - a, c - a), normal) > 0f;
            for (int k = 0; ear && k < m; k++)
            {
                int q = left[k];
                if (q == i0 || q == i1 || q == i2) continue;
                Vector3 w = o[q];
                if (Vector3.Dot(Vector3.Cross(b - a, w - a), normal) >= 0f && Vector3.Dot(Vector3.Cross(c - b, w - b), normal) >= 0f && Vector3.Dot(Vector3.Cross(a - c, w - c), normal) >= 0f) ear = false;
            }
            if (!ear) { tries++; continue; }
            if (turned) { Tri(p, a, b, c); Tri(p, a + along, c + along, b + along); }
            else { Tri(p, c, b, a); Tri(p, a + along, b + along, c + along); }
            left.RemoveAt((tries + 1) % m);
            tries = 0;
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            if (turned) Quad(p, o[i], o[i] + along, o[j] + along, o[j]); else Quad(p, o[j], o[j] + along, o[i] + along, o[i]);
        }
        End(from);
    }

    // Shape drawn from the side: pairs of z and y, from x0 to x1
    public void Side(int p, float x0, float x1, params float[] q)
    {
        var o = new Vector3[q.Length / 2];
        for (int i = 0; i < o.Length; i++) o[i] = new Vector3(x0, q[i * 2 + 1], q[i * 2]);
        Extrude(p, Vector3.right * (x1 - x0), o);
    }

    // Shape drawn from above: pairs of x and z, from y0 to y1
    public void Plan(int p, float y0, float y1, params float[] q)
    {
        var o = new Vector3[q.Length / 2];
        for (int i = 0; i < o.Length; i++) o[i] = new Vector3(q[i * 2], y0, q[i * 2 + 1]);
        Extrude(p, Vector3.up * (y1 - y0), o);
    }

    // Thin plate on a face. a-b = bottom edge, d-c = top edge; u, v = which part of the face.
    public void Pane(int p, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float u1, float v0, float v1, float thick)
    {
        Vector3 At(float u, float w) => Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(d, c, u), w);
        Vector3 n = Vector3.Cross(At(u1, v0) - At(u0, v0), At(u0, v1) - At(u0, v0)).normalized * thick;
        Extrude(p, n * 2f, At(u0, v0) - n, At(u1, v0) - n, At(u1, v1) - n, At(u0, v1) - n);
    }

    // Like Pane, but only the outside, so you can look out from inside
    public void Window(int p, Vector3 inside, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u0, float u1, float v0, float v1, float lift)
    {
        Vector3 At(float u, float w) => Vector3.Lerp(Vector3.Lerp(a, b, u), Vector3.Lerp(d, c, u), w);
        Vector3 e = At(u0, v0), f = At(u1, v0), g = At(u1, v1), h = At(u0, v1), n = Vector3.Cross(f - e, h - e).normalized;
        Begin();
        if (Vector3.Dot(n, e - inside) < 0f) { n = -n; (f, h) = (h, f); }
        n *= lift;
        Quad(p, e + n, f + n, g + n, h + n);
    }

    // Wing or fin. Front and back edges at the root and tip, thickness along `up`.
    public void Wing(int p, Vector3 rootFront, Vector3 rootBack, Vector3 tipFront, Vector3 tipBack, float thick0, float thick1, Vector3 up, Func<int, int, int> partAt = null)
    {
        float[] at = { 0f, 0.015f, 0.06f, 0.18f, 0.40f, 0.70f, 1f }, t = { 0f, 0.30f, 0.58f, 0.88f, 1f, 0.62f, 0.06f };
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= 6; i++)
        {
            float k = i / 6f, th = Mathf.Lerp(thick0, thick1, k) * 0.5f;
            Vector3 f = Vector3.Lerp(rootFront, tipFront, k), b = Vector3.Lerp(rootBack, tipBack, k);
            var r = new Vector3[12];
            for (int j = 0; j < 7; j++)
            {
                r[j] = Vector3.Lerp(f, b, at[j]) + up * (t[j] * th);
                if (j > 0 && j < 6) r[12 - j] = Vector3.Lerp(f, b, at[j]) - up * (t[j] * th);
            }
            rings.Add(r);
        }
        Loft(p, rings, true, partAt);
    }

    // Handrail: posts with two lines
    public void Rail(int p, float height, float step, float r, params Vector3[] q)
    {
        for (int i = 0; i < q.Length - 1; i++)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(q[i], q[i + 1]) / step));
            for (int k = i == 0 ? 0 : 1; k <= n; k++)
            {
                Vector3 b = Vector3.Lerp(q[i], q[i + 1], k / (float)n);
                Rod(p, b, b + Vector3.up * height, r, r, 4);
            }
            foreach (float h in new[] { 0.5f, 1f }) Rod(p, q[i] + Vector3.up * (height * h), q[i + 1] + Vector3.up * (height * h), r * 0.8f, r * 0.8f, 4);
        }
    }

    // Smooth line through pairs of position and value
    public static float Curve(float z, params float[] t)
    {
        int n = t.Length / 2;
        if (z <= t[0]) return t[1];
        if (z >= t[n * 2 - 2]) return t[n * 2 - 1];
        int i = 0;
        while (t[i * 2 + 2] < z) i++;
        float S(int k) => (t[k * 2 + 1] - t[k * 2 - 1]) / (t[k * 2] - t[k * 2 - 2]);
        float Slope(int k)                                  // never overshoots
        {
            if (k == 0) return S(1);
            if (k == n - 1) return S(n - 1);
            float a = S(k), b = S(k + 1);
            return a * b <= 0f ? 0f : 2f * a * b / (a + b);
        }
        float h = t[i * 2 + 2] - t[i * 2], u = (z - t[i * 2]) / h, u2 = u * u, u3 = u2 * u;
        return (2 * u3 - 3 * u2 + 1) * t[i * 2 + 1] + (u3 - 2 * u2 + u) * h * Slope(i) + (3 * u2 - 2 * u3) * t[i * 2 + 3] + (u3 - u2) * h * Slope(i + 1);
    }

    // Edges sharper than `angle` degrees stay sharp
    public Mesh Finish(string name, int parts, float angle = 38f)
    {
        int tris = v.Count / 3;
        var face = new Vector3[tris];
        var at = new Dictionary<(Vector3Int, int), List<int>>();
        (Vector3Int, int) Key(int i) => (Vector3Int.RoundToInt(v[i] * 5000f), group[i / 3]);
        for (int t = 0; t < tris; t++)
        {
            face[t] = Vector3.Cross((v[t * 3 + 1] - v[t * 3]) * 1000f, (v[t * 3 + 2] - v[t * 3]) * 1000f);      // x1000: tiny pieces need a direction too
            for (int c = 0; c < 3; c++)
            {
                var k = Key(t * 3 + c);
                if (!at.TryGetValue(k, out var list)) at[k] = list = new List<int>(6);
                list.Add(t);
            }
        }
        float limit = Mathf.Cos(angle * Mathf.Deg2Rad);
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var index = new List<int>[parts];
        for (int i = 0; i < parts; i++) index[i] = new List<int>();
        var known = new Dictionary<(Vector3, Vector3Int), int>();
        for (int t = 0; t < tris; t++)
        {
            Vector3 own = face[t].normalized;
            for (int c = 0; c < 3; c++)
            {
                Vector3 n = Vector3.zero;
                foreach (int o in at[Key(t * 3 + c)]) if (Vector3.Dot(face[o].normalized, own) > limit) n += face[o];
                n = n.sqrMagnitude > 0f ? n.normalized : own;
                var k = (v[t * 3 + c], Vector3Int.RoundToInt(n * 200f));
                if (!known.TryGetValue(k, out int i))
                {
                    known[k] = i = verts.Count;
                    verts.Add(v[t * 3 + c]); normals.Add(n);
                }
                index[part[t]].Add(i);
            }
        }
        var mesh = new Mesh { name = name, indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.subMeshCount = parts;                          // after the index format, which clears it
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        for (int i = 0; i < parts; i++) mesh.SetTriangles(index[i], i);
        mesh.RecalculateBounds();
        return mesh;
    }
}
