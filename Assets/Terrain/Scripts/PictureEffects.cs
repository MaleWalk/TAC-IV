using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// Finishing touches on the picture: rays of light around the sun, a little lens flare, and eyes that slowly get used to
// dark and bright places. Colours, bloom and the dark corners are set in Picture.asset.
[DefaultExecutionOrder(70)]                       // after the weather
public class PictureEffects : MonoBehaviour
{
    [Header("Sun")]
    [Range(0, 2)] public float rays = 1f;
    [Range(0, 2)] public float flare = 1f;

    [Header("Eyes")]
    [Tooltip("How much the picture brightens in dark places and darkens in bright ones. 0 = never.")]
    [Range(0, 1)] public float adapt = 0.32f;
    public float darkest = 0.40f, brightest = 0.60f;         // at most this many stops down and up
    public float seconds = 1.3f;
    [Tooltip("Brightness (log2) that needs no change.")]
    public float normal = -1.9f;

    [Header("Sharpness")]
    [Range(0, 1)] public float sharpen = 0.3f;

    [Header("Set up by the scene builder")]
    public Camera cam;
    public Material material;
    public ComputeShader measure;

    public float Measured { get; private set; }
    public float Change { get; private set; }

    RaysPass raysPass;
    MeasurePass measurePass;
    ColorAdjustments colour;
    GraphicsBuffer sums;
    Action<AsyncGPUReadbackRequest> got;
    float baseExposure;
    bool asked, known;
    int wait;

    static readonly int SunSpot = Shader.PropertyToID("_SunSpot"), RayStep = Shader.PropertyToID("_RayStep"), TrueSun = Shader.PropertyToID("_TrueSun"), SkyGlow = Shader.PropertyToID("_SkyGlow");

    void OnEnable()
    {
        raysPass = new RaysPass { material = material, renderPassEvent = RenderPassEvent.AfterRenderingTransparents + 2 };
        raysPass.ConfigureInput(ScriptableRenderPassInput.Depth);
        sums = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 16, 16);
        measurePass = new MeasurePass { shader = measure, sums = sums, renderPassEvent = RenderPassEvent.AfterRenderingTransparents + 3 };
        got = Got;
        var volume = GetComponent<Volume>();
        if (volume && volume.profile.TryGet(out colour)) baseExposure = colour.postExposure.value;       // .profile is a copy: the file never changes
        var data = cam.GetUniversalAdditionalCameraData();
        data.taaSettings.contrastAdaptiveSharpening = sharpen;
        data.dithering = true;                                                                           // no stripes in the sky
        RenderPipelineManager.beginCameraRendering += AddPasses;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= AddPasses;
        AsyncGPUReadback.WaitAllRequests();
        sums?.Release();
        sums = null;
        if (colour) colour.postExposure.value = baseExposure;
    }

    void AddPasses(ScriptableRenderContext context, Camera c)
    {
        if (c != cam) return;
        var r = c.GetUniversalAdditionalCameraData().scriptableRenderer;
        if (raysPass.on && material) r.EnqueuePass(raysPass);
        if (measurePass.on && measure) r.EnqueuePass(measurePass);
    }

    void LateUpdate()
    {
        // Where the sun is on the screen
        Vector4 sun = Shader.GetGlobalVector(TrueSun);
        Vector3 v = cam.WorldToViewportPoint(cam.transform.position + (Vector3)sun * 10000f);
        float off = Mathf.Max(Mathf.Max(-v.x, v.x - 1f), Mathf.Max(-v.y, v.y - 1f)), up = Mathf.Clamp01((sun.y + 0.03f) / 0.06f);
        float ray = v.z > 0f ? rays * up * Mathf.Clamp01(1f - off / 0.45f) : 0f;
        raysPass.on = ray > 0.005f && Shader.GetGlobalVector(SkyGlow).x > 0.02f;
        if (raysPass.on) raysPass.spot = new Vector4(v.x, v.y, ray * 0.55f, flare * up * Mathf.Clamp01(1f - off / 0.05f));

        if (!colour) return;
        measurePass.on = adapt > 0f && !asked && ++wait >= 3;
        float want = known ? Mathf.Clamp((normal - Measured) * adapt, -darkest, brightest) : 0f;
        Change = Mathf.Lerp(Change, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(seconds, 0.05f)));
        colour.postExposure.Override(baseExposure + Change);
        if (measurePass.done)
        {
            measurePass.done = false;
            asked = true; wait = 0;
            AsyncGPUReadback.Request(sums, got);
        }
    }

    void Got(AsyncGPUReadbackRequest r)
    {
        asked = false;
        if (r.hasError || sums == null) return;
        NativeArray<Vector4> a = r.GetData<Vector4>();
        float sum = 0f, all = 0f;
        for (int i = 0; i < a.Length; i++) { sum += a[i].x; all += a[i].y; }
        if (all <= 0f || float.IsNaN(sum)) return;
        Measured = sum / all;
        if (!known) { known = true; Change = Mathf.Clamp((normal - Measured) * adapt, -darkest, brightest); }
    }

    class RaysPass : ScriptableRenderPass
    {
        public Material material;
        public Vector4 spot;
        public bool on;
        class Data { public Material material; public TextureHandle source; public Vector4 spot, step; public int pass; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var camera = frame.Get<UniversalCameraData>();
            if (res.isActiveTargetBackBuffer || !res.cameraDepthTexture.IsValid()) return;
            var desc = camera.cameraTargetDescriptor;
            float wide = desc.width / (float)desc.height;
            int cut = Mathf.Clamp(Mathf.RoundToInt(desc.height / 300f), 2, 6);
            desc.width = Mathf.Max(1, desc.width / cut); desc.height = Mathf.Max(1, desc.height / cut);
            desc.msaaSamples = 1; desc.depthStencilFormat = GraphicsFormat.None; desc.graphicsFormat = GraphicsFormat.R16_SFloat;
            TextureHandle a = UniversalRenderer.CreateRenderGraphTexture(graph, desc, "_SunRaysA", false, FilterMode.Bilinear);
            TextureHandle b = UniversalRenderer.CreateRenderGraphTexture(graph, desc, "_SunRaysB", false, FilterMode.Bilinear);
            Step(graph, "Sun Sky", 0, a, a, res.cameraDepthTexture, 0f, wide);
            Step(graph, "Sun Smear", 1, a, b, default, 0.09f, wide);
            Step(graph, "Sun Smear Far", 1, b, a, default, 0.95f, wide);
            Step(graph, "Sun Rays", 2, a, res.activeColorTexture, res.cameraDepthTexture, 0f, wide);
        }

        void Step(RenderGraph graph, string name, int pass, TextureHandle from, TextureHandle to, TextureHandle depth, float step, float wide)
        {
            using var b = graph.AddRasterRenderPass<Data>(name, out var d);
            d.material = material; d.source = from; d.spot = spot; d.step = new Vector4(step, wide, 0, 0); d.pass = pass;
            if (pass != 0) b.UseTexture(from);
            if (depth.IsValid()) b.UseTexture(depth);
            b.UseAllGlobalTextures(true);
            b.AllowGlobalStateModification(true);
            b.SetRenderAttachment(to, 0);
            b.SetRenderFunc(static (Data p, RasterGraphContext c) =>
            {
                c.cmd.SetGlobalVector(SunSpot, p.spot);
                c.cmd.SetGlobalVector(RayStep, p.step);
                if (p.pass == 0) Blitter.BlitTexture(c.cmd, new Vector4(1, 1, 0, 0), p.material, 0);
                else Blitter.BlitTexture(c.cmd, p.source, new Vector4(1, 1, 0, 0), p.material, p.pass);
            });
        }
    }

    class MeasurePass : ScriptableRenderPass
    {
        public ComputeShader shader;
        public GraphicsBuffer sums;
        public bool on, done;
        class Data { public ComputeShader shader; public GraphicsBuffer sums; public TextureHandle picture; public Vector4 size; }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var camera = frame.Get<UniversalCameraData>();
            if (res.isActiveTargetBackBuffer) return;
            using var b = graph.AddComputePass<Data>("Brightness", out var d);
            d.shader = shader; d.sums = sums; d.picture = res.activeColorTexture;
            d.size = new Vector4(camera.cameraTargetDescriptor.width, camera.cameraTargetDescriptor.height, 0, 0);
            b.UseTexture(d.picture);
            b.AllowPassCulling(false);
            b.SetRenderFunc(static (Data p, ComputeGraphContext c) =>
            {
                c.cmd.SetComputeVectorParam(p.shader, "_PictureSize", p.size);
                c.cmd.SetComputeTextureParam(p.shader, 0, "_Picture", p.picture);
                c.cmd.SetComputeBufferParam(p.shader, 0, "_Sums", p.sums);
                c.cmd.DispatchCompute(p.shader, 0, 1, 1, 1);
            });
            done = true;
        }
    }
}
