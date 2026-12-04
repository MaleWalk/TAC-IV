using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

// Draws the water of rivers close to the camera, and keeps three small maps of them for the ground and grass shaders (see Rivers.hlsl).
// A job on another thread makes the list when the camera has moved a bit. The list keeps its own origin, like the one in TownRenderer.
[DefaultExecutionOrder(97)]                      // before the ground
public class RiverRenderer : MonoBehaviour
{
    const int Most = 16384, MapSize = 1024;
    const float Near = 11800f, Furthest = 45000f, Refresh = 250f, NearTexel = 4f, MidTexel = 16f, FarTexel = 64f;

    public Camera cam;
    public Material material;

    // Same layout as Piece in River.shader
    struct Piece { public float2 a, b, sideA, sideB; public float levelA, levelB, halfA, halfB, distance, fadeA, fadeB, slopeA, slopeB; public float4 bed; }

    [BurstCompile(CompileSynchronously = true)]
    struct FindJob : IJob
    {
        public double2 here, origin;
        public float range;
        [ReadOnly] public NativeArray<Rivers.DrawInfo> draw;
        public NativeList<Piece> pieces;

        public void Execute()
        {
            ref RiverData r = ref Rivers.Raw;
            for (int i = 0; i < r.segs.Length && pieces.Length < Most; i++)
            {
                RiverSeg s = r.segs[i];
                float far = (float)math.distancesq((double2)s.a, here);
                if (far > range * range) continue;
                Rivers.DrawInfo w = draw[i];
                if (far > Near * Near && math.max(s.halfA, s.halfB) < FarTexel * 0.25f) continue;      // too thin for the widest map
                pieces.Add(new Piece
                {
                    a = (float2)((double2)s.a - origin), b = (float2)((double2)s.b - origin), sideA = w.sideA, sideB = w.sideB, levelA = s.levelA, levelB = s.levelB,
                    halfA = s.halfA, halfB = s.halfB, distance = w.distance, fadeA = w.fadeA, fadeB = w.fadeB, slopeA = w.slopeA, slopeB = w.slopeB, bed = w.bed
                });
            }
        }
    }

    NativeList<Piece> pieces;
    JobHandle job;
    bool busy;
    ComputeBuffer buffer;
    MaterialPropertyBlock props;
    RenderTexture nearMap, midMap, farMap, mapDepth;
    CommandBuffer commands;
    Texture2D ripples;
    double2 builtAt = double.MaxValue, jobAt, jobOrigin, origin;
    float range;

    public int Drawn { get; private set; }

    void Awake()
    {
        buffer = new ComputeBuffer(Most, 84);
        props = new MaterialPropertyBlock();
        props.SetBuffer("_Pieces", buffer);
        pieces = new NativeList<Piece>(Most, Allocator.Persistent);
        RenderTexture Make(string name)
        {
            var t = new RenderTexture(MapSize, MapSize, 0, GraphicsFormat.R32G32B32A32_SFloat) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.Create();
            return t;
        }
        nearMap = Make("Rivers near"); midMap = Make("Rivers"); farMap = Make("Rivers far");
        mapDepth = new RenderTexture(MapSize, MapSize, GraphicsFormat.None, GraphicsFormat.D32_SFloat) { name = "Rivers depth" };
        mapDepth.Create();
        commands = new CommandBuffer { name = "River maps" };
        ripples = SurfaceTextures.Ripples(512);
        Shader.SetGlobalTexture("_Ripples", ripples);
        Shader.SetGlobalTexture("_RiverNear", nearMap);
        Shader.SetGlobalTexture("_RiverMid", midMap);
        Shader.SetGlobalTexture("_RiverFar", farMap);
        NoMaps();
    }

    static void NoMaps()
    {
        foreach (var n in new[] { "_RiverNearWindow", "_RiverMidWindow", "_RiverFarWindow" }) Shader.SetGlobalVector(n, Vector4.zero);
    }

    void OnDestroy()
    {
        job.Complete();
        pieces.Dispose();
        buffer?.Release();
        commands?.Release();
        NoMaps();
        Destroy(nearMap); Destroy(midMap); Destroy(farMap); Destroy(mapDepth); Destroy(ripples);
    }

    void LateUpdate()
    {
        Shader.SetGlobalVector("_RiverRules", new Vector4(Rivers.Raw.real, Time.time % 3600f, 0, 0));
        if (Rivers.Count == 0) return;
        var o = FloatingOrigin.Instance;
        double2 here = o.ToMap(cam.transform.position).xz;
        float want = Mathf.Clamp(WorldWeather.FogDistance, Near, Furthest);      // further when high up
        bool lost = math.any(math.abs(here - builtAt) > 1800f);
        if (busy && (job.IsCompleted || lost))
        {
            job.Complete();
            busy = false;
            Take();
        }
        if (!busy && (lost || math.any(math.abs(here - builtAt) > Refresh) || want > range * 1.15f || want < range * 0.75f))
        {
            range = Mathf.Min(want * 1.05f, Furthest);
            jobAt = here; jobOrigin = new double2(o.X, o.Z);
            pieces.Clear();
            job = new FindJob { here = here, origin = jobOrigin, range = range + Refresh, draw = Rivers.Draw, pieces = pieces }.Schedule();
            JobHandle.ScheduleBatchedJobs();
            busy = true;
            if (lost) { job.Complete(); busy = false; Take(); }
        }

        float2 d = (float2)(origin - new double2(o.X, o.Z));
        var shift = new Vector4(d.x, 0, d.y, 0);
        Shader.SetGlobalVector("_RiverShift", shift);
        if (Drawn == 0) return;
        var rp = new RenderParams(material)
        {
            worldBounds = new Bounds(cam.transform.position, Vector3.one * 60000f), matProps = props,
            shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, Drawn);
    }

    void Take()
    {
        builtAt = jobAt; origin = jobOrigin;
        Drawn = pieces.Length;
        if (Drawn > 0) buffer.SetData(pieces.AsArray(), 0, 0, Drawn);
        commands.Clear();
        Vector4 near = Map(nearMap, NearTexel), mid = Map(midMap, MidTexel), far = Map(farMap, FarTexel);
        Graphics.ExecuteCommandBuffer(commands);
        Shader.SetGlobalVector("_RiverNearWindow", near);
        Shader.SetGlobalVector("_RiverMidWindow", mid);
        Shader.SetGlobalVector("_RiverFarWindow", far);
    }

    // Draws the rivers as seen from above: how far every spot is from the water and the stony bed, and how high the water is.
    float4 Map(RenderTexture map, float texel)
    {
        float size = MapSize * texel;
        float2 corner = (float2)(math.floor((builtAt - size * 0.5f) / texel) * texel - origin);
        var window = new float4(corner, size, 1f / size);
        commands.SetRenderTarget(map.colorBuffer, mapDepth.depthBuffer);
        commands.ClearRenderTarget(true, true, new Color(1000f, -1000f, 1000f, 0f), 1f);
        if (Drawn == 0) return window;
        commands.SetGlobalVector("_MapWindow", new Vector4(corner.x, corner.y, size, texel));
        foreach (var pass in new[] { "Map", "MapBed" })
            commands.DrawProcedural(Matrix4x4.identity, material, material.FindPass(pass), MeshTopology.Triangles, 6, Drawn, props);
        return window;
    }
}
