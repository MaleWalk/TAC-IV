using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;

// Keeps the player near Unity's (0,0,0), where positions are precise.
// When the focus gets too far away, every root object in the scene is moved back together.
// Use ToMap / ToLocal to convert between exact map positions and Unity positions.
[DefaultExecutionOrder(-1000)]
public class FloatingOrigin : MonoBehaviour
{
    public const int Step = 4096;                // must stay 4096: shader noise and waves repeat at this size

    public static FloatingOrigin Instance { get; private set; }
    public static event Action<Vector3> Shifted; // for things that store their own Unity positions

    [Tooltip("The thing to stay close to, usually the player's aircraft.")]
    public Transform focus;

    public int X { get; private set; }
    public int Z { get; private set; }
    public int ShiftCount { get; private set; }

    readonly List<GameObject> roots = new List<GameObject>();
    readonly List<Transform> extra = new List<Transform>();

    void OnEnable() => Instance = this;
    void OnDisable() { if (Instance == this) Instance = null; }

    public static FloatingOrigin GetOrCreate()
    {
        if (Instance) return Instance;
        var found = FindAnyObjectByType<FloatingOrigin>();
        return Instance = found ? found : new GameObject("Floating Origin").AddComponent<FloatingOrigin>();
    }

    public void SetStart(double mapX, double mapZ)
    {
        X = (int)Math.Round(mapX / Step) * Step;
        Z = (int)Math.Round(mapZ / Step) * Step;
    }

    public double3 ToMap(Vector3 local) => new double3((double)local.x + X, local.y, (double)local.z + Z);
    public Vector3 ToLocal(double3 map) => new Vector3((float)(map.x - X), (float)map.y, (float)(map.z - Z));

    // Root objects are found automatically. Use this for DontDestroyOnLoad objects.
    public void Track(Transform t) { if (!extra.Contains(t)) extra.Add(t); }

    // In FixedUpdate, smoothed rigidbodies sit at their true physics position, so moving them is safe.
    void FixedUpdate() => CheckShift();

    public void CheckShift()
    {
        if (!focus) return;
        Vector3 p = focus.position;
        if (Mathf.Abs(p.x) < Step && Mathf.Abs(p.z) < Step) return;
        int sx = Mathf.RoundToInt(p.x / Step) * Step, sz = Mathf.RoundToInt(p.z / Step) * Step;
        X += sx; Z += sz;
        ShiftCount++;
        Shift(new Vector3(-sx, 0, -sz));
    }

    void Shift(Vector3 d)
    {
        // Pause smoothing so bodies don't slide across the jump.
        var bodies = FindObjectsByType<Rigidbody>(FindObjectsSortMode.None);
        var modes = new RigidbodyInterpolation[bodies.Length];
        for (int i = 0; i < bodies.Length; i++)
        {
            modes[i] = bodies[i].interpolation;
            bodies[i].interpolation = RigidbodyInterpolation.None;
        }

        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            var scene = SceneManager.GetSceneAt(s);
            if (!scene.isLoaded) continue;
            scene.GetRootGameObjects(roots);
            foreach (var r in roots)
                if (r != gameObject && !(r.transform is RectTransform)) r.transform.position += d;
        }
        extra.RemoveAll(t => !t);
        foreach (var t in extra) t.position += d;
        Physics.SyncTransforms();

        for (int i = 0; i < bodies.Length; i++) bodies[i].interpolation = modes[i];

        foreach (var trail in FindObjectsByType<TrailRenderer>(FindObjectsSortMode.None))
            for (int i = 0; i < trail.positionCount; i++) trail.SetPosition(i, trail.GetPosition(i) + d);
        foreach (var line in FindObjectsByType<LineRenderer>(FindObjectsSortMode.None))
            if (line.useWorldSpace)
                for (int i = 0; i < line.positionCount; i++) line.SetPosition(i, line.GetPosition(i) + d);
        foreach (var ps in FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)) MoveParticles(ps, d);

        Shifted?.Invoke(d);
    }

    static void MoveParticles(ParticleSystem ps, Vector3 d)
    {
        if (ps.main.simulationSpace != ParticleSystemSimulationSpace.World || ps.particleCount == 0) return;
        var p = new ParticleSystem.Particle[ps.particleCount];
        int n = ps.GetParticles(p);
        for (int i = 0; i < n; i++) p[i].position += d;
        ps.SetParticles(p, n);
    }
}
