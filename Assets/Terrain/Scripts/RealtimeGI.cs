using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// Realtime global illumination: light that bounces off things onto other things, worked out again every frame.
// Runs before the world is drawn. Shaders read the result from _GITex (colour = bounced light, alpha = how much sky is seen).
public class RealtimeGI : MonoBehaviour
{
    public Camera cam;
    public ComputeShader shader;
    [Tooltip("Unity's own corner darkening, switched off while this is on: it would darken twice.")] public ScriptableRendererFeature darkCorners;
    [Tooltip("Furthest a light ray looks, in metres.")] public float rayLength = 60f;
    [Range(1, 8)] public int rays = 3;
    [Range(0f, 2f)] public float bounce = 1.3f;

    public static bool On = true;
    TracePass trace;
    KeepPass keep;
    static GlobalKeyword keyword;

    class Shared
    {
        public RTHandle color, gi, giOld, depthNow, depthOld;
        public Matrix4x4 oldVP;
        public bool valid;
        public int frame, lastFrame = -10;
        public Camera cam;
        public void Release() { color?.Release(); gi?.Release(); giOld?.Release(); depthNow?.Release(); depthOld?.Release(); color = gi = giOld = depthNow = depthOld = null; valid = false; }
    }
    readonly Shared shared = new Shared();

    void OnEnable()
    {
        keyword = GlobalKeyword.Create("_REALTIME_GI");
        trace = new TracePass { owner = this, s = shared, renderPassEvent = RenderPassEvent.AfterRenderingPrePasses + 1 };
        trace.ConfigureInput(ScriptableRenderPassInput.Depth);
        keep = new KeepPass { owner = this, s = shared, renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing };
        RenderPipelineManager.beginCameraRendering += Add;
        FloatingOrigin.Shifted += Shift;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= Add;
        FloatingOrigin.Shifted -= Shift;
        Shader.SetKeyword(keyword, false);
        shared.Release();
        if (darkCorners) darkCorners.SetActive(true);
    }

    void Shift(Vector3 d) => shared.oldVP *= Matrix4x4.Translate(-d);

    void Update()
    {
        if (darkCorners && darkCorners.isActive == On) darkCorners.SetActive(!On);
    }

    void Add(ScriptableRenderContext context, Camera c)
    {
        bool use = On && shader && (cam ? c == cam : c.cameraType == CameraType.Game);
        Shader.SetKeyword(keyword, use);
        if (!use) return;
        var r = c.GetUniversalAdditionalCameraData().scriptableRenderer;
        r.EnqueuePass(trace);
        r.EnqueuePass(keep);
    }

    static System.Reflection.PropertyInfo irradiance = typeof(UniversalResourceData).GetProperty("irradianceTexture", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    class TracePass : ScriptableRenderPass
    {
        public RealtimeGI owner;
        public Shared s;
        class Data
        {
            public ComputeShader cs;
            public TextureHandle depth, color, gi, giOld, depthNow, depthOld, a, b, full, irr;
            public Matrix4x4 vp, oldVP, view, proj;
            public Vector4 size, fullSize, lens, opts, top, bottom, zParams;
        }

        public override void RecordRenderGraph(RenderGraph g, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            var cam = frame.Get<UniversalCameraData>();
            var d = cam.cameraTargetDescriptor;
            int fw = d.width, fh = d.height, w = (fw + 1) / 2, h = (fh + 1) / 2;
            if (s.cam != cam.camera) { s.valid = false; s.cam = cam.camera; }
            var half = new RenderTextureDescriptor(w, h, GraphicsFormat.R16G16B16A16_SFloat, 0) { enableRandomWrite = true, msaaSamples = 1 };
            bool made = RenderingUtils.ReAllocateHandleIfNeeded(ref s.gi, half, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "GI now");
            RenderingUtils.ReAllocateHandleIfNeeded(ref s.giOld, half, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "GI before");
            half.graphicsFormat = GraphicsFormat.B10G11R11_UFloatPack32;
            RenderingUtils.ReAllocateHandleIfNeeded(ref s.color, half, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "GI last picture");
            half.graphicsFormat = GraphicsFormat.R32_SFloat;
            RenderingUtils.ReAllocateHandleIfNeeded(ref s.depthNow, half, FilterMode.Point, TextureWrapMode.Clamp, name: "GI depth now");
            RenderingUtils.ReAllocateHandleIfNeeded(ref s.depthOld, half, FilterMode.Point, TextureWrapMode.Clamp, name: "GI depth before");
            if (made || Time.frameCount - s.lastFrame > 4) s.valid = false;
            (s.gi, s.giOld) = (s.giOld, s.gi);
            (s.depthNow, s.depthOld) = (s.depthOld, s.depthNow);

            Matrix4x4 view = cam.GetViewMatrix(), proj = cam.GetProjectionMatrix(), vp = GL.GetGPUProjectionMatrix(proj, false) * view;
            using var b = g.AddUnsafePass<Data>("Realtime GI", out var p);
            p.cs = owner.shader;
            p.depth = res.cameraDepthTexture;
            p.color = g.ImportTexture(s.color); p.gi = g.ImportTexture(s.gi); p.giOld = g.ImportTexture(s.giOld);
            p.depthNow = g.ImportTexture(s.depthNow); p.depthOld = g.ImportTexture(s.depthOld);
            var td = new TextureDesc(w, h) { format = GraphicsFormat.R16G16B16A16_SFloat, enableRandomWrite = true, name = "GI work" };
            p.a = g.CreateTexture(td); p.b = g.CreateTexture(td);
            td.width = fw; td.height = fh; td.name = "GI";
            p.full = g.CreateTexture(td);
            td.format = GraphicsFormat.B10G11R11_UFloatPack32; td.name = "GI light";
            p.irr = g.CreateTexture(td);
            p.vp = vp; p.oldVP = s.valid ? s.oldVP : vp; p.view = view; p.proj = proj;
            p.size = new Vector4(w, h, 1f / w, 1f / h); p.fullSize = new Vector4(fw, fh, 1f / fw, 1f / fh);
            p.lens = new Vector4(1f / proj.m00, 1f / proj.m11, s.frame++, s.valid ? 1 : 0);
            p.opts = new Vector4(owner.rayLength, owner.rays, 1, owner.bounce);
            p.top = Shader.GetGlobalVector("_AmbientTop"); p.bottom = Shader.GetGlobalVector("_AmbientBottom");
            b.UseTexture(p.depth); b.UseTexture(p.color); b.UseTexture(p.gi, AccessFlags.ReadWrite); b.UseTexture(p.giOld);
            b.UseTexture(p.depthNow, AccessFlags.ReadWrite); b.UseTexture(p.depthOld); b.UseTexture(p.a, AccessFlags.ReadWrite); b.UseTexture(p.b, AccessFlags.ReadWrite);
            b.UseTexture(p.full, AccessFlags.Write); b.UseTexture(p.irr, AccessFlags.Write);
            b.AllowPassCulling(false);
            b.AllowGlobalStateModification(true);
            b.SetGlobalTextureAfterPass(p.full, Shader.PropertyToID("_GITex"));
            b.SetRenderFunc((Data q, UnsafeGraphContext c) => Run(q, CommandBufferHelpers.GetNativeCommandBuffer(c.cmd)));
            irradiance?.SetValue(res, p.irr);
            s.oldVP = vp; s.lastFrame = Time.frameCount;
        }

        static void Run(Data q, CommandBuffer cmd)
        {
            var cs = q.cs;
            cmd.SetComputeMatrixParam(cs, "_IVP", q.vp.inverse);
            cmd.SetComputeMatrixParam(cs, "_OldVP", q.oldVP);
            cmd.SetComputeMatrixParam(cs, "_ViewM", q.view);
            cmd.SetComputeVectorParam(cs, "_Size", q.size);
            cmd.SetComputeVectorParam(cs, "_FullSize", q.fullSize);
            cmd.SetComputeVectorParam(cs, "_Lens", q.lens);
            cmd.SetComputeVectorParam(cs, "_Opts", q.opts);
            cmd.SetComputeVectorParam(cs, "_Top", q.top);
            cmd.SetComputeVectorParam(cs, "_Bottom", q.bottom);
            int gx = ((int)q.size.x + 7) / 8, gy = ((int)q.size.y + 7) / 8;

            int k = cs.FindKernel("Trace");
            cmd.SetComputeTextureParam(cs, k, "_Depth", q.depth); cmd.SetComputeTextureParam(cs, k, "_Color", q.color); cmd.SetComputeTextureParam(cs, k, "_Out", q.a);
            cmd.DispatchCompute(cs, k, gx, gy, 1);

            k = cs.FindKernel("Mix");
            cmd.SetComputeTextureParam(cs, k, "_Depth", q.depth); cmd.SetComputeTextureParam(cs, k, "_In", q.a); cmd.SetComputeTextureParam(cs, k, "_Old", q.giOld);
            cmd.SetComputeTextureParam(cs, k, "_OldDepth", q.depthOld); cmd.SetComputeTextureParam(cs, k, "_OutDepth", q.depthNow); cmd.SetComputeTextureParam(cs, k, "_Out", q.gi);
            cmd.DispatchCompute(cs, k, gx, gy, 1);

            k = cs.FindKernel("Smooth");
            TextureHandle from = q.gi, to = q.a;
            for (int i = 0; i < 3; i++)
            {
                cmd.SetComputeVectorParam(cs, "_Opts", new Vector4(q.opts.x, q.opts.y, 1 << i, q.opts.w));
                cmd.SetComputeTextureParam(cs, k, "_Depth", q.depth); cmd.SetComputeTextureParam(cs, k, "_In", from); cmd.SetComputeTextureParam(cs, k, "_Out", to);
                cmd.DispatchCompute(cs, k, gx, gy, 1);
                (from, to) = (to, i == 0 ? q.b : from);
            }
            k = cs.FindKernel("Grow");
            cmd.SetComputeTextureParam(cs, k, "_Depth", q.depth); cmd.SetComputeTextureParam(cs, k, "_In", from);
            cmd.SetComputeTextureParam(cs, k, "_Full", q.full); cmd.SetComputeTextureParam(cs, k, "_Irradiance", q.irr);
            cmd.DispatchCompute(cs, k, ((int)q.fullSize.x + 7) / 8, ((int)q.fullSize.y + 7) / 8, 1);
        }
    }

    class KeepPass : ScriptableRenderPass
    {
        public RealtimeGI owner;
        public Shared s;
        class Data { public ComputeShader cs; public TextureHandle from, to; public Vector4 size; }

        public override void RecordRenderGraph(RenderGraph g, ContextContainer frame)
        {
            if (s.color == null) return;
            var res = frame.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer) return;
            using var b = g.AddUnsafePass<Data>("Keep picture for GI", out var p);
            p.cs = owner.shader; p.from = res.activeColorTexture; p.to = g.ImportTexture(s.color);
            int w = s.color.rt.width, h = s.color.rt.height;
            p.size = new Vector4(w, h, 1f / w, 1f / h);
            b.UseTexture(p.from); b.UseTexture(p.to, AccessFlags.Write);
            b.AllowPassCulling(false);
            b.SetRenderFunc((Data q, UnsafeGraphContext c) =>
            {
                var cmd = CommandBufferHelpers.GetNativeCommandBuffer(c.cmd);
                int k = q.cs.FindKernel("History");
                cmd.SetComputeVectorParam(q.cs, "_Size", q.size);
                cmd.SetComputeTextureParam(q.cs, k, "_Color", q.from); cmd.SetComputeTextureParam(q.cs, k, "_Out", q.to);
                cmd.DispatchCompute(q.cs, k, ((int)q.size.x + 7) / 8, ((int)q.size.y + 7) / 8, 1);
            });
            s.valid = true;
        }
    }
}
