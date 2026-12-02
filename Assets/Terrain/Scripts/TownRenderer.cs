using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

// Draws buildings, bridges, pylons, poles and wires near the camera, and tells the terrain shader where roads are.
// The lists are rebuilt when the camera has moved a bit.
[DefaultExecutionOrder(99)]                      // before the terrain
public class TownRenderer : MonoBehaviour
{
    const float NearRange = 6500f, FarRange = 13500f, Refresh = 400f, PoleRange = 3200f;
    const int Cells = 216;                       // 64 m squares for painting roads
    const float Pad = 6f;
    const int MaxPieces = 131072, MaxList = 1048576, MaxItems = 16384, MaxWires = 24576;
    const int Shapes = (int)StructureMeshes.Shape.Count;

    public Camera cam;
    public Material material, wireMaterial, lampMaterial;
    public ComputeShader cullShader;

    struct Wire { public float3 a, b; public float sag, radius; }

    readonly List<CityPiece> pieces = new List<CityPiece>();
    readonly List<CityItem>[] items = new List<CityItem>[Shapes];
    readonly List<Wire> wires = new List<Wire>();
    readonly Dictionary<int, bool> poleAt = new Dictionary<int, bool>();
    readonly HashSet<int> seen = new HashSet<int>();
    readonly uint[] start = new uint[Cells * Cells + 1];
    readonly uint[] list = new uint[MaxList];

    ComputeBuffer pieceBuffer, startBuffer, listBuffer, wireBuffer;
    readonly ComputeBuffer[] meshes = new ComputeBuffer[Shapes], itemBuffers = new ComputeBuffer[Shapes];
    readonly int[] vertexCount = new int[Shapes];
    readonly MaterialPropertyBlock[] props = new MaterialPropertyBlock[Shapes];
    MaterialPropertyBlock wireProps;
    readonly int[] drawn = new int[Shapes];

    // Real maps: found by a job
    bool busy;
    JobHandle job;
    CityJob city;
    NativeArray<TaiwanMap.Sign> signs;
    Texture2DArray signTexture;
    GlobalKeyword tunnelKeyword;
    static int Room(int shape) => shape == (int)StructureMeshes.Shape.Box ? 524288
        : shape == (int)StructureMeshes.Shape.BoxShade || shape == (int)StructureMeshes.Shape.Deck || shape == (int)StructureMeshes.Shape.Wall ? 32768 : MaxItems;
    public int Drawn(StructureMeshes.Shape s) => drawn[(int)s];
    double2 builtAt = double.MaxValue;
    int builtShift = -1;
    bool high;                                   // seen from high up: twice as far, with coarser squares
    float Range => high ? FarRange : NearRange;
    const float Smallest = 0.0034f, SmallestHigh = 0.0019f, MostRange = 22000f;      // smallest size / distance: lower when high up
    float CityRange => Mathf.Clamp(WorldWeather.FogDistance, NearRange, MostRange);
    static float SmallestNow => Mathf.Lerp(Smallest, SmallestHigh, Mathf.InverseLerp(7000f, 13000f, WorldWeather.FogDistance));

    // Street lamps
    const int MaxLamps = 262144, MaxLampList = 131072;
    ComputeBuffer lampBuffer, lampStartBuffer, lampListBuffer;
    readonly List<CityLamp> nearLamps = new List<CityLamp>();
    readonly Light[] lights = new Light[10];
    float nextLights;
    public int LampsDrawn { get; private set; }

    // Buildings picked on the graphics card
    static readonly StructureMeshes.Shape[] Picked = { StructureMeshes.Shape.Gable, StructureMeshes.Shape.Flat, StructureMeshes.Shape.BoxShade, StructureMeshes.Shape.Box };
    readonly ComputeBuffer[] seenBuffers = new ComputeBuffer[Shapes];
    readonly GraphicsBuffer[] seenArgs = new GraphicsBuffer[Shapes];
    readonly Plane[] planes = new Plane[6];
    readonly Vector4[] planeVectors = new Vector4[6];
    Material pickedMaterial;
    float CellSize => high ? 128f : 64f;

    public int BuildingsDrawn => drawn[0] + drawn[1] + drawn[2] + Drawn(StructureMeshes.Shape.Box) + Drawn(StructureMeshes.Shape.BoxShade);
    public int PylonsDrawn => Drawn(StructureMeshes.Shape.Pylon);
    public int PolesDrawn => Drawn(StructureMeshes.Shape.Pole);
    public int BridgesDrawn => Drawn(StructureMeshes.Shape.Bridge) + Drawn(StructureMeshes.Shape.Deck);
    public int WiresDrawn => wires.Count;
    public int PiecesUsed { get; private set; }
    public int ListUsed => (int)start[Cells * Cells];
    public float LastCollectMs { get; private set; }

    void Awake()
    {
        pieceBuffer = new ComputeBuffer(MaxPieces, 32);
        startBuffer = new ComputeBuffer(start.Length, 4);
        listBuffer = new ComputeBuffer(MaxList, 4);
        wireBuffer = new ComputeBuffer(MaxWires, 32);
        wireProps = new MaterialPropertyBlock();
        wireProps.SetBuffer("_Wires", wireBuffer);
        for (int i = 0; i < Shapes; i++)
        {
            var mesh = StructureMeshes.Build((StructureMeshes.Shape)i);
            vertexCount[i] = mesh.Length;
            meshes[i] = new ComputeBuffer(mesh.Length, 48);
            meshes[i].SetData(mesh);
            itemBuffers[i] = new ComputeBuffer(Room(i), 48);
            items[i] = new List<CityItem>();
            props[i] = new MaterialPropertyBlock();
            props[i].SetBuffer("_Parts", meshes[i]);
            props[i].SetBuffer("_Items", itemBuffers[i]);
        }
        pickedMaterial = new Material(material);
        pickedMaterial.EnableKeyword("_PICKED");
        foreach (var shape in Picked)
        {
            int i = (int)shape;
            seenBuffers[i] = new ComputeBuffer(Room(i), 16, ComputeBufferType.Append);
            seenArgs[i] = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.CopyDestination, 1, GraphicsBuffer.IndirectDrawArgs.size);
            seenArgs[i].SetData(new uint[] { (uint)vertexCount[i], 0, 0, 0 });
            props[i].SetBuffer("_Seen", seenBuffers[i]);
        }
        lampBuffer = new ComputeBuffer(MaxLamps, 16);
        lampStartBuffer = new ComputeBuffer(CityJob.LampCells * CityJob.LampCells + 1, 4);
        lampListBuffer = new ComputeBuffer(MaxLampList, 4);
        Shader.SetGlobalBuffer("_LampLights", lampBuffer);
        Shader.SetGlobalBuffer("_LampStart", lampStartBuffer);
        Shader.SetGlobalBuffer("_LampList", lampListBuffer);
        Shader.SetGlobalVector("_LampWindow", Vector4.zero);
        startBuffer.SetData(start);
        Shader.SetGlobalBuffer("_RoadPieces", pieceBuffer);
        Shader.SetGlobalBuffer("_RoadStart", startBuffer);
        Shader.SetGlobalBuffer("_RoadList", listBuffer);
        tunnelKeyword = GlobalKeyword.Create("_TUNNELS");
        Shader.SetKeyword(tunnelKeyword, false);
        if (Towns.Raw.real == 0) return;
        city = new CityJob
        {
            items = new NativeList<CityItem>(65536, Allocator.Persistent), shapes = new NativeList<byte>(65536, Allocator.Persistent), first = new NativeArray<int>(Shapes + 1, Allocator.Persistent),
            pieces = new NativeList<CityPiece>(65536, Allocator.Persistent), start = new NativeArray<uint>(start.Length, Allocator.Persistent), list = new NativeList<uint>(262144, Allocator.Persistent),
            lamps = new NativeList<CityLamp>(65536, Allocator.Persistent), lampStart = new NativeArray<uint>(CityJob.LampCells * CityJob.LampCells + 1, Allocator.Persistent), lampList = new NativeList<uint>(32768, Allocator.Persistent),
            tunnels = new NativeReference<int>(Allocator.Persistent), cells = Cells, maxPieces = MaxPieces,
            signs = signs = new NativeArray<TaiwanMap.Sign>(TaiwanMap.Signs ?? System.Array.Empty<TaiwanMap.Sign>(), Allocator.Persistent)
        };
        signTexture = TaiwanMap.SignTexture();
        if (signTexture) Shader.SetGlobalTexture("_SignText", signTexture);
        Shader.SetGlobalVector("_SignCells", new Vector4(TaiwanMap.SignCellsX, TaiwanMap.SignCellsY, 0, 0));
    }

    void OnDestroy()
    {
        Shader.SetGlobalVector("_RoadWindow", Vector4.zero);
        Shader.SetGlobalVector("_LampWindow", Vector4.zero);
        Shader.SetKeyword(tunnelKeyword, false);
        job.Complete();
        if (city.items.IsCreated)
        {
            city.items.Dispose(); city.shapes.Dispose(); city.first.Dispose(); city.pieces.Dispose(); city.start.Dispose(); city.list.Dispose(); city.tunnels.Dispose(); signs.Dispose();
            city.lamps.Dispose(); city.lampStart.Dispose(); city.lampList.Dispose();
        }
        if (signTexture) Destroy(signTexture);
        pieceBuffer?.Release(); startBuffer?.Release(); listBuffer?.Release(); wireBuffer?.Release();
        for (int i = 0; i < Shapes; i++) { meshes[i]?.Release(); itemBuffers[i]?.Release(); seenBuffers[i]?.Release(); seenArgs[i]?.Release(); }
        lampBuffer?.Release(); lampStartBuffer?.Release(); lampListBuffer?.Release();
        if (pickedMaterial) Destroy(pickedMaterial);
    }

    void LateUpdate()
    {
        var origin = FloatingOrigin.Instance;
        Vector3 c = cam.transform.position;
        double2 here = origin.ToMap(c).xz;
        bool wasHigh = high;
        high = WorldWeather.FogDistance > (high ? 8000f : 8800f);
        if (city.items.IsCreated) TickCity(here, origin, wasHigh != high);
        else if (wasHigh != high || math.any(math.abs(here - builtAt) > (high ? Refresh * 2f : Refresh)) || builtShift != origin.ShiftCount)
        {
            float t = Time.realtimeSinceStartup;
            Collect(here, origin);
            LastCollectMs = (Time.realtimeSinceStartup - t) * 1000f;
        }

        for (int i = 0; i < Shapes; i++)
        {
            if (drawn[i] == 0) continue;
            bool picked = seenBuffers[i] != null;
            if (picked) Pick(i, c);
            if (i == (int)StructureMeshes.Shape.Box) continue;             // too far for shadows
            var rp = new RenderParams(material)
            {
                worldBounds = new Bounds(c, Vector3.one * 40000f), matProps = props[i],
                shadowCastingMode = i == (int)StructureMeshes.Shape.Tunnel ? ShadowCastingMode.Off : picked ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On, receiveShadows = false
            };
            Graphics.RenderPrimitives(rp, MeshTopology.Triangles, vertexCount[i], drawn[i]);
        }
        DrawLamps(c);
        if (wires.Count == 0) return;
        var wp = new RenderParams(wireMaterial)
        {
            worldBounds = new Bounds(c, Vector3.one * 40000f), matProps = wireProps,
            shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitives(wp, MeshTopology.Triangles, 60, math.min(wires.Count, MaxWires));
    }

    // Draws one kind of building: only what the camera can see.
    void Pick(int i, Vector3 c)
    {
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        for (int k = 0; k < 6; k++) planeVectors[k] = new Vector4(planes[k].normal.x, planes[k].normal.y, planes[k].normal.z, planes[k].distance);
        seenBuffers[i].SetCounterValue(0);
        cullShader.SetBuffer(0, "_Items", itemBuffers[i]);
        cullShader.SetBuffer(0, "_Out", seenBuffers[i]);
        cullShader.SetVectorArray("_Planes", planeVectors);
        cullShader.SetVector("_CamPos", c);
        bool real = city.items.IsCreated;
        cullShader.SetVector("_CityLimits", new Vector4(real ? CityRange : Range, real ? SmallestNow : 0.0016f, drawn[i], 0));
        int groups = (drawn[i] + 63) / 64;
        cullShader.Dispatch(0, Mathf.Min(groups, 1024), (groups + 1023) / 1024, 1);
        GraphicsBuffer.CopyCount(seenBuffers[i], seenArgs[i], 4);
        var rp = new RenderParams(pickedMaterial)
        {
            worldBounds = new Bounds(c, Vector3.one * 60000f), matProps = props[i], shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitivesIndirect(rp, MeshTopology.Triangles, seenArgs[i]);
    }

    // The glow of every lamp, and real lights around the vehicle for things drawn by Unity's own shaders.
    void DrawLamps(Vector3 c)
    {
        bool on = WorldWeather.Night > 0.01f && LampsDrawn > 0;
        if (on)
            Graphics.RenderPrimitives(new RenderParams(lampMaterial)
            {
                worldBounds = new Bounds(c, Vector3.one * 60000f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
            }, MeshTopology.Triangles, 6, LampsDrawn);

        if (Time.unscaledTime < nextLights) return;
        nextLights = Time.unscaledTime + 0.15f;
        var select = VehicleSelect.Instance;
        Vector3 me = select && select.Current ? select.Current.transform.position : c;
        for (int k = 0; k < lights.Length; k++)
        {
            // The closest lamp that is not used yet
            int best = -1;
            float bestAway = 70f * 70f;
            if (on)
                for (int i = 0; i < nearLamps.Count; i++)
                {
                    float away = ((Vector3)nearLamps[i].pos - me).sqrMagnitude;
                    if (away < bestAway && (k == 0 || away > lastAway)) { bestAway = away; best = i; }
                }
            lastAway = bestAway;
            if (best < 0)
            {
                if (lights[k]) lights[k].enabled = false;
                if (k > 0) continue;
                for (int j = 1; j < lights.Length; j++) if (lights[j]) lights[j].enabled = false;
                return;
            }
            if (!lights[k])
            {
                lights[k] = new GameObject("Lamp light").AddComponent<Light>();
                lights[k].transform.SetParent(transform, false);
                lights[k].type = LightType.Spot;
                lights[k].spotAngle = 150f; lights[k].innerSpotAngle = 90f;
                lights[k].range = 32f;
                lights[k].shadows = LightShadows.None;
                lights[k].transform.rotation = Quaternion.LookRotation(Vector3.down);
            }
            var lamp = nearLamps[best];
            lights[k].transform.position = lamp.pos;
            lights[k].color = (lamp.info & 4u) != 0 ? new Color(1f, 0.80f, 0.53f) : new Color(1f, 0.93f, 0.81f);
            float tall = (lamp.info >> 8 & 255u) * 0.1f;
            lights[k].intensity = tall * tall * 3f * WorldWeather.Night;
            lights[k].enabled = true;
        }
    }

    float lastAway;

    void TickCity(double2 here, FloatingOrigin origin, bool changed)
    {
        bool moved = builtShift != origin.ShiftCount;
        if (busy && (moved || job.IsCompleted))
        {
            job.Complete();
            busy = false;
            if (!moved) Upload();
        }
        if (busy || !(changed || moved || math.any(math.abs(here - builtAt) > (high ? Refresh : Refresh * 0.5f)))) return;
        builtAt = here; builtShift = origin.ShiftCount;
        city.settings = CDLODTerrain.Instance.settings;
        city.here = here; city.origin = new double2(origin.X, origin.Z);
        city.refresh = (high ? Refresh : Refresh * 0.5f) + 300f; city.smallest = SmallestNow * 0.95f;
        city.lamps.Clear(); city.lampList.Clear();
        city.lampCorner = (float2)(math.floor(here / CityJob.LampCell) * CityJob.LampCell - CityJob.LampCells / 2 * CityJob.LampCell - city.origin);
        city.range = CityRange; city.cellSize = CellSize; city.high = high;
        city.corner = (float2)(math.floor(here / CellSize) * CellSize - Cells / 2 * CellSize - city.origin);
        city.items.Clear(); city.shapes.Clear(); city.pieces.Clear(); city.list.Clear();
        float t = Time.realtimeSinceStartup;
        job = city.Schedule();
        JobHandle.ScheduleBatchedJobs();
        busy = true;
        if (!moved && PiecesUsed > 0) return;
        job.Complete();                          // the world has moved: the old lists are in the wrong place
        busy = false;
        Upload();
        LastCollectMs = (Time.realtimeSinceStartup - t) * 1000f;
    }

    void Upload()
    {
        for (int i = 0; i < Shapes; i++)
        {
            int a = city.first[i], n = math.min(city.first[i + 1] - a, Room(i));
            if (n > 0) itemBuffers[i].SetData(city.items.AsArray(), a, 0, n);
            if (city.first[i + 1] - a > Room(i)) Debug.LogWarning($"Too many {(StructureMeshes.Shape)i}: {city.first[i + 1] - a}");
            drawn[i] = n;
        }
        LampsDrawn = math.min(city.lamps.Length, MaxLamps);
        if (city.lamps.Length > MaxLamps) Debug.LogWarning($"Too many lamps: {city.lamps.Length}");
        if (LampsDrawn > 0) lampBuffer.SetData(city.lamps.AsArray(), 0, 0, LampsDrawn);
        bool room = city.lampList.Length <= MaxLampList && city.lamps.Length <= MaxLamps;
        if (room)
        {
            lampStartBuffer.SetData(city.lampStart);
            if (city.lampList.Length > 0) lampListBuffer.SetData(city.lampList.AsArray(), 0, 0, city.lampList.Length);
        }
        else Debug.LogWarning($"Too many lamps in squares: {city.lampList.Length}");
        Shader.SetGlobalVector("_LampWindow", room ? new Vector4(city.lampCorner.x, city.lampCorner.y, CityJob.LampCells, CityJob.LampCell) : Vector4.zero);
        nearLamps.Clear();
        float2 around = (float2)(city.here - city.origin);
        for (int i = 0; i < LampsDrawn; i++)
            if (math.distancesq(city.lamps[i].pos.xz, around) < 1100f * 1100f) nearLamps.Add(city.lamps[i]);
        PiecesUsed = city.pieces.Length;
        if (PiecesUsed > 0) pieceBuffer.SetData(city.pieces.AsArray(), 0, 0, PiecesUsed);
        startBuffer.SetData(city.start);
        start[Cells * Cells] = city.start[Cells * Cells];
        if (city.list.Length > MaxList) Debug.LogWarning($"Too many road squares: {city.list.Length}");
        else if (city.list.Length > 0) listBuffer.SetData(city.list.AsArray(), 0, 0, city.list.Length);
        Shader.SetGlobalVector("_RoadWindow", city.list.Length > MaxList ? Vector4.zero : new Vector4(city.corner.x, city.corner.y, Cells, city.cellSize));
        Shader.SetKeyword(tunnelKeyword, city.tunnels.Value > 0);
    }

    void Collect(double2 here, FloatingOrigin origin)
    {
        builtAt = here; builtShift = origin.ShiftCount;
        pieces.Clear(); wires.Clear(); poleAt.Clear(); seen.Clear();
        foreach (var l in items) l.Clear();
        var o = new double2(origin.X, origin.Z);
        double2 corner = math.floor(here / CellSize) * CellSize - Cells / 2 * CellSize;
        if (Towns.SegCount > 0)
        {
            ref var d = ref Towns.Raw;
            int2 lo = math.max((int2)math.floor((here - Range) / Towns.SegSquare), 0);
            int2 hi = math.min((int2)math.floor((here + Range) / Towns.SegSquare), Towns.SegGrid - 1);
            for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    int cell = z * Towns.SegGrid + x;
                    for (int i = d.segStart[cell]; i < d.segStart[cell + 1]; i++)
                        if (seen.Add(d.segList[i])) AddSeg(d.segList[i], here, o);
                    for (int i = d.buildStart[cell]; i < d.buildStart[cell + 1]; i++)
                    {
                        Building b = d.buildings[d.buildList[i]];
                        if (math.all((int2)math.floor(b.pos / Towns.SegSquare) == new int2(x, z))) AddBuilding(b, o);      // once, from its own square
                    }
                }
            AddPower(here, o);
        }
        for (int i = 0; i < Shapes; i++)
        {
            drawn[i] = math.min(items[i].Count, MaxItems);
            if (drawn[i] > 0) itemBuffers[i].SetData(items[i], 0, 0, drawn[i]);
        }
        PiecesUsed = pieces.Count;
        if (wires.Count > 0) wireBuffer.SetData(wires, 0, 0, math.min(wires.Count, MaxWires));
        SortPieces((float2)(corner - o));
    }

    static float3 Local(float2 p, float y, double2 o)
    {
        float2 q = (float2)((double2)p - o);
        return new float3(q.x, y, q.y);
    }

    void AddSeg(int i, double2 here, double2 o)
    {
        RoadSeg s = Towns.GetSeg(i);
        if (s.Kind == RoadSeg.Clearing) return;
        float2 dir = math.normalizesafe(s.b - s.a, new float2(0, 1));
        if (s.IsBridge)
        {
            float len = math.distance(s.a, s.b);
            items[(int)StructureMeshes.Shape.Bridge].Add(new CityItem
            {
                pos = Local((s.a + s.b) * 0.5f, (s.levelA + s.levelB) * 0.5f + 0.06f, o), axis = dir,
                half = new float2(s.half + 0.6f, len * 0.5f + 0.15f), pitch = (s.levelB - s.levelA) / len, style = 10,
                roof = s.along + len * 0.5f
            });
        }
        pieces.Add(new CityPiece { a = (float2)((double2)s.a - o), b = (float2)((double2)s.b - o), half = s.half, along = s.along, kind = (uint)s.kind });

        if (s.Kind != RoadSeg.Main || math.distancesq((double2)s.a, here) > PoleRange * PoleRange || !HasPole(i)) return;
        float3 p = Local(PoleSpot(s), s.levelA, o);
        items[(int)StructureMeshes.Shape.Pole].Add(new CityItem { pos = p, axis = dir, half = 1f, height = 1f, style = 8 });
        for (int k = 2; k <= 4; k += 2)
        {
            if (i + k >= Towns.SegCount || Towns.GetSeg(i + k).Road != s.Road || !HasPole(i + k)) continue;
            RoadSeg n = Towns.GetSeg(i + k);
            float2 nd = math.normalizesafe(n.b - n.a, new float2(0, 1));
            float3 q = Local(PoleSpot(n), n.levelA, o);
            float sag = math.distance(p, q) * 0.014f;
            for (int w = -1; w <= 1; w++)
            {
                float y = w == 0 ? 9.2f : StructureMeshes.PoleTop, x = w * StructureMeshes.PoleArm;
                wires.Add(new Wire { a = p + new float3(dir.y * x, y, -dir.x * x), b = q + new float3(nd.y * x, y, -nd.x * x), sag = sag, radius = 0.018f });
            }
            break;
        }
    }

    static float2 PoleSpot(in RoadSeg s)
    {
        float2 d = math.normalizesafe(s.b - s.a);
        return s.a + new float2(d.y, -d.x) * ((s.half + 3.2f) * ((s.Road & 1) == 0 ? 1f : -1f));
    }

    // Wooden poles stand by every second piece of main road, if nothing is in the way.
    bool HasPole(int i)
    {
        if (poleAt.TryGetValue(i, out bool yes)) return yes;
        RoadSeg s = Towns.GetSeg(i);
        yes = s.Kind == RoadSeg.Main && !s.IsBridge && (int)math.round(s.along / 32f) % 2 == 0;
        if (yes)
        {
            float2 p = PoleSpot(s);
            yes = Towns.RoadEdge(p.x, p.y) > 1.5f && !Towns.NearBuilding(p.x, p.y, 0.6f) && Rivers.BankDistance(p.x, p.y, out _) > 13f;
        }
        poleAt[i] = yes;
        return yes;
    }

    void AddBuilding(in Building b, double2 o)
    {
        var style = (BuildingStyle)b.style;
        var shape = style switch
        {
            BuildingStyle.House => StructureMeshes.Shape.Gable,
            BuildingStyle.Warehouse => StructureMeshes.Shape.Gable,
            BuildingStyle.Church => StructureMeshes.Shape.Gable,
            BuildingStyle.Tower => StructureMeshes.Shape.Spire,
            BuildingStyle.Pylon => StructureMeshes.Shape.Pylon,
            _ => StructureMeshes.Shape.Flat
        };
        items[(int)shape].Add(new CityItem { pos = Local(b.pos, b.ground, o), axis = b.axis, half = b.half, height = b.height, roof = b.roof, style = (uint)b.style, seed = b.seed });
    }

    void AddPower(double2 here, double2 o)
    {
        foreach (var s in Towns.Power)
        {
            if (math.distancesq((double2)s.a, here) > Range * Range) continue;
            float span = math.distance(s.a, s.b), sag = TownBuilder.Sag(span);
            float3 a = Local(s.a, s.groundA, o), b = Local(s.b, s.groundB, o);
            for (int k = 0; k < 3; k++)
                for (int w = -1; w <= 1; w += 2)
                {
                    float2 side = s.sideA * (w * StructureMeshes.ArmLength[k]);
                    var off = new float3(side.x, StructureMeshes.ArmHeight[k] - StructureMeshes.InsulatorLength, side.y);
                    wires.Add(new Wire { a = a + off, b = b + off, sag = sag, radius = 0.04f });
                }
            var top = new float3(0, StructureMeshes.PylonTop, 0);
            wires.Add(new Wire { a = a + top, b = b + top, sag = sag * 0.8f, radius = 0.03f });
        }
    }

    // Sorts roads into squares for the terrain shader.
    void SortPieces(float2 corner)
    {
        int n = math.min(pieces.Count, MaxPieces);
        System.Array.Clear(start, 0, start.Length);
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1)
            {
                uint sum = 0;
                for (int i = 0; i < start.Length; i++) { uint c = start[i]; start[i] = sum; sum += c; }
            }
            for (int i = 0; i < n; i++)
            {
                CityPiece s = pieces[i];
                float2 v = s.b - s.a;
                float reach = s.half + Pad, r = reach + CellSize * 0.71f;
                int2 lo = math.max((int2)math.floor((math.min(s.a, s.b) - reach - corner) / CellSize), 0);
                int2 hi = math.min((int2)math.floor((math.max(s.a, s.b) + reach - corner) / CellSize), Cells - 1);
                for (int z = lo.y; z <= hi.y; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        float2 m = corner + (new float2(x, z) + 0.5f) * CellSize;
                        float t = math.saturate(math.dot(m - s.a, v) / math.max(math.dot(v, v), 1e-3f));
                        if (math.distancesq(m, s.a + v * t) > r * r) continue;
                        int k = z * Cells + x;
                        if (pass == 0) start[k]++;
                        else if (start[k] < MaxList) list[start[k]++] = (uint)i;
                    }
            }
        }
        // Filling moved every start to its end, so shift them back.
        for (int i = start.Length - 1; i > 0; i--) start[i] = start[i - 1];
        start[0] = 0;
        if (n > 0) pieceBuffer.SetData(pieces, 0, 0, n);
        startBuffer.SetData(start);
        listBuffer.SetData(list, 0, 0, math.max(1, math.min((int)start[start.Length - 1], MaxList)));
        Shader.SetGlobalVector("_RoadWindow", new Vector4(corner.x, corner.y, Cells, CellSize));
    }
}
