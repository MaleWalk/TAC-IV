using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// Remembers how far away everything in the last picture was, so trees behind buildings, hills and other trees can be skipped.
// The picture is kept small: every spot holds the farthest distance under it, so nothing that shows through a gap is skipped.
public class TreeHiding : ScriptableRenderPass
{
    public const int Width = 256, Height = 128, Levels = 8;

    readonly ComputeShader shader;
    readonly int first, down;
    readonly Camera cam;
    readonly RenderTexture map;
    readonly RTHandle handle;
    Matrix4x4 view;                     // how the last picture was seen
    Vector3 eye;
    double originX, originZ;
    int seenFrame = -10;

    public bool on = true;

    class Data { public TextureHandle depth, map; public Vector4 size; }

    public TreeHiding(ComputeShader shader, Camera cam)
    {
        this.shader = shader; this.cam = cam;
        first = shader.FindKernel("HideFirst"); down = shader.FindKernel("HideDown");
        map = new RenderTexture(Width, Height, 0, RenderTextureFormat.RFloat) { useMipMap = true, autoGenerateMips = false, enableRandomWrite = true, filterMode = FilterMode.Point, name = "Tree hiding" };
        map.Create();
        handle = RTHandles.Alloc(map);
        ConfigureInput(ScriptableRenderPassInput.Depth);
        renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
        RenderPipelineManager.beginCameraRendering += Begin;
    }

    public void Release()
    {
        RenderPipelineManager.beginCameraRendering -= Begin;
        handle?.Release();
        if (map) { map.Release(); Object.Destroy(map); }
    }

    void Begin(ScriptableRenderContext context, Camera c)
    {
        if (on && c == cam && !c.stereoEnabled) c.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
    }

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
    {
        var resources = frame.Get<UniversalResourceData>();
        var camera = frame.Get<UniversalCameraData>();
        if (!resources.cameraDepthTexture.IsValid()) return;
        using var b = graph.AddComputePass<Data>("Tree hiding", out var d);
        d.depth = resources.cameraDepthTexture;
        d.map = graph.ImportTexture(handle);
        d.size = new Vector4(camera.cameraTargetDescriptor.width, camera.cameraTargetDescriptor.height, 0, 0);
        b.UseTexture(d.depth);
        b.UseTexture(d.map, AccessFlags.ReadWrite);
        b.AllowPassCulling(false);
        b.SetRenderFunc((Data p, ComputeGraphContext c) =>
        {
            c.cmd.SetComputeVectorParam(shader, "_HideSize", p.size);
            c.cmd.SetComputeTextureParam(shader, first, "_HideDepth", p.depth);
            c.cmd.SetComputeTextureParam(shader, first, "_HideOut", p.map, 0);
            c.cmd.DispatchCompute(shader, first, Width / 8, Height / 8, 1);
            for (int m = 1; m < Levels; m++)
            {
                c.cmd.SetComputeTextureParam(shader, down, "_HideIn", p.map, m - 1);
                c.cmd.SetComputeTextureParam(shader, down, "_HideOut", p.map, m);
                c.cmd.DispatchCompute(shader, down, Mathf.Max(1, (Width >> m) / 8), Mathf.Max(1, (Height >> m) / 8), 1);
            }
        });
        view = GL.GetGPUProjectionMatrix(cam.projectionMatrix, true) * cam.worldToCameraMatrix;
        eye = cam.transform.position;
        originX = FloatingOrigin.Instance.X; originZ = FloatingOrigin.Instance.Z;
        seenFrame = Time.frameCount;
    }

    // Tells the tree picker what is known. Nothing is hidden right after a jump to another place.
    public void Use(int kernel, Vector3 now)
    {
        var o = FloatingOrigin.Instance;
        var moved = new Vector3((float)(o.X - originX), 0f, (float)(o.Z - originZ));
        bool good = on && Time.frameCount - seenFrame <= 1 && (now + moved - eye).sqrMagnitude < 30f * 30f;
        shader.SetTexture(kernel, "_HideMap", map);
        shader.SetMatrix("_HideView", view * Matrix4x4.Translate(moved));
        shader.SetVector("_HideOn", new Vector4(good ? 1f : 0f, 0, 0, 0));
    }
}
