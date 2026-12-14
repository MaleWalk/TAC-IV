using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

// Endless sea that follows the camera. Wave sizes fit exactly into 4096 m, so waves don't jump when the origin moves.
// The 12 biggest waves are added up one by one, so ships can call WaveHeight to float on the same waves the shader draws.
// All smaller waves (from 26 m down to 7 cm) come from an FFT on the GPU (OceanWaves.compute), into two textures that
// repeat every 64 m and every 8 m.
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
    readonly Vector4[] big = new Vector4[BigWaves];
    Mesh mesh;
    float seaLevel;
    double2 foamDrift;

    // The FFT waves: two sizes. Smallest and biggest wave in each, how strong, how far tops lean over.
    const int Size = 256;
    static readonly float[] Tile = { 4096f / 64, 4096f / 512 }, Shortest = { 1f, 0.07f }, Longest = { 26f, 1f }, Choppy = { 0.8f, 0.6f };
    [Tooltip("How rough the small waves are.")]
    public float smallWaves = 4e-4f;
    ComputeShader fft;
    int kInit, kAnimate, kRows, kCols, kAssemble;
    readonly RenderTexture[] h0 = new RenderTexture[2], buf0 = new RenderTexture[2], buf1 = new RenderTexture[2],
        disp = new RenderTexture[2], slopes = new RenderTexture[2];
    float builtWind = float.NaN, builtSmall;

    public RenderTexture DetailSlopes(int i) => slopes[i];       // for tests

    void Awake() => Instance = this;

    void Start()
    {
        seaLevel = CDLODTerrain.Instance.settings.seaLevel;
        if (!SeaFoam.Instance) gameObject.AddComponent<SeaFoam>();
        MakeWaves();
        mesh = BuildDisc();
        MakeFFT();
    }

    void OnDestroy()
    {
        if (mesh) Destroy(mesh);
        foreach (var set in new[] { h0, buf0, buf1, disp, slopes })
            for (int i = 0; i < set.Length; i++) if (set[i]) { set[i].Release(); Destroy(set[i]); }
    }

    static RenderTexture Target(string name, GraphicsFormat format, bool mips)
    {
        var t = new RenderTexture(Size, Size, 0, format, mips ? 0 : 1)
        {
            name = name, enableRandomWrite = true, useMipMap = mips, autoGenerateMips = false,
            wrapMode = TextureWrapMode.Repeat, filterMode = mips ? FilterMode.Trilinear : FilterMode.Point, anisoLevel = mips ? 4 : 0
        };
        t.Create();
        return t;
    }

    void MakeFFT()
    {
        fft = SystemInfo.supportsComputeShaders ? Resources.Load<ComputeShader>("OceanWaves") : null;
        var black = Texture2D.blackTexture;
        material.SetTexture("_OceanDisp0", black);
        material.SetTexture("_OceanSlopes0", black);
        material.SetTexture("_OceanSlopes1", black);
        if (!fft) return;
        kInit = fft.FindKernel("Init"); kAnimate = fft.FindKernel("Animate"); kRows = fft.FindKernel("Rows");
        kCols = fft.FindKernel("Cols"); kAssemble = fft.FindKernel("Assemble");
        for (int c = 0; c < 2; c++)
        {
            h0[c] = Target("Ocean start " + c, GraphicsFormat.R32G32B32A32_SFloat, false);
            buf0[c] = Target("Ocean FFT a " + c, GraphicsFormat.R32G32B32A32_SFloat, false);
            buf1[c] = Target("Ocean FFT b " + c, GraphicsFormat.R32G32B32A32_SFloat, false);
            disp[c] = Target("Ocean push " + c, GraphicsFormat.R16G16B16A16_SFloat, true);
            slopes[c] = Target("Ocean slopes " + c, GraphicsFormat.R16G16B16A16_SFloat, true);
        }
        material.SetTexture("_OceanDisp0", disp[0]);
        material.SetTexture("_OceanSlopes0", slopes[0]);
        material.SetTexture("_OceanSlopes1", slopes[1]);
    }

    void Cascade(int c)
    {
        fft.SetVector("_Cascade", new Vector4(Tile[c], Shortest[c], Longest[c], 17 + c * 101));
        fft.SetFloat("_Taper", c == 0 ? 25f : 0f);
    }

    void StepFFT()
    {
        if (!fft) return;
        float a = windDirection * Mathf.Deg2Rad;
        fft.SetVector("_Wind", new Vector4(Mathf.Sin(a), Mathf.Cos(a), smallWaves, 1f));
        bool fresh = windDirection != builtWind || smallWaves != builtSmall;
        builtWind = windDirection; builtSmall = smallWaves;
        float fade = Mathf.Exp(-Time.deltaTime / 2.5f);
        for (int c = 0; c < 2; c++)
        {
            Cascade(c);
            if (fresh)
            {
                fft.SetTexture(kInit, "_H0", h0[c]);
                fft.Dispatch(kInit, Size / 8, Size / 8, 1);
            }
            fft.SetVector("_Frame", new Vector4(Time.time, roughness, fade, Choppy[c]));
            fft.SetTexture(kAnimate, "_H0", h0[c]);
            fft.SetTexture(kAnimate, "_Buf0", buf0[c]);
            fft.SetTexture(kAnimate, "_Buf1", buf1[c]);
            fft.Dispatch(kAnimate, Size / 8, Size / 8, 1);
            foreach (int k in new[] { kRows, kCols })
            {
                fft.SetTexture(k, "_Buf0", buf0[c]);
                fft.SetTexture(k, "_Buf1", buf1[c]);
                fft.Dispatch(k, Size, 1, 1);
            }
            fft.SetTexture(kAssemble, "_Buf0", buf0[c]);
            fft.SetTexture(kAssemble, "_Buf1", buf1[c]);
            fft.SetTexture(kAssemble, "_Displace", disp[c]);
            fft.SetTexture(kAssemble, "_Slopes", slopes[c]);
            fft.Dispatch(kAssemble, Size / 8, Size / 8, 1);
            if (c == 0) disp[c].GenerateMips();
            slopes[c].GenerateMips();
        }
    }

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
        StepFFT();
        // Sea foam drifts with the wind, a few percent of its speed. Kept under 4096 m: the lace fits that many times.
        float a = windDirection * Mathf.Deg2Rad;
        foamDrift = math.fmod(foamDrift + new double2(Mathf.Sin(a), Mathf.Cos(a)) * (Time.deltaTime * (0.15 + 0.25 * roughness)), 4096.0 / 0.6 * 3);
        double2 d1 = math.fmod(foamDrift, 4096.0), d2 = math.fmod(foamDrift * 0.6, 4096.0);
        Shader.SetGlobalVector("_FoamDrift", new Vector4((float)d1.x, (float)d1.y, (float)d2.x, (float)d2.y));
        System.Array.Copy(waves, big, BigWaves);
        material.SetVectorArray("_Waves", big);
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
