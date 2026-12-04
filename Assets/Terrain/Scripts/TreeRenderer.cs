using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

public struct TreeData
{
    public float3 pos;             // x, z from the cell corner; y = real height
    public uint packed;            // kind (bits 0-7), size (8-15), turn (16-23), random (24-31)
}

// Plants one 256 m cell. The same cell always gets the same trees.
[BurstCompile(CompileSynchronously = true)]
public struct PlantJob : IJob
{
    public const int Side = 32, MaxTrees = Side * Side;
    public const float CellSize = 256f;
    public TerrainGenSettings settings;
    public int cx, cz;
    [WriteOnly] public NativeArray<TreeData> output;
    public NativeArray<int> count;

    public void Execute()
    {
        var rng = new Unity.Mathematics.Random(math.hash(new int3(cx, cz, settings.seed)) | 1u);
        double ox = cx * (double)CellSize, oz = cz * (double)CellSize;
        float3 climate = TerrainGen.Climate(ox + 128, oz + 128, settings);
        int n = 0;
        const float step = CellSize / Side;
        for (int i = 0; i < MaxTrees; i++)
        {
            float2 local = (new float2(i % Side, i / Side) + rng.NextFloat2()) * step;
            float roll = rng.NextFloat(), pick = rng.NextFloat(), sizeRoll = rng.NextFloat();
            uint bits = rng.NextUInt();
            double2 p = new double2(ox + local.x, oz + local.y);

            // Cheap test first: skip spots no height could turn into forest.
            float sparse = 0.02f;
            if (settings.map == 1)
            {
                float4 cover = TaiwanMap.Cover(p.x, p.y, 2f);
                climate.z = (cover.x - 0.42f) * 0.55f - (climate.y - 0.45f) * 1.3f;
                sparse = cover.w < -0.3f ? 0f : 0.02f * (1f - 0.8f * cover.y) * (1f - 0.9f * math.saturate(cover.w));      // few in fields and on stones, none in ponds
            }
            float most = math.max(sparse, TerrainGen.Forest(p, climate.x, climate.y, climate.z, 1e6f, 0f));
            if (roll > most) continue;

            if (Rivers.BankDistance(p.x, p.y, out _) < 6f) continue;
            if (Towns.RoadEdge(p.x, p.y, true) < 7f || Towns.NearBuilding(p.x, p.y, 3.5f)) continue;
            float h = TerrainGen.Height(p.x, p.y, settings);
            float above = h - settings.seaLevel;
            if (above < 4f || Towns.InCut(p.x, p.y, h) || Towns.UnderWires(p.x, p.y, h)) continue;
            float temp = TerrainGen.Temperature(climate.x, h, settings.seaLevel);
            float forest = TerrainGen.Forest(p, temp, climate.y, climate.z, h, settings.seaLevel);
            float lone = temp > 0.2f ? sparse : 0f;
            if (roll > math.max(forest, lone)) continue;

            float sx = TerrainGen.Height(p.x + 3, p.y, settings, 4f) - h, sz = TerrainGen.Height(p.x, p.y + 3, settings, 4f) - h;
            if (sx * sx + sz * sz > 2.7f * 2.7f) continue;    // too steep (about 42 degrees)

            // A little randomness blends neighbouring biomes instead of leaving a hard line.
            float blend = (bits & 0xFFFFu) / 65535f - 0.5f;
            TreeKind wanted = Pick(temp + blend * 0.12f, climate.y + blend * 0.12f, above, pick);
            // Taiwan: woods of broad trees, with a grove of palms here and there
            if (settings.map == 1 && wanted == TreeKind.Palm && above > 8f + pick * 25f && TerrainGen.DetailNoise(p + 777.0, 256f) < 0.34f - 0.12f * blend) wanted = (bits & 7u) == 0u ? TreeKind.Palm : (bits & 8u) != 0u ? TreeKind.Oak : TreeKind.Shrub;
            int kind = (int)wanted;
            uint size = (uint)(sizeRoll * 255f);
            output[n++] = new TreeData
            {
                pos = new float3(local.x, h - 0.3f, local.y),
                packed = (uint)kind | (size << 8) | (bits & 0xFFFF0000u)
            };
        }
        count[0] = n;
    }

    static TreeKind Pick(float t, float m, float above, float r)
    {
        if (t > 0.56f)                                               // hot
        {
            if (above < 8f + r * 50f && m > 0.3f) return r < 0.6f ? TreeKind.Palm : TreeKind.Shrub;
            if (m < 0.3f) return r < 0.4f ? TreeKind.Cactus : TreeKind.Shrub;
            if (m < 0.52f) return r < 0.6f ? TreeKind.Acacia : TreeKind.Shrub;
            return r < 0.3f ? TreeKind.Palm : r < 0.85f ? TreeKind.Oak : TreeKind.Shrub;
        }
        if (t > 0.34f)                                               // mild
        {
            if (m < 0.3f) return r < 0.7f ? TreeKind.Shrub : TreeKind.Pine;
            return r < 0.5f ? TreeKind.Oak : r < 0.75f ? TreeKind.Birch : r < 0.9f ? TreeKind.Pine : TreeKind.Shrub;
        }
        return r < 0.6f ? TreeKind.Spruce : r < 0.9f ? TreeKind.Pine : TreeKind.Birch;   // cold
    }
}

// Keeps cells near the camera planted, then lets the GPU pick which trees to draw and how detailed.
[DefaultExecutionOrder(110)]
public class TreeRenderer : MonoBehaviour
{
    const int Pool = 2048, MaxVisible = 2048, Lods = TreeMeshes.Lods, Shadows = Lods - 1;
    static readonly int[] Capacity = { 4000, 30000, 150000, 600000 };

    public Camera cam;
    public Material material;
    public ComputeShader cullShader;
    [Tooltip("How far away trees are drawn, in metres. At most 5500.")]
    public float viewDistance = 5000f;
    public float closeDistance = 55f;
    public float nearDistance = 200f;
    public float middleDistance = 1200f;
    [Tooltip("How far away trees throw shadows, in metres. Same as the pipeline's shadow distance.")]
    public float shadowDistance = 1200f;
    public int maxJobs = 16;
    public int maxUploadsPerFrame = 24;

    class Cell { public int slot, count; }
    struct SlotInfo { public int count, cx, cz; public float lo, hi; }       // count 0 = unused
    class Pending { public JobHandle handle; public NativeArray<TreeData> data; public NativeArray<int> count; }
    struct Visible { public float2 offset; public int slot, count; }

    readonly Dictionary<Vector2Int, Cell> cells = new Dictionary<Vector2Int, Cell>();
    readonly Dictionary<Vector2Int, Pending> pending = new Dictionary<Vector2Int, Pending>();
    readonly Stack<int> freeSlots = new Stack<int>();
    readonly List<Vector2Int> temp = new List<Vector2Int>();
    readonly List<Vector2Int> order = new List<Vector2Int>();
    NativeArray<SlotInfo> slots;
    NativeArray<Visible> visible, casters;
    NativeArray<int> found;
    Vector2Int lastHere = new Vector2Int(int.MinValue, 0);
    readonly Plane[] planes = new Plane[6];
    readonly Vector4[] planeVectors = new Vector4[6];

    ComputeBuffer poolBuffer, visibleBuffer, shadowCellBuffer;
    readonly ComputeBuffer[] meshBuffers = new ComputeBuffer[Lods];
    readonly ComputeBuffer[] drawBuffers = new ComputeBuffer[Lods];
    readonly GraphicsBuffer[] args = new GraphicsBuffer[Lods];
    readonly MaterialPropertyBlock[] props = new MaterialPropertyBlock[Lods];
    static readonly int[] ShadowCapacity = { 4000, 16000, 120000 };
    readonly ComputeBuffer[] shadowBuffers = new ComputeBuffer[Shadows];
    readonly GraphicsBuffer[] shadowArgs = new GraphicsBuffer[Shadows];
    readonly MaterialPropertyBlock[] shadowProps = new MaterialPropertyBlock[Shadows];
    bool missingCells = true, wasLow;
    TreeHiding hiding;

    // Skip trees hidden behind other things.
    public bool Hide { get => hiding.on; set => hiding.on = value; }

    public int PlantedCells => cells.Count;
    public int PlantedTrees { get; private set; }
    public bool Busy => pending.Count > 0 || missingCells;

    // For tests and statistics: how many trees of each detail level were drawn. Slow.
    public uint[] ReadDrawCounts()
    {
        var result = new uint[Lods];
        var a = new uint[4];
        for (int l = 0; l < Lods; l++) { args[l].GetData(a); result[l] = a[1]; }
        return result;
    }

    void Start()
    {
        PlantTextures.Use();
        hiding = new TreeHiding(cullShader, cam);
        viewDistance = Mathf.Min(viewDistance, 5500f);          // what the pool has room for
        for (int i = Pool - 1; i >= 0; i--) freeSlots.Push(i);
        slots = new NativeArray<SlotInfo>(Pool, Allocator.Persistent);
        visible = new NativeArray<Visible>(MaxVisible, Allocator.Persistent);
        casters = new NativeArray<Visible>(MaxVisible, Allocator.Persistent);
        found = new NativeArray<int>(2, Allocator.Persistent);
        poolBuffer = new ComputeBuffer(Pool * PlantJob.MaxTrees, 16);
        visibleBuffer = new ComputeBuffer(MaxVisible, 16);
        shadowCellBuffer = new ComputeBuffer(MaxVisible, 16);
        for (int l = 0; l < Lods; l++)
        {
            var verts = TreeMeshes.Build(l, out int perTree);
            meshBuffers[l] = new ComputeBuffer(verts.Length, 48);
            meshBuffers[l].SetData(verts);
            drawBuffers[l] = new ComputeBuffer(Capacity[l], 16, ComputeBufferType.Append);
            args[l] = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.CopyDestination, 1, GraphicsBuffer.IndirectDrawArgs.size);
            args[l].SetData(new uint[] { (uint)perTree, 0, 0, 0 });
            props[l] = new MaterialPropertyBlock();
            props[l].SetBuffer("_TreeVerts", meshBuffers[l]);
            props[l].SetBuffer("_Trees", drawBuffers[l]);
            props[l].SetInt("_VertsPerTree", perTree);
            if (l == 0) continue;                   // shadows use the simpler shapes
            int s = l - 1;
            shadowBuffers[s] = new ComputeBuffer(ShadowCapacity[s], 16, ComputeBufferType.Append);
            shadowArgs[s] = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.CopyDestination, 1, GraphicsBuffer.IndirectDrawArgs.size);
            shadowArgs[s].SetData(new uint[] { (uint)perTree, 0, 0, 0 });
            shadowProps[s] = new MaterialPropertyBlock();
            shadowProps[s].SetBuffer("_TreeVerts", meshBuffers[l]);
            shadowProps[s].SetBuffer("_Trees", shadowBuffers[s]);
            shadowProps[s].SetInt("_VertsPerTree", perTree);
        }

        // Spiral-like list of cell offsets, nearest first.
        int r = Mathf.CeilToInt(viewDistance / PlantJob.CellSize);
        for (int z = -r; z <= r; z++)
            for (int x = -r; x <= r; x++)
                if (x * x + z * z <= r * r) order.Add(new Vector2Int(x, z));
        order.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
    }

    void OnDestroy()
    {
        hiding?.Release();
        foreach (var p in pending.Values) { p.handle.Complete(); p.data.Dispose(); p.count.Dispose(); }
        if (slots.IsCreated) { slots.Dispose(); visible.Dispose(); casters.Dispose(); found.Dispose(); }
        poolBuffer?.Release(); visibleBuffer?.Release(); shadowCellBuffer?.Release();
        for (int l = 0; l < Lods; l++) { meshBuffers[l]?.Release(); drawBuffers[l]?.Release(); args[l]?.Release(); }
        for (int s = 0; s < Shadows; s++) { shadowBuffers[s]?.Release(); shadowArgs[s]?.Release(); }
    }

    static readonly int[] OutIds = Ids("_Out", Lods), ShadowIds = Ids("_Shadow", Shadows);
    static int[] Ids(string name, int n)
    {
        var ids = new int[n];
        for (int i = 0; i < n; i++) ids[i] = Shader.PropertyToID(name + i);
        return ids;
    }

    void LateUpdate()
    {
        var origin = FloatingOrigin.Instance;
        var terrain = CDLODTerrain.Instance;
        if (!origin || !terrain) return;
        Vector3 c = cam.transform.position;
        double3 map = origin.ToMap(c);
        var here = new Vector2Int((int)math.floor(map.x / PlantJob.CellSize), (int)math.floor(map.z / PlantJob.CellSize));

        Stream(here, terrain, c.y - terrain.SurfaceHeight(c) < viewDistance);
        Pick(c, origin);
        if (found[0] > 0) Draw(c, found[0]);
        if (found[1] > 0) DrawShadows(c, found[1]);
    }

    void Stream(Vector2Int here, CDLODTerrain terrain, bool lowEnough)
    {
        // Forget far cells.
        if (here != lastHere)
        {
            float keep = viewDistance / PlantJob.CellSize + 2f;
            temp.Clear();
            foreach (var k in cells.Keys) if ((k - here).sqrMagnitude > keep * keep) temp.Add(k);
            foreach (var k in temp)
            {
                int slot = cells[k].slot;
                if (slot >= 0) { freeSlots.Push(slot); slots[slot] = default; }
                PlantedTrees -= cells[k].count;
                cells.Remove(k);
            }
            lastHere = here;
            missingCells = true;
        }

        // Collect finished cells.
        temp.Clear();
        foreach (var kv in pending)
            if (temp.Count < maxUploadsPerFrame && kv.Value.handle.IsCompleted) temp.Add(kv.Key);
        foreach (var k in temp)
        {
            var p = pending[k];
            pending.Remove(k);
            p.handle.Complete();
            int n = p.count[0];
            var cell = new Cell { slot = -1 };
            if (n > 0 && freeSlots.Count > 0)
            {
                cell.slot = freeSlots.Pop(); cell.count = n;
                var info = new SlotInfo { count = n, cx = k.x, cz = k.y, lo = float.MaxValue, hi = float.MinValue };
                for (int i = 0; i < n; i++)
                {
                    info.lo = Mathf.Min(info.lo, p.data[i].pos.y);
                    info.hi = Mathf.Max(info.hi, p.data[i].pos.y + 35f);
                }
                slots[cell.slot] = info;
                poolBuffer.SetData(p.data, 0, cell.slot * PlantJob.MaxTrees, n);
                PlantedTrees += n;
            }
            cells[k] = cell;
            p.data.Dispose(); p.count.Dispose();
        }

        // Start new ones.
        if (!missingCells && lowEnough == wasLow) return;          // everything around is planted
        wasLow = lowEnough;
        missingCells = false;
        if (!lowEnough) return;
        int limit = (int)(CDLODTerrain.MapSize / PlantJob.CellSize);
        foreach (var o in order)
        {
            var k = here + o;
            if (k.x < 0 || k.y < 0 || k.x >= limit || k.y >= limit || cells.ContainsKey(k) || pending.ContainsKey(k)) continue;
            missingCells = true;
            if (pending.Count >= maxJobs) break;
            if (terrain.MinMax.Get(2, k.x, k.y).y < terrain.settings.seaLevel) { cells[k] = new Cell { slot = -1 }; continue; }  // open sea
            var p = new Pending
            {
                data = new NativeArray<TreeData>(PlantJob.MaxTrees, Allocator.Persistent, NativeArrayOptions.UninitializedMemory),
                count = new NativeArray<int>(1, Allocator.Persistent)
            };
            p.handle = new PlantJob { settings = terrain.settings, cx = k.x, cz = k.y, output = p.data, count = p.count }.Schedule();
            pending[k] = p;
        }
        JobHandle.ScheduleBatchedJobs();
    }

    // Which cells can be seen, and which can throw a shadow you can see.
    [BurstCompile(CompileSynchronously = true)]
    struct PickJob : IJob
    {
        [ReadOnly] public NativeArray<SlotInfo> slots;
        [ReadOnly] public NativeArray<float4> planes;
        [WriteOnly] public NativeArray<Visible> visible, casters;
        public NativeArray<int> found;
        public double2 origin;
        public float3 cam, sun;
        public float view, fog, shadow;

        bool Inside(float3 lo, float3 hi)
        {
            for (int i = 0; i < 5; i++)                 // the far side is checked by distance
            {
                float4 p = planes[i];
                if (math.dot(p.xyz, math.select(lo, hi, p.xyz > 0f)) + p.w < 0f) return false;
            }
            return true;
        }

        public void Execute()
        {
            int n = 0, m = 0;
            for (int s = 0; s < slots.Length; s++)
            {
                SlotInfo c = slots[s];
                if (c.count == 0) continue;
                float2 at = (float2)(new double2(c.cx, c.cz) * PlantJob.CellSize - origin);
                float3 lo = new float3(at.x - 6f, c.lo, at.y - 6f), hi = new float3(at.x + PlantJob.CellSize + 6f, c.hi, at.y + PlantJob.CellSize + 6f);
                float3 to = math.max(0f, math.max(lo - cam, cam - hi));
                float d2 = math.dot(to, to), flat = math.length(to.xz);
                var v = new Visible { offset = at, slot = s, count = c.count };
                if (d2 < view * view && flat < fog && Inside(lo, hi)) visible[n++] = v;
                if (d2 < shadow * shadow)
                {
                    // Stretch the box along its shadow
                    float3 end = -sun * math.min(60f / math.max(sun.y, 0.1f), 400f);
                    if (Inside(lo + math.min(end, 0f), hi + math.max(end, 0f))) casters[m++] = v;
                }
            }
            found[0] = n; found[1] = m;
        }
    }

    void Pick(Vector3 c, FloatingOrigin origin)
    {
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        for (int i = 0; i < 6; i++) planeVectors[i] = new Vector4(planes[i].normal.x, planes[i].normal.y, planes[i].normal.z, planes[i].distance);
        var p = new NativeArray<float4>(6, Allocator.TempJob);
        for (int i = 0; i < 6; i++) p[i] = planeVectors[i];
        Vector3 sun = -WorldWeather.Instance.sun.transform.forward;
        new PickJob
        {
            slots = slots, planes = p, visible = visible, casters = casters, found = found, origin = new double2(origin.X, origin.Z),
            cam = c, sun = sun, view = viewDistance, fog = WorldWeather.FogDistance, shadow = shadowDistance
        }.Run();
        p.Dispose();
    }

    void DrawShadows(Vector3 c, int count)
    {
        shadowCellBuffer.SetData(casters, 0, 0, count);
        int k = cullShader.FindKernel("CullShadow");
        cullShader.SetBuffer(k, "_Pool", poolBuffer);
        cullShader.SetBuffer(k, "_Visible", shadowCellBuffer);
        cullShader.SetVector("_CamPos", c);
        cullShader.SetVector("_ShadowDistances", new Vector4(180f, shadowDistance, 45f, 0));
        for (int s = 0; s < Shadows; s++)
        {
            shadowBuffers[s].SetCounterValue(0);
            cullShader.SetBuffer(k, ShadowIds[s], shadowBuffers[s]);
        }
        cullShader.Dispatch(k, PlantJob.MaxTrees / 64, count, 1);
        for (int s = 0; s < 2; s++)
        {
            GraphicsBuffer.CopyCount(shadowBuffers[s], shadowArgs[s], 4);
            var rp = new RenderParams(material)
            {
                worldBounds = new Bounds(c, Vector3.one * 2f * shadowDistance), matProps = shadowProps[s],
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly, receiveShadows = false
            };
            Graphics.RenderPrimitivesIndirect(rp, MeshTopology.Triangles, shadowArgs[s]);
        }
    }

    void Draw(Vector3 c, int count)
    {
        visibleBuffer.SetData(visible, 0, 0, count);
        cullShader.SetBuffer(0, "_Pool", poolBuffer);
        cullShader.SetBuffer(0, "_Visible", visibleBuffer);
        cullShader.SetVectorArray("_Planes", planeVectors);
        cullShader.SetVector("_CamPos", c);
        cullShader.SetVector("_Distances", new Vector4(nearDistance, middleDistance, viewDistance, closeDistance));
        hiding.Use(0, c);
        for (int l = 0; l < Lods; l++)
        {
            drawBuffers[l].SetCounterValue(0);
            cullShader.SetBuffer(0, OutIds[l], drawBuffers[l]);
        }
        cullShader.Dispatch(0, PlantJob.MaxTrees / 64, count, 1);

        for (int l = 0; l < Lods; l++)
        {
            GraphicsBuffer.CopyCount(drawBuffers[l], args[l], 4);
            var rp = new RenderParams(material)
            {
                worldBounds = new Bounds(c, Vector3.one * 20000f), matProps = props[l],
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false
            };
            Graphics.RenderPrimitivesIndirect(rp, MeshTopology.Triangles, args[l]);
        }
    }
}
