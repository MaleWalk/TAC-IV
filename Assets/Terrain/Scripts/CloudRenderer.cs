using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// Makes the cloud textures once, then draws clouds over the finished picture of every game camera.
public class CloudRenderer : MonoBehaviour
{
    public const int MapPixels = 512, NoisePixels = 96;
    public const float MapSize = 49152f, NoiseSize = 4800f;

    public Material material;

    Texture2D map;
    Texture3D noise;
    float[] mapValues;
    CloudPass pass;
    AfterPass after;
    static readonly int Seen = Shader.PropertyToID("_CloudsSeen");

    void OnEnable()
    {
        BuildMap();
        BuildNoise();
        pass = new CloudPass { material = material, renderPassEvent = RenderPassEvent.AfterRenderingTransparents };
        pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        after = new AfterPass { renderPassEvent = RenderPassEvent.AfterRenderingTransparents + 1 };
        Shader.SetGlobalTexture(Seen, Texture2D.whiteTexture);
        RenderPipelineManager.beginCameraRendering += AddPass;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= AddPass;
        if (map) Destroy(map);
        if (noise) Destroy(noise);
    }

    void AddPass(ScriptableRenderContext context, Camera camera)
    {
        if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
        var r = camera.GetUniversalAdditionalCameraData().scriptableRenderer;
        if (camera.cameraType == CameraType.Game && material) r.EnqueuePass(pass);
        r.EnqueuePass(after);
    }

    // drift = how far the wind has carried the clouds, metres
    public void Apply(double3 drift)
    {
        var o = FloatingOrigin.Instance;
        double2 m = math.frac((new double2(o.X, o.Z) - drift.xz) / MapSize);
        double3 n = math.frac((new double3(o.X, 0, o.Z) - drift) / NoiseSize);
        Shader.SetGlobalTexture("_CloudMap", map);
        Shader.SetGlobalVector("_CloudMapParams", new Vector4((float)m.x, (float)m.y, 1f / MapSize, 0));
        material.SetTexture("_CloudNoise", noise);
        material.SetVector("_CloudNoiseOffset", new Vector4((float)n.x, (float)n.y, (float)n.z, 1f / NoiseSize));
    }

    // Cloud map value above a map position, 0..1. Same numbers the shaders use.
    public float MapValue(double2 mapPos, double3 drift)
    {
        int2 i = (int2)math.floor(math.frac((mapPos - drift.xz) / MapSize) * MapPixels);
        i = math.clamp(i, 0, MapPixels - 1);
        return mapValues[i.y * MapPixels + i.x];
    }

    void BuildMap()
    {
        using var v = new NativeArray<float>(MapPixels * MapPixels, Allocator.TempJob);
        new MapJob { output = v }.Schedule(v.Length, 1024).Complete();
        // Spread the values evenly over 0..1, so "coverage 0.4" really means 40% of the sky.
        mapValues = v.ToArray();
        var order = new int[mapValues.Length];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        System.Array.Sort((float[])mapValues.Clone(), order);
        for (int i = 0; i < order.Length; i++) mapValues[order[i]] = i / (order.Length - 1f);
        var half = new ushort[mapValues.Length];
        for (int i = 0; i < half.Length; i++) half[i] = (ushort)(mapValues[i] * 65535f);
        map = new Texture2D(MapPixels, MapPixels, TextureFormat.R16, false, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        map.SetPixelData(half, 0);
        map.Apply(false);
    }

    void BuildNoise()
    {
        int count = NoisePixels * NoisePixels * NoisePixels;
        using var v = new NativeArray<float2>(count, Allocator.TempJob);
        new NoiseJob { output = v }.Schedule(count, 512).Complete();
        float2 lo = float.MaxValue, hi = float.MinValue;
        foreach (var f in v) { lo = math.min(lo, f); hi = math.max(hi, f); }
        var px = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            float2 f = (v[i] - lo) / (hi - lo);
            px[i * 2] = (byte)(f.x * 255f); px[i * 2 + 1] = (byte)(f.y * 255f);
        }
        noise = new Texture3D(NoisePixels, NoisePixels, NoisePixels, TextureFormat.RG16, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        noise.SetPixelData(px, 0);
        noise.Apply(false);
    }

    static float Hash(int3 i, int seed) => (math.hash(new int4(i, seed)) >> 8) * (1f / 16777215f);

    // Smooth noise that repeats every `period` cells, 0..1
    static float Smooth(float3 p, int period, int seed)
    {
        p *= period;
        int3 i = (int3)math.floor(p);
        float3 f = p - i, u = f * f * (3f - 2f * f);
        float v = 0f;
        for (int c = 0; c < 8; c++)
        {
            int3 o = new int3(c & 1, (c >> 1) & 1, c >> 2);
            float3 w = math.select(1f - u, u, o == 1);
            v += Hash((i + o) % period, seed) * w.x * w.y * w.z;
        }
        return v;
    }

    // 1 at scattered points, falling to 0 between them: gives puffy shapes
    static float Puffs(float3 p, int period, int seed)
    {
        p *= period;
        int3 i = (int3)math.floor(p);
        float best = 10f;
        for (int c = 0; c < 27; c++)
        {
            int3 n = i + new int3(c % 3, c / 3 % 3, c / 9) - 1;
            int3 w = (n % period + period) % period;
            float3 q = n + new float3(Hash(w, seed), Hash(w, seed + 1), Hash(w, seed + 2)) - p;
            best = math.min(best, math.dot(q, q));
        }
        return 1f - math.saturate(math.sqrt(best));
    }

    [BurstCompile(CompileSynchronously = true)]
    struct MapJob : IJobParallelFor
    {
        [WriteOnly] public NativeArray<float> output;
        public void Execute(int i)
        {
            var p = new float3((i % MapPixels + 0.5f) / MapPixels, (i / MapPixels + 0.5f) / MapPixels, 0.01f);
            float v = 0f, a = 0.5f;
            for (int o = 0; o < 6; o++) { v += Smooth(p, 6 << o, 50 + o) * a; a *= 0.5f; }
            output[i] = v;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    struct NoiseJob : IJobParallelFor
    {
        [WriteOnly] public NativeArray<float2> output;
        public void Execute(int i)
        {
            float3 p = (new float3(i % NoisePixels, i / NoisePixels % NoisePixels, i / NoisePixels / NoisePixels) + 0.5f) / NoisePixels;
            float soft = Smooth(p, 4, 1) * 0.5f + Smooth(p, 8, 2) * 0.25f + Smooth(p, 16, 3) * 0.15f;
            float puff = Puffs(p, 4, 10) * 0.55f + Puffs(p, 8, 20) * 0.3f + Puffs(p, 16, 30) * 0.15f;
            float small = 1f - (Puffs(p, 6, 40) * 0.6f + Puffs(p, 12, 44) * 0.4f);
            output[i] = new float2(soft * 0.5f + puff, small);
        }
    }

    class CloudPass : ScriptableRenderPass
    {
        public Material material;
        class Data { public Material material; public TextureHandle source; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>();
            if (res.isActiveTargetBackBuffer || !res.cameraDepthTexture.IsValid()) return;
            var desc = cam.cameraTargetDescriptor;
            int cut = Mathf.Clamp(Mathf.RoundToInt(desc.height / 720f), 2, 4);      // half size, or less for very large pictures
            desc.width = Mathf.Max(1, desc.width / cut); desc.height = Mathf.Max(1, desc.height / cut);
            desc.msaaSamples = 1; desc.depthStencilFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.None;
            desc.graphicsFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat;
            TextureHandle small = UniversalRenderer.CreateRenderGraphTexture(graph, desc, "_CloudsSmall", false, FilterMode.Bilinear);
            TextureHandle soft = UniversalRenderer.CreateRenderGraphTexture(graph, desc, "_CloudsSoft", false, FilterMode.Bilinear);

            using (var b = graph.AddRasterRenderPass<Data>("Clouds", out var data))
            {
                data.material = material;
                b.UseTexture(res.cameraDepthTexture);
                b.UseAllGlobalTextures(true);
                b.SetRenderAttachment(small, 0);
                b.SetRenderFunc(static (Data d, RasterGraphContext c) => Blitter.BlitTexture(c.cmd, new Vector4(1, 1, 0, 0), d.material, 0));
            }
            using (var b = graph.AddRasterRenderPass<Data>("Clouds Soften", out var data))
            {
                data.material = material; data.source = small;
                b.UseTexture(small);
                b.UseTexture(res.cameraDepthTexture);
                b.SetRenderAttachment(soft, 0);
                b.SetGlobalTextureAfterPass(soft, Seen);
                b.SetRenderFunc(static (Data d, RasterGraphContext c) => Blitter.BlitTexture(c.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 2));
            }
            using (var b = graph.AddRasterRenderPass<Data>("Clouds Combine", out var data))
            {
                data.material = material; data.source = soft;
                b.UseTexture(soft);
                b.UseTexture(res.cameraDepthTexture);
                b.UseAllGlobalTextures(true);
                b.SetRenderAttachment(res.activeColorTexture, 0);
                b.SetRenderFunc(static (Data d, RasterGraphContext c) => Blitter.BlitTexture(c.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 1));
            }
        }
    }

    // Wires, bullets, smoke and rain. They don't write depth, so clouds drawn after them would cover them.
    class AfterPass : ScriptableRenderPass
    {
        class Data { public RendererListHandle list; }
        static readonly ShaderTagId Tag = new ShaderTagId("AfterClouds");

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>();
            var draw = frame.Get<UniversalRenderingData>();
            var settings = RenderingUtils.CreateDrawingSettings(Tag, draw, cam, frame.Get<UniversalLightData>(), SortingCriteria.CommonTransparent);
            var list = graph.CreateRendererList(new RendererListParams(draw.cullResults, settings, new FilteringSettings(RenderQueueRange.transparent)));
            using (var b = graph.AddRasterRenderPass<Data>("After Clouds", out var data))
            {
                data.list = list;
                b.UseRendererList(list);
                b.UseAllGlobalTextures(true);
                b.SetRenderAttachment(res.activeColorTexture, 0);
                b.SetRenderAttachmentDepth(res.activeDepthTexture, AccessFlags.Read);
                b.SetRenderFunc(static (Data d, RasterGraphContext c) => c.cmd.DrawRendererList(d.list));
            }
        }
    }
}
