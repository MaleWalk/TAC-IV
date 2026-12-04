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
    public float reach;                    // real roads: how far it shapes the land, 0 = not at all. Tunnels: room inside
    // Real roads: class (bits 0-3), one way (4), lanes (5-8), bridge (9), tunnel (10), free side for a barrier left (11) and right (12), lies on the ground (13), in a city (14), real (15)
    public uint info;
    public const uint Real = 1u << 15;
    public bool IsReal => (info & Real) != 0;
    public bool IsTunnel => (info >> 10 & 1u) != 0;
    public bool IsElevated => IsReal && IsBridge;
    public int Class => (int)(info & 15u);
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

// Something that holds up wires. side = direction of its arms.
public struct Support { public float2 pos, side; public float ground, tall; public int kind; }
public struct PowerSpan { public int a, b; public float sag; }      // from one support to the next

// Sizes of power line supports, as shares of their height.
public static class Pylons
{
    public const int Big = 0, Middle = 1, Small = 2, Tube = 3, Pole = 4, Frame = 5;      // 345 kV, 161 kV, 69 kV, steel tube, street pole, frame at a substation

    // Arms from low to high.
    public static float ArmY(int kind, int k) => kind == Big ? 0.62f + 0.133f * k : kind == Tube ? 0.62f + 0.13f * k : 0.58f + 0.14f * k;
    public static float ArmX(int kind, int k) => kind == Big ? 0.155f - 0.02f * k : kind == Tube ? (k == 1 ? 0.105f : 0.09f) : k == 1 ? 0.145f : k == 0 ? 0.125f : 0.112f;
    public static float Insulator(int kind) => kind == Big ? 3.4f : kind == Middle ? 1.8f : kind == Small ? 1.1f : kind == Tube ? 1.2f : kind == Frame ? 0.9f : 0f;
    // Share of the height where the lowest wire hangs.
    public static float Low(int kind) => kind == Pole ? 0.80f : kind == Frame ? 0.90f : ArmY(kind, 0) - 0.05f;

    // Where wire w hangs, in metres: x along the arms, y up. 0-5 = three on each side, 6 and 7 = earth wires at the top.
    public static float2 Hang(int kind, int w, float tall)
    {
        int k = w / 2;
        float s = (w & 1) == 0 ? -1f : 1f;
        if (kind == Pole) return w < 3 ? new float2((w - 1) * 1.02f, tall + 0.12f) : w == 3 ? new float2(0.16f, tall * 0.76f) : new float2(0.2f, tall * 0.55f);
        if (kind == Frame) return w < 6 ? new float2(s * (0.12f + 0.16f * k) * tall, tall * 0.96f - 0.9f) : new float2(s * 0.5f * tall, tall * 1.1f);
        if (w < 6) return new float2(s * ArmX(kind, k) * tall, ArmY(kind, k) * tall - Insulator(kind));
        return kind == Big ? new float2(s * 0.085f * tall, tall * 0.985f) : new float2(0f, tall);
    }
}

// Towns, roads, buildings and power lines for the whole map. TownBuilder fills this once at start.
public static class Towns
{
    public struct Data
    {
        public UnsafeList<Town> towns;
        public UnsafeList<RoadSeg> segs;
        public UnsafeList<Building> buildings;
        public UnsafeList<int> townStart, townList, segStart, segList, buildStart, buildList;
        public UnsafeList<Support> supports;
        public UnsafeList<PowerSpan> spans;
        public UnsafeList<int> spanStart, spanList;
        public int lines;                  // 1 = power lines are there
        public float sea;
        public int grid, real;             // squares per side for roads and houses; 1 = real roads
        public int ready;                  // 0 nothing, 1 towns only, 2 roads, 3 buildings too
    }
    class Key { }
    static readonly SharedStatic<Data> shared = SharedStatic<Data>.GetOrCreate<Key>();
    public static ref Data Raw => ref shared.Data;

    public const int TownGrid = 512, WorldSegGrid = 2048;                  // 1024 m and 256 m squares
    public const float TownSquare = TerrainGen.MapSize / TownGrid;
    public static int SegGrid => shared.Data.grid == 0 ? WorldSegGrid : shared.Data.grid;
    public static float SegSquare => TerrainGen.MapSize / SegGrid;
    public const float Reach = 64f;        // how far from the tarmac a road shapes the land

    public static int TownCount => shared.Data.ready >= 1 ? shared.Data.towns.Length : 0;
    public static int SegCount => shared.Data.ready >= 2 ? shared.Data.segs.Length : 0;
    public static int BuildingCount => shared.Data.ready >= 3 ? shared.Data.buildings.Length : 0;
    public static Town GetTown(int i) => shared.Data.towns[i];
    public static RoadSeg GetSeg(int i) => shared.Data.segs[i];
    public static Building GetBuilding(int i) => shared.Data.buildings[i];
    public static void SetBuilding(int i, in Building b) => shared.Data.buildings[i] = b;

    public static void Clear()
    {
        ref Data d = ref shared.Data;
        if (d.ready >= 1) { d.towns.Dispose(); d.townStart.Dispose(); d.townList.Dispose(); }
        if (d.ready >= 2) { d.segs.Dispose(); d.segStart.Dispose(); d.segList.Dispose(); }
        if (d.ready >= 3) { d.buildings.Dispose(); d.buildStart.Dispose(); d.buildList.Dispose(); }
        if (d.lines != 0) { d.supports.Dispose(); d.spans.Dispose(); d.spanStart.Dispose(); d.spanList.Dispose(); }
        d = default;
    }

    static bool SegRange(double x, double z, in Data d, out int from, out int to)
    {
        from = to = 0;
        int SegGrid = d.grid == 0 ? WorldSegGrid : d.grid;
        double SegSquare = TerrainGen.MapSize / SegGrid;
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
        float sum = 0f, weight = 0f, edge = Reach, rel = 1f, roof = float.MaxValue;
        for (int i = from; i < to; i++)
        {
            RoadSeg s = d.segs[d.segList[i]];
            if (s.Kind == RoadSeg.Clearing) continue;
            float reach = Reach;
            if (s.IsReal)
            {
                if (s.reach <= 0f || s.IsTunnel) continue;
                if (s.IsBridge)                              // nothing may stick up through a bridge
                {
                    float2 ap = (float2)(p - (double2)s.a), v = s.b - s.a;
                    float u = math.dot(ap, v) / math.max(math.dot(v, v), 1e-3f);
                    if (u <= 0f || u >= 1f) continue;
                    float over = math.length(ap - v * u) - s.half;
                    if (over < 4f) roof = math.min(roof, math.lerp(s.levelA, s.levelB, u) - 1.7f + math.max(0f, over - 0.8f));
                    continue;
                }
                reach = s.reach;
            }
            float dist = DistanceTo(p, s, out float t), e = dist - s.half;
            if (e >= reach) continue;
            rel = math.min(rel, math.max(e, 0f) / reach);
            float near = 1f - math.max(e, 0f) / reach, q = s.IsReal ? math.max(e, 0f) * math.max(e, 0f) + 0.015f * dist * dist + 0.3f : dist * dist + 0.5f;
            float w = near * near / (q * q * q);
            sum += math.lerp(s.levelA, s.levelB, t) * w;
            weight += w;
            edge = math.min(edge, e);
        }
        if (weight <= 0f) return math.min(h, roof);
        if (edge <= 0.6f) roof = float.MaxValue;
        // Flat under the road, then banks that get steeper until they meet the natural ground.
        float level = sum / weight, off = math.max(0f, edge - 1.5f), room = 0.5f * off + 0.012f * off * off;
        float shaped = math.lerp(math.clamp(h, level - room, level + room), h, math.smoothstep(0.7f, 1f, rel));
        float bank = Rivers.BankDistance(x, z, out _);       // leave rivers alone: bridges cross them
        float dry = math.smoothstep(2f, 12f, bank);
        // Banks higher than the bridge are dug away, so nothing sticks up through it
        return math.min(roof, math.min(math.lerp(h, shaped, dry), level + room - 0.3f * (1f - dry) + math.max(0f, h - level) * math.smoothstep(0.7f, 1f, rel)));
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
            if (s.Kind == RoadSeg.Clearing && !clearings || s.IsTunnel) continue;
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

    public const float TunnelHeight = 5.4f;

    // Real roads: is there a bridge or tunnel floor for something at height y? ground = the land there.
    public static bool Deck(double x, double z, float y, float ground, out float level)
    {
        ref Data d = ref shared.Data;
        level = 0f;
        if (d.real == 0 || !SegRange(x, z, d, out int from, out int to)) return false;
        var p = new double2(x, z);
        float best = float.MinValue, lowest = float.MaxValue;
        bool cut = false;
        for (int i = from; i < to; i++)
        {
            RoadSeg s = d.segs[d.segList[i]];
            if (!s.IsBridge && !s.IsTunnel || DistanceTo(p, s, out float t) > s.half + 0.6f) continue;
            float l = math.lerp(s.levelA, s.levelB, t) + 0.06f;
            if (s.IsTunnel && ground > l - 1f && ground < l + s.reach) cut = true;       // the land is open here
            if (l <= y + 1.4f) best = math.max(best, l);
            lowest = math.min(lowest, l);
        }
        if (lowest == float.MaxValue) return false;
        if (!cut && ground <= y + 1.4f && ground >= best) return false;                        // standing on the land
        if (!cut && best == float.MinValue) return false;
        level = best == float.MinValue ? lowest : best;
        return true;
    }

    // Is this spot where a tunnel breaks through the land?
    public static bool InCut(double x, double z, float ground)
    {
        ref Data d = ref shared.Data;
        if (d.real == 0 || !SegRange(x, z, d, out int from, out int to)) return false;
        for (int i = from; i < to; i++)
        {
            RoadSeg s = d.segs[d.segList[i]];
            if (!s.IsTunnel || DistanceTo(new double2(x, z), s, out float t) > s.half + 2f) continue;
            float l = math.lerp(s.levelA, s.levelB, t);
            if (ground > l - 2f && ground < l + s.reach + 3f) return true;
        }
        return false;
    }

    // Is this spot right below low wires? Trees are cut there.
    public static bool UnderWires(double x, double z, float ground)
    {
        ref Data d = ref shared.Data;
        int gx = (int)math.floor(x / TownSquare), gz = (int)math.floor(z / TownSquare);
        if (d.lines == 0 || gx < 0 || gz < 0 || gx >= TownGrid || gz >= TownGrid) return false;
        for (int i = d.spanStart[gz * TownGrid + gx]; i < d.spanStart[gz * TownGrid + gx + 1]; i++)
        {
            PowerSpan s = d.spans[d.spanList[i]];
            Support a = d.supports[s.a], b = d.supports[s.b];
            float2 ap = (float2)(new double2(x, z) - (double2)a.pos), v = b.pos - a.pos;
            float t = math.saturate(math.dot(ap, v) / math.max(math.dot(v, v), 1e-3f));
            bool small = a.kind == Pylons.Pole || b.kind == Pylons.Pole;
            if (math.length(ap - v * t) > (small ? 3.5f : 15f)) continue;
            float wire = math.lerp(a.ground + a.tall * Pylons.Low(a.kind), b.ground + b.tall * Pylons.Low(b.kind), t) - 4f * t * (1f - t) * s.sag;
            if (wire - ground < 25f) return true;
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
        int SegGrid = d.grid == 0 ? WorldSegGrid : d.grid;
        double SegSquare = TerrainGen.MapSize / SegGrid;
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

    // Building that fills this exact place (y = height), or -1.
    public static int FindSolid(double3 p, float pad = 0f)
    {
        ref Data d = ref shared.Data;
        int n = d.grid == 0 ? WorldSegGrid : d.grid;
        int2 c = (int2)math.floor(p.xz / (TerrainGen.MapSize / n));
        if (d.ready < 3 || math.any(c < 0) || math.any(c >= n)) return -1;
        for (int i = d.buildStart[c.y * n + c.x]; i < d.buildStart[c.y * n + c.x + 1]; i++)
        {
            Building b = d.buildings[d.buildList[i]];
            if (p.y > b.ground + b.height || p.y < b.ground - 6.0) continue;
            float2 o = (float2)(p.xz - (double2)b.pos);
            if (math.all(math.abs(new float2(o.x * b.axis.y - o.y * b.axis.x, math.dot(o, b.axis))) < b.half + pad)) return d.buildList[i];
        }
        return -1;
    }

    // All buildings whose walls are within reach of a spot.
    public static void BuildingsNear(double2 p, float reach, List<int> found)
    {
        found.Clear();
        ref Data d = ref shared.Data;
        if (d.ready < 3) return;
        int n = d.grid == 0 ? WorldSegGrid : d.grid;
        double square = TerrainGen.MapSize / n;
        int2 lo = math.max((int2)math.floor((p - reach) / square), 0), hi = math.min((int2)math.floor((p + reach) / square), n - 1);
        for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
                for (int i = d.buildStart[z * n + x]; i < d.buildStart[z * n + x + 1]; i++)
                {
                    int k = d.buildList[i];
                    Building b = d.buildings[k];
                    float2 o = (float2)(p - (double2)b.pos), l = new float2(o.x * b.axis.y - o.y * b.axis.x, math.dot(o, b.axis));
                    if (math.length(math.max(math.abs(l) - b.half, 0f)) <= reach && !found.Contains(k)) found.Add(k);
                }
    }

    public static void SetPower(Support[] supports, PowerSpan[] spans)
    {
        ref Data d = ref shared.Data;
        var held = new UnsafeList<Support>(math.max(supports.Length, 1), Allocator.Persistent);
        foreach (var s in supports) held.Add(s);
        var list = new UnsafeList<PowerSpan>(math.max(spans.Length, 1), Allocator.Persistent);
        foreach (var s in spans) list.Add(s);
        d.supports = held; d.spans = list;
        Index(spans.Length, TownGrid, i =>
        {
            float2 a = supports[spans[i].a].pos, b = supports[spans[i].b].pos;
            return (math.min(a, b) - 16f, math.max(a, b) + 16f);
        }, ref d.spanStart, ref d.spanList);
        d.lines = 1;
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
