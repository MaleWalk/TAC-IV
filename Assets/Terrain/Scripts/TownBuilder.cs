using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

// Plans every town, road, building and power line. The same settings always give the same result.
public static class TownBuilder
{
    const float Spacing = 10000f, PathCell = 128f, Step = 32f, MaxRoad = 26000f;
    const float MaxGrade = 0.085f, MaxDig = 26f;
    public const float MainHalf = 4.5f, StreetHalf = 3.5f;
    const float BridgeBank = 22f;                        // road is a bridge this close to a river

    public static int DroppedRoads { get; private set; }
    public static int RoadCount { get; private set; }

    // Finds a flat place for a town.
    [BurstCompile(CompileSynchronously = true)]
    struct TownJob : IJobParallelFor
    {
        public TerrainGenSettings settings;
        [ReadOnly] public NativeArray<float3> areas;     // centre and half size
        [WriteOnly] public NativeArray<Town> output;

        public void Execute(int i)
        {
            var rng = new Unity.Mathematics.Random(math.hash(new int3(i, settings.seed, 77)) | 1u);
            float roll = rng.NextFloat();
            float most = i == 0 ? 520f : roll < 0.06f ? 800f : roll < 0.22f ? 500f : roll < 0.6f ? 320f : 220f;
            Town best = default;
            for (int k = 0; k < (i == 0 ? 500 : 14); k++)
            {
                float2 p = areas[i].xy + rng.NextFloat2(-1f, 1f) * areas[i].z;
                float turn = rng.NextFloat(0f, math.PI * 2f);
                for (float r = most; r >= 150f && r > best.radius; r *= 0.8f)
                    if (Try(p, r, turn, out Town t)) { best = t; break; }
                if (best.radius >= most) break;
            }
            output[i] = best;
        }

        bool Try(float2 p, float r, float turn, out Town t)
        {
            t = default;
            float fade = r * 0.4f + 150f, full = r + fade, sea = settings.seaLevel;
            const double edge = 6000;
            if (math.any((double2)p < edge) || math.any((double2)p > TerrainGen.MapSize - edge)) return false;
            float mid = TerrainGen.BaseHeight(p.x, p.y, settings, 48f);
            if (mid < sea + 8f || TerrainGen.Temperature(TerrainGen.Climate(p.x, p.y, settings).x, mid, sea) < 0.22f) return false;

            const int n = 14;
            var hs = new FixedList4096Bytes<float>();
            float sum = 0f, count = 0f, xx = 0f;
            float2 xh = 0f;
            for (int j = 0; j < (n + 1) * (n + 1); j++)
            {
                float2 o = (new float2(j % (n + 1), j / (n + 1)) / n * 2f - 1f) * full;
                float d = math.length(o), h = 0f;
                if (d <= full)
                {
                    h = TerrainGen.BaseHeight(p.x + o.x, p.y + o.y, settings, 48f);
                    if (h < sea + 2f || Rivers.BankDistance(p.x + o.x, p.y + o.y, out _) < 130f) return false;
                    if (d <= r) { sum += h; count++; xh += o * h; xx += o.x * o.x; }
                }
                hs.Add(h);
            }
            float2 slope = xh / math.max(xx, 1f);
            if (math.length(slope) > 0.05f) return false;
            t = new Town { pos = p, radius = r, fade = fade, level = sum / count, slope = slope, axis = new float2(math.sin(turn), math.cos(turn)) };
            if (t.level - math.length(slope) * r < sea + 5f) return false;
            for (int j = 0; j < (n + 1) * (n + 1); j++)
            {
                float2 o = (new float2(j % (n + 1), j / (n + 1)) / n * 2f - 1f) * full;
                float d = math.length(o);
                if (d <= r && math.abs(hs[j] - t.Plane(o)) > 7f + r * 0.035f) return false;
                if (d <= full && math.abs(hs[j] - t.Plane(o)) > 12f + r * 0.06f) return false;
            }
            return true;
        }
    }

    // Cheapest way between two town gates: avoids steep slopes, water and towns.
    [BurstCompile(CompileSynchronously = true)]
    struct PathJob : IJobParallelFor
    {
        public const int MaxPoints = 512;
        public TerrainGenSettings settings;
        [ReadOnly] public NativeArray<float4> ends;
        [ReadOnly] public NativeArray<Town> towns;
        [NativeDisableParallelForRestriction] public NativeArray<float2> points;
        public NativeArray<int> count;

        public void Execute(int job)
        {
            count[job] = 0;
            float2 from = ends[job].xy, to = ends[job].zw;
            const float margin = 4000f;
            int2 lo = (int2)math.floor((math.min(from, to) - margin) / PathCell), hi = (int2)math.ceil((math.max(from, to) + margin) / PathCell);
            int w = hi.x - lo.x + 1, h = hi.y - lo.y + 1, n = w * h;
            var height = new NativeArray<float>(n, Allocator.Temp);
            var river = new NativeArray<float>(n, Allocator.Temp);
            var cost = new NativeArray<float>(n, Allocator.Temp);
            var back = new NativeArray<int>(n, Allocator.Temp);
            var done = new NativeArray<byte>(n, Allocator.Temp);
            for (int i = 0; i < n; i++) { height[i] = float.NaN; cost[i] = float.MaxValue; }
            var near = new NativeList<Town>(Allocator.Temp);
            for (int i = 0; i < towns.Length; i++)
                if (math.all(towns[i].pos > (float2)lo * PathCell - 1500f) && math.all(towns[i].pos < (float2)hi * PathCell + 1500f)) near.Add(towns[i]);

            int2 a = (int2)math.round(from / PathCell) - lo, b = (int2)math.round(to / PathCell) - lo;
            int start = a.y * w + a.x, goal = b.y * w + b.x;
            var heapKey = new NativeList<float>(1024, Allocator.Temp);
            var heapId = new NativeList<int>(1024, Allocator.Temp);
            cost[start] = 0f; back[start] = -1;
            Push(heapKey, heapId, 0f, start);
            bool found = false;
            while (heapId.Length > 0)
            {
                int c = Pop(heapKey, heapId);
                if (done[c] != 0) continue;
                done[c] = 1;
                if (c == goal) { found = true; break; }
                int2 cp = new int2(c % w, c / w);
                float hc = Height(c, cp, lo, start, goal, near, ref height, ref river);
                for (int dz = -2; dz <= 2; dz++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int ax = math.abs(dx), az = math.abs(dz);
                        if (ax + az == 0 || (ax != 1 && az != 1 && !(ax + az == 1)) || (ax == 2 && az == 0) || (ax == 0 && az == 2)) continue;
                        int2 q = cp + new int2(dx, dz);
                        if (q.x < 0 || q.y < 0 || q.x >= w || q.y >= h) continue;
                        int j = q.y * w + q.x;
                        if (done[j] != 0) continue;
                        float hj = Height(j, q, lo, start, goal, near, ref height, ref river);
                        if (hj < 0f) continue;
                        float len = math.length(new float2(dx, dz)) * PathCell, grade = math.abs(hj - hc) / len;
                        float step = len * (1f + grade * 5f + 3f * math.pow(grade / 0.1f, 3f)) + river[j];
                        if (cost[c] + step >= cost[j]) continue;
                        cost[j] = cost[c] + step;
                        back[j] = c;
                        Push(heapKey, heapId, cost[j] + math.distance(q, b) * PathCell, j);
                    }
            }
            if (!found) return;
            int len2 = 0;
            for (int c = goal; c >= 0; c = back[c]) len2++;
            if (len2 > MaxPoints) return;
            count[job] = len2;
            for (int c = goal, k = len2 - 1; c >= 0; c = back[c], k--)
                points[job * MaxPoints + k] = ((float2)(new int2(c % w, c / w) + lo)) * PathCell;
            points[job * MaxPoints] = from;
            points[job * MaxPoints + len2 - 1] = to;
        }

        // -1 = roads can't go here
        float Height(int i, int2 c, int2 lo, int start, int goal, NativeList<Town> near, ref NativeArray<float> height, ref NativeArray<float> river)
        {
            if (!math.isnan(height[i])) return height[i];
            float2 p = (float2)(c + lo) * PathCell;
            float h = -1f;
            bool ok = math.all(p > 2000f) && math.all(p < TerrainGen.MapSize - 2000f);
            if (ok && i != start && i != goal)
                for (int t = 0; t < near.Length; t++)
                    if (math.distancesq(near[t].pos, p) < math.square(near[t].radius + 45f)) ok = false;
            if (ok)
            {
                h = TerrainGen.Height(p.x, p.y, settings, 64f);
                if (h < settings.seaLevel + 3f) h = -1f;
                float bank = Rivers.BankDistance(p.x, p.y, out _);
                river[i] = bank < -30f ? 4000f : bank < 0f ? 900f : bank < 60f ? 200f : 0f;
            }
            height[i] = h;
            return h;
        }

        static void Push(NativeList<float> key, NativeList<int> id, float k, int v)
        {
            key.Add(k); id.Add(v);
            int i = key.Length - 1;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (key[p] <= k) break;
                key[i] = key[p]; id[i] = id[p];
                i = p;
            }
            key[i] = k; id[i] = v;
        }

        static int Pop(NativeList<float> key, NativeList<int> id)
        {
            int result = id[0], last = key.Length - 1;
            float k = key[last]; int v = id[last];
            key.Length = last; id.Length = last;
            int i = 0;
            while (last > 0)
            {
                int c = i * 2 + 1;
                if (c >= last) break;
                if (c + 1 < last && key[c + 1] < key[c]) c++;
                if (key[c] >= k) break;
                key[i] = key[c]; id[i] = id[c];
                i = c;
            }
            if (last > 0) { key[i] = k; id[i] = v; }
            return result;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    struct GroundJob : IJobParallelFor
    {
        public TerrainGenSettings settings;
        [ReadOnly] public NativeArray<float2> points;
        [WriteOnly] public NativeArray<float> ground, bank, water, riverHalf;
        public void Execute(int i)
        {
            float2 p = points[i];
            ground[i] = TerrainGen.Height(p.x, p.y, settings, 12f);
            bank[i] = Rivers.BankDistance(p.x, p.y, out float level, out float half);
            water[i] = level; riverHalf[i] = half;
        }
    }

    static float[] Heights(List<float2> pts, in TerrainGenSettings s)
    {
        var p = new NativeArray<float2>(pts.Count + 1, Allocator.TempJob);
        var a = new NativeArray<float>(p.Length, Allocator.TempJob); var b = new NativeArray<float>(p.Length, Allocator.TempJob);
        var c = new NativeArray<float>(p.Length, Allocator.TempJob); var d = new NativeArray<float>(p.Length, Allocator.TempJob);
        for (int i = 0; i < pts.Count; i++) p[i] = pts[i];
        new GroundJob { settings = s, points = p, ground = a, bank = b, water = c, riverHalf = d }.Schedule(p.Length, 64).Complete();
        var r = a.ToArray();
        p.Dispose(); a.Dispose(); b.Dispose(); c.Dispose(); d.Dispose();
        return r;
    }

    class Road { public int a, b; public float2[] points; public float[] level; public int first; }

    public static IEnumerator Build(TerrainGenSettings s, bool enabled, float2 start)
    {
        Towns.Clear();
        if (s.map == 1) { if (enabled && Application.isPlaying) yield return TaiwanMap.BuildTowns(s); yield break; }
        DroppedRoads = RoadCount = 0;
        if (!enabled || Application.isEditor && !Application.isPlaying) yield break;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        WorldLoader.Say(0.28f, "Finding places for towns");
        yield return null;
        var towns = new List<Town>();
        yield return FindTowns(s, start, towns);
        long t1 = clock.ElapsedMilliseconds;
        var segs = new List<RoadSeg>();
        var links = Link(towns);
        WorldLoader.Say(0.42f, "Building roads between towns");
        yield return null;
        var roads = new List<Road>();
        yield return PlanRoads(s, towns, links, roads);
        WorldLoader.Say(0.58f, null);
        yield return null;
        Profile(s, towns, roads, segs);
        WorldLoader.Say(0.64f, "Laying out streets");
        yield return null;
        var blocks = new List<(int town, float2 lo, float2 hi)>();
        for (int i = 0; i < towns.Count; i++) Streets(towns[i], i, segs, blocks);
        yield return null;
        PublishSegs(segs);                                   // ground height is final from here
        WorldLoader.Say(0.68f, "Putting up buildings");
        yield return null;
        long t2 = clock.ElapsedMilliseconds;

        var buildings = new List<Building>();
        TerrainGenSettings set = s;
        var perBlock = new List<Building>[blocks.Count];
        yield return WorldLoader.Thread(() => Parallel.For(0, blocks.Count, i =>
        {
            perBlock[i] = new List<Building>();
            FillBlock(set, towns[blocks[i].town], blocks[i].town, blocks[i].lo, blocks[i].hi, perBlock[i]);
        }));
        foreach (var l in perBlock) buildings.AddRange(l);
        long t3 = clock.ElapsedMilliseconds;
        WorldLoader.Say(0.74f, null);
        yield return null;
        Farms(s, towns, segs, buildings);
        long t4 = clock.ElapsedMilliseconds;
        WorldLoader.Say(0.77f, "Stringing power lines");
        yield return WorldLoader.Thread(() => PowerLines(set, towns, links, segs, buildings));
        PublishSegs(segs);                                   // again, now with gaps in the forest for power lines
        yield return null;
        PublishBuildings(buildings);
        Timing = $"towns {t1} roads {t2 - t1} buildings {t3 - t2} farms {t4 - t3} power and lists {clock.ElapsedMilliseconds - t4} ms";
    }

    public static string Timing { get; private set; } = "";

    // --- Towns ---

    static IEnumerator FindTowns(TerrainGenSettings s, float2 start, List<Town> towns)
    {
        int dim = (int)(TerrainGen.MapSize / Spacing);
        var areas = new NativeArray<float3>(dim * dim + 1, Allocator.Persistent);
        areas[0] = new float3(start, 9000f);                 // always try to have a town close to the start
        for (int i = 0; i < dim * dim; i++) areas[i + 1] = new float3((i % dim + 0.5f) * Spacing, (i / dim + 0.5f) * Spacing, Spacing * 0.4f);
        var result = new NativeArray<Town>(areas.Length, Allocator.Persistent);
        try
        {
        yield return WorldLoader.Wait(new TownJob { settings = s, areas = areas, output = result }.Schedule(areas.Length, 4));
        foreach (var t in result)
        {
            if (t.radius <= 0f) continue;
            bool ok = true;
            foreach (var o in towns)
                if (math.distance(o.pos, t.pos) < o.radius + o.fade + t.radius + t.fade + 600f) { ok = false; break; }
            if (ok) towns.Add(t);
        }
        }
        finally { areas.Dispose(); result.Dispose(); }
        PublishTowns(s, towns);
    }

    static void PublishTowns(in TerrainGenSettings s, List<Town> towns)
    {
        ref var d = ref Towns.Raw;
        d.towns = new UnsafeList<Town>(math.max(towns.Count, 1), Allocator.Persistent);
        foreach (var t in towns) d.towns.Add(t);
        Towns.Index(towns.Count, Towns.TownGrid, i => (towns[i].pos - towns[i].radius - towns[i].fade, towns[i].pos + towns[i].radius + towns[i].fade), ref d.townStart, ref d.townList);
        d.sea = s.seaLevel;
        d.ready = 1;
    }

    // Neighbours: two towns are linked unless a third one lies between them.
    static List<int2> Link(List<Town> towns)
    {
        var links = new List<int2>();
        for (int i = 0; i < towns.Count; i++)
            for (int j = i + 1; j < towns.Count; j++)
            {
                float d = math.distance(towns[i].pos, towns[j].pos);
                if (d > MaxRoad) continue;
                bool ok = true;
                for (int k = 0; k < towns.Count && ok; k++)
                    if (k != i && k != j && math.distance(towns[i].pos, towns[k].pos) < d && math.distance(towns[j].pos, towns[k].pos) < d) ok = false;
                if (ok) links.Add(new int2(i, j));
            }
        return links;
    }

    // The end of the main street that faces a place.
    static float2 Gate(in Town t, float2 to)
    {
        float2 d = to - t.pos, side = new float2(t.axis.y, -t.axis.x);
        float a = math.dot(d, t.axis), b = math.dot(d, side);
        return math.abs(a) > math.abs(b) ? t.axis * math.sign(a) : side * math.sign(b);
    }

    // --- Main roads ---

    static IEnumerator PlanRoads(TerrainGenSettings s, List<Town> towns, List<int2> links, List<Road> roads)
    {
        int n = links.Count;
        var ends = new NativeArray<float4>(math.max(n, 1), Allocator.Persistent);
        for (int i = 0; i < n; i++)
        {
            Town a = towns[links[i].x], b = towns[links[i].y];
            ends[i] = new float4(a.pos + Gate(a, b.pos) * (a.radius + 110f), b.pos + Gate(b, a.pos) * (b.radius + 110f));
        }
        var all = new NativeArray<Town>(towns.ToArray(), Allocator.Persistent);
        var points = new NativeArray<float2>(math.max(n, 1) * PathJob.MaxPoints, Allocator.Persistent);
        var count = new NativeArray<int>(math.max(n, 1), Allocator.Persistent);
        try
        {
        yield return WorldLoader.Wait(new PathJob { settings = s, ends = ends, towns = all, points = points, count = count }.Schedule(n, 1));
        for (int i = 0; i < n; i++)
        {
            if (count[i] < 2) { DroppedRoads++; continue; }
            Town a = towns[links[i].x], b = towns[links[i].y];
            var p = new List<float2>();
            float2 ga = Gate(a, b.pos), gb = Gate(b, a.pos);
            p.Add(a.pos);
            p.Add(a.pos + ga * (a.radius + 40f));
            for (int k = 0; k < count[i]; k++) p.Add(points[i * PathJob.MaxPoints + k]);
            p.Add(b.pos + gb * (b.radius + 40f));
            p.Add(b.pos);
            roads.Add(new Road { a = links[i].x, b = links[i].y, points = Smooth(p) });
        }
        }
        finally { ends.Dispose(); all.Dispose(); points.Dispose(); count.Dispose(); }
    }

    // Rounds corners, keeping the straight bits inside both towns, then spaces points evenly.
    static float2[] Smooth(List<float2> p)
    {
        int n = p.Count;
        for (int pass = 0; pass < 4; pass++)
        {
            float2 before = p[1];
            for (int i = 2; i < n - 2; i++)
            {
                float2 now = p[i];
                p[i] = (before + 2f * now + p[i + 1]) * 0.25f;
                before = now;
            }
        }
        var fine = new List<float2> { p[0] };
        for (int i = 0; i < n - 1; i++)
        {
            float2 p0 = p[math.max(i - 1, 0)], p1 = p[i], p2 = p[i + 1], p3 = p[math.min(i + 2, n - 1)];
            bool straight = i == 0 || i == n - 2;
            for (int k = 1; k <= 16; k++)
            {
                float t = k / 16f;
                fine.Add(straight ? math.lerp(p1, p2, t)
                    : 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (3f * p1 - p0 - 3f * p2 + p3) * t * t * t));
            }
        }
        // The curve next to a straight bit can overshoot, so smooth once more at fine scale.
        float total = 0f;
        for (int i = 1; i < fine.Count; i++) total += math.distance(fine[i - 1], fine[i]);
        int m = math.max(2, (int)math.round(total / Step));
        var result = new float2[m + 1];
        int at = 0; float done = 0f;
        for (int i = 0; i <= m; i++)
        {
            float want = total * i / m;
            while (at < fine.Count - 2 && done + math.distance(fine[at], fine[at + 1]) < want) { done += math.distance(fine[at], fine[at + 1]); at++; }
            float len = math.distance(fine[at], fine[at + 1]);
            result[i] = math.lerp(fine[at], fine[at + 1], math.saturate((want - done) / math.max(len, 1e-3f)));
        }
        return result;
    }

    // Works out how high each road runs: gentle slopes, above rivers, level with towns and roads it meets.
    static void Profile(in TerrainGenSettings s, List<Town> towns, List<Road> roads, List<RoadSeg> segs)
    {
        int total = 0;
        foreach (var r in roads) { r.first = total; total += r.points.Length; }
        var pts = new NativeArray<float2>(total + 1, Allocator.TempJob);
        var ground = new NativeArray<float>(total + 1, Allocator.TempJob); var bank = new NativeArray<float>(total + 1, Allocator.TempJob);
        var water = new NativeArray<float>(total + 1, Allocator.TempJob); var half = new NativeArray<float>(total + 1, Allocator.TempJob);
        foreach (var r in roads) for (int i = 0; i < r.points.Length; i++) pts[r.first + i] = r.points[i];
        new GroundJob { settings = s, points = pts, ground = ground, bank = bank, water = water, riverHalf = half }.Schedule(pts.Length, 64).Complete();

        var placed = new Dictionary<int2, List<(float2 a, float2 b, float la, float lb)>>();
        int number = 0;
        foreach (var r in roads)
        {
            int n = r.points.Length;
            float[] up = new float[n], down = new float[n], floor = new float[n], level = new float[n], lo = new float[n], hi = new float[n];
            var pinned = new bool[n];
            Town ta = towns[r.a], tb = towns[r.b];
            for (int i = 0; i < n; i++)
            {
                int k = r.first + i;
                float2 p = r.points[i];
                up[i] = down[i] = ground[k];
                floor[i] = s.seaLevel + 3f;
                for (int q = -16; q <= 16; q += 8)            // look between the points too: streams are narrow
                {
                    float2 d = i + 1 < n ? r.points[i + 1] - p : p - r.points[i - 1];
                    float2 at = p + math.normalizesafe(d) * q;
                    float e = q == 0 ? bank[k] : Rivers.BankDistance(at.x, at.y, out _);
                    if (e < BridgeBank + 4f)
                    {
                        Rivers.BankDistance(at.x, at.y, out float level0, out float h0);
                        floor[i] = math.max(floor[i], level0 + (h0 > 12f ? 7f : 2.6f));
                    }
                }
                if (bank[k] < 60f) floor[i] = math.max(floor[i], water[k] + 1.5f);
                lo[i] = float.MinValue; hi[i] = float.MaxValue;
                float2 da = p - ta.pos, db = p - tb.pos;
                if (math.length(da) <= ta.radius + 24f) { lo[i] = hi[i] = ta.Plane(da); pinned[i] = true; }
                else if (math.length(db) <= tb.radius + 24f) { lo[i] = hi[i] = tb.Plane(db); pinned[i] = true; }
                else if (OnPlaced(placed, p, out float other)) { lo[i] = hi[i] = other; pinned[i] = true; }
            }
            float g = MaxGrade * Step;
            Sweep(up, g, true); Sweep(down, g, false); Sweep(floor, g, true); Sweep(lo, g, true); Sweep(hi, g, false);
            bool ok = true;
            for (int i = 0; i < n; i++) level[i] = math.max(math.clamp((up[i] + down[i]) * 0.5f, lo[i], math.max(lo[i], hi[i])), floor[i]);
            for (int pass = 0; pass < 6; pass++)
            {
                float before = level[0];
                for (int i = 1; i < n - 1; i++)
                {
                    float now = level[i];
                    if (!pinned[i]) level[i] = math.max((before + 2f * now + level[i + 1]) * 0.25f, floor[i]);
                    before = now;
                }
            }
            int bridge = 0;
            for (int i = 0; i < n && ok; i++)
            {
                int k = r.first + i;
                if (pinned[i] && (level[i] > hi[i] + 0.3f || level[i] < lo[i] - 0.3f)) ok = false;       // can't climb that fast
                if (bank[k] > 25f && math.abs(level[i] - ground[k]) > MaxDig) ok = false;
                bridge = bank[k] < BridgeBank ? bridge + 1 : 0;
                if (bridge > 16) ok = false;
                if (i > 0 && math.abs(level[i] - level[i - 1]) > 0.13f * Step) ok = false;
                if (i > 1 && math.dot(math.normalizesafe(r.points[i] - r.points[i - 1]), math.normalizesafe(r.points[i - 1] - r.points[i - 2])) < 0.5f) ok = false;   // hairpin
            }
            if (!ok) { DroppedRoads++; continue; }
            r.level = level;
            number++;
            RoadCount++;
            float along = 0f;
            for (int i = 1; i < n; i++)
            {
                float2 a = r.points[i - 1], b = r.points[i];
                bool over = false;
                for (int q = 0; q <= 8; q++)
                {
                    float2 m = math.lerp(a, b, q / 8f);
                    over |= Rivers.BankDistance(m.x, m.y, out _) < BridgeBank;
                }
                segs.Add(new RoadSeg { a = a, b = b, levelA = level[i - 1], levelB = level[i], half = MainHalf, along = along, kind = RoadSeg.Main | (over ? RoadSeg.Bridge : 0) | number << 3 });
                along += math.distance(a, b);
                int2 c = (int2)math.floor(a / 64f);
                if (!placed.TryGetValue(c, out var l)) placed[c] = l = new List<(float2, float2, float, float)>();
                l.Add((a, b, level[i - 1], level[i]));
            }
        }
        pts.Dispose(); ground.Dispose(); bank.Dispose(); water.Dispose(); half.Dispose();
    }

    static bool OnPlaced(Dictionary<int2, List<(float2 a, float2 b, float la, float lb)>> placed, float2 p, out float level)
    {
        level = 0f;
        float best = 20f;
        int2 c = (int2)math.floor(p / 64f);
        for (int k = 0; k < 9; k++)
        {
            if (!placed.TryGetValue(c + new int2(k % 3 - 1, k / 3 - 1), out var l)) continue;
            foreach (var s in l)
            {
                float2 v = s.b - s.a;
                float t = math.saturate(math.dot(p - s.a, v) / math.max(math.dot(v, v), 1e-3f)), d = math.distance(p, s.a + v * t);
                if (d < best) { best = d; level = math.lerp(s.la, s.lb, t); }
            }
        }
        return best < 20f;
    }

    // Spreads values along the road so they never change faster than g per point.
    static void Sweep(float[] v, float g, bool highest)
    {
        for (int i = 1; i < v.Length; i++) v[i] = highest ? math.max(v[i], v[i - 1] - g) : math.min(v[i], v[i - 1] + g);
        for (int i = v.Length - 2; i >= 0; i--) v[i] = highest ? math.max(v[i], v[i + 1] - g) : math.min(v[i], v[i + 1] + g);
    }

    static void PublishSegs(List<RoadSeg> segs)
    {
        ref var d = ref Towns.Raw;
        if (d.ready >= 2) { d.segs.Dispose(); d.segStart.Dispose(); d.segList.Dispose(); }
        d.segs = new UnsafeList<RoadSeg>(math.max(segs.Count, 1), Allocator.Persistent);
        foreach (var s in segs) d.segs.Add(s);
        Towns.Index(segs.Count, Towns.SegGrid, i => (math.min(segs[i].a, segs[i].b) - segs[i].half - Towns.Reach, math.max(segs[i].a, segs[i].b) + segs[i].half + Towns.Reach), ref d.segStart, ref d.segList);
        d.ready = math.max(d.ready, 2);
    }

    static void PublishBuildings(List<Building> list)
    {
        ref var d = ref Towns.Raw;
        d.buildings = new UnsafeList<Building>(math.max(list.Count, 1), Allocator.Persistent);
        foreach (var b in list) d.buildings.Add(b);
        Towns.Index(list.Count, Towns.SegGrid, i => { float r = math.length(list[i].half) + 8f; return (list[i].pos - r, list[i].pos + r); }, ref d.buildStart, ref d.buildList);
        d.ready = 3;
    }

    // --- Streets and buildings. Worked out in town coordinates: x = sideways, y = along the main street. ---

    static float2 ToMap(in Town t, float2 p) => t.pos + new float2(t.axis.y, -t.axis.x) * p.x + t.axis * p.y;
    static Unity.Mathematics.Random Rng(in Town t, int i, uint salt) => new Unity.Mathematics.Random(math.hash(new float3(t.pos, i)) * 31u + salt | 1u);

    static List<float> Lines(float radius, ref Unity.Mathematics.Random rng)
    {
        var l = new List<float> { 0f };
        for (float v = 0; (v += rng.NextFloat(78f, 112f)) < radius;) l.Add(v);
        for (float v = 0; (v -= rng.NextFloat(78f, 112f)) > -radius;) l.Insert(0, v);
        return l;
    }

    static void Streets(in Town t, int index, List<RoadSeg> segs, List<(int, float2, float2)> blocks)
    {
        var rng = Rng(t, index, 5);
        var xs = Lines(t.radius, ref rng);
        var zs = Lines(t.radius, ref rng);
        float most = t.radius - 8f;
        for (int pass = 0; pass < 2; pass++)
        {
            var a = pass == 0 ? xs : zs; var b = pass == 0 ? zs : xs;
            for (int i = 0; i < a.Count; i++)
            {
                float along = 0f;
                for (int j = 1; j < b.Count; j++)
                {
                    float2 p = pass == 0 ? new float2(a[i], b[j - 1]) : new float2(b[j - 1], a[i]);
                    float2 q = pass == 0 ? new float2(a[i], b[j]) : new float2(b[j], a[i]);
                    if (math.length(p) > most || math.length(q) > most) continue;
                    float2 mp = ToMap(t, p), mq = ToMap(t, q);
                    segs.Add(new RoadSeg
                    {
                        a = mp, b = mq, levelA = t.Plane(mp - t.pos), levelB = t.Plane(mq - t.pos), along = along,
                        half = a[i] == 0f ? MainHalf : StreetHalf, kind = RoadSeg.Street | (100000 + index * 64 + pass * 32 + i) << 3
                    });
                    along += math.distance(mp, mq);
                }
            }
        }
        for (int i = 1; i < xs.Count; i++)
            for (int j = 1; j < zs.Count; j++)
            {
                int inside = 0;
                for (int k = 0; k < 4; k++) if (math.length(new float2(xs[i - (k & 1)], zs[j - (k >> 1)])) <= most) inside++;
                if (inside >= 3) blocks.Add((index, new float2(xs[i - 1], zs[j - 1]), new float2(xs[i], zs[j])));
            }
    }

    static void FillBlock(in TerrainGenSettings s, in Town t, int index, float2 lo, float2 hi, List<Building> list)
    {
        float2 mid = (lo + hi) * 0.5f;
        var rng = Rng(t, (int)math.hash(new float3(mid, index)), 9);
        float out01 = math.length(mid) / t.radius;
        bool city = t.radius > 420f, industry = t.radius > 260f && out01 > 0.6f && math.dot(math.normalizesafe(mid), new float2(0.6f, 0.8f)) > 0.75f;
        float zone = out01 * (city ? 1f : 1.6f) + rng.NextFloat(-0.08f, 0.08f);
        int first = list.Count;

        bool church = math.all(lo == 0f);
        if (church)
        {
            float2 c = mid;
            Add(s, t, list, first, c, new float2(7f, 15f), new float2(0, 1), 9f, 8f, BuildingStyle.Church, ref rng);
            Add(s, t, list, list.Count, c + new float2(0, 18.5f), new float2(3.4f, 3.4f), new float2(0, 1), 19f, 11f, BuildingStyle.Tower, ref rng);
            first = list.Count;
            return;
        }
        for (int side = 0; side < 4; side++)
        {
            bool alongX = side < 2;
            float from = alongX ? lo.x : lo.y, to = alongX ? hi.x : hi.y;
            float2 inward = side == 0 ? new float2(0, 1) : side == 1 ? new float2(0, -1) : side == 2 ? new float2(1, 0) : new float2(-1, 0);
            float edge = side == 0 ? lo.y : side == 1 ? hi.y : side == 2 ? lo.x : hi.x;
            float at = from + 11f;
            while (at < to - 11f)
            {
                BuildingStyle style; float w, d, h, roof = 0f, gap, set;
                if (industry) { style = BuildingStyle.Warehouse; w = rng.NextFloat(24, 40); d = rng.NextFloat(18, 26); h = rng.NextFloat(7, 10); roof = rng.NextFloat(1.5f, 3f); gap = 12; set = 9; }
                else if (city && zone < 0.28f) { style = BuildingStyle.Office; w = rng.NextFloat(20, 30); d = rng.NextFloat(20, 28); h = 3.4f * math.round(rng.NextFloat(6, 10) + math.saturate(t.radius / 800f) * 14f * rng.NextFloat() * (1f - zone)); gap = 6; set = 5; }
                else if (zone < 0.5f) { bool shop = rng.NextFloat() < 0.4f || !city; style = shop ? BuildingStyle.Shop : BuildingStyle.Flats; w = rng.NextFloat(14, 22); d = rng.NextFloat(12, 15); h = 3.1f * (shop ? rng.NextInt(2, 4) : rng.NextInt(3, 7)); gap = rng.NextFloat(1.5f, 5f); set = 4.5f; }
                else { style = BuildingStyle.House; w = rng.NextFloat(10, 14); d = rng.NextFloat(8, 11); h = 2.9f * (rng.NextFloat() < 0.4f ? 1 : 2); roof = rng.NextFloat(2.4f, 3.6f); gap = rng.NextFloat(6, 13); set = 7.5f; }
                if (at + w > to - 10f) break;
                if (rng.NextFloat() < (style == BuildingStyle.House ? 0.88f : 0.95f))
                {
                    float c = at + w * 0.5f;
                    float2 pos = (alongX ? new float2(c, edge) : new float2(edge, c)) + inward * (MainHalf + set + d * 0.5f);
                    Add(s, t, list, first, pos, new float2(d, w) * 0.5f, alongX ? new float2(1, 0) : new float2(0, 1), h, roof, style, ref rng);
                }
                at += w + gap;
            }
        }
    }

    static void Add(in TerrainGenSettings s, in Town t, List<Building> list, int first, float2 p, float2 half, float2 axis, float h, float roof, BuildingStyle style, ref Unity.Mathematics.Random rng)
    {
        // Sizes along the town's own x and y
        float2 box = axis.x != 0f ? new float2(half.y, half.x) : half;
        float2 m = ToMap(t, p), dir = ToMap(t, axis) - t.pos;
        if (math.length(p) + math.length(half) > t.radius + t.fade * 0.15f) return;
        for (int i = first; i < list.Count; i++)
        {
            float2 o = list[i].pos - t.pos, q = new float2(o.x * t.axis.y - o.y * t.axis.x, math.dot(o, t.axis));
            float2 other = math.abs(math.dot(list[i].axis, t.axis)) > 0.5f ? list[i].half : list[i].half.yx;
            if (math.all(math.abs(q - p) < box + other + 1.5f)) return;
        }
        float low = float.MaxValue;
        for (int k = 0; k < 9; k++)
        {
            float2 c = p + box * new float2(k % 3 - 1, k / 3 - 1), q = ToMap(t, c);
            if (Towns.RoadEdge(q.x, q.y) < 2.5f) return;
            low = math.min(low, t.Plane(q - t.pos));
        }
        if (math.length(p) + math.length(half) > t.radius) low = math.min(low, TerrainGen.Height(m.x, m.y, s));
        list.Add(new Building { pos = m, half = half, axis = dir, ground = low, height = h + (t.Plane(p.x * new float2(t.axis.y, -t.axis.x) + p.y * t.axis) - low), roof = roof, style = (int)style, seed = rng.NextUInt() });
    }

    // Lonely farms beside main roads.
    static void Farms(in TerrainGenSettings s, List<Town> towns, List<RoadSeg> segs, List<Building> list)
    {
        var plan = new List<(float2 pos, float2 axis, uint seed)>();
        var pts = new List<float2>();
        for (int i = 0; i < segs.Count; i++)
        {
            RoadSeg g = segs[i];
            if (g.Kind != RoadSeg.Main || g.IsBridge) continue;
            var rng = new Unity.Mathematics.Random(math.hash(g.a) | 1u);
            if (rng.NextFloat() > 0.022f) continue;
            float2 dir = math.normalizesafe(g.b - g.a), side = new float2(dir.y, -dir.x) * (rng.NextFloat() < 0.5f ? 1f : -1f);
            float2 p = g.a + side * rng.NextFloat(30f, 60f);
            plan.Add((p, dir, rng.NextUInt() | 1u));
            for (int k = 0; k < 9; k++) pts.Add(p + dir * ((k % 3 - 1) * 24f) + side * ((k / 3 - 1) * 14f));
        }
        var hs = Heights(pts, s);
        for (int i = 0; i < plan.Count; i++)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            bool ok = true;
            for (int k = 0; k < 9; k++)
            {
                float2 q = pts[i * 9 + k];
                lo = math.min(lo, hs[i * 9 + k]); hi = math.max(hi, hs[i * 9 + k]);
                ok &= Towns.RoadEdge(q.x, q.y) > 6f && Rivers.BankDistance(q.x, q.y, out _) > 25f;
            }
            if (!ok || hi - lo > 4.5f || lo < s.seaLevel + 5f) continue;
            if (TerrainGen.Temperature(TerrainGen.Climate(plan[i].pos.x, plan[i].pos.y, s).x, lo, s.seaLevel) < 0.2f) continue;
            bool inTown = false;
            foreach (var t in towns) inTown |= math.distancesq(t.pos, plan[i].pos) < math.square(t.radius + 60f);
            if (inTown) continue;
            var rng = new Unity.Mathematics.Random(plan[i].seed);
            float2 dir = plan[i].axis;
            list.Add(new Building { pos = plan[i].pos - dir * 15f, half = new float2(4.6f, 6f), axis = dir, ground = lo, height = 5.6f + (hi - lo) * 0.5f, roof = 3.2f, style = (int)BuildingStyle.House, seed = rng.NextUInt() });
            list.Add(new Building { pos = plan[i].pos + dir * 12f, half = new float2(6f, 10f), axis = dir, ground = lo, height = 5f + (hi - lo) * 0.5f, roof = 3.4f, style = (int)BuildingStyle.Warehouse, seed = rng.NextUInt() });
        }
    }

    // --- High-voltage lines between towns ---

    public const float WireClear = 9f;
    public static float Sag(float span) => 0.02f * span + span * span * 4e-5f;
    public const float PylonTall = 44f, LowestArm = 23.7f;

    static void PowerLines(in TerrainGenSettings s, List<Town> towns, List<int2> links, List<RoadSeg> segs, List<Building> list)
    {
        var spans = new List<PowerSpan>();
        var supports = new List<Support>();
        TerrainGenSettings set = s;
        var taken = new HashSet<int2>();                     // 16 m squares with a building
        foreach (var b in list) taken.Add((int2)math.floor(b.pos / 16f));
        var lines = new (List<float2> line, List<float> h, float2 dir)[links.Count];
        Parallel.For(0, links.Count, i => lines[i] = PlanLine(set, towns, links[i]));
        foreach (var (line, h, dir) in lines)
        {
            if (line == null) continue;
            for (int i = 0; i < line.Count; i++)
            {
                float2 d = dir;
                list.Add(new Building { pos = line[i], half = new float2(2f, 2f), axis = d, ground = h[i], height = PylonTall, style = (int)BuildingStyle.Pylon });
                supports.Add(new Support { pos = line[i], side = new float2(d.y, -d.x), ground = h[i], tall = PylonTall, kind = Pylons.Middle });
                if (i == 0) continue;
                spans.Add(new PowerSpan { a = supports.Count - 2, b = supports.Count - 1, sag = Sag(math.distance(line[i - 1], line[i])) });
                segs.Add(new RoadSeg { a = line[i - 1], b = line[i], half = 12f, kind = RoadSeg.Clearing });
            }
            Substation(s, line[0] - dir * 26f, dir, list, taken);
            Substation(s, line[line.Count - 1] + dir * 26f, dir, list, taken);
        }
        Towns.SetPower(supports.ToArray(), spans.ToArray());
    }

    static (List<float2>, List<float>, float2) PlanLine(TerrainGenSettings s, List<Town> towns, int2 l)
    {
        {
            Town a = towns[l.x], b = towns[l.y];
            float2 dir = math.normalize(b.pos - a.pos);
            float2 from = a.pos + dir * (a.radius + 70f), to = b.pos - dir * (b.radius + 70f);
            float total = math.distance(from, to);
            int n = math.max(1, (int)math.round(total / 280f));
            var line = new List<float2>(); var h = new List<float>();
            bool ok = true;
            for (int i = 0; i <= n && ok; i++)
            {
                float2 p = math.lerp(from, to, i / (float)n);
                bool good = false;
                for (int k = 0; k < 7 && !good; k++)          // step along the line to miss roads and water
                {
                    float2 q = p + dir * ((k + 1) / 2 * (k % 2 == 0 ? 28f : -28f));
                    if (i == 0 && k > 0 || i == n && k > 0) q = p + (i == 0 ? dir : -dir) * (k * 20f);
                    good = Spot(s, q, towns, out float g);
                    if (good) { line.Add(q); h.Add(g); }
                }
                if (!good && (i == 0 || i == n)) ok = false;
            }
            // Wires must clear the ground: add pylons on hilltops
            for (int i = 1; i < line.Count && ok; i++)
            {
                float span = math.distance(line[i - 1], line[i]);
                if (span > 900f) { ok = false; break; }
                float worst = float.MaxValue, where = 0f;
                for (int k = 1; k < 8; k++)
                {
                    float t = k / 8f;
                    float2 q = math.lerp(line[i - 1], line[i], t);
                    float wire = math.lerp(h[i - 1], h[i], t) + LowestArm - 4f * t * (1f - t) * Sag(span);
                    float gap = wire - math.max(TerrainGen.Height(q.x, q.y, s), s.seaLevel);
                    if (gap < worst) { worst = gap; where = t; }
                }
                if (worst >= WireClear) continue;
                where = math.clamp(where, 0.3f, 0.7f);
                float2 m = math.lerp(line[i - 1], line[i], where);
                if (span < 90f || !Spot(s, m, towns, out float g)) { ok = false; break; }
                line.Insert(i, m); h.Insert(i, g);
                i--;
                if (line.Count > 400) ok = false;
            }
            return ok && line.Count >= 2 ? (line, h, dir) : (null, null, dir);
        }
    }

    static bool Spot(in TerrainGenSettings s, float2 p, List<Town> towns, out float h)
    {
        h = TerrainGen.Height(p.x, p.y, s);
        if (h < s.seaLevel + 3f || Rivers.BankDistance(p.x, p.y, out _) < 14f || Towns.RoadEdge(p.x, p.y) < 9f) return false;
        foreach (var t in towns) if (math.distancesq(t.pos, p) < math.square(t.radius + 30f)) return false;
        h = math.min(h, math.min(math.min(TerrainGen.Height(p.x + 3, p.y, s), TerrainGen.Height(p.x - 3, p.y, s)), math.min(TerrainGen.Height(p.x, p.y + 3, s), TerrainGen.Height(p.x, p.y - 3, s))) + 1f);
        return true;
    }

    static void Substation(in TerrainGenSettings s, float2 p, float2 dir, List<Building> list, HashSet<int2> taken)
    {
        if (Towns.RoadEdge(p.x, p.y) < 16f) return;
        float2 side = new float2(dir.y, -dir.x);
        for (int k = -1; k <= 1; k++)
        {
            float2 q = p + side * (k * 9f);
            float g = TerrainGen.Height(q.x, q.y, s);
            bool free = true;
            for (int j = 0; j < 9; j++) free &= !taken.Contains((int2)math.floor(q / 16f) + new int2(j % 3 - 1, j / 3 - 1));
            if (!free) continue;
            list.Add(new Building { pos = q, half = k == 0 ? new float2(3f, 4f) : new float2(2f, 2.6f), axis = dir, ground = g, height = k == 0 ? 3.6f : 4.6f, style = (int)BuildingStyle.Substation });
        }
    }
}
