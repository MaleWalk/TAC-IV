using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

// Town ground is a gently tilted plane that blends into the natural land around it.
public struct Town
{
    public float2 pos, slope, axis;        // axis = direction of the main street
    public float radius, fade, level;
    public float Plane(float2 d) => level + math.dot(slope, d);
}

public struct RoadSeg
{
    public const int Main = 0, Street = 1, Clearing = 2, Bridge = 4;       // Clearing = only keeps trees away
    public float2 a, b;
    public float levelA, levelB, half;     // half the width of the tarmac
    public int kind;                       // kind (bits 0-1), bridge (bit 2), road number (bits 3+)
    public float along;                    // distance from the start of the road
    public int Kind => kind & 3;
    public bool IsBridge => (kind & Bridge) != 0;
    public int Road => kind >> 3;
}

public enum BuildingStyle { House, Flats, Office, Shop, Warehouse, Church, Tower, Pylon, Pole, Substation }

public struct Building
{
    public float2 pos, half, axis;         // half = half the size sideways (x) and lengthways (y, along axis)
    public float ground, height, roof;     // wall height, extra roof height
    public int style;
    public uint seed;
}

public struct PowerSpan { public float2 a, b, sideA, sideB; public float groundA, groundB; }

// Towns, roads, buildings and power lines for the whole map. TownBuilder fills this once at start.
public static class Towns
{
    public struct Data
    {
        public UnsafeList<Town> towns;
        public UnsafeList<RoadSeg> segs;
        public UnsafeList<Building> buildings;
        public UnsafeList<int> townStart, townList, segStart, segList, buildStart, buildList;
        public float sea;
        public int ready;                  // 0 nothing, 1 towns only, 2 roads, 3 buildings too
    }
    class Key { }
    static readonly SharedStatic<Data> shared = SharedStatic<Data>.GetOrCreate<Key>();
    public static ref Data Raw => ref shared.Data;

    public const int TownGrid = 512, SegGrid = 2048;                       // 1024 m and 256 m squares
    public const float TownSquare = TerrainGen.MapSize / TownGrid, SegSquare = TerrainGen.MapSize / SegGrid;
    public const float Reach = 64f;        // how far from the tarmac a road shapes the land

    // Managed copies for drawing
    public static PowerSpan[] Power;       // set in Clear: a starting value here would stop Burst compiling every job that uses Towns
    public static int TownCount => shared.Data.ready >= 1 ? shared.Data.towns.Length : 0;
    public static int SegCount => shared.Data.ready >= 2 ? shared.Data.segs.Length : 0;
    public static int BuildingCount => shared.Data.ready >= 3 ? shared.Data.buildings.Length : 0;
    public static Town GetTown(int i) => shared.Data.towns[i];
    public static RoadSeg GetSeg(int i) => shared.Data.segs[i];
    public static Building GetBuilding(int i) => shared.Data.buildings[i];

    public static void Clear()
    {
        ref Data d = ref shared.Data;
        if (d.ready >= 1) { d.towns.Dispose(); d.townStart.Dispose(); d.townList.Dispose(); }
        if (d.ready >= 2) { d.segs.Dispose(); d.segStart.Dispose(); d.segList.Dispose(); }
        if (d.ready >= 3) { d.buildings.Dispose(); d.buildStart.Dispose(); d.buildList.Dispose(); }
        d = default;
        Power = System.Array.Empty<PowerSpan>();
    }

    static bool SegRange(double x, double z, in Data d, out int from, out int to)
    {
        from = to = 0;
        int gx = (int)math.floor(x / SegSquare), gz = (int)math.floor(z / SegSquare);
        if (d.ready < 2 || gx < 0 || gz < 0 || gx >= SegGrid || gz >= SegGrid) return false;
        from = d.segStart[gz * SegGrid + gx]; to = d.segStart[gz * SegGrid + gx + 1];
        return from < to;
    }

    static float DistanceTo(double2 p, in RoadSeg s, out float t)
    {
        float2 ap = (float2)(p - (double2)s.a), v = s.b - s.a;
        t = math.saturate(math.dot(ap, v) / math.max(math.dot(v, v), 1e-3f));
        return math.length(ap - v * t);
    }

    // Reshapes the ground for towns and roads.
    public static float Shape(double x, double z, float h)
    {
        ref Data d = ref shared.Data;
        if (d.ready == 0) return h;
        var p = new double2(x, z);
        int gx = (int)math.floor(x / TownSquare), gz = (int)math.floor(z / TownSquare);
        if (gx >= 0 && gz >= 0 && gx < TownGrid && gz < TownGrid)
            for (int i = d.townStart[gz * TownGrid + gx]; i < d.townStart[gz * TownGrid + gx + 1]; i++)
            {
                Town t = d.towns[d.townList[i]];
                float2 o = (float2)(p - (double2)t.pos);
                float r = math.length(o);
                if (r < t.radius + t.fade) h = math.lerp(t.Plane(o), h, math.smoothstep(t.radius, t.radius + t.fade, r));
            }

        if (!SegRange(x, z, d, out int from, out int to)) return h;
        float sum = 0f, weight = 0f, edge = Reach;
        for (int i = from; i < to; i++)
        {
            RoadSeg s = d.segs[d.segList[i]];
            if (s.Kind == RoadSeg.Clearing) continue;
            float dist = DistanceTo(p, s, out float t), e = dist - s.half;
            if (e >= Reach) continue;
            float near = 1f - math.max(e, 0f) / Reach, q = dist * dist + 0.5f;
            float w = near * near / (q * q * q);
            sum += math.lerp(s.levelA, s.levelB, t) * w;
            weight += w;
            edge = math.min(edge, e);
        }
        if (weight <= 0f) return h;
        // Flat under the road, then banks that get steeper until they meet the natural ground.
        float level = sum / weight, off = math.max(0f, edge - 1.5f), room = 0.5f * off + 0.012f * off * off;
        float shaped = math.lerp(math.clamp(h, level - room, level + room), h, math.smoothstep(Reach * 0.7f, Reach, edge));
        float bank = Rivers.BankDistance(x, z, out _);       // leave rivers alone: bridges cross them
        float dry = math.smoothstep(2f, 12f, bank);
        // Banks higher than the bridge are dug away, so nothing sticks up through it
        return math.min(math.lerp(h, shaped, dry), level + room - 0.3f * (1f - dry) + math.max(0f, h - level) * math.smoothstep(Reach * 0.7f, Reach, edge));
    }

    // Distance past the edge of the closest road (negative = on it). 1000 if there is none close.
    public static float RoadEdge(double x, double z, bool clearings = false)
    {
        ref Data d = ref shared.Data;
        float best = 1000f;
        if (!SegRange(x, z, d, out int from, out int to)) return best;
        var p = new double2(x, z);
        for (int i = from; i < to; i++)
        {
            RoadSeg s = d.segs[d.segList[i]];
            if (s.Kind == RoadSeg.Clearing && !clearings) continue;
            best = math.min(best, DistanceTo(p, s, out _) - s.half);
        }
        return best;
    }

    // Same, ignoring one road.
    public static float OtherRoadEdge(double x, double z, int road)
    {
        ref Data d = ref shared.Data;
        float best = 1000f;
        if (!SegRange(x, z, d, out int from, out int to)) return best;
        var p = new double2(x, z);
        for (int i = from; i < to; i++)
        {
            RoadSeg s = d.segs[d.segList[i]];
            if (s.Kind != RoadSeg.Clearing && s.Road != road) best = math.min(best, DistanceTo(p, s, out _) - s.half);
        }
        return best;
    }

    // Small terrain bumps fade out on roads. Matches RoadDetail in Roads.hlsl.
    public static float DetailAmount(double x, double z) => math.smoothstep(1f, 5f, RoadEdge(x, z));

    // Road surface of a bridge over this spot.
    public static bool BridgeDeck(double x, double z, out float level)
    {
        ref Data d = ref shared.Data;
        level = 0f;
        if (!SegRange(x, z, d, out int from, out int to)) return false;
        var p = new double2(x, z);
        for (int i = from; i < to; i++)
        {
            RoadSeg s = d.segs[d.segList[i]];
            if (!s.IsBridge || DistanceTo(p, s, out float t) > s.half + 0.6f) continue;
            level = math.lerp(s.levelA, s.levelB, t) + 0.06f;
            return true;
        }
        return false;
    }

    // Is there a building within pad metres?
    public static bool NearBuilding(double x, double z, float pad) => FindBuilding(x, z, pad, out _) >= 0;

    // Building at a spot, or -1. local = position measured along its sides.
    public static int FindBuilding(double x, double z, float pad, out float2 local)
    {
        ref Data d = ref shared.Data;
        local = 0f;
        int gx = (int)math.floor(x / SegSquare), gz = (int)math.floor(z / SegSquare);
        if (d.ready < 3 || gx < 0 || gz < 0 || gx >= SegGrid || gz >= SegGrid) return -1;
        var p = new double2(x, z);
        for (int i = d.buildStart[gz * SegGrid + gx]; i < d.buildStart[gz * SegGrid + gx + 1]; i++)
        {
            Building b = d.buildings[d.buildList[i]];
            float2 o = (float2)(p - (double2)b.pos);
            local = new float2(o.x * b.axis.y - o.y * b.axis.x, math.dot(o, b.axis));
            if (math.all(math.abs(local) < b.half + pad)) return d.buildList[i];
        }
        return -1;
    }

    // Sorts things into grid squares for quick lookup.
    public static void Index(int count, int grid, System.Func<int, (float2 lo, float2 hi)> box, ref UnsafeList<int> start, ref UnsafeList<int> list)
    {
        float square = TerrainGen.MapSize / grid;
        var counts = new int[grid * grid + 1];
        var items = new List<(int cell, int id)>();
        for (int i = 0; i < count; i++)
        {
            var (a, b) = box(i);
            int2 lo = math.max((int2)math.floor(a / square), 0), hi = math.min((int2)math.floor(b / square), grid - 1);
            for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++) { items.Add((z * grid + x, i)); counts[z * grid + x]++; }
        }
        start = new UnsafeList<int>(counts.Length, Allocator.Persistent);
        list = new UnsafeList<int>(math.max(items.Count, 1), Allocator.Persistent);
        list.Resize(math.max(items.Count, 1));
        int sum = 0;
        for (int i = 0; i < counts.Length; i++) { int c = counts[i]; counts[i] = sum; start.Add(sum); sum += c; }
        foreach (var it in items) list[counts[it.cell]++] = it.id;
    }
}
