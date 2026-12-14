using System.Collections;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

// CDLOD: one grid mesh. A quadtree picks which squares to draw each frame, all drawn instanced.
// LOD 0 = finest (1 m triangles). Node size at level L = LeafSize * 2^L. The map is 524 km wide.
[DefaultExecutionOrder(100)]                     // after the camera has moved
public class CDLODTerrain : MonoBehaviour
{
    public const int LeafSize = 64, LodCount = 14, MapSize = LeafSize << (LodCount - 1);
    const int GridQuads = 64, MaxNodes = 8192;
    const float BoundsPadding = 80f, MorphPortion = 0.7f;

    public Camera cam;
    public Material material;
    public TerrainGenSettings settings = TerrainGenSettings.Default;
    [Tooltip("Distance where the finest detail ends. Doubles for each level.")]
    public float firstRange = 560f;
    public int tileSlots = 512;
    public int maxTileJobs = 12;
    public int maxUploadsPerFrame = 6;
    [Tooltip("Map position placed at the Unity origin on start, in metres.")]
    public Vector2 startPosition = new Vector2(MapSize / 2, MapSize / 2);

    [Header("Rivers")]
    public bool rivers = true;
    [Tooltip("How much land must drain into a stream before it counts as a river. Smaller = more rivers.")]
    public float springSize = 220f;

    [Header("Towns, roads and power lines")]
    public bool towns = true;

    struct NodeData { public Vector2 offset; public float size, lod, morphStart, morphEnd; }

    public static CDLODTerrain Instance { get; private set; }
    public int NodeCount { get; private set; }
    public TerrainTileStreamer Streamer { get; private set; }
    public MinMaxPyramid MinMax { get; private set; }

    readonly float[] ranges = new float[LodCount];
    readonly float[] tileRadius = new float[TerrainTileStreamer.PinnedFromLevel];
    readonly NodeData[] nodes = new NodeData[MaxNodes];
    readonly Plane[] planes = new Plane[6];
    FloatingOrigin origin;
    float camHeight;

    // Camera height above the ground right below it (averaged over 800 m).
    public float CamHeight => camHeight;
    ComputeBuffer nodeBuffer;
    MaterialPropertyBlock props;
    Mesh grid;
    Texture2D climate, noise;
    bool warnedFull, prepared;

    void Awake()
    {
        Instance = this;
        // Below this, a node can reach past the next level's morph start, which opens cracks.
        float minRange = LeafSize * 2 * Mathf.Sqrt(2f) / MorphPortion;
        if (firstRange < minRange)
        {
            Debug.LogWarning($"firstRange raised to {minRange:0} m to avoid cracks.");
            firstRange = minRange;
        }
        if (!prepared) WorldLoader.RunNow(Prepare());
        nodeBuffer = new ComputeBuffer(MaxNodes, sizeof(float) * 6);
        props = new MaterialPropertyBlock();
        grid = BuildGrid(GridQuads);
        noise = SurfaceTextures.Noise(256);
        Shader.SetGlobalTexture("_GroundNoise", noise);
        foreach (var t in new[] { "_GroundColour", "_GroundShape" }) Shader.SetGlobalTexture(t, material.GetTexture(t));      // for the rocks too
    }

    // The slow part. A loading screen runs this step by step before switching the terrain on.
    public IEnumerator Prepare()
    {
        firstRange = Mathf.Max(firstRange, LeafSize * 2 * Mathf.Sqrt(2f) / MorphPortion);
        for (int i = 0; i < LodCount; i++) ranges[i] = firstRange * (1 << i);

        for (int k = 0; k < tileRadius.Length; k++) tileRadius[k] = ranges[k + 1] + (LeafSize << (k + 2)) * 1.5f;

        origin = FloatingOrigin.GetOrCreate();
        if (!origin.focus) origin.focus = cam.transform;
        origin.SetStart(startPosition.x, startPosition.y);

        Towns.Clear();
        TaiwanMap.Clear();
        if (settings.map == 1) yield return TaiwanMap.Load();
        WorldLoader.Say(0.02f, "Shaping mountains and rivers");
        yield return null;
        yield return Rivers.Build(settings, rivers, springSize);      // first: rivers change the ground height
        yield return TownBuilder.Build(settings, towns, startPosition);  // second: towns and roads level the ground
        WorldLoader.Say(0.80f, "Measuring the ground");
        yield return null;
        MinMax = new MinMaxPyramid(LodCount - 1);
        yield return MinMax.Build(LeafSize, BoundsPadding, settings);
        WorldLoader.Say(0.84f, null);
        yield return null;
        Streamer = new TerrainTileStreamer(settings, tileSlots, maxTileJobs, maxUploadsPerFrame);
        yield return Streamer.Finish();
        yield return BuildClimate();
        Ground.Begin();
        Publish(cam.transform.position);     // towns run before the terrain, so they need these in the first frame
        prepared = true;
    }

    IEnumerator BuildClimate()
    {
        int ClimateSize = settings.map == 1 ? 1024 : 2048;       // the real map has its own land cover (see TerrainTileStreamer)
        climate = new Texture2D(ClimateSize, ClimateSize, TextureFormat.RGBAHalf, false, true)
        { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        using (var data = new NativeArray<half4>(ClimateSize * ClimateSize, Allocator.Persistent))
        {
            yield return WorldLoader.Wait(new ClimateJob { settings = settings, dim = ClimateSize, output = data }.Schedule(data.Length, 2048));
            climate.SetPixelData(data, 0);
        }
        climate.Apply(false, true);
    }

    void OnDestroy()
    {
        Streamer?.Dispose();
        Ground.End();
        nodeBuffer?.Release();
        if (grid) Destroy(grid);
        if (climate) Destroy(climate);
        if (noise) Destroy(noise);
    }

    // Ground height at a Unity world position, including the sea bed. Within about half a metre of what is drawn nearby.
    public float GroundHeight(Vector3 world)
    {
        double3 p = origin.ToMap(world);
        return Ground.Floor(p.x, p.y, p.z, settings);
    }

    // Water height here: the river's if this spot is in a river, otherwise the sea's.
    public float WaterLevel(Vector3 world)
    {
        double3 p = origin.ToMap(world);
        return Ground.Water(p.x, p.z, settings.seaLevel);
    }

    // River current here in metres a second (Unity x, z). Zero on the sea and on land.
    public Vector2 Current(Vector3 world)
    {
        double3 p = origin.ToMap(world);
        float2 f = Rivers.Current(p.x, p.z);
        return new Vector2(f.x, f.y);
    }

    // Ground or water, whichever is higher.
    public float SurfaceHeight(Vector3 world)
    {
        double3 p = origin.ToMap(world);
        return Ground.Surface(p.x, p.y, p.z, settings);
    }

    // Values the ground, towns, trees and grass shaders share
    void Publish(Vector3 c)
    {
        Shader.SetGlobalVector("_Beach", settings.map == 1 ? new Vector4(0.7f, 2.2f) : new Vector4(2f, 7f));
        Shader.SetGlobalTexture("_ClimateMap", climate);
        Shader.SetGlobalVector("_TerrainOrigin", new Vector4(origin.X, origin.Z, 0, 0));
        Shader.SetGlobalVector("_TerrainCam", new Vector4(c.x, camHeight, c.z, firstRange));
    }

    void LateUpdate()
    {
        Vector3 c = cam.transform.position;

        // Distance = sideways distance plus ONE height for the whole frame. Neighbouring nodes then always
        // agree on distance, so edges match. The ground is averaged over a wide area so it changes smoothly.
        double3 map = origin.ToMap(c);
        camHeight = Mathf.Max(0f, c.y - Ground.Around(map.x, map.y, map.z, 400, settings));
        Streamer.Tick(map.x, map.z, camHeight, tileRadius);
        Publish(c);

        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        NodeCount = 0;
        Select(LodCount - 1, 0, 0, c);
        if (NodeCount == 0) return;

        nodeBuffer.SetData(nodes, 0, 0, NodeCount);
        props.SetBuffer("_Nodes", nodeBuffer);
        var rp = new RenderParams(material)
        {
            worldBounds = new Bounds(c, Vector3.one * 2e6f), matProps = props,
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderMeshPrimitives(rp, grid, 0, NodeCount);
    }

    void Select(int level, int gx, int gz, Vector3 c)
    {
        int size = LeafSize << level;
        float x0 = gx * size - origin.X, z0 = gz * size - origin.Z;
        float2 h = MinMax.Get(level, gx, gz);
        float dx = Mathf.Max(0f, Mathf.Max(x0 - c.x, c.x - x0 - size)), dz = Mathf.Max(0f, Mathf.Max(z0 - c.z, c.z - z0 - size));
        float away = dx * dx + dz * dz, fog = WorldWeather.FogDistance;
        if (away > fog * fog) return;                                  // hidden by fog
        float far = Mathf.Min(Mathf.Sqrt(away) + size * 1.5f, fog * 1.5f);
        var b = new Bounds();                                          // reaches down because far land drops behind the curve of the Earth
        b.SetMinMax(new Vector3(x0, h.x - far * far / 12742000f, z0), new Vector3(x0 + size, h.y, z0 + size));
        if (!GeometryUtility.TestPlanesAABB(planes, b)) return;

        if (level > 0)
        {
            float r = ranges[level - 1];
            if (away + camHeight * camHeight < r * r)
            {
                for (int i = 0; i < 4; i++) Select(level - 1, gx * 2 + (i & 1), gz * 2 + (i >> 1), c);
                return;
            }
        }

        if (NodeCount >= MaxNodes)
        {
            if (!warnedFull) Debug.LogWarning("Too many terrain nodes; lower firstRange.");
            warnedFull = true;
            return;
        }
        float prev = level > 0 ? ranges[level - 1] : 0f;
        nodes[NodeCount++] = new NodeData
        {
            offset = new Vector2(x0, z0), size = size, lod = level,
            morphStart = Mathf.Lerp(prev, ranges[level], MorphPortion), morphEnd = ranges[level]
        };
    }

    // Flat grid; the shader scales it and lifts it to the ground height.
    static Mesh BuildGrid(int q)
    {
        var verts = new Vector3[(q + 1) * (q + 1)];
        var tris = new int[q * q * 6];
        for (int z = 0; z <= q; z++)
            for (int x = 0; x <= q; x++) verts[z * (q + 1) + x] = new Vector3(x, 0, z);
        int t = 0;
        for (int z = 0; z < q; z++)
            for (int x = 0; x < q; x++)
            {
                int i = z * (q + 1) + x;
                tris[t++] = i; tris[t++] = i + q + 1; tris[t++] = i + 1;
                tris[t++] = i + 1; tris[t++] = i + q + 1; tris[t++] = i + q + 2;
            }
        return new Mesh { name = "CDLOD Grid", vertices = verts, triangles = tris, bounds = new Bounds(Vector3.zero, Vector3.one * 2e6f) };
    }
}
