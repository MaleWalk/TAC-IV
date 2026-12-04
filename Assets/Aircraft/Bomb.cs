using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

// Mk 82: a 227 kg bomb without guidance. It falls on its own, even after the player changes vehicle.
public class Bomb : MonoBehaviour
{
    const float Mass = 227f, Area = 0.0585f, Drag = 0.12f, BlastRadius = 30f, Damage = 3500f;
    public const float PushOff = 3f;                 // m/s, away from the aircraft

    Vehicle owner;
    float age;
    public Vector3 Velocity { get; private set; }
    public static Vector3 LastImpact { get; private set; }

    public void Release(Vehicle from, Vector3 velocity) { owner = from; Velocity = velocity; }

    const float Slow = 0.5f * Drag * Area / Mass;

    // Does this path meet a building, the ground or the water?
    static bool Meets(Vector3 from, Vector3 to, out Vector3 point)
    {
        var o = FloatingOrigin.Instance;
        float t = Ground.Meets(o.ToMap(from), o.ToMap(to), 6f, 0f, 1, 0f, CDLODTerrain.Instance.settings);
        if (Destruction.Hit(from, to, out point, out _, out _, out float k) && k < t) return true;
        point = from + (to - from) * Mathf.Min(t, 1f);
        return t <= 1f;
    }

    // Where a bomb let go now would land.
    public static bool Predict(Vector3 p, Vector3 v, out Vector3 point, out float seconds)
    {
        var o = FloatingOrigin.Instance;
        bool found = Ground.Lands(o.ToMap(p), (float3)v, Slow, 70f, CDLODTerrain.Instance.settings, out double3 at, out seconds) != 0;
        point = o.ToLocal(at);
        return found;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        age += dt;
        Vector3 from = transform.position, p, v;
        double3 at = (float3)from;
        float3 speed = Velocity;
        int steps = Mathf.CeilToInt(dt / 0.02f);
        for (int i = 0; i < steps; i++) Ground.Fall(ref at, ref speed, dt / steps, Slow, CDLODTerrain.Instance.settings.seaLevel);
        p = (float3)at; v = speed;
        if (Meets(from, p, out Vector3 hit))
        {
            LastImpact = hit;
            Guns.Instance.Explode(hit, BlastRadius, Damage, 1, owner);
            Destroy(gameObject);
            return;
        }
        transform.position = p;
        Velocity = v;
        // The fins turn the nose into the wind
        if (v.sqrMagnitude > 1f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(v, transform.up), 1f - Mathf.Exp(-dt * 1.5f));
        if (age > 120f) Destroy(gameObject);
    }

    static Mesh mesh;
    // Parts: green body, yellow ring, dark metal.
    public static Mesh Shape()
    {
        if (mesh) return mesh;
        var m = new MeshMaker();
        Vector3 nose = Vector3.forward * 1.1f, back = Vector3.back;
        m.Lathe(2, nose, back, 16, 0f, 0f, 0f, 0.022f, 0.03f, 0.034f, 0.10f, 0.040f, 0.10f, 0f);                                              // fuse
        m.Lathe(0, nose, back, 32, 0.09f, 0f, 0.09f, 0.050f, 0.18f, 0.077f, 0.30f, 0.102f, 0.44f, 0.121f, 0.60f, 0.133f, 0.78f, 0.1365f, 1.02f, 0.1365f,
            1.22f, 0.130f, 1.42f, 0.114f, 1.56f, 0.098f, 1.57f, 0.104f, 1.64f, 0.102f, 1.65f, 0.092f, 2.0f, 0.062f, 2.2f, 0.048f, 2.21f, 0.040f, 2.21f, 0f);
        m.Lathe(1, nose, back, 32, 0.34f, 0.100f, 0.34f, 0.1115f, 0.41f, 0.1205f, 0.41f, 0.100f);                                             // yellow ring
        for (int i = 0; i < 4; i++)
        {
            float a = (i + 0.5f) * Mathf.PI * 0.5f;
            Vector3 d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f), t = Vector3.Cross(d, Vector3.forward) * 0.004f;
            m.Extrude(0, t * 2f, d * 0.07f - t + Vector3.back * 0.60f, d * 0.19f - t + Vector3.back * 0.82f, d * 0.19f - t + Vector3.back * 1.11f, d * 0.04f - t + Vector3.back * 1.11f);
        }
        foreach (float z in new[] { 0.28f, -0.08f })                                                                                          // hooks
        {
            m.Box(2, new Vector3(0f, 0.142f, z), new Vector3(0.05f, 0.016f, 0.07f), 0.004f);
            m.Bar(2, 0.008f, 6, new Vector3(0f, 0.145f, z - 0.022f), new Vector3(0f, 0.180f, z - 0.016f), new Vector3(0f, 0.180f, z + 0.016f), new Vector3(0f, 0.145f, z + 0.022f));
        }
        return mesh = m.Finish("Mk 82", 3);
    }
}

// Carries the bombs under the wings and drops them. Space = drop, hold = one after another.
public class BombRack : MonoBehaviour
{
    public const int Most = 6;
    const float Gap = 0.25f, RearmSeconds = 20f;
    // Left and right in turn, lowest ones first
    static readonly Vector3[] Slots =
    {
        new Vector3(-2.2f, -0.775f, -0.5f), new Vector3(2.2f, -0.775f, -0.5f),
        new Vector3(-2.46f, -0.565f, -0.5f), new Vector3(2.46f, -0.565f, -0.5f),
        new Vector3(-1.94f, -0.565f, -0.5f), new Vector3(1.94f, -0.565f, -0.5f)
    };

    readonly List<GameObject> hung = new List<GameObject>();
    Material[] materials;
    Vehicle vehicle;
    float next, rearmAt = -1f;

    public int Left { get; private set; } = Most;
    public float Rearm => Left > 0 ? -1f : Mathf.Clamp01(1f - (rearmAt - Time.time) / RearmSeconds);
    public bool HasAim { get; private set; }
    public Vector3 AimPoint => FloatingOrigin.Instance.ToLocal(aim);
    double3 aim;
    int wait;
    public float FallTime { get; private set; }

    void Awake()
    {
        vehicle = GetComponent<Vehicle>();
        Material Paint(Color c, float metal, float smooth)
        {
            var m = new Material(GetComponent<MeshRenderer>().sharedMaterials[4]);
            m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
            return m;
        }
        materials = new[] { Paint(new Color(0.20f, 0.23f, 0.12f), 0f, 0.25f), Paint(new Color(0.85f, 0.62f, 0.06f), 0f, 0.3f), Paint(new Color(0.22f, 0.22f, 0.23f), 0.6f, 0.4f) };
        foreach (var s in Slots)
        {
            var o = Make();
            o.transform.SetParent(transform, false);
            o.transform.localPosition = s;
            // Each one hangs by its hooks, so the outer ones are turned
            float side = Mathf.Abs(s.x) - 2.2f;
            o.transform.localRotation = Quaternion.Euler(0f, 0f, side == 0f ? 0f : (side > 0f ? 80f : -80f) * Mathf.Sign(s.x));
            hung.Add(o);
        }
    }

    void OnDestroy() { if (materials != null) foreach (var m in materials) Destroy(m); }

    GameObject Make()
    {
        var o = new GameObject("Mk 82");
        o.AddComponent<MeshFilter>().sharedMesh = Bomb.Shape();
        o.AddComponent<MeshRenderer>().sharedMaterials = materials;
        return o;
    }

    public void Fill()
    {
        Left = Most;
        rearmAt = -1f;
        foreach (var o in hung) o.SetActive(true);
    }

    Vector3 Release => vehicle.Velocity - transform.up * Bomb.PushOff;

    public bool Drop()
    {
        if (Left <= 0 || Time.time < next) return false;
        next = Time.time + Gap;
        var from = hung[Most - Left];
        Left--;
        Stats.Bomb(vehicle);
        from.SetActive(false);
        var o = Make();
        o.transform.SetPositionAndRotation(from.transform.position, from.transform.rotation);
        o.AddComponent<Bomb>().Release(vehicle, Release);
        if (Guns.Instance) Guns.Instance.Sound(5, from.transform.position, 0.8f);
        if (Left == 0) rearmAt = Time.time + RearmSeconds;
        return true;
    }

    void LateUpdate()
    {
        if (Time.deltaTime <= 0f || !Guns.Instance || !CDLODTerrain.Instance) return;
        if (Left == 0 && Time.time > rearmAt) Fill();
        if (Left == 0) { HasAim = false; return; }
        var kb = Keyboard.current;
        if (kb != null && kb[Key.Space].isPressed && !WeatherMenu.IsOpen && !GameFlow.Covering && !VehicleSelect.Instance.IsOpen) Drop();
        if (Left == 0) return;
        if (HasAim && --wait > 0)                                    // in between, the mark moves along with the aircraft
        {
            Vector3 along = vehicle.Velocity * Time.deltaTime;
            aim.x += along.x; aim.z += along.z;
            return;
        }
        wait = 3;
        HasAim = Bomb.Predict(hung[Most - Left].transform.position, Release, out Vector3 p, out float t);
        aim = FloatingOrigin.Instance.ToMap(p); FallTime = t;
    }
}
