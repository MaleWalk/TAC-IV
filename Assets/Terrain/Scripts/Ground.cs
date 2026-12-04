using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

// Questions about the ground and buildings that the game asks many times every frame. Compiled by Burst, so each one takes
// about a millionth of a second. Positions are map metres. Only for the main thread. CDLODTerrain, GroundSampler, Solids,
// Destruction and Guns wrap these for Unity positions.
[BurstCompile(CompileSynchronously = true)]
public static unsafe class Ground
{
    // Heights on the 2 m grid that were asked for lately. Each spot has one place in the table.
    struct Known { public int x, z; public float h; public uint age; }
    struct Memory { public UnsafeList<Known> table; public uint age; }
    class Key { }
    static readonly SharedStatic<Memory> memory = SharedStatic<Memory>.GetOrCreate<Key>();
    const int Slots = 1 << 16;
    public const float Cell = 2f;

    // A building on the way of a path. The path enters it at "a" and leaves at "b" (0..1).
    public struct Way { public int building; public float a, b; public int side; }

    // Forgets everything. Called when a world is made.
    public static void Begin()
    {
        ref Memory m = ref memory.Data;
        if (!m.table.IsCreated)
        {
            m.table = new UnsafeList<Known>(Slots, Allocator.Persistent);
            m.table.Resize(Slots, NativeArrayOptions.ClearMemory);
        }
        m.age++;
        if (m.age == 0) m.age = 1;
    }

    public static void End()
    {
        ref Memory m = ref memory.Data;
        if (m.table.IsCreated) m.table.Dispose();
        m = default;
    }

    // --- Height ---

    // Ground with rivers, towns and roads, without bridges and small bumps.
    [BurstCompile(CompileSynchronously = true)]
    public static float Land(double x, double z, in TerrainGenSettings s, float spacing) => TerrainGen.Height(x, z, s, spacing);

    // The ground or the bridge something at height y stands on.
    [BurstCompile(CompileSynchronously = true)]
    public static float Floor(double x, double y, double z, in TerrainGenSettings s) => FloorAt(x, y, z, s);

    static float FloorAt(double x, double y, double z, in TerrainGenSettings s)
    {
        float h = TerrainGen.Height(x, z, s);
        return Towns.Deck(x, z, (float)y, h, out float deck) ? deck : h;
    }

    // Height of the river here, otherwise of the sea.
    [BurstCompile(CompileSynchronously = true)]
    public static float Water(double x, double z, float sea) => WaterAt(x, z, sea);

    static float WaterAt(double x, double z, float sea) =>
        Rivers.WaterEdge(x, z, out float level, out float half) < Rivers.BankExtra ? math.max(level - Rivers.Low(half, level), sea) : sea;

    // Ground or water, whichever is higher.
    [BurstCompile(CompileSynchronously = true)]
    public static float Surface(double x, double y, double z, in TerrainGenSettings s) => SurfaceAt(x, y, z, s);

    static float SurfaceAt(double x, double y, double z, in TerrainGenSettings s) => math.max(FloorAt(x, y, z, s), WaterAt(x, z, s.seaLevel));

    // Average of nine spots.
    [BurstCompile(CompileSynchronously = true)]
    public static float Around(double x, double y, double z, double step, in TerrainGenSettings s)
    {
        float sum = 0f;
        for (int i = 0; i < 9; i++) sum += SurfaceAt(x + (i % 3 - 1) * step, y, z + (i / 3 - 1) * step, s);
        return sum / 9f;
    }

    // --- What wheels and feet stand on: the 2 m grid the graphics card draws, with its small bumps ---

    static float Corner(int x, int z, in TerrainGenSettings s)
    {
        ref Memory m = ref memory.Data;
        if (!m.table.IsCreated) return TerrainGen.Height(x * (double)Cell, z * (double)Cell, s);
        ref Known k = ref m.table.ElementAt((int)(((uint)x * 73856093u ^ (uint)z * 19349663u) & (Slots - 1)));
        if (k.age == m.age && k.x == x && k.z == z) return k.h;
        k.x = x; k.z = z; k.age = m.age;
        k.h = TerrainGen.Height(x * (double)Cell, z * (double)Cell, s);
        return k.h;
    }

    static float Grid(double x, double z, in TerrainGenSettings s)
    {
        double gx = x / Cell, gz = z / Cell;
        int ix = (int)math.floor(gx), iz = (int)math.floor(gz);
        float fx = (float)(gx - ix), fz = (float)(gz - iz);
        return math.lerp(math.lerp(Corner(ix, iz, s), Corner(ix + 1, iz, s), fx),
                         math.lerp(Corner(ix, iz + 1, s), Corner(ix + 1, iz + 1, s), fx), fz);
    }

    // Small bumps added by the shader. Matches Detail() in CDLODHeight.hlsl.
    static float Bumps(double x, double z)
    {
        var p = new double2(x, z);
        return TerrainGen.DetailNoise(p, 8f) * 0.18f + TerrainGen.DetailNoise(p, 4f) * 0.12f + TerrainGen.DetailNoise(p, 2f) * 0.06f;
    }

    // Height (w) and facing direction (xyz) of what something at height y stands on.
    [BurstCompile(CompileSynchronously = true)]
    public static void Stand(double x, double y, double z, in TerrainGenSettings s, out float4 spot)
    {
        const double e = 0.5;
        float deck;
        if (Towns.Raw.real == 0 && Towns.BridgeDeck(x, z, out deck) && y > deck - 1.2f && Grid(x, z, s) < deck)
        {
            float ex = Towns.BridgeDeck(x + e, z, out float hx) ? hx - deck : 0f, ez = Towns.BridgeDeck(x, z + e, out float hz) ? hz - deck : 0f;
            spot = new float4(math.normalize(new float3(-ex * 2f, 1f, -ez * 2f)), deck);
            return;
        }
        // No bumps on roads, in towns and at the water
        float smooth = Towns.DetailAmount(x, z);
        if (smooth > 0f) smooth *= Rivers.DetailAmount(x, z);
        if (smooth > 0f) smooth *= TaiwanMap.TownDetail(x, z);
        float land = Grid(x, z, s);
        if (smooth > 0f) land += smooth * Bumps(x, z);
        if (Towns.Raw.real != 0 && Towns.Deck(x, z, (float)y, land, out deck))
        {
            float ex = Towns.Deck(x + e, z, (float)y, land, out float hx) ? hx - deck : 0f, ez = Towns.Deck(x, z + e, (float)y, land, out float hz) ? hz - deck : 0f;
            spot = new float4(math.normalize(new float3(-ex * 2f, 1f, -ez * 2f)), deck);
            return;
        }
        float dx = Grid(x + e, z, s) - Grid(x - e, z, s), dz = Grid(x, z + e, s) - Grid(x, z - e, s);
        if (smooth > 0f)
        {
            dx += smooth * (Bumps(x + e, z) - Bumps(x - e, z));
            dz += smooth * (Bumps(x, z + e) - Bumps(x, z - e));
        }
        spot = new float4(math.normalize(new float3(-dx, 1f, -dz)), land);
    }

    // --- Buildings ---

    // The wall closest to a point inside a building: how far to go (xyz) to get out, and the direction. 0 = not inside one.
    [BurstCompile(CompileSynchronously = true)]
    public static int Wall(double x, double y, double z, out float3 step, out float3 normal)
    {
        step = normal = 0f;
        int i = Towns.FindSolid(new double3(x, y, z));
        if (i < 0) return 0;
        Building b = Towns.GetBuilding(i);
        float2 o = (float2)(new double2(x, z) - (double2)b.pos), local = new float2(o.x * b.axis.y - o.y * b.axis.x, math.dot(o, b.axis));
        float2 room = b.half - math.abs(local), side = new float2(b.axis.y, -b.axis.x);
        float2 n = room.x < room.y ? side * math.sign(local.x) : b.axis * math.sign(local.y);
        normal = new float3(n.x, 0f, n.y);
        step = normal * math.min(room.x, room.y);
        return 1;
    }

    // Building that fills this place, or -1.
    [BurstCompile(CompileSynchronously = true)]
    public static int Solid(double x, double y, double z, float pad) => Towns.FindSolid(new double3(x, y, z), pad);

    // Building over this spot, or -1. Does not look at the height.
    [BurstCompile(CompileSynchronously = true)]
    public static int Roof(double x, double z, float pad) => Towns.FindBuilding(x, z, pad, out _);

    // Buildings a straight path goes through, closest first. Returns how many.
    [BurstCompile(CompileSynchronously = true)]
    public static int Buildings(in double3 from, in double3 to, Way* list, int room)
    {
        ref Towns.Data d = ref Towns.Raw;
        if (d.ready < 3) return 0;
        int n = d.grid == 0 ? Towns.WorldSegGrid : d.grid, count = 0;
        double square = TerrainGen.MapSize / n;
        double3 v = to - from;
        // Walks through the squares the path crosses
        int2 c = (int2)math.floor(from.xz / square), end = (int2)math.floor(to.xz / square);
        int2 way = new int2(v.x > 0 ? 1 : -1, v.z > 0 ? 1 : -1);
        double2 each = math.select(square / math.abs(v.xz), 1e30, math.abs(v.xz) < 1e-9);
        double2 next = math.select(math.abs(((double2)(c + math.max(way, 0)) * square - from.xz) / v.xz), 1e30, math.abs(v.xz) < 1e-9);
        int most = math.abs(end.x - c.x) + math.abs(end.y - c.y) + 1;
        for (int k = 0; k < most && k < 4096; k++)
        {
            if (c.x >= 0 && c.y >= 0 && c.x < n && c.y < n)
                for (int i = d.buildStart[c.y * n + c.x]; i < d.buildStart[c.y * n + c.x + 1]; i++)
                {
                    int id = d.buildList[i];
                    if (!Crosses(d.buildings[id], from, to, out Way w)) continue;
                    if (room == 1 && w.a <= 0f && w.b < 1f) continue;          // starts inside and goes out: does not count
                    bool known = false;                                        // a building can be in more than one square
                    for (int q = 0; q < count && !known; q++) known = list[q].building == id;
                    if (known || count == room && list[room - 1].a <= w.a) continue;
                    w.building = id;
                    int at = count < room ? count++ : room - 1;                // keeps the list in order
                    while (at > 0 && list[at - 1].a > w.a) { list[at] = list[at - 1]; at--; }
                    list[at] = w;
                }
            // Everything in the squares still to come is further away than the whole list?
            if (count == room && list[room - 1].a <= (float)math.min(next.x, next.y)) break;
            if (next.x < next.y) { c.x += way.x; next.x += each.x; } else { c.y += way.y; next.y += each.y; }
        }
        return count;
    }

    static float3 Inside(in Building b, in double3 p)
    {
        float2 o = (float2)(p.xz - (double2)b.pos);
        return new float3(o.x * b.axis.y - o.y * b.axis.x, (float)(p.y - b.ground), math.dot(o, b.axis));
    }

    static bool Crosses(in Building b, in double3 from, in double3 to, out Way w)
    {
        w = default;
        float3 p = Inside(b, from), q = Inside(b, to), d = q - p, lo = new float3(-b.half.x, -6f, -b.half.y), hi = new float3(b.half.x, b.height, b.half.y);
        float t0 = 0f, t1 = 1f;
        for (int k = 0; k < 3; k++)
        {
            if (math.abs(d[k]) < 1e-6f)
            {
                if (p[k] < lo[k] || p[k] > hi[k]) return false;
                continue;
            }
            float u = (lo[k] - p[k]) / d[k], v = (hi[k] - p[k]) / d[k];
            if (u > v) { float x = u; u = v; v = x; }
            if (u > t0) { t0 = u; w.side = d[k] > 0f ? -(k + 1) : k + 1; }
            t1 = math.min(t1, v);
            if (t0 > t1) return false;
        }
        w.a = t0; w.b = t1;
        return true;
    }

    // --- Long looks ---

    // How far along a path (0..1) it first goes into the ground (and the water, if asked). 2 = not at all.
    // step = length of the steps close to the ground. They get longer high above it, and by the share "grow" far away.
    [BurstCompile(CompileSynchronously = true)]
    public static float Meets(in double3 from, in double3 to, float step, float grow, int water, float lift, in TerrainGenSettings s)
    {
        double3 v = to - from;
        float len = (float)math.length(v), at = 0f, last = 0f;
        if (len < 1e-4f) return 2f;
        for (int k = 0; k < 4000; k++)
        {
            double3 p = from + v * (at / len);
            float g = (water != 0 ? SurfaceAt(p.x, p.y, p.z, s) : FloorAt(p.x, p.y, p.z, s)) + lift, up = (float)p.y - g;
            if (up < 0f)
            {
                if (at <= 0f) return 0f;
                float lo = last, hi = at;
                for (int i = 0; i < 7; i++)
                {
                    float m = (lo + hi) * 0.5f;
                    p = from + v * (m / len);
                    g = (water != 0 ? SurfaceAt(p.x, p.y, p.z, s) : FloorAt(p.x, p.y, p.z, s)) + lift;
                    if (p.y < g) hi = m; else lo = m;
                }
                return lo / len;
            }
            if (at >= len) return 2f;
            last = at;
            at = math.min(at + math.max(math.max(step, at * grow), up * 0.35f), len);
        }
        return 2f;
    }

    // Trees between two places. 0 = clear.
    [BurstCompile(CompileSynchronously = true)]
    public static float Woods(in double3 a, in double3 b, in TerrainGenSettings s)
    {
        float sum = 0f;
        for (int i = 1; i <= 2; i++)
        {
            double3 m = math.lerp(a, b, i * 0.5);
            if (Towns.RoadEdge(m.x, m.z) < 7f || Towns.NearBuilding(m.x, m.z, 3.5f)) continue;      // no trees here
            float h = TerrainGen.Height(m.x, m.z, s);
            float3 c = TerrainGen.Climate(m.x, m.z, s);
            sum += math.saturate(TerrainGen.Forest(new double2(m.x, m.z), TerrainGen.Temperature(c.x, h, s.seaLevel), c.y, c.z, h, s.seaLevel));
        }
        return sum;
    }

    // How thick the forest is here, 0..1.
    [BurstCompile(CompileSynchronously = true)]
    public static float Forest(double x, double z, float h, in TerrainGenSettings s)
    {
        float3 c = TerrainGen.Climate(x, z, s);
        return TerrainGen.Forest(new double2(x, z), TerrainGen.Temperature(c.x, h, s.seaLevel), c.y, c.z, h, s.seaLevel);
    }

    // Dry, gentle ground with nothing on it. 1 = yes.
    [BurstCompile(CompileSynchronously = true)]
    public static int Free(double x, double z, float dry, float bank, float house, float reach, float rise, in TerrainGenSettings s)
    {
        float h = TerrainGen.Height(x, z, s);
        if (h < s.seaLevel + dry || Rivers.BankDistance(x, z, out _) < bank || Towns.NearBuilding(x, z, house)) return 0;
        return math.abs(TerrainGen.Height(x + reach, z, s) - h) < rise && math.abs(TerrainGen.Height(x, z + reach, s) - h) < rise ? 1 : 0;
    }

    // Closest main road piece, or -1. Looks in squares further and further out.
    [BurstCompile(CompileSynchronously = true)]
    public static int NearestRoad(double x, double z, float most)
    {
        ref Towns.Data d = ref Towns.Raw;
        if (d.ready < 2) return -1;
        var p = new float2((float)x, (float)z);
        double best = (double)most * most;
        int found = -1;
        if (d.real == 0)
        {
            for (int i = 0; i < d.segs.Length; i++)
            {
                RoadSeg s = d.segs[i];
                if (s.Kind != RoadSeg.Main || s.IsBridge) continue;
                double far = math.distancesq(s.a, p);
                if (far < best) { best = far; found = i; }
            }
            return found;
        }
        int grid = d.grid;
        double square = TerrainGen.MapSize / grid;
        int2 c = (int2)math.floor((double2)p / square);
        int rings = (int)(most / square) + 1;
        for (int ring = 0; ring <= rings && (found < 0 || (ring - 1) * square < math.sqrt(best)); ring++)
            for (int j = -ring; j <= ring; j++)
                for (int i = -ring; i <= ring; i += math.abs(j) == ring ? 1 : math.max(2 * ring, 1))
                {
                    int2 q = c + new int2(i, j);
                    if (q.x < 0 || q.y < 0 || q.x >= grid || q.y >= grid) continue;
                    for (int k = d.segStart[q.y * grid + q.x]; k < d.segStart[q.y * grid + q.x + 1]; k++)
                    {
                        RoadSeg s = d.segs[d.segList[k]];
                        if (s.Kind != RoadSeg.Main || s.IsBridge || s.IsTunnel || s.half < 2.8f) continue;
                        double far = math.distancesq((s.a + s.b) * 0.5f, p);
                        if (far < best) { best = far; found = d.segList[k]; }
                    }
                }
        return found;
    }

    // Distance past the closest road or river bank.
    [BurstCompile(CompileSynchronously = true)]
    public static float RoadEdge(double x, double z) => Towns.RoadEdge(x, z);
    [BurstCompile(CompileSynchronously = true)]
    public static float Bank(double x, double z) => Rivers.BankDistance(x, z, out _);

    // --- Bombs ---

    // Moves a falling bomb forward in time. drag = how much the air slows it, per metre.
    public static void Fall(ref double3 p, ref float3 v, float dt, float drag, float sea)
    {
        float3 half = v + Pull((float)p.y, v, drag, sea) * (dt * 0.5f);             // speed halfway through the step
        float3 a = Pull((float)p.y + v.y * dt * 0.5f, half, drag, sea);
        p += (double3)(half * dt);
        v += a * dt;
    }

    static float3 Pull(float y, float3 v, float drag, float sea) =>
        new float3(0f, -9.81f, 0f) - v * (drag * 1.225f * math.exp(-math.max(0f, y - sea) / 8500f) * math.length(v));

    // Where a bomb let go now would land. 1 = found.
    [BurstCompile(CompileSynchronously = true)]
    public static int Lands(in double3 from, in float3 speed, float drag, float most, in TerrainGenSettings s, out double3 point, out float seconds)
    {
        const float step = 0.1f;
        double3 p = from, tested = from;
        float3 v = speed;
        var list = stackalloc Way[1];
        int n = 0;
        for (seconds = 0f; seconds < most; seconds += step)
        {
            double3 was = p;
            Fall(ref p, ref v, step, drag, s.seaLevel);
            if (Buildings(was, p, list, 1) > 0)
            {
                point = math.lerp(was, p, (double)list[0].a);
                if (point.y > SurfaceAt(point.x, point.y, point.z, s)) return 1;
            }
            if (++n % 4 != 0 || p.y > SurfaceAt(p.x, p.y, p.z, s)) { if (n % 4 == 0) tested = p; continue; }
            double3 lo = tested, hi = p;
            for (int i = 0; i < 8; i++)
            {
                double3 m = (lo + hi) * 0.5;
                if (m.y > SurfaceAt(m.x, m.y, m.z, s)) lo = m; else hi = m;
            }
            point = lo;
            return 1;
        }
        point = p;
        return 0;
    }

    // Does land hide something in this direction? The steps get longer.
    [BurstCompile(CompileSynchronously = true)]
    public static int Hides(in double3 from, in float3 way, in TerrainGenSettings s, float first, float grow, int steps, float lift)
    {
        float t = first;
        for (int i = 0; i < steps; i++, t *= grow)
        {
            double3 p = from + (double3)(way * t);
            if (p.x < 0 || p.z < 0 || p.x > TerrainGen.MapSize || p.z > TerrainGen.MapSize) return 0;
            if (TerrainGen.Height(p.x, p.z, s, 64f) > p.y + lift) return 1;
        }
        return 0;
    }
}
