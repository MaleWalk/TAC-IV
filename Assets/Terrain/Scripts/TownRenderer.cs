using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

// Draws buildings, bridges, power lines and lamps near the camera, and tells the ground shader where roads are.
// A job on another thread looks around whenever the camera has moved a bit. Its lists are handed to the graphics card a
// little every frame, into buffers that are not shown yet. So there is never one slow frame.
[DefaultExecutionOrder(99)]                      // before the terrain
public class TownRenderer : MonoBehaviour
{
    const float NearRange = 6500f, FarRange = 13500f, Refresh = 200f;
    const int Cells = 432;                       // 32 m squares for painting roads
    const int MaxPieces = 131072, MaxList = 3 << 20, MaxItems = 16384, MaxWires = 32768, MaxLamps = 262144, MaxLampList = 131072;
    const int Shapes = (int)StructureMeshes.Shape.Count;
    const int PerFrame = 3 << 19;                // bytes handed over in one frame
    const float Smallest = 0.0034f, SmallestHigh = 0.0019f, MostRange = 22000f;      // smallest size / distance: lower when high up

    public Camera cam;
    public Material material, wireMaterial, lampMaterial;
    public ComputeShader cullShader;

    // Everything from one search. Two of them: one is shown while the other is filled.
    class Batch
    {
        public readonly ComputeBuffer[] items = new ComputeBuffer[Shapes];
        public readonly MaterialPropertyBlock[] props = new MaterialPropertyBlock[Shapes];
        public readonly int[] count = new int[Shapes];
        public ComputeBuffer pieces, start, list, wires, lamps, lampStart, lampList;
        public MaterialPropertyBlock wireProps;
        public int pieceCount, listCount, wireCount, lampCount;
        public Vector4 roadWindow, lampWindow;
        public double2 origin;
        public bool tunnels;
    }
    Batch shown, next;

    readonly ComputeBuffer[] meshes = new ComputeBuffer[Shapes];
    readonly int[] vertexCount = new int[Shapes];

    enum State { Idle, Searching, Filling }
    State state;
    JobHandle job;
    CityJob city;
    NativeArray<TaiwanMap.Sign> signs;
    NativeList<CityLamp> nearLamps;              // positions as in the list that is shown
    Texture2DArray signTexture;
    GlobalKeyword tunnelKeyword;
    double2 builtAt = double.MaxValue;
    bool high;                                   // seen from high up: twice as far, with coarser squares
    bool real;

    float Range => high ? FarRange : NearRange;
    float CityRange => real ? Mathf.Clamp(WorldWeather.FogDistance, NearRange, MostRange) : Range;
    static float SmallestNow => Mathf.Lerp(Smallest, SmallestHigh, Mathf.InverseLerp(7000f, 13000f, WorldWeather.FogDistance));
    float CellSize => high ? 64f : 32f;

    // Buildings picked on the graphics card
    static readonly StructureMeshes.Shape[] Picked = { StructureMeshes.Shape.Gable, StructureMeshes.Shape.Flat, StructureMeshes.Shape.BoxShade, StructureMeshes.Shape.Box };
    readonly ComputeBuffer[] seenBuffers = new ComputeBuffer[Shapes];
    readonly GraphicsBuffer[] seenArgs = new GraphicsBuffer[Shapes];
    readonly Plane[] planes = new Plane[6];
    readonly Vector4[] planeVectors = new Vector4[6];
    Material pickedMaterial, rodMaterial;
    Destruction broken;

    readonly Light[] lights = new Light[10];
    readonly int[] nearest = new int[10];
    readonly float[] away = new float[10];
    float nextLights;

    static int Room(int shape) => shape == (int)StructureMeshes.Shape.Box ? 524288
        : shape == (int)StructureMeshes.Shape.BoxShade || shape == (int)StructureMeshes.Shape.Deck || shape == (int)StructureMeshes.Shape.Wall ? 32768 : MaxItems;
    public int Drawn(StructureMeshes.Shape s) => shown == null ? 0 : shown.count[(int)s];
    public int BuildingsDrawn => Drawn(StructureMeshes.Shape.Gable) + Drawn(StructureMeshes.Shape.Flat) + Drawn(StructureMeshes.Shape.Spire) + Drawn(StructureMeshes.Shape.Box) + Drawn(StructureMeshes.Shape.BoxShade);
    public int PylonsDrawn => Drawn(StructureMeshes.Shape.PylonFar) + Drawn(StructureMeshes.Shape.Pylon2Far);
    public int PolesDrawn => Drawn(StructureMeshes.Shape.PoleRods);
    public int BridgesDrawn => Drawn(StructureMeshes.Shape.Bridge) + Drawn(StructureMeshes.Shape.Deck);
    public int WiresDrawn => shown == null ? 0 : shown.wireCount;
    public int LampsDrawn => shown == null ? 0 : shown.lampCount;
    public int PiecesUsed => shown == null ? 0 : shown.pieceCount;
    public int ListUsed => shown == null ? 0 : shown.listCount;
    public int Searches { get; private set; }
    public int Waited { get; private set; }      // searches the game had to wait for
    public string Counts()
    {
        var s = new System.Text.StringBuilder($"pieces {PiecesUsed} list {ListUsed} wires {WiresDrawn} lamps {LampsDrawn}");
        for (int i = 0; i < Shapes; i++) if (shown.count[i] > 0) s.Append($" {(StructureMeshes.Shape)i} {shown.count[i]}");
        return s.ToString();
    }

    static bool IsRods(int shape) => shape >= (int)StructureMeshes.Shape.PylonRods && shape <= (int)StructureMeshes.Shape.FrameRods;

    Batch MakeBatch()
    {
        var b = new Batch
        {
            pieces = new ComputeBuffer(MaxPieces, 32), start = new ComputeBuffer(Cells * Cells + 1, 4), list = new ComputeBuffer(MaxList, 4), wires = new ComputeBuffer(MaxWires, 32),
            lamps = new ComputeBuffer(MaxLamps, 16), lampStart = new ComputeBuffer(CityJob.LampCells * CityJob.LampCells + 1, 4), lampList = new ComputeBuffer(MaxLampList, 4),
            wireProps = new MaterialPropertyBlock()
        };
        b.wireProps.SetBuffer("_Wires", b.wires);
        for (int i = 0; i < Shapes; i++)
        {
            b.items[i] = new ComputeBuffer(Room(i), 48);
            b.props[i] = new MaterialPropertyBlock();
            b.props[i].SetBuffer("_Parts", meshes[i]);
            b.props[i].SetBuffer("_Items", b.items[i]);
            if (seenBuffers[i] != null) b.props[i].SetBuffer("_Seen", seenBuffers[i]);
        }
        return b;
    }

    static void Free(Batch b)
    {
        if (b == null) return;
        b.pieces.Release(); b.start.Release(); b.list.Release(); b.wires.Release(); b.lamps.Release(); b.lampStart.Release(); b.lampList.Release();
        foreach (var i in b.items) i.Release();
    }

    void Awake()
    {
        real = Towns.Raw.real != 0;
        for (int i = 0; i < Shapes; i++)
        {
            var mesh = StructureMeshes.Build((StructureMeshes.Shape)i);
            vertexCount[i] = IsRods(i) ? mesh.Length * 3 : mesh.Length;         // a rod is two ends and six corners
            meshes[i] = new ComputeBuffer(mesh.Length, 48);
            meshes[i].SetData(mesh);
        }
        broken = gameObject.AddComponent<Destruction>();
        broken.SetUp(material);
        pickedMaterial = new Material(material);
        pickedMaterial.EnableKeyword("_PICKED");
        rodMaterial = new Material(wireMaterial);
        rodMaterial.EnableKeyword("_RODS");
        foreach (var shape in Picked)
        {
            int i = (int)shape;
            seenBuffers[i] = new ComputeBuffer(Room(i), 16, ComputeBufferType.Append);
            seenArgs[i] = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.CopyDestination, 1, GraphicsBuffer.IndirectDrawArgs.size);
            seenArgs[i].SetData(new uint[] { (uint)vertexCount[i], 0, 0, 0 });
        }
        next = MakeBatch();
        next.start.SetData(new uint[Cells * Cells + 1]);
        tunnelKeyword = GlobalKeyword.Create("_TUNNELS");
        Show(next);                              // empty, until the first search is done
        shown = null;
        city = new CityJob
        {
            items = new NativeList<CityItem>(65536, Allocator.Persistent), shapes = new NativeList<byte>(65536, Allocator.Persistent), first = new NativeArray<int>(Shapes + 1, Allocator.Persistent),
            pieces = new NativeList<CityPiece>(65536, Allocator.Persistent), start = new NativeArray<uint>(Cells * Cells + 1, Allocator.Persistent), list = new NativeList<uint>(1 << 20, Allocator.Persistent),
            lamps = new NativeList<CityLamp>(65536, Allocator.Persistent), close = new NativeList<CityLamp>(4096, Allocator.Persistent),
            lampStart = new NativeArray<uint>(CityJob.LampCells * CityJob.LampCells + 1, Allocator.Persistent), lampList = new NativeList<uint>(32768, Allocator.Persistent),
            wires = new NativeList<CityWire>(8192, Allocator.Persistent), tunnels = new NativeReference<int>(Allocator.Persistent), cells = Cells, maxPieces = MaxPieces, maxWires = MaxWires,
            signs = signs = new NativeArray<TaiwanMap.Sign>(real && TaiwanMap.Signs != null ? TaiwanMap.Signs : System.Array.Empty<TaiwanMap.Sign>(), Allocator.Persistent)
        };
        nearLamps = new NativeList<CityLamp>(4096, Allocator.Persistent);
        if (!real) return;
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
            city.lamps.Dispose(); city.close.Dispose(); city.lampStart.Dispose(); city.lampList.Dispose(); city.wires.Dispose(); nearLamps.Dispose();
        }
        if (signTexture) Destroy(signTexture);
        Free(shown); Free(next);
        for (int i = 0; i < Shapes; i++) { meshes[i]?.Release(); seenBuffers[i]?.Release(); seenArgs[i]?.Release(); }
        if (pickedMaterial) Destroy(pickedMaterial);
        if (rodMaterial) Destroy(rodMaterial);
    }

    // --- Searching ---

    void Search(double2 here, FloatingOrigin origin)
    {
        builtAt = here;
        city.settings = CDLODTerrain.Instance.settings;
        city.here = here; city.origin = new double2(origin.X, origin.Z);
        city.refresh = (high ? Refresh * 2f : Refresh) + 300f; city.smallest = SmallestNow * 0.95f;
        city.lampCorner = (float2)(math.floor(here / CityJob.LampCell) * CityJob.LampCell - CityJob.LampCells / 2 * CityJob.LampCell - city.origin);
        city.range = CityRange; city.cellSize = CellSize; city.high = high;
        city.corner = (float2)(math.floor(here / CellSize) * CellSize - Cells / 2 * CellSize - city.origin);
        city.items.Clear(); city.shapes.Clear(); city.pieces.Clear(); city.list.Clear(); city.lamps.Clear(); city.close.Clear(); city.lampList.Clear(); city.wires.Clear();
        job = city.Schedule();
        JobHandle.ScheduleBatchedJobs();
        state = State.Searching;
        step = sent = 0;
        Searches++;
    }

    void Tick(double2 here, FloatingOrigin origin, bool changed)
    {
        bool lost = shown == null || math.any(math.abs(here - builtAt) > 3000f);        // a new place: nothing here yet
        if (state == State.Searching && (lost || job.IsCompleted))
        {
            job.Complete();
            state = State.Filling;
        }
        if (state == State.Filling && !lost && Fill(next, PerFrame))
        {
            Swap();
            state = State.Idle;
        }
        if (lost)
        {
            Search(here, origin);
            job.Complete();
            while (!Fill(next, 1 << 28)) { }
            Swap();
            state = State.Idle;
            Waited++;
        }
        else if (state == State.Idle && (changed || math.any(math.abs(here - builtAt) > (high ? Refresh * 2f : Refresh)))) Search(here, origin);
    }

    // --- Handing the lists to the graphics card, a part every frame ---

    int step, sent, room;

    bool Send<T>(ref int mine, ComputeBuffer to, NativeArray<T> from, int first, int n) where T : struct
    {
        if (mine++ < step) return true;
        int size = UnsafeUtility.SizeOf<T>();
        while (sent < n)
        {
            if (room <= 0) return false;
            int k = math.min(n - sent, math.max(room / size, 1));
            to.SetData(from, first + sent, sent, k);
            sent += k; room -= k * size;
        }
        step++; sent = 0;
        return true;
    }

    bool Fill(Batch b, int bytes)
    {
        room = bytes;
        int mine = 0;
        for (int i = 0; i < Shapes; i++)
        {
            int a = city.first[i], n = math.min(city.first[i + 1] - a, Room(i));
            b.count[i] = n;
            if (!Send(ref mine, b.items[i], city.items.AsArray(), a, n)) return false;
        }
        b.lampCount = math.min(city.lamps.Length, MaxLamps);
        if (!Send(ref mine, b.lamps, city.lamps.AsArray(), 0, b.lampCount)) return false;
        bool lampsFit = city.lampList.Length <= MaxLampList && city.lamps.Length <= MaxLamps;
        if (lampsFit && !(Send(ref mine, b.lampStart, city.lampStart, 0, city.lampStart.Length) && Send(ref mine, b.lampList, city.lampList.AsArray(), 0, city.lampList.Length))) return false;
        b.pieceCount = city.pieces.Length;
        if (!Send(ref mine, b.pieces, city.pieces.AsArray(), 0, b.pieceCount)) return false;
        bool roadsFit = city.list.Length <= MaxList;
        b.listCount = city.list.Length;
        if (roadsFit && !(Send(ref mine, b.start, city.start, 0, city.start.Length) && Send(ref mine, b.list, city.list.AsArray(), 0, b.listCount))) return false;
        b.wireCount = math.min(city.wires.Length, MaxWires);
        if (!Send(ref mine, b.wires, city.wires.AsArray(), 0, b.wireCount)) return false;

        b.origin = city.origin;
        b.tunnels = city.tunnels.Value > 0;
        b.lampWindow = lampsFit ? new Vector4(city.lampCorner.x, city.lampCorner.y, CityJob.LampCells, CityJob.LampCell) : Vector4.zero;
        b.roadWindow = roadsFit ? new Vector4(city.corner.x, city.corner.y, Cells, city.cellSize) : Vector4.zero;
        nearLamps.Clear();
        nearLamps.AddRange(city.close.AsArray());
        if (!lampsFit || !roadsFit) Debug.LogWarning($"Too much city: {city.lamps.Length} lamps, {city.list.Length} road squares");
        for (int i = 0; i < Shapes; i++) if (city.first[i + 1] - city.first[i] > Room(i)) Debug.LogWarning($"Too many {(StructureMeshes.Shape)i}: {city.first[i + 1] - city.first[i]}");
        return true;
    }

    void Swap()
    {
        var old = shown ?? MakeBatch();
        Show(next);
        shown = next;
        next = old;
    }

    void Show(Batch b)
    {
        Shader.SetGlobalBuffer("_LampLights", b.lamps);
        Shader.SetGlobalBuffer("_LampStart", b.lampStart);
        Shader.SetGlobalBuffer("_LampList", b.lampList);
        Shader.SetGlobalBuffer("_RoadPieces", b.pieces);
        Shader.SetGlobalBuffer("_RoadStart", b.start);
        Shader.SetGlobalBuffer("_RoadList", b.list);
        Shader.SetGlobalVector("_RoadWindow", b.roadWindow);
        Shader.SetKeyword(tunnelKeyword, b.tunnels);
    }

    // --- Drawing ---

    void LateUpdate()
    {
        var origin = FloatingOrigin.Instance;
        Vector3 c = cam.transform.position;
        bool wasHigh = high;
        high = WorldWeather.FogDistance > (high ? 8000f : 8800f);
        Tick(origin.ToMap(c).xz, origin, wasHigh != high);

        // The lists keep their own origin, so nothing has to be made again when the world is moved back
        float2 d = (float2)(shown.origin - new double2(origin.X, origin.Z));
        var shift = new Vector4(d.x, 0, d.y, 0);
        Shader.SetGlobalVector("_ListShift", shift);
        Vector4 w = shown.lampWindow;
        Shader.SetGlobalVector("_LampWindow", new Vector4(w.x + d.x, w.y + d.y, w.z, w.w));

        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        for (int k = 0; k < 6; k++) planeVectors[k] = new Vector4(planes[k].normal.x, planes[k].normal.y, planes[k].normal.z, planes[k].distance);
        for (int i = 0; i < Shapes; i++)
        {
            if (shown.count[i] == 0) continue;
            shown.props[i].SetVector("_ItemShift", shift);
            bool picked = seenBuffers[i] != null, rods = IsRods(i);
            if (picked) Pick(i, c, shift);
            if (i == (int)StructureMeshes.Shape.Box) continue;             // too far for shadows
            var rp = new RenderParams(rods ? rodMaterial : material)
            {
                worldBounds = new Bounds(c, Vector3.one * 40000f), matProps = shown.props[i],
                shadowCastingMode = rods || i == (int)StructureMeshes.Shape.Tunnel ? ShadowCastingMode.Off : picked ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On, receiveShadows = false
            };
            Graphics.RenderPrimitives(rp, MeshTopology.Triangles, vertexCount[i], shown.count[i]);
        }
        broken.Draw(cam);
        DrawLamps(c, shift);
        if (shown.wireCount == 0) return;
        shown.wireProps.SetVector("_ItemShift", shift);
        var wp = new RenderParams(wireMaterial)
        {
            worldBounds = new Bounds(c, Vector3.one * 40000f), matProps = shown.wireProps,
            shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitives(wp, MeshTopology.Triangles, 72, shown.wireCount);
    }

    // Draws one kind of building: only what the camera can see.
    void Pick(int i, Vector3 c, Vector4 shift)
    {
        seenBuffers[i].SetCounterValue(0);
        cullShader.SetBuffer(0, "_Items", shown.items[i]);
        cullShader.SetBuffer(0, "_Out", seenBuffers[i]);
        cullShader.SetBuffer(0, "_BrokenKeys", broken.Keys);
        cullShader.SetVectorArray("_Planes", planeVectors);
        cullShader.SetVector("_CamPos", c);
        cullShader.SetVector("_ItemShift", shift);
        cullShader.SetVector("_CityLimits", new Vector4(CityRange, real ? SmallestNow : 0.0016f, shown.count[i], 0));
        int groups = (shown.count[i] + 63) / 64;
        cullShader.Dispatch(0, Mathf.Min(groups, 1024), (groups + 1023) / 1024, 1);
        GraphicsBuffer.CopyCount(seenBuffers[i], seenArgs[i], 4);
        var rp = new RenderParams(pickedMaterial)
        {
            worldBounds = new Bounds(c, Vector3.one * 60000f), matProps = shown.props[i], shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitivesIndirect(rp, MeshTopology.Triangles, seenArgs[i]);
    }

    // The glow of every lamp, and real lights around the vehicle for things drawn by Unity's own shaders.
    void DrawLamps(Vector3 c, Vector3 shift)
    {
        bool on = WorldWeather.Night > 0.01f && LampsDrawn > 0;
        if (on)
            Graphics.RenderPrimitives(new RenderParams(lampMaterial)
            {
                worldBounds = new Bounds(c, Vector3.one * 60000f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
            }, MeshTopology.Triangles, 6, LampsDrawn);

        if (Time.unscaledTime < nextLights) return;
        nextLights = Time.unscaledTime + 0.15f;
        // The closest lamps, sorted
        int found = 0;
        if (on)
        {
            var select = VehicleSelect.Instance;
            float3 me = (float3)(select && select.Current ? select.Current.transform.position : c) - (float3)shift;
            for (int i = 0; i < nearLamps.Length; i++)
            {
                float far = math.distancesq(nearLamps[i].pos, me);
                if (far > 70f * 70f || found == nearest.Length && far >= away[found - 1]) continue;
                int k = found < nearest.Length ? found++ : found - 1;
                for (; k > 0 && away[k - 1] > far; k--) { away[k] = away[k - 1]; nearest[k] = nearest[k - 1]; }
                away[k] = far; nearest[k] = i;
            }
        }
        for (int k = 0; k < lights.Length; k++)
        {
            if (k >= found)
            {
                if (lights[k] && lights[k].enabled) lights[k].enabled = false;
                continue;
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
            var lamp = nearLamps[nearest[k]];
            lights[k].transform.position = (Vector3)lamp.pos + shift;
            lights[k].color = (lamp.info & 4u) != 0 ? new Color(1f, 0.80f, 0.53f) : new Color(1f, 0.93f, 0.81f);
            float tall = (lamp.info >> 8 & 255u) * 0.1f;
            lights[k].intensity = tall * tall * 3f * WorldWeather.Night;
            lights[k].enabled = true;
        }
    }
}
