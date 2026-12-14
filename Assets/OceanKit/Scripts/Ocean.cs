using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace OceanKit
{
    // An endless sea that follows the camera. Put it on any object and press Play.
    //
    // The 12 biggest waves are added up one by one, so boats can call WaveHeight to float on the same waves you see.
    // All smaller waves (26 m down to 7 cm) come from an FFT on the graphics card, in two textures that repeat every
    // 64 m and every 8 m. All wave sizes fit a whole number of times into 4096 m: a floating origin that moves the world
    // in steps of 4096 m (see Shift) never makes the waves jump.
    [DefaultExecutionOrder(105)]
    public class Ocean : MonoBehaviour
    {
        const int Waves = 28, BigWaves = 12, Rings = 280, Spokes = 256, Size = 256;
        const float Repeat = 4096f, Radius = 62000f;

        [Tooltip("The camera the sea follows. Empty = the main camera.")]
        public Camera cam;
        [Tooltip("Empty = a new material with the OceanKit/Ocean shader.")]
        public Material material;
        [Tooltip("Height of the calm sea.")]
        public float seaLevel = 0f;
        [Tooltip("Wind direction in degrees: 0 = towards +z, 90 = towards +x.")]
        public float windDirection = 60f;
        [Tooltip("0 = calm, 1 = normal, 2 = rough.")]
        [Range(0f, 2f)] public float roughness = 1f;
        [Tooltip("How rough the small waves are.")]
        public float smallWaves = 4e-4f;
        [Tooltip("Optional: a Unity Terrain. The sea gets shallow, calm and foamy where it meets the land.")]
        public Terrain shore;
        [Tooltip("Keep a picture of the sky up to date for the water to reflect, even without baked lighting.")]
        public bool skyReflection = true;

        public static Ocean Instance { get; private set; }

        // Sizes of the FFT waves: smallest and biggest wave in each texture, how far the tops lean over
        static readonly float[] Tile = { 4096f / 64, 4096f / 512 }, Shortest = { 1f, 0.07f }, Longest = { 26f, 1f }, Choppy = { 0.8f, 0.6f };

        readonly Vector4[] waves = new Vector4[Waves];     // kx, kz, height, speed
        readonly Vector4[] big = new Vector4[BigWaves];
        Mesh mesh;
        bool ownMaterial;
        double driftX, driftZ;
        ComputeShader fft;
        int kInit, kAnimate, kRows, kCols, kAssemble;
        readonly RenderTexture[] h0 = new RenderTexture[2], buf0 = new RenderTexture[2], buf1 = new RenderTexture[2],
            disp = new RenderTexture[2], slopes = new RenderTexture[2];
        float builtWind = float.NaN, builtSmall, madeWind;
        ReflectionProbe probe;
        Vector3 probeSun;
        float probeTime = -99f;

        void Awake()
        {
            Instance = this;
            if (!material)
            {
                material = new Material(Shader.Find("OceanKit/Ocean")) { name = "Ocean (made at start)" };
                ownMaterial = true;
            }
            if (!GetComponent<SeaFoam>()) gameObject.AddComponent<SeaFoam>();
            MakeWaves();
            mesh = BuildDisc();
            MakeFFT();
            if (skyReflection) MakeProbe();
        }

        // A reflection probe that sees only the sky, around the camera. Made again when the sun moves.
        void MakeProbe()
        {
            var go = new GameObject("Ocean sky reflection");
            go.transform.SetParent(transform, false);
            probe = go.AddComponent<ReflectionProbe>();
            probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Realtime;
            probe.refreshMode = UnityEngine.Rendering.ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = UnityEngine.Rendering.ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.cullingMask = 0;
            probe.clearFlags = UnityEngine.Rendering.ReflectionProbeClearFlags.Skybox;
            probe.resolution = 128;
            probe.hdr = true;
            probe.size = Vector3.one * 400000f;
            probe.importance = 0;
        }

        void UpdateProbe(Vector3 c)
        {
            if (!probe) return;
            probe.transform.position = c;
            var sun = RenderSettings.sun;
            Vector3 dir = sun ? sun.transform.forward : Vector3.down;
            if (Vector3.Angle(dir, probeSun) < 0.5f && Time.time - probeTime < 30f) return;
            probeSun = dir;
            probeTime = Time.time;
            probe.RenderProbe();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (mesh) Destroy(mesh);
            if (ownMaterial) Destroy(material);
            foreach (var set in new[] { h0, buf0, buf1, disp, slopes })
                for (int i = 0; i < set.Length; i++) if (set[i]) { set[i].Release(); Destroy(set[i]); }
        }

        void MakeWaves()
        {
            madeWind = windDirection;
            var rng = new System.Random(11);
            for (int i = 0; i < Waves; i++)
            {
                float length = 180f * Mathf.Pow(1.8f / 180f, i / (Waves - 1f)) * Mathf.Lerp(0.92f, 1.08f, (float)rng.NextDouble());
                float spread = Mathf.Lerp(0.5f, 1.2f, i / (Waves - 1f));
                float a = windDirection * Mathf.Deg2Rad + ((float)rng.NextDouble() * 2 - 1) * spread;
                float n = Repeat / length;
                // A whole number of waves per 4096 m
                Vector2 k = new Vector2(Mathf.Round(Mathf.Sin(a) * n), Mathf.Round(Mathf.Cos(a) * n)) * (2f * Mathf.PI / Repeat);
                float kl = k.magnitude;
                waves[i] = new Vector4(k.x, k.y, 0.011f / kl * Mathf.Lerp(1.4f, 0.9f, i / (Waves - 1f)), Mathf.Sqrt(9.81f * kl));
            }
            System.Array.Copy(waves, big, BigWaves);
        }

        // Height of the water at a world position, from the big waves. Matches what is drawn to within a few centimetres.
        // depth: how deep the water is there, if you know it; waves die down in shallow water.
        public float WaveHeight(Vector3 p, float depth = 1000f)
        {
            float calm = Mathf.SmoothStep(0f, 1f, depth / 10f);
            float y = seaLevel;
            float t = Time.time;
            for (int i = 0; i < BigWaves; i++)
            {
                Vector4 w = waves[i];
                y += w.z * roughness * calm * Mathf.Sin(w.x * p.x + w.y * p.z - w.w * t);
            }
            return y;
        }

        // Which way is up on the water here, from the big waves.
        public Vector3 WaveNormal(Vector3 p, float step = 1f)
        {
            float h = WaveHeight(p), hx = WaveHeight(p + Vector3.right * step), hz = WaveHeight(p + Vector3.forward * step);
            return new Vector3(h - hx, step, h - hz).normalized;
        }

        // Call this if your game moves the whole world by d (a floating origin). Steps of 4096 m keep the waves in place.
        public void Shift(Vector3 d)
        {
            if (SeaFoam.Instance) SeaFoam.Instance.Shift(d);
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
            fft = SystemInfo.supportsComputeShaders ? Resources.Load<ComputeShader>("OceanKitWaves") : null;
            var black = Texture2D.blackTexture;
            material.SetTexture("_OceanDisp0", black);
            material.SetTexture("_OceanSlopes0", black);
            material.SetTexture("_OceanSlopes1", black);
            if (!fft) { Debug.LogWarning("Ocean Kit: no compute shaders here, so only the big waves are drawn."); return; }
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
                fft.SetVector("_Cascade", new Vector4(Tile[c], Shortest[c], Longest[c], 17 + c * 101));
                fft.SetFloat("_Taper", c == 0 ? 25f : 0f);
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

        void SetShore()
        {
            if (shore && shore.terrainData && shore.terrainData.heightmapTexture)
            {
                var d = shore.terrainData;
                Vector3 p = shore.transform.position, s = d.size;
                material.SetTexture("_ShoreHeights", d.heightmapTexture);
                material.SetVector("_ShoreRect", new Vector4(p.x, p.z, 1f / s.x, 1f / s.z));
                material.SetVector("_ShoreHeight", new Vector2(p.y, s.y * 65535f / 32766f));      // the heightmap holds 0..0.5
            }
            else material.SetVector("_ShoreRect", Vector4.zero);
        }

        void LateUpdate()
        {
            if (!cam) cam = Camera.main;
            if (!cam) return;
            if (windDirection != madeWind) MakeWaves();
            StepFFT();
            SetShore();
            UpdateProbe(cam.transform.position);
            // Sea foam drifts with the wind. Kept under 4096 m: the foam texture fits that many times.
            float a = windDirection * Mathf.Deg2Rad;
            double step = Time.deltaTime * (0.15 + 0.25 * roughness);
            driftX = (driftX + Mathf.Sin(a) * step) % 20480.0;
            driftZ = (driftZ + Mathf.Cos(a) * step) % 20480.0;
            Shader.SetGlobalVector("_OKFoamDrift", new Vector4((float)(driftX % 4096.0), (float)(driftZ % 4096.0), (float)(driftX * 0.6 % 4096.0), (float)(driftZ * 0.6 % 4096.0)));

            Vector3 c = cam.transform.position;
            material.SetVectorArray("_Waves", big);
            material.SetFloat("_WaveTime", Time.time);
            material.SetFloat("_Roughness", roughness);
            var rp = new RenderParams(material)
            {
                worldBounds = new Bounds(c, Vector3.one * 2e6f),
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true,
                reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbes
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
}
