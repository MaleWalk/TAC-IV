using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

// One straight piece of river. a = upstream end. Positions are map metres.
public struct RiverSeg
{
    public float2 a, b;
    public float levelA, levelB;     // water height
    public float halfA, halfB;       // half the width
}

// Everything TerrainGen.Height needs. Kept in native memory so Burst jobs can read it.
public struct RiverData
{
    public UnsafeList<RiverSeg> segs;
    public UnsafeList<int> start;    // per grid square: first entry in list. One extra at the end.
    public UnsafeList<int> list;     // segment numbers
    public float sea;
    public int ready, real;
}

// Finds where water would flow from every spot to the sea, then cuts river valleys along the biggest flows.
// Runs once at start. The same settings always give the same rivers.
public static class Rivers
{
    class Key { }
    static readonly SharedStatic<RiverData> shared = SharedStatic<RiverData>.GetOrCreate<Key>();

    public static ref RiverData Raw => ref shared.Data;

    public const int Grid = 1024;                          // squares of 512 m used to find nearby river pieces
    public const float Square = TerrainGen.MapSize / Grid;
    public const float Reach = 420f;                       // how far from the bank a river shapes the land
    public const float BankExtra = 4f;                     // water is drawn this far past the bank, under the ground
    const float RealReach = 60f;                           // real valleys are already in the data
    const int N = 2048;                                    // flow map, 256 m cells
    const float Cell = TerrainGen.MapSize / N;
    const float MaxCut = 140f;                             // deepest gorge allowed

    public static int Count => shared.Data.ready != 0 ? shared.Data.segs.Length : 0;
    public static RiverSeg Get(int i) => shared.Data.segs[i];

    // For drawing: segment index -> bend directions and distance along the river.
    // bed = how far the stony bed reaches from the middle: left and right at a, left and right at b.
    public struct DrawInfo { public float2 sideA, sideB; public float distance, fadeA, fadeB, slopeA, slopeB; public float4 bed; }
    public static NativeArray<DrawInfo> Draw { get; private set; }      // no starting value, so Burst can compile this class

    // These three match Rivers.hlsl. Real rivers are shallow, with water that does not reach the top of the banks, and banks of stones.
    public static float Depth(float half) => shared.Data.real != 0 ? math.clamp(0.8f + half * 0.045f, 1.0f, 4.2f) : math.clamp(0.9f + half * 0.10f, 1.2f, 7f);

    // How far the water lies below the banks.
    public static float Low(float half, float level) => shared.Data.real == 0 ? 0f
        : math.min(Depth(half) * 0.3f, 1.2f) * math.smoothstep(6f, 20f, half) * math.smoothstep(2f, 5f, level - shared.Data.sea);

    // Banks of stones in the water, 0..1.
    static float Bar(double2 p, float half, float level)
    {
        float most = math.smoothstep(10f, 30f, half) * math.smoothstep(3f, 6f, level - shared.Data.sea);
        if (most <= 0f) return 0f;
        return most * math.smoothstep(0.08f, 0.34f, TerrainGen.DetailNoise(p, 64f) * 0.65f + TerrainGen.DetailNoise(p, 16f) * 0.35f);
    }

    // Real banks are uneven: the water is narrower in places, never wider. Matches RiverUneven in Rivers.hlsl.
    static float Uneven(double2 p, float half, float level)
    {
        float most = math.min(half * 0.45f, 12f) * math.smoothstep(4f, 12f, half) * math.smoothstep(3f, 6f, level - shared.Data.sea);
        if (shared.Data.real == 0 || most <= 0f) return 0f;
        return most * math.smoothstep(-0.35f, 0.65f, TerrainGen.DetailNoise(p, 64f) * 0.6f + TerrainGen.DetailNoise(p, 32f) * 0.4f);
    }

    // Small bumps of the ground fade out at the water. Matches RiverDetail in Rivers.hlsl.
    public static float DetailAmount(double x, double z) => math.smoothstep(0.5f, 6f, WaterEdge(x, z, out _, out _));

    static float DistanceTo(double2 p, in RiverSeg s, out float t)
    {
        float2 ap = (float2)(p - (double2)s.a), d = s.b - s.a;
        t = math.saturate(math.dot(ap, d) / math.max(math.dot(d, d), 1e-3f));
        return math.length(ap - d * t);
    }

    // Reshapes natural ground height h around rivers.
    public static float Carve(double x, double z, float h)
    {
        ref RiverData r = ref shared.Data;
        if (r.ready == 0) return h;
        int gx = (int)math.floor(x / Square), gz = (int)math.floor(z / Square);
        if (gx < 0 || gz < 0 || gx >= Grid || gz >= Grid) return h;
        int from = r.start[gz * Grid + gx], to = r.start[gz * Grid + gx + 1];
        if (from == to) return h;

        var p = new double2(x, z);
        float roof = float.MaxValue, floor = float.MinValue;
        for (int i = from; i < to; i++)
        {
            RiverSeg s = r.segs[r.list[i]];
            float d = DistanceTo(p, s, out float t);
            float half = math.lerp(s.halfA, s.halfB, t), level = math.lerp(s.levelA, s.levelB, t);
            float e = d - half;
            if (e > (r.real != 0 ? RealReach : Reach)) continue;
            e += Uneven(p, half, level);
            if (e < 0f)
            {
                float m = 1f + e / half, bed = level - Depth(half) * (1f - m * m);
                if (r.real != 0)
                {
                    float top = level - Low(half, level) + 0.4f, bar = top > bed ? Bar(p, half, level) : 0f;
                    bed = math.lerp(bed, math.max(bed, top), bar * (1f - m * m * m * m));
                }
                roof = math.min(roof, bed);
                floor = math.max(floor, roof);
                continue;
            }
            // Valley sides: gentle by the water, steeper further up, then back to the natural ground.
            float side = r.real != 0 ? level + 0.35f * e + 0.012f * e * e : level + 0.10f * e + 0.0016f * e * e;
            side += math.max(0f, h - side) * (r.real != 0 ? math.smoothstep(RealReach * 0.4f, RealReach, e) : math.smoothstep(Reach * 0.55f, Reach, e));
            roof = math.min(roof, side);
            // Low bank so water can't hang in the air where the land dips.
            float bank = level + 0.45f * math.smoothstep(0f, BankExtra, e) - 0.35f * math.max(0f, e - 14f);
            if (h < bank && level > r.sea + 0.5f) floor = math.max(floor, bank);
        }
        return math.min(math.max(h, floor), roof);
    }

    // Distance past the edge of the water, with its uneven banks.
    public static float WaterEdge(double x, double z, out float level, out float half)
    {
        float e = BankDistance(x, z, out level, out half);
        return e < 1000f ? e + Uneven(new double2(x, z), half, level) : e;
    }

    // Distance past the bank of the closest river (negative = in the river). 1000 if there is none.
    public static float BankDistance(double x, double z, out float level) => BankDistance(x, z, out level, out _);

    public static float BankDistance(double x, double z, out float level, out float half)
    {
        level = float.MinValue; half = 0f;
        float best = 1000f;
        ref RiverData r = ref shared.Data;
        if (r.ready == 0) return best;
        int gx = (int)math.floor(x / Square), gz = (int)math.floor(z / Square);
        if (gx < 0 || gz < 0 || gx >= Grid || gz >= Grid) return best;
        int from = r.start[gz * Grid + gx], to = r.start[gz * Grid + gx + 1];
        var p = new double2(x, z);
        for (int i = from; i < to; i++)
        {
            RiverSeg s = r.segs[r.list[i]];
            float d = DistanceTo(p, s, out float t), w = math.lerp(s.halfA, s.halfB, t), e = d - w;
            if (e >= best) continue;
            best = e; half = w;
            level = math.lerp(s.levelA, s.levelB, t);
        }
        return best;
    }

    // How fast the water flows here, in metres a second (map x, z). Zero outside rivers. The same speed the river shader
    // moves its ripples and foam at.
    public static float2 Current(double x, double z)
    {
        ref RiverData r = ref shared.Data;
        if (r.ready == 0) return 0;
        int gx = (int)math.floor(x / Square), gz = (int)math.floor(z / Square);
        if (gx < 0 || gz < 0 || gx >= Grid || gz >= Grid) return 0;
        int from = r.start[gz * Grid + gx], to = r.start[gz * Grid + gx + 1];
        var p = new double2(x, z);
        float best = 0f;
        float2 flow = 0;
        for (int i = from; i < to; i++)
        {
            RiverSeg s = r.segs[r.list[i]];
            float d = DistanceTo(p, s, out float t), e = d - math.lerp(s.halfA, s.halfB, t);
            if (e >= best) continue;
            best = e;
            float len = math.max(math.length(s.b - s.a), 1e-3f), slope = math.max(s.levelA - s.levelB, 0f) / len;
            flow = (s.b - s.a) / len * (0.7f + 2.6f * math.saturate(slope * 14f)) * math.saturate(-e / 3f);
        }
        return flow;
    }

    // --- Building ---

    [BurstCompile(CompileSynchronously = true)]
    struct SampleJob : IJobParallelFor
    {
        public TerrainGenSettings settings;
        [WriteOnly] public NativeArray<float> height, rain;
        public void Execute(int i)
        {
            double x = (i % N + 0.5) * Cell, z = (i / N + 0.5) * Cell;
            height[i] = TerrainGen.BaseHeight(x, z, settings, 96f);
            rain[i] = 0.15f + TerrainGen.Climate(x, z, settings).y;
        }
    }

    // Floods the land from the sea upward. Each cell drains to the cell that flooded it,
    // which is always the easiest way out. Then adds up how much water passes each cell.
    [BurstCompile(CompileSynchronously = true)]
    struct FlowJob : IJob
    {
        [ReadOnly] public NativeArray<float> height, rain;
        public float sea;
        public NativeArray<int> into;                  // cell this one flows to; -1 = sea, -2 = not reached
        public NativeArray<float> water, limit;
        public NativeArray<byte> good;                 // reaches the sea (not the map edge)
        public NativeList<int> order;
        public NativeArray<float> heapKey;
        public NativeArray<int> heapId;
        int heapCount;

        void Push(float k, int id)
        {
            int i = heapCount++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (heapKey[p] <= k) break;
                heapKey[i] = heapKey[p]; heapId[i] = heapId[p];
                i = p;
            }
            heapKey[i] = k; heapId[i] = id;
        }

        int Pop(out float key)
        {
            key = heapKey[0];
            int id = heapId[0];
            float k = heapKey[--heapCount];
            int last = heapId[heapCount], i = 0;
            while (true)
            {
                int c = i * 2 + 1;
                if (c >= heapCount) break;
                if (c + 1 < heapCount && heapKey[c + 1] < heapKey[c]) c++;
                if (heapKey[c] >= k) break;
                heapKey[i] = heapKey[c]; heapId[i] = heapId[c];
                i = c;
            }
            heapKey[i] = k; heapId[i] = last;
            return id;
        }

        bool Coast(int x, int z)
        {
            for (int n = 0; n < 9; n++)
            {
                int a = math.clamp(x + n % 3 - 1, 0, N - 1), b = math.clamp(z + n / 3 - 1, 0, N - 1);
                if (height[b * N + a] >= sea) return true;
            }
            return false;
        }

        public void Execute()
        {
            for (int i = 0; i < N * N; i++)
            {
                int x = i % N, z = i / N;
                into[i] = height[i] < sea ? -1 : -2;
                good[i] = (byte)(height[i] < sea ? 1 : 0);
                if (x == 0 || z == 0 || x == N - 1 || z == N - 1) { into[i] = -1; if (height[i] >= sea) { order.Add(i); } }
                if (into[i] == -1 && (height[i] >= sea || Coast(x, z))) Push(math.max(height[i], sea), i);
                limit[i] = -1e9f;
                water[i] = rain[i];
            }
            while (heapCount > 0)
            {
                int c = Pop(out float key);
                if (into[c] >= 0) order.Add(c);
                int cx = c % N, cz = c / N;
                for (int n = 0; n < 8; n++)
                {
                    int k = n < 4 ? n : n + 1;
                    int x = cx + k % 3 - 1, z = cz + k / 3 - 1;
                    if (x < 0 || z < 0 || x >= N || z >= N) continue;
                    int j = z * N + x;
                    if (into[j] != -2) continue;
                    into[j] = c;
                    good[j] = good[c];
                    limit[j] = math.max(height[c] >= sea ? limit[c] : -1e9f, height[j] - MaxCut);
                    Push(math.max(key + 0.001f, height[j]), j);
                }
            }
            for (int i = order.Length - 1; i >= 0; i--)
            {
                int c = order[i];
                if (into[c] >= 0) water[into[c]] += water[c];
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    struct PointHeightJob : IJobParallelFor
    {
        public TerrainGenSettings settings;
        [ReadOnly] public NativeArray<float2> points;
        [WriteOnly] public NativeArray<float> output;
        public void Execute(int i) => output[i] = TerrainGen.BaseHeight(points[i].x, points[i].y, settings, 16f);
    }

    class Chain
    {
        public List<int> cells = new List<int>();          // from the mouth upward
        public Chain parent;
        public int joinAt;                                 // cell number in the parent
        public float2[] points;                            // mouth first
        public float[] level, half;
        public int first;                                  // start in the shared point list
    }
    const int Sub = 4;                                     // points per cell

    static float HalfWidth(float water) => math.clamp(2.5f + 1.1f * math.sqrt(water * (Cell * Cell * 1e-6f)), 3f, 90f);

    public static IEnumerator Build(TerrainGenSettings settings, bool enabled, float spring)
    {
        Clear();
        if (!enabled) yield break;
        if (settings.map == 1)
        {
            yield return TaiwanMap.ReadRivers((c, p, bed) => Real(settings, c, p, bed));
            yield break;
        }
        var height = new NativeArray<float>(N * N, Allocator.Persistent);
        var rain = new NativeArray<float>(N * N, Allocator.Persistent);
        var into = new NativeArray<int>(N * N, Allocator.Persistent);
        var water = new NativeArray<float>(N * N, Allocator.Persistent);
        var limit = new NativeArray<float>(N * N, Allocator.Persistent);
        var good = new NativeArray<byte>(N * N, Allocator.Persistent);
        var order = new NativeList<int>(N * N, Allocator.Persistent);
        var heapKey = new NativeArray<float>(N * N, Allocator.Persistent);
        var heapId = new NativeArray<int>(N * N, Allocator.Persistent);
        try
        {
            var h = new SampleJob { settings = settings, height = height, rain = rain }.Schedule(N * N, 2048);
            var f = new FlowJob { height = height, rain = rain, sea = settings.seaLevel, into = into, water = water, limit = limit, good = good, order = order, heapKey = heapKey, heapId = heapId }.Schedule(h);
            yield return WorldLoader.Wait(f);
            WorldLoader.Say(0.22f, null);
            yield return null;
            Trace(settings, spring, height, into, water, limit, good, order);
        }
        finally
        {
            height.Dispose(); rain.Dispose(); into.Dispose(); water.Dispose(); limit.Dispose(); good.Dispose(); order.Dispose(); heapKey.Dispose(); heapId.Dispose();
        }
    }

    public static void Clear()
    {
        ref RiverData r = ref shared.Data;
        if (r.ready != 0) { r.segs.Dispose(); r.start.Dispose(); r.list.Dispose(); }
        r = default;
        if (Draw.IsCreated) Draw.Dispose();
        Draw = default;
    }

    static float2 Centre(int c) => new float2((c % N + 0.5f) * Cell, (c / N + 0.5f) * Cell);

    static void Trace(in TerrainGenSettings settings, float spring, NativeArray<float> height, NativeArray<int> into,
                      NativeArray<float> water, NativeArray<float> limit, NativeArray<byte> good, NativeList<int> order)
    {
        // Which cells hold a river, and the biggest river flowing into each
        var isRiver = new HashSet<int>();
        var mainChild = new Dictionary<int, int>();
        var riverOrder = new List<int>();
        for (int i = 0; i < order.Length; i++)
        {
            int c = order[i], to = into[c];
            if (to < 0 || good[c] == 0 || water[c] < spring) continue;
            bool mouth = height[to] < settings.seaLevel;
            if (!mouth && (!isRiver.Contains(to) || height[c] < limit[to])) continue;
            isRiver.Add(c);
            riverOrder.Add(c);
            if (!mouth && (!mainChild.TryGetValue(to, out int m) || water[c] > water[m])) mainChild[to] = c;
        }

        var chainOf = new Dictionary<int, (Chain chain, int at)>();
        var chains = new List<Chain>();
        foreach (int c in riverOrder)
        {
            int to = into[c];
            bool mouth = height[to] < settings.seaLevel;
            if (!mouth && mainChild[to] == c) continue;        // already part of a longer river
            var ch = new Chain();
            if (!mouth)
            {
                if (!chainOf.TryGetValue(to, out var join)) continue;
                ch.parent = join.chain; ch.joinAt = join.at;
            }
            ch.cells.Add(to);
            for (int k = c; ;)
            {
                ch.cells.Add(k);
                if (!mainChild.TryGetValue(k, out k)) break;
            }
            if (ch.cells.Count < 9) continue;                  // under 2 km
            for (int k = 1; k < ch.cells.Count; k++) chainOf[ch.cells[k]] = (ch, k);
            chains.Add(ch);
        }

        // Smooth paths
        int total = 0;
        foreach (var ch in chains)
        {
            int n = ch.cells.Count;
            var p = new float2[n];
            for (int i = 0; i < n; i++) p[i] = Centre(ch.cells[i]);
            if (ch.parent != null) p[0] = ch.parent.points[ch.joinAt * Sub];
            var q = new float2[n];
            for (int pass = 0; pass < 5; pass++)
            {
                for (int i = 1; i < n - 1; i++) q[i] = (p[i - 1] + 2f * p[i] + p[i + 1]) * 0.25f;
                q[0] = p[0]; q[n - 1] = p[n - 1];
                (p, q) = (q, p);
            }
            ch.points = new float2[(n - 1) * Sub + 1];
            for (int i = 0; i < ch.points.Length; i++)
            {
                int k = math.min(i / Sub, n - 2);
                float t = (i - k * Sub) / (float)Sub;
                float2 p0 = p[math.max(k - 1, 0)], p1 = p[k], p2 = p[k + 1], p3 = p[math.min(k + 2, n - 1)];
                ch.points[i] = 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (3f * p1 - p0 - 3f * p2 + p3) * t * t * t);
            }
            ch.first = total;
            total += ch.points.Length;
        }

        // Natural ground along each path
        var pts = new NativeArray<float2>(math.max(total, 1), Allocator.TempJob);
        var hs = new NativeArray<float>(math.max(total, 1), Allocator.TempJob);
        foreach (var ch in chains) for (int i = 0; i < ch.points.Length; i++) pts[ch.first + i] = ch.points[i];
        new PointHeightJob { settings = settings, points = pts, output = hs }.Schedule(pts.Length, 64).Complete();

        // Water levels: never uphill on the way to the sea
        float seaLevel = settings.seaLevel;
        // Highest the water may be at each point. Side streams also hold the main river down, so nothing is left hanging.
        for (int c = chains.Count - 1; c >= 0; c--)
        {
            var ch = chains[c];
            float run = float.MaxValue;
            for (int i = ch.points.Length - 1; i >= 0; i--)
            {
                run = math.min(run, hs[ch.first + i] - 1f);
                hs[ch.first + i] = run;
            }
            if (ch.parent == null) continue;
            int at = ch.parent.first + ch.joinAt * Sub;
            hs[at] = math.min(hs[at], run + 1f);
        }
        foreach (var ch in chains)
        {
            int n = ch.points.Length;
            float floor = ch.parent != null ? ch.parent.level[ch.joinAt * Sub] : seaLevel;
            ch.level = new float[n]; ch.half = new float[n];
            for (int i = 0; i < n; i++) ch.level[i] = math.max(hs[ch.first + i], floor);
            ch.level[0] = floor;
            for (int pass = 0; pass < 12; pass++)
            {
                float before = ch.level[0];
                for (int i = 1; i < n - 1; i++)
                {
                    float now = ch.level[i];
                    ch.level[i] = (before + 2f * now + ch.level[i + 1]) * 0.25f;
                    before = now;
                }
            }
            // Smoothing must not lift water above the land
            for (int i = 1; i < n; i++) ch.level[i] = math.max(math.min(ch.level[i], hs[ch.first + i]), ch.level[i - 1]);
            for (int i = 0; i < n; i++)
            {
                int k = math.min(i / Sub, ch.cells.Count - 2);
                float w0 = water[ch.cells[math.max(k, 1)]], w1 = water[ch.cells[k + 1]];
                float half = HalfWidth(math.lerp(w0, w1, (i - k * Sub) / (float)Sub));
                ch.half[i] = math.max(1.5f, half * math.saturate((n - 1 - i) / 32f + 0.15f));      // narrow at the spring
            }
            if (ch.parent != null)
                for (int i = 0; i < math.min(4, n); i++) ch.half[i] = math.min(ch.half[i], ch.parent.half[ch.joinAt * Sub]);
        }
        pts.Dispose(); hs.Dispose();

        // Pieces, upstream end first
        int segCount = 0;
        foreach (var ch in chains) segCount += ch.points.Length - 1;
        ref RiverData r = ref shared.Data;
        r.segs = new UnsafeList<RiverSeg>(math.max(segCount, 1), Allocator.Persistent);
        var draw = new DrawInfo[segCount];
        foreach (var ch in chains)
        {
            int n = ch.points.Length;
            float dist = 0f;
            for (int i = n - 1; i > 0; i--)
            {
                var s = new RiverSeg
                {
                    a = ch.points[i], b = ch.points[i - 1], levelA = ch.level[i], levelB = ch.level[i - 1],
                    halfA = ch.half[i], halfB = ch.half[i - 1]
                };
                draw[r.segs.Length] = new DrawInfo
                {
                    sideA = Side(ch.points, i), sideB = Side(ch.points, i - 1), distance = dist % 4096f,
                    fadeA = Fade(ch, i, seaLevel), fadeB = Fade(ch, i - 1, seaLevel),
                    slopeA = Slope(ch, i), slopeB = Slope(ch, i - 1),
                    bed = new float4(ch.half[i], ch.half[i], ch.half[i - 1], ch.half[i - 1]) * 1.15f + 2f
                };
                dist += math.distance(s.a, s.b);
                r.segs.Add(s);
            }
        }
        Draw = new NativeArray<DrawInfo>(draw, Allocator.Persistent);
        Sort(seaLevel);
    }

    // Real rivers: chains of points, upstream first. Point = x, z, water height, half width.
    static void Real(in TerrainGenSettings settings, int[] chains, float4[] p, float2[] bed)
    {
        ref RiverData r = ref shared.Data;
        r.real = 1;
        r.segs = new UnsafeList<RiverSeg>(p.Length, Allocator.Persistent);
        var draw = new List<DrawInfo>(p.Length);
        float sea = settings.seaLevel;
        int f = 0;
        foreach (int n in chains)
        {
            float2 SideAt(int i)
            {
                float2 d = math.normalizesafe(p[f + math.min(i + 1, n - 1)].xy - p[f + math.max(i - 1, 0)].xy, new float2(0, 1));
                return new float2(d.y, -d.x);
            }
            float FadeAt(int i) => math.saturate((p[f + i].z - sea - 0.15f) / 0.5f);
            float SlopeAt(int i)
            {
                int a = math.max(i - 2, 0), b = math.min(i + 2, n - 1);
                return (p[f + a].z - p[f + b].z) / math.max(math.distance(p[f + a].xy, p[f + b].xy), 1f);
            }
            float dist = 0f;
            for (int i = 0; i + 1 < n; i++)
            {
                float4 a = p[f + i], b = p[f + i + 1];
                r.segs.Add(new RiverSeg { a = a.xy, b = b.xy, levelA = a.z, levelB = b.z, halfA = a.w, halfB = b.w });
                draw.Add(new DrawInfo { sideA = SideAt(i), sideB = SideAt(i + 1), distance = dist % 4096f, fadeA = FadeAt(i), fadeB = FadeAt(i + 1), slopeA = SlopeAt(i), slopeB = SlopeAt(i + 1), bed = new float4(bed[f + i], bed[f + i + 1]) });
                dist += math.distance(a.xy, b.xy);
            }
            f += n;
        }
        Draw = new NativeArray<DrawInfo>(draw.ToArray(), Allocator.Persistent);
        Sort(sea);
    }

    static void Sort(float seaLevel)
    {
        ref RiverData r = ref shared.Data;
        float around = r.real != 0 ? RealReach : Reach;

        // Grid for quick lookup
        var counts = new int[Grid * Grid + 1];
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1)
            {
                int sum = 0;
                r.start = new UnsafeList<int>(counts.Length, Allocator.Persistent);
                for (int i = 0; i < counts.Length; i++) { int c = counts[i]; counts[i] = sum; r.start.Add(sum); sum += c; }
                r.list = new UnsafeList<int>(math.max(sum, 1), Allocator.Persistent);
                r.list.Resize(math.max(sum, 1));
            }
            for (int i = 0; i < r.segs.Length; i++)
            {
                RiverSeg s = r.segs[i];
                float pad = around + math.max(s.halfA, s.halfB);
                int2 lo = math.max((int2)math.floor((math.min(s.a, s.b) - pad) / Square), 0);
                int2 hi = math.min((int2)math.floor((math.max(s.a, s.b) + pad) / Square), Grid - 1);
                for (int z = lo.y; z <= hi.y; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                        if (pass == 0) counts[z * Grid + x]++;
                        else r.list[counts[z * Grid + x]++] = i;
            }
        }
        r.sea = seaLevel;
        r.ready = 1;
    }

    static float2 Side(float2[] p, int i)
    {
        float2 d = math.normalizesafe(p[math.max(i - 1, 0)] - p[math.min(i + 1, p.Length - 1)], new float2(0, 1));
        return new float2(d.y, -d.x);
    }

    // Steepness around a point, averaged so rapids start and end gently.
    static float Slope(Chain ch, int i)
    {
        int a = math.max(i - 2, 0), b = math.min(i + 2, ch.points.Length - 1);
        return (ch.level[b] - ch.level[a]) / math.max(math.distance(ch.points[a], ch.points[b]), 1f);
    }

    // Water fades out where a small river enters a big one, and where the sea takes over.
    static float Fade(Chain ch, int i, float sea)
    {
        float f = math.saturate((ch.level[i] - sea - 0.15f) / 0.5f);
        if (ch.parent != null && i == 0) f = 0f;
        if (i == ch.points.Length - 1) f = 0f;
        return f;
    }
}
