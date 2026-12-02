using System.Collections.Generic;
using Unity.Collections;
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
    const int MaxPieces = 65536, MaxList = 262144, MaxItems = 16384, MaxWires = 24576;
    const int Shapes = (int)StructureMeshes.Shape.Count;

    public Camera cam;
    public Material material, wireMaterial;

    struct Piece { public float2 a, b; public float half, along; public uint kind; public float pad; }
    struct Item { public float3 pos; public float2 axis, half; public float height, roof, pitch; public uint style, seed; }
    struct Wire { public float3 a, b; public float sag, radius; }

    readonly List<Piece> pieces = new List<Piece>();
    readonly List<Item>[] items = new List<Item>[Shapes];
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
    double2 builtAt = double.MaxValue;
    int builtShift = -1;
    bool high;                                   // seen from high up: twice as far, with coarser squares
    float Range => high ? FarRange : NearRange;
    float CellSize => high ? 128f : 64f;

    public int BuildingsDrawn => items[0].Count + items[1].Count + items[2].Count;
    public int PylonsDrawn => items[(int)StructureMeshes.Shape.Pylon].Count;
    public int PolesDrawn => items[(int)StructureMeshes.Shape.Pole].Count;
    public int BridgesDrawn => items[(int)StructureMeshes.Shape.Bridge].Count;
    public int WiresDrawn => wires.Count;
    public int PiecesUsed => pieces.Count;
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
            itemBuffers[i] = new ComputeBuffer(MaxItems, 48);
            items[i] = new List<Item>();
            props[i] = new MaterialPropertyBlock();
            props[i].SetBuffer("_Parts", meshes[i]);
            props[i].SetBuffer("_Items", itemBuffers[i]);
        }
        startBuffer.SetData(start);
        Shader.SetGlobalBuffer("_RoadPieces", pieceBuffer);
        Shader.SetGlobalBuffer("_RoadStart", startBuffer);
        Shader.SetGlobalBuffer("_RoadList", listBuffer);
    }

    void OnDestroy()
    {
        Shader.SetGlobalVector("_RoadWindow", Vector4.zero);
        pieceBuffer?.Release(); startBuffer?.Release(); listBuffer?.Release(); wireBuffer?.Release();
        for (int i = 0; i < Shapes; i++) { meshes[i]?.Release(); itemBuffers[i]?.Release(); }
    }

    void LateUpdate()
    {
        var origin = FloatingOrigin.Instance;
        Vector3 c = cam.transform.position;
        double2 here = origin.ToMap(c).xz;
        bool wasHigh = high;
        high = WorldWeather.FogDistance > (high ? 8000f : 8800f);
        if (wasHigh != high || math.any(math.abs(here - builtAt) > (high ? Refresh * 2f : Refresh)) || builtShift != origin.ShiftCount)
        {
            float t = Time.realtimeSinceStartup;
            Collect(here, origin);
            LastCollectMs = (Time.realtimeSinceStartup - t) * 1000f;
        }

        for (int i = 0; i < Shapes; i++)
        {
            if (items[i].Count == 0) continue;
            var rp = new RenderParams(material)
            {
                worldBounds = new Bounds(c, Vector3.one * 40000f), matProps = props[i],
                shadowCastingMode = ShadowCastingMode.On, receiveShadows = false
            };
            Graphics.RenderPrimitives(rp, MeshTopology.Triangles, vertexCount[i], math.min(items[i].Count, MaxItems));
        }
        if (wires.Count == 0) return;
        var wp = new RenderParams(wireMaterial)
        {
            worldBounds = new Bounds(c, Vector3.one * 40000f), matProps = wireProps,
            shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitives(wp, MeshTopology.Triangles, 60, math.min(wires.Count, MaxWires));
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
        for (int i = 0; i < Shapes; i++) if (items[i].Count > 0) itemBuffers[i].SetData(items[i], 0, 0, math.min(items[i].Count, MaxItems));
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
            items[(int)StructureMeshes.Shape.Bridge].Add(new Item
            {
                pos = Local((s.a + s.b) * 0.5f, (s.levelA + s.levelB) * 0.5f + 0.06f, o), axis = dir,
                half = new float2(s.half + 0.6f, len * 0.5f + 0.15f), pitch = (s.levelB - s.levelA) / len, style = 10,
                roof = s.along + len * 0.5f
            });
        }
        pieces.Add(new Piece { a = (float2)((double2)s.a - o), b = (float2)((double2)s.b - o), half = s.half, along = s.along, kind = (uint)s.kind });

        if (s.Kind != RoadSeg.Main || math.distancesq((double2)s.a, here) > PoleRange * PoleRange || !HasPole(i)) return;
        float3 p = Local(PoleSpot(s), s.levelA, o);
        items[(int)StructureMeshes.Shape.Pole].Add(new Item { pos = p, axis = dir, half = 1f, height = 1f, style = 8 });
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
        items[(int)shape].Add(new Item { pos = Local(b.pos, b.ground, o), axis = b.axis, half = b.half, height = b.height, roof = b.roof, style = (uint)b.style, seed = b.seed });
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
                Piece s = pieces[i];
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
