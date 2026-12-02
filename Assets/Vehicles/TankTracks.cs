using System.Collections.Generic;
using UnityEngine;

// Moving tracks and road wheels of a tank.
public class TankTracks : MonoBehaviour
{
    public Material rubber, metal;
    public float x = 1.45f, halfWidth = 0.30f;
    const int RoadWheels = 7;
    const float WheelSize = 0.33f, EndSize = 0.30f, LinkLength = 0.16f, Thick = 0.05f;
    const float FrontZ = 3.05f, BackZ = -3.05f, EndY = -0.32f;

    Car car;
    readonly Mesh[] mesh = new Mesh[2];
    readonly Transform[] wheels = new Transform[RoadWheels * 2], ends = new Transform[4];
    readonly float[] phase = new float[2], turned = new float[2];
    readonly List<Vector2> path = new List<Vector2>();          // z, y: outside of the wheels
    readonly List<float> along = new List<float>();
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<int> tris = new List<int>();

    void Awake()
    {
        car = GetComponent<Car>();
        for (int s = 0; s < 2; s++)
        {
            mesh[s] = new Mesh { name = "Track" };
            mesh[s].MarkDynamic();
            var g = new GameObject("Track", typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(transform, false);
            g.GetComponent<MeshFilter>().sharedMesh = mesh[s];
            g.GetComponent<MeshRenderer>().sharedMaterial = rubber;
            for (int i = 0; i < RoadWheels; i++) wheels[s * RoadWheels + i] = Wheel(WheelSize - 0.03f);
            for (int i = 0; i < 2; i++) ends[s * 2 + i] = Wheel(EndSize - 0.03f, i == 0 ? VehicleModels.Shape.TankWheel : VehicleModels.Shape.Sprocket);
        }
    }

    void OnDestroy() { foreach (var m in mesh) if (m) Destroy(m); }

    Transform Wheel(float radius, VehicleModels.Shape shape = VehicleModels.Shape.TankWheel)
    {
        var g = new GameObject("Road wheel", typeof(MeshFilter), typeof(MeshRenderer));
        g.SetActive(false);                             // so the shape is set before it is built
        g.transform.SetParent(transform, false);
        g.GetComponent<MeshRenderer>().sharedMaterials = new[] { metal, metal, rubber };
        var m = g.AddComponent<VehicleModels>();
        m.shape = shape;
        m.wheelRadius = radius;
        g.SetActive(true);
        return g.transform;
    }

    void LateUpdate() => Pose(Time.deltaTime);

    public void Pose(float dt)
    {
        for (int s = 0; s < 2; s++)
        {
            float side = s == 0 ? -x : x;
            float go = car.TrackSpeed(side) * dt;
            phase[s] = Mathf.Repeat(phase[s] + go, LinkLength * 2f);
            turned[s] = Mathf.Repeat(turned[s] + go / WheelSize * Mathf.Rad2Deg, 360f);

            // Road wheels follow the springs at both ends. The track's outside touches the ground.
            float lift = car.wheelRadius - WheelSize - Thick;
            float front = car.hubHeight - car.Hang(s) - lift, back = car.hubHeight - car.Hang(s + 2) - lift;
            path.Clear();
            for (int i = 0; i < RoadWheels; i++)
            {
                float z = Mathf.Lerp(-2.45f, 2.45f, i / (RoadWheels - 1f));
                float y = Mathf.LerpUnclamped(back, front, (z - car.axleRear) / (car.axleFront - car.axleRear));
                var w = wheels[s * RoadWheels + i];
                w.localPosition = new Vector3(side, y, z);
                w.localRotation = Quaternion.Euler(turned[s], 0, 0);
            }
            for (int i = 0; i < 2; i++)
            {
                ends[s * 2 + i].localPosition = new Vector3(side, EndY, i == 0 ? FrontZ : BackZ);
                ends[s * 2 + i].localRotation = Quaternion.Euler(turned[s] * 1.1f, 0, 0);
            }

            // Once round: along the bottom to the front, up round the front wheel, back along the top, down round the back wheel
            path.Add(new Vector2(-2.5f, back - WheelSize));
            path.Add(new Vector2(2.5f, front - WheelSize));
            for (int i = 0; i <= 6; i++) Round(FrontZ, Mathf.Lerp(-50f, 90f, i / 6f));
            for (int i = 0; i <= 6; i++) Round(BackZ, Mathf.Lerp(90f, 230f, i / 6f));
            path.Add(path[0]);
            BuildTrack(mesh[s], side, phase[s]);
        }
    }

    void Round(float z, float degrees)
    {
        float a = degrees * Mathf.Deg2Rad;
        path.Add(new Vector2(z + Mathf.Cos(a) * EndSize, EndY + Mathf.Sin(a) * EndSize));
    }

    void BuildTrack(Mesh m, float cx, float offset)
    {
        along.Clear();
        along.Add(0f);
        for (int i = 1; i < path.Count; i++) along.Add(along[i - 1] + Vector2.Distance(path[i - 1], path[i]));
        float total = along[along.Count - 1];
        int links = Mathf.Max(8, Mathf.RoundToInt(total / LinkLength / 2f) * 2);
        float pitch = total / links;
        verts.Clear();
        tris.Clear();
        // On the ground the track runs backward when the tank goes forward
        float start = -offset / LinkLength * pitch;
        for (int k = 0; k < links; k++)
        {
            float a = Mathf.Repeat(start + k * pitch, total);
            Vector2 p = Point(a), q = Point(Mathf.Repeat(a + pitch * 0.86f, total));
            Vector2 d = (q - p).normalized, n = new Vector2(d.y, -d.x);        // n points out of the loop
            Link(cx, p, q, n, k % 2 == 0 ? Thick - 0.018f : Thick - 0.026f);
        }
        m.Clear();
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
    }

    Vector2 Point(float s)
    {
        int i = 1;
        while (i < along.Count - 1 && along[i] < s) i++;
        return Vector2.Lerp(path[i - 1], path[i], Mathf.InverseLerp(along[i - 1], along[i], s));
    }

    void Link(float cx, Vector2 p, Vector2 q, Vector2 n, float t)
    {
        Vector2 po = p + n * t, qo = q + n * t, pi = p - n * 0.02f, qi = q - n * 0.02f;
        Vector3 V(float side, Vector2 v) => new Vector3(cx + side * halfWidth, v.y, v.x);
        Quad(V(-1, po), V(1, po), V(1, qo), V(-1, qo));        // outside
        Quad(V(-1, pi), V(-1, qi), V(1, qi), V(1, pi));        // inside
        Quad(V(-1, po), V(-1, qo), V(-1, qi), V(-1, pi));      // ends
        Quad(V(1, po), V(1, pi), V(1, qi), V(1, qo));
        // Rubber pads outside, and a guide tooth between the wheels inside
        Vector2 d = q - p, a = p + d * 0.2f + n * t, b = p + d * 0.8f + n * t, g0 = p + d * 0.25f - n * 0.02f, g1 = p + d * 0.75f - n * 0.02f, g = p + d * 0.5f - n * 0.085f;
        for (int k = 0; k < 2; k++)
        {
            float s0 = k == 0 ? -0.92f : 0.08f, s1 = s0 + 0.84f;
            Vector2 a1 = a + n * 0.018f, b1 = b + n * 0.018f;
            Quad(V(s0, a1), V(s1, a1), V(s1, b1), V(s0, b1));
            Quad(V(s0, a), V(s1, a), V(s1, a1), V(s0, a1));
            Quad(V(s0, b1), V(s1, b1), V(s1, b), V(s0, b));
        }
        Quad(V(-0.12f, g0), V(-0.06f, g), V(0.06f, g), V(0.12f, g0));
        Quad(V(-0.12f, g1), V(0.12f, g1), V(0.06f, g), V(-0.06f, g));
        Quad(V(-0.12f, g0), V(-0.12f, g1), V(-0.06f, g), V(-0.06f, g));
        Quad(V(0.12f, g0), V(0.06f, g), V(0.06f, g), V(0.12f, g1));
        Quad(V(-1, po), V(-1, pi), V(1, pi), V(1, po));
        Quad(V(-1, qo), V(1, qo), V(1, qi), V(-1, qi));
    }

    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int i = verts.Count;
        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
        tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
    }
}
