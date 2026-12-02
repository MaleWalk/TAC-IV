using System.Collections.Generic;
using UnityEngine;

// Car, tank and ship shapes built in code.
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public partial class VehicleModels : MonoBehaviour
{
    public enum Shape { Truck, SportsCar, Wheel, PatrolBoat, Frigate, TruckMount, TruckGun, BoatMount, BoatGun, ShipMount, ShipGun, CloseMount, CloseGun, Tank, TankMount, TankGun, TruckAmmo, CloseBarrels, SportWheel, TankWheel, Sprocket }
    public Shape shape;
    public float wheelRadius = 0.42f;

    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<int>[] parts = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };   // paint, glass, dark, front lights, rear lights

    static readonly Dictionary<(Shape, float), Mesh> made = new Dictionary<(Shape, float), Mesh>();

    void Awake()
    {
        // Wheels of the same size share one shape
        if (!made.TryGetValue((shape, wheelRadius), out var mesh) || !mesh) made[(shape, wheelRadius)] = mesh = Build();
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    Mesh Build()
    {
        Mesh mesh;
        if (shape == Shape.SportsCar || shape == Shape.SportWheel)
        {
            if (shape == Shape.SportsCar) SportsCar(); else SportWheel();
            mesh = new Mesh { name = shape.ToString(), subMeshCount = shape == Shape.SportsCar ? 5 : 3 };
            mesh.SetVertices(verts);
            for (int i = 0; i < mesh.subMeshCount; i++) mesh.SetTriangles(parts[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
        var m = new MeshMaker();
        switch (shape)
        {
            case Shape.Truck: Truck(m); break;
            case Shape.Tank: Tank(m); break;
            case Shape.TankMount: TankMount(m); break;
            case Shape.TankGun: TankGun(m); break;
            case Shape.TruckMount: TruckMount(m); break;
            case Shape.TruckGun: TruckGun(m); break;
            case Shape.TruckAmmo: TruckAmmo(m); break;
            case Shape.PatrolBoat: PatrolBoat(m); break;
            case Shape.BoatMount: BoatMount(m); break;
            case Shape.BoatGun: BoatGun(m); break;
            case Shape.Frigate: Frigate(m); break;
            case Shape.ShipMount: ShipMount(m); break;
            case Shape.ShipGun: ShipGun(m); break;
            case Shape.CloseMount: CloseMount(m); break;
            case Shape.CloseGun: CloseGun(m); break;
            case Shape.CloseBarrels: CloseBarrels(m); break;
            case Shape.Wheel: TruckWheel(m, wheelRadius); break;
            case Shape.TankWheel: TankWheel(m, wheelRadius); break;
            case Shape.Sprocket: Sprocket(m, wheelRadius); break;
        }
        mesh = m.Finish(shape.ToString(), 6);
        if (shape == Shape.Tank)                 // so the turret and tracks can be hit too
        {
            var b = mesh.bounds;
            b.Encapsulate(new Vector3(0, 1.35f, 0));
            b.Encapsulate(new Vector3(0, -1f, 0));
            mesh.bounds = b;
        }
        return mesh;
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
}
