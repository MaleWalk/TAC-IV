using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

// One thing to draw: a building, a piece of bridge, a lamp... Same layout as Item in Structures.shader.
public struct CityItem { public float3 pos; public float2 axis, half; public float height, roof, pitch; public uint style, seed; }

// A piece of road for the ground shader. Same layout as RoadPiece in Roads.hlsl. info = RoadSeg.info; tunnels keep their levels in along and level.
public struct CityPiece { public float2 a, b; public float half, along; public uint kind, info; }

// A street lamp's light. Same layout as Lamp in Lamps.hlsl.
public struct CityLamp { public float3 pos; public uint info; }

// Finds everything to draw around the camera on a real map. Runs on another thread.
[BurstCompile(CompileSynchronously = true)]
public struct CityJob : IJob
{
    public TerrainGenSettings settings;
    public double2 here, origin;
    public float range, cellSize;
    public int cells, maxPieces;
    public float2 corner;                              // of the first road square, in Unity metres
    public bool high;
    [ReadOnly] public NativeArray<TaiwanMap.Sign> signs;

    public NativeList<CityItem> items;                 // sorted by shape when done
    public NativeList<byte> shapes;
    public NativeArray<int> first;                     // first item of each shape, one extra at the end
    public NativeList<CityPiece> pieces;
    public NativeArray<uint> start;
    public NativeList<uint> list;
    public float smallest, refresh;                    // smallest size / distance worth drawing; how far the camera moves before the next search
    public NativeList<CityLamp> lamps;
    public NativeArray<uint> lampStart;                // lamps near the camera, in squares
    public NativeList<uint> lampList;
    public float2 lampCorner;
    public const int LampCells = 128;
    public const float LampCell = 32f, LampReach = 27f;
    public NativeReference<int> tunnels;               // close by

    const float FullHouse = 900f, ShadeHouse = 1350f, RoadRange = 13500f;

    void Add(StructureMeshes.Shape s, in CityItem i) { items.Add(i); shapes.Add((byte)s); }

    float3 Local(float2 p, float y)
    {
        float2 q = (float2)((double2)p - origin);
        return new float3(q.x, y, q.y);
    }

    public void Execute()
    {
        ref var d = ref Towns.Raw;
        int grid = Towns.SegGrid, near = 0;
        float square = Towns.SegSquare;
        int2 lo = math.max((int2)math.floor((here - range) / square), 0), hi = math.min((int2)math.floor((here + range) / square), grid - 1);
        for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int c = z * grid + x;
                var me = new int2(x, z);
                for (int k = d.segStart[c]; k < d.segStart[c + 1]; k++)
                {
                    RoadSeg s = d.segs[d.segList[k]];
                    if (math.all((int2)math.floor((s.a + s.b) * 0.5f / square) == me)) Road(s, ref near);      // once, from its own square
                }
                for (int k = d.buildStart[c]; k < d.buildStart[c + 1]; k++)
                {
                    Building b = d.buildings[d.buildList[k]];
                    if (math.all((int2)math.floor(b.pos / square) == me)) House(b);
                }
            }
        tunnels.Value = near;
        for (int i = 0; i < signs.Length; i++) SignOver(signs[i]);
        SortItems();
        SortPieces();
        SortLamps();
    }

    void House(in Building b)
    {
        float dist = (float)math.distance((double2)b.pos, here);
        float size = math.max(b.height, math.cmax(b.half) * 1.1f);
        if (dist > range + refresh || size < (dist - refresh) * smallest) return;      // the graphics card checks again every frame
        var i = new CityItem { pos = Local(b.pos, b.ground), axis = b.axis, half = b.half, height = b.height, roof = b.roof, style = (uint)b.style, seed = b.seed };
        var full = b.style == 0 || b.style == 4 || b.style == 5 ? StructureMeshes.Shape.Gable : StructureMeshes.Shape.Flat;
        if (b.height > 300f) full = StructureMeshes.Shape.Box;
        // The simple shape has no wall around its roof, so make it as tall as that wall
        if (dist >= FullHouse && full != StructureMeshes.Shape.Box) { i.height += full == StructureMeshes.Shape.Gable ? i.roof * 0.5f : 0.8f; i.roof = 0f; }
        Add(dist < FullHouse ? full : dist < ShadeHouse + b.height ? StructureMeshes.Shape.BoxShade : StructureMeshes.Shape.Box, i);
    }

    static float RangeOf(int c) => c <= 5 ? 1e9f : c <= 7 ? 5500f : c == 8 ? 4200f : c <= 10 ? 1900f : 2600f;

    void Road(in RoadSeg s, ref int near)
    {
        float2 mid = (s.a + s.b) * 0.5f, v = s.b - s.a;
        float dist = (float)math.distance((double2)mid, here), len = math.length(v);
        int c = s.Class;
        if (len < 0.05f) return;
        if (dist < range) Lamps(s, c, v / len, len, dist);
        if (dist > math.min(math.min(range, RoadRange), RangeOf(c) * (high ? 1.5f : 1f))) return;
        float2 dir = v / len, right = new float2(dir.y, -dir.x);
        float pitch = (s.levelB - s.levelA) / len, level = (s.levelA + s.levelB) * 0.5f;
        bool city = (s.info >> 14 & 1u) != 0, freeL = (s.info >> 11 & 1u) != 0, freeR = (s.info >> 12 & 1u) != 0;

        if (s.IsTunnel)
        {
            if (dist < 4000f)
            {
                Add(StructureMeshes.Shape.Tunnel, new CityItem { pos = Local(mid, level + 0.06f), axis = dir, half = new float2(s.half + 0.9f, len * 0.5f + 0.25f), pitch = pitch, style = 10, seed = s.info, roof = s.along + len * 0.5f, height = s.reach / Towns.TunnelHeight });
                if (dist < 2500f) near++;
                if (pieces.Length < maxPieces) pieces.Add(new CityPiece { a = Local(s.a, 0).xz, b = Local(s.b, 0).xz, half = s.half + 0.9f, along = s.levelA, kind = 3u | (uint)(s.reach * 20f) << 3, info = math.asuint(s.levelB) });
            }
            return;
        }
        if (s.IsBridge)
        {
            Add(StructureMeshes.Shape.Deck, new CityItem { pos = Local(mid, level + 0.06f), axis = dir, half = new float2(s.half + 0.5f, len * 0.5f + 0.2f), pitch = pitch, style = 10, seed = s.info, roof = s.along + len * 0.5f });
            if (dist < 3500f) Pillars(s, dir, right, len, pitch);
        }
        else if (pieces.Length < maxPieces)
            pieces.Add(new CityPiece { a = Local(s.a, 0).xz, b = Local(s.b, 0).xz, half = s.half, along = s.along, kind = (uint)s.kind, info = s.info });

        // Barriers
        bool fast = c <= 1, road = c <= 3;
        for (int side = -1; side <= 1; side += 2)
        {
            bool free = side < 0 ? freeL : freeR;
            if (!free) continue;
            bool wall = s.IsBridge || fast && side < 0;
            if (wall && dist < (c <= 3 ? 4500f : 2500f))
                Add(StructureMeshes.Shape.Wall, new CityItem { pos = Local(mid + right * (side * (s.half + 0.2f)), level), axis = dir, half = new float2(0.3f, len * 0.5f + 0.1f), pitch = pitch, height = 0.95f, style = 11, seed = s.info });
            else if (!wall && (road || c <= 5 && !city && s.reach > 0f) && (road || side > 0) && dist < 1500f)
                Add(StructureMeshes.Shape.Rail, new CityItem { pos = Local(mid + right * (side * (s.half + 0.6f)), level), axis = dir * side, half = new float2(0.2f, len * 0.5f), pitch = pitch * side, height = 0.8f, style = 11, seed = s.info });
            if (s.IsBridge && c <= 2 && city && side > 0 && dist < 3000f && (math.hash(new int2(s.Road, (int)(s.along / 300f))) & 3u) == 0u)
                Add(StructureMeshes.Shape.NoiseWall, new CityItem { pos = Local(mid + right * (s.half + 0.35f), level + 0.9f), axis = dir, half = new float2(0.1f, len * 0.5f + 0.1f), pitch = pitch, height = 2.6f, style = 11, seed = s.info });
        }

    }

    // Street lights every 40 m, where nothing is in the way. The posts are drawn when close, the lights always.
    void Lamps(in RoadSeg s, int c, float2 dir, float len, float dist)
    {
        bool city = (s.info >> 14 & 1u) != 0, freeR = (s.info >> 12 & 1u) != 0;
        bool lit = city && c <= 6 || s.IsBridge && c <= 3 || city && c == 8 || c == 1;
        if (!lit || s.IsTunnel || c <= 5 && !freeR) return;
        float2 right = new float2(dir.y, -dir.x);
        float gap = c == 8 ? 34f : 40f, tall = c == 8 ? 6f : 10f;
        int level = (int)math.clamp(math.log2(math.max(dist - refresh, 1f) / 3500f), 0f, 3f);      // far away fewer, see Lamps.shader
        for (int k = (int)math.ceil(s.along / gap); k * gap < s.along + len; k++)
        {
            float t = (k * gap - s.along) / len;
            int rank = math.min(math.tzcnt(k), 3);
            if (rank < level) continue;
            float2 p = math.lerp(s.a, s.b, t) + right * (s.half + (s.IsBridge ? 0.3f : 0.9f));
            float ground = math.lerp(s.levelA, s.levelB, t);
            lamps.Add(new CityLamp { pos = Local(p - right * 2.6f, ground + tall + 0.35f), info = (uint)rank | (c <= 1 || (math.hash(new int2(s.Road, 7)) & 3u) == 0u ? 4u : 0u) | (uint)(tall * 10f) << 8 });
            if (dist < 1900f) Add(StructureMeshes.Shape.Lamp, new CityItem { pos = Local(p, ground), axis = dir, half = 1f, height = tall, style = 8, seed = 1 });
        }
    }

    void Pillars(in RoadSeg s, float2 dir, float2 right, float len, float pitch)
    {
        const float gap = 38f;
        for (int k = (int)math.ceil(s.along / gap); k * gap < s.along + len; k++)
        {
            float at = k * gap - s.along;
            for (int n = 0; n < 5; n++)
            {
                float q = at + (n == 0 ? 0f : n == 1 ? 8f : n == 2 ? -8f : n == 3 ? 15f : -15f);
                if (q < 0f || q > len) continue;
                float2 p = s.a + dir * q;
                float deck = s.levelA + pitch * q, ground = TerrainGen.Height(p.x, p.y, settings, 8f), height = deck - 1.5f - ground;
                if (height < 1.6f) break;
                if (Blocked(p, deck, s.Road)) continue;
                Add(StructureMeshes.Shape.Pillar, new CityItem { pos = Local(p, ground), axis = dir, half = new float2(s.half, 1f), height = height, style = 11, seed = s.info });
                break;
            }
        }
    }

    // Would a pillar here stand on a road below?
    static bool Blocked(float2 p, float deck, int road)
    {
        ref var d = ref Towns.Raw;
        int2 g = (int2)math.floor(p / Towns.SegSquare);
        int grid = Towns.SegGrid;
        if (math.any(g < 0) || math.any(g >= grid)) return false;
        for (int k = d.segStart[g.y * grid + g.x]; k < d.segStart[g.y * grid + g.x + 1]; k++)
        {
            RoadSeg s = d.segs[d.segList[k]];
            if (s.Road == road || s.IsTunnel) continue;
            float2 ap = p - s.a, v = s.b - s.a;
            float t = math.saturate(math.dot(ap, v) / math.max(math.dot(v, v), 1e-3f));
            if (math.length(ap - v * t) < s.half + 1.2f && math.lerp(s.levelA, s.levelB, t) < deck - 2.5f) return true;
        }
        return false;
    }

    void SignOver(in TaiwanMap.Sign g)
    {
        if (math.distancesq((double2)g.pos, here) > 2600.0 * 2600.0) return;
        Add(StructureMeshes.Shape.Gantry, new CityItem { pos = Local(g.pos, g.level), axis = g.dir, half = new float2(g.half + 1.2f, 1f), height = 6.2f, style = 11, seed = (uint)g.text });
    }

    void SortItems()
    {
        int kinds = first.Length - 1;
        for (int i = 0; i <= kinds; i++) first[i] = 0;
        for (int i = 0; i < items.Length; i++) first[shapes[i]] = first[shapes[i]] + 1;
        int sum = 0;
        for (int i = 0; i <= kinds; i++) { int c = first[i]; first[i] = sum; sum += c; }
        var copy = new NativeArray<CityItem>(items.AsArray(), Allocator.Temp);
        for (int i = 0; i < copy.Length; i++) { int k = first[shapes[i]]; items[k] = copy[i]; first[shapes[i]] = k + 1; }
        for (int i = kinds; i > 0; i--) first[i] = first[i - 1];
        first[0] = 0;
    }

    // Sorts near lamps into squares, so every spot of ground knows which lamps reach it.
    void SortLamps()
    {
        for (int i = 0; i < lampStart.Length; i++) lampStart[i] = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1)
            {
                uint sum = 0;
                for (int i = 0; i < lampStart.Length; i++) { uint c = lampStart[i]; lampStart[i] = sum; sum += c; }
                lampList.Resize((int)sum, NativeArrayOptions.UninitializedMemory);
            }
            for (int i = 0; i < lamps.Length; i++)
            {
                float2 p = lamps[i].pos.xz - lampCorner;
                int2 lo = math.max((int2)math.floor((p - LampReach) / LampCell), 0), hi = math.min((int2)math.floor((p + LampReach) / LampCell), LampCells - 1);
                for (int z = lo.y; z <= hi.y; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        int k = z * LampCells + x;
                        if (pass == 1) lampList[(int)lampStart[k]] = (uint)i;
                        lampStart[k] = lampStart[k] + 1;
                    }
            }
        }
        for (int i = lampStart.Length - 1; i > 0; i--) lampStart[i] = lampStart[i - 1];
        lampStart[0] = 0;
    }

    // Sorts road pieces into squares for the shaders.
    void SortPieces()
    {
        const float pad = 6f;
        for (int i = 0; i < start.Length; i++) start[i] = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1)
            {
                uint sum = 0;
                for (int i = 0; i < start.Length; i++) { uint c = start[i]; start[i] = sum; sum += c; }
                list.Resize((int)sum, NativeArrayOptions.UninitializedMemory);
            }
            for (int i = 0; i < pieces.Length; i++)
            {
                CityPiece s = pieces[i];
                float2 v = s.b - s.a;
                float reach = s.half + pad, r = reach + cellSize * 0.71f;
                int2 lo = math.max((int2)math.floor((math.min(s.a, s.b) - reach - corner) / cellSize), 0);
                int2 hi = math.min((int2)math.floor((math.max(s.a, s.b) + reach - corner) / cellSize), cells - 1);
                for (int z = lo.y; z <= hi.y; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                    {
                        float2 m = corner + (new float2(x, z) + 0.5f) * cellSize;
                        float t = math.saturate(math.dot(m - s.a, v) / math.max(math.dot(v, v), 1e-3f));
                        if (math.distancesq(m, s.a + v * t) > r * r) continue;
                        int k = z * cells + x;
                        if (pass == 1) list[(int)start[k]] = (uint)i;
                        start[k] = start[k] + 1;
                    }
            }
        }
        for (int i = start.Length - 1; i > 0; i--) start[i] = start[i - 1];
        start[0] = 0;
    }
}
