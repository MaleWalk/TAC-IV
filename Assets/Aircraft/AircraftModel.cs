using System.Collections.Generic;
using UnityEngine;

// Builds a simple jet shape in code. Replace with a real model later.
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class AircraftModel : MonoBehaviour
{
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<int>[] parts = { new List<int>(), new List<int>(), new List<int>() };   // body, glass, engine

    void Awake()
    {
        // Body: rings along the length (z, radius x, radius y, centre y)
        Loft(0, 10, new[]
        {
            new Vector4(7.6f, 0.02f, 0.02f, -0.1f), new Vector4(6.2f, 0.45f, 0.4f, -0.05f), new Vector4(4f, 0.8f, 0.75f, 0.05f),
            new Vector4(1.5f, 1.15f, 0.9f, 0f), new Vector4(-2f, 1.35f, 0.85f, 0f), new Vector4(-5.5f, 1.2f, 0.75f, 0f), new Vector4(-6.6f, 0.8f, 0.65f, 0f)
        });
        Loft(1, 8, new[]
        {
            new Vector4(5.4f, 0.05f, 0.05f, 0.5f), new Vector4(4.4f, 0.42f, 0.5f, 0.75f), new Vector4(3.2f, 0.45f, 0.55f, 0.8f), new Vector4(1.4f, 0.1f, 0.15f, 0.8f)
        });
        Loft(2, 10, new[] { new Vector4(-6.55f, 0.75f, 0.6f, 0f), new Vector4(-7.4f, 0.6f, 0.5f, 0f), new Vector4(-7.2f, 0.02f, 0.02f, 0f) });

        foreach (float s in new[] { -1f, 1f })
        {
            Fin(new Vector3(s * 0.9f, 0, 2.2f), new Vector3(s * 5.2f, 0, -2.4f), new Vector3(s * 5.2f, 0, -3.6f), new Vector3(s * 0.9f, 0, -3.8f), 0.12f, Vector3.up);
            Fin(new Vector3(s * 0.9f, 0, -4.4f), new Vector3(s * 3.1f, 0, -6.6f), new Vector3(s * 3.1f, 0, -7.3f), new Vector3(s * 0.9f, 0, -7.0f), 0.08f, Vector3.up);
            Fin(new Vector3(s * 0.85f, 0.5f, -3.6f), new Vector3(s * 1.5f, 2.9f, -5.8f), new Vector3(s * 1.5f, 2.9f, -6.7f), new Vector3(s * 0.85f, 0.5f, -6.2f), 0.08f, Vector3.right);
        }

        var mesh = new Mesh { name = "Simple Jet", subMeshCount = 3 };
        mesh.SetVertices(verts);
        for (int i = 0; i < 3; i++) mesh.SetTriangles(parts[i], i);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    void Quad(int part, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int i = verts.Count;
        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
        parts[part].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
    }

    void Loft(int part, int sides, Vector4[] rings)
    {
        int start = verts.Count;
        foreach (var r in rings)
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2 / sides;
                verts.Add(new Vector3(Mathf.Cos(a) * r.y, Mathf.Sin(a) * r.z + r.w, r.x));
            }
        for (int r = 0; r < rings.Length - 1; r++)
            for (int s = 0; s < sides; s++)
            {
                int s1 = (s + 1) % sides, a = start + r * sides + s, b = start + r * sides + s1, c = a + sides, d = b + sides;
                parts[part].AddRange(new[] { a, c, b, b, c, d });
            }
    }

    void Fin(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float thick, Vector3 up)
    {
        Vector3 t = up * thick, tip = up * (thick * 0.3f);
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (Vector3.Dot(n, up) < 0) { (b, d) = (d, b); }   // keep the outside facing out
        bool swapped = Vector3.Dot(n, up) < 0;
        Vector3 tb = swapped ? t : tip, td = swapped ? tip : t;
        Vector3 a1 = a + t, b1 = b + tb, c1 = c + tip, d1 = d + td, a0 = a - t, b0 = b - tb, c0 = c - tip, d0 = d - td;
        Quad(0, a1, b1, c1, d1);
        Quad(0, d0, c0, b0, a0);
        Quad(0, b1, a1, a0, b0);
        Quad(0, c1, b1, b0, c0);
        Quad(0, d1, c1, c0, d0);
        Quad(0, a1, d1, d0, a0);
    }
}
