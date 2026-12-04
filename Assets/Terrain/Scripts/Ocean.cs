using Unity.Mathematics;
using UnityEngine;

// Endless sea that follows the camera. Wave sizes fit exactly into 4096 m, so waves don't jump when the origin moves.
// Ships can call WaveHeight to float on the same big waves the shader draws.
[DefaultExecutionOrder(105)]
public class Ocean : MonoBehaviour
{
    const int Waves = 28, BigWaves = 12, Rings = 280, Spokes = 256;
    const float Repeat = FloatingOrigin.Step, Radius = 62000f;

    public Camera cam;
    public Material material;
    [Tooltip("Wind direction in degrees: 0 = towards north, 90 = towards east.")]
    public float windDirection = 60f;
    [Tooltip("0 = calm, 1 = normal, 2 = rough.")]
    [Range(0f, 2f)] public float roughness = 1f;

    public static Ocean Instance { get; private set; }

    readonly Vector4[] waves = new Vector4[Waves];     // kx, kz, height, speed
    Mesh mesh;
    float seaLevel;

    void Awake() => Instance = this;

    void Start()
    {
        seaLevel = CDLODTerrain.Instance.settings.seaLevel;
        if (!SeaFoam.Instance) gameObject.AddComponent<SeaFoam>();
        MakeWaves();
        mesh = BuildDisc();
    }

    void OnDestroy() { if (mesh) Destroy(mesh); }

    void MakeWaves()
    {
        var rng = new System.Random(11);
        for (int i = 0; i < Waves; i++)
        {
            float length = 180f * Mathf.Pow(1.8f / 180f, i / (Waves - 1f)) * Mathf.Lerp(0.92f, 1.08f, (float)rng.NextDouble());
            float spread = Mathf.Lerp(0.5f, 1.2f, i / (Waves - 1f));
            float a = windDirection * Mathf.Deg2Rad + ((float)rng.NextDouble() * 2 - 1) * spread;
            float n = Repeat / length;
            float2 whole = math.round(new float2(Mathf.Sin(a), Mathf.Cos(a)) * n);   // whole number of waves per 4096 m
            float2 k = whole * (2f * Mathf.PI / Repeat);
            float kl = math.length(k);
            waves[i] = new Vector4(k.x, k.y, 0.011f / kl * Mathf.Lerp(1.4f, 0.9f, i / (Waves - 1f)), Mathf.Sqrt(9.81f * kl));
        }
    }

    // Height of the big waves at a Unity position. Matches the shader's up and down movement.
    public float WaveHeight(Vector3 p, float depth = 1000f)
    {
        float calm = Mathf.SmoothStep(0f, 1f, depth / 10f);      // waves die down in shallow water and rivers
        float y = seaLevel;
        for (int i = 0; i < BigWaves; i++)
        {
            Vector4 w = waves[i];
            y += w.z * roughness * calm * Mathf.Sin(w.x * p.x + w.y * p.z - w.w * Time.time);
        }
        return y;
    }

    void LateUpdate()
    {
        Vector3 c = cam.transform.position;
        material.SetVectorArray("_Waves", waves);
        material.SetFloat("_WaveTime", Time.time);
        material.SetFloat("_Roughness", roughness);
        var rp = new RenderParams(material)
        {
            worldBounds = new Bounds(c, Vector3.one * 2e6f),
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.Translate(new Vector3(c.x, seaLevel, c.z)));
    }

    // Rings get wider further out, so there is plenty of detail close by.
    static Mesh BuildDisc()
    {
        var verts = new Vector3[Rings * Spokes + 1];
        var tris = new int[((Rings - 1) * 2 + 1) * Spokes * 3];
        verts[Rings * Spokes] = Vector3.zero;
        for (int r = 0; r < Rings; r++)
        {
            float f = r / (Rings - 1f);
            float radius = 2f * Mathf.Pow(Radius / 2f, f);
            for (int s = 0; s < Spokes; s++)
            {
                float a = s * Mathf.PI * 2f / Spokes;
                verts[r * Spokes + s] = new Vector3(Mathf.Sin(a) * radius, 0, Mathf.Cos(a) * radius);
            }
        }
        int t = 0;
        for (int s = 0; s < Spokes; s++)
        {
            int s1 = (s + 1) % Spokes;
            tris[t++] = Rings * Spokes; tris[t++] = s; tris[t++] = s1;
            for (int r = 0; r < Rings - 1; r++)
            {
                int a = r * Spokes + s, b = r * Spokes + s1, c = a + Spokes, d = b + Spokes;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }
        }
        return new Mesh
        {
            name = "Ocean", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32,
            vertices = verts, triangles = tris, bounds = new Bounds(Vector3.zero, Vector3.one * 2e6f)
        };
    }
}
