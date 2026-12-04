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

// A hanging wire. Same layout as Wire in Wires.shader.
public struct CityWire { public float3 a, b; public float sag, radius; }

// Lamp posts and poles beside real roads: the same rules when loading and when drawing.
public static class Posts
{
    public const float PoleGap = 36f, PoleTall = 11.6f;
    public static float LampGap(int c) => c == 8 ? 34f : 40f;
    public static float LampTall(int c) => c == 8 ? 6f : 10f;

    public static bool Lit(in RoadSeg s)
    {
        int c = s.Class;
        bool city = (s.info >> 14 & 1u) != 0, freeR = (s.info >> 12 & 1u) != 0;
        return (city && c <= 6 || s.IsBridge && c <= 3 || city && c == 8 || c == 1) && !s.IsTunnel && (c > 5 || freeR);
    }

    // Small roads in the country, and some back streets. Big city streets have their wires under the ground.
    public static bool HasPoles(in RoadSeg s)
    {
        int c = s.Class;
        if (c < 5 || c > 8 || s.IsBridge || s.IsTunnel) return false;
        uint luck = math.hash(new int2(s.Road, 31)) & 15u;
        return (s.info >> 14 & 1u) != 0 ? c >= 7 && luck < 5u : luck < 12u;
    }

    public static float2 LampSpot(in RoadSeg s, float2 right, float t) => math.lerp(s.a, s.b, t) + right * (s.half + (s.IsBridge ? 0.3f : 0.9f));
    public static float2 PoleSpot(in RoadSeg s, float2 right, float t) => math.lerp(s.a, s.b, t) - right * (s.half + 0.8f);

    // Is this spot on the tarmac of some other piece of road at about this height?
    public static bool OnRoad(float2 p, float level, int me, float pad)
    {
        ref var d = ref Towns.Raw;
        int2 g = (int2)math.floor(p / Towns.SegSquare);
        int grid = Towns.SegGrid;
        if (math.any(g < 0) || math.any(g >= grid)) return false;
        for (int k = d.segStart[g.y * grid + g.x]; k < d.segStart[g.y * grid + g.x + 1]; k++)
        {
            int j = d.segList[k];
            if (j == me) continue;
            RoadSeg s = d.segs[j];
            if (s.IsTunnel) continue;
            float2 ap = p - s.a, v = s.b - s.a;
            float t = math.saturate(math.dot(ap, v) / math.max(math.dot(v, v), 1e-3f));
            if (math.length(ap - v * t) < s.half + pad && math.abs(math.lerp(s.levelA, s.levelB, t) - level) < 4.5f) return true;
        }
        return false;
    }
}

// Finds everything to draw around the camera. Runs on another thread.
[BurstCompile(CompileSynchronously = true)]
public struct CityJob : IJob
{
    public TerrainGenSettings settings;
    public double2 here, origin;                       // positions in the lists are measured from origin
    public float range, cellSize;
    public int cells, maxPieces, maxWires;
    public float2 corner;                              // of the first road square
    public bool high;
    [ReadOnly] public NativeArray<TaiwanMap.Sign> signs;

    public NativeList<CityItem> items;                 // sorted by shape when done
    public NativeList<byte> shapes;
    public NativeArray<int> first;                     // first item of each shape, one extra at the end
    public NativeList<CityPiece> pieces;
    public NativeArray<uint> start;
    public NativeList<uint> list;
    public float smallest, refresh;                    // smallest size / distance worth drawing; how far the camera moves before the next search
    public NativeList<CityLamp> lamps, close;          // close = lamps right around the camera
    public NativeArray<uint> lampStart;                // lamps near the camera, in squares
    public NativeList<uint> lampList;
    public float2 lampCorner;
    public NativeList<CityWire> wires;
    public const int LampCells = 128;
    public const float LampCell = 32f, LampReach = 27f;
    public NativeReference<int> tunnels;               // close by

    const float FullHouse = 900f, ShadeHouse = 1350f, RoadRange = 13500f, LampPosts = 1900f;
    // Thin things are solid up to here, and soft strips after that (they overlap, see Wires.shader)
    const float ThinSolid = 260f;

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
        bool real = d.real != 0;
        float square = Towns.SegSquare;
        int2 lo = math.max((int2)math.floor((here - range) / square), 0), hi = math.min((int2)math.floor((here + range) / square), grid - 1);
        if (d.ready >= 3)
            for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    int c = z * grid + x;
                    var me = new int2(x, z);
                    for (int k = d.segStart[c]; k < d.segStart[c + 1]; k++)
                    {
                        int i = d.segList[k];
                        RoadSeg s = d.segs[i];
                        if (math.any((int2)math.floor((s.a + s.b) * 0.5f / square) != me)) continue;      // once, from its own square
                        if (real) Road(i, s, ref near); else MadeRoad(i, s);
                    }
                    for (int k = d.buildStart[c]; k < d.buildStart[c + 1]; k++)
                    {
                        Building b = d.buildings[d.buildList[k]];
                        if (math.any((int2)math.floor(b.pos / square) != me)) continue;
                        if (real) House(b); else MadeHouse(b);
                    }
                }
        if (d.lines != 0) Power();
        tunnels.Value = near;
        for (int i = 0; i < signs.Length; i++) SignOver(signs[i]);
        SortItems();
        SortPieces();
        SortLamps();
    }

    // --- The made-up world ---

    void MadeHouse(in Building b)
    {
        if (b.style == 7 || b.style == 8) return;
        var shape = b.style == 0 || b.style == 4 || b.style == 5 ? StructureMeshes.Shape.Gable : b.style == 6 ? StructureMeshes.Shape.Spire : StructureMeshes.Shape.Flat;
        Add(shape, new CityItem { pos = Local(b.pos, b.ground), axis = b.axis, half = b.half, height = b.height, roof = b.roof, style = (uint)b.style, seed = b.seed });
    }

    void MadeRoad(int i, in RoadSeg s)
    {
        if (s.Kind == RoadSeg.Clearing) return;
        float2 dir = math.normalizesafe(s.b - s.a, new float2(0, 1));
        if (s.IsBridge)
        {
            float len = math.distance(s.a, s.b);
            Add(StructureMeshes.Shape.Bridge, new CityItem
            {
                pos = Local((s.a + s.b) * 0.5f, (s.levelA + s.levelB) * 0.5f + 0.06f), axis = dir,
                half = new float2(s.half + 0.6f, len * 0.5f + 0.15f), pitch = (s.levelB - s.levelA) / len, style = 10, roof = s.along + len * 0.5f
            });
        }
        if (pieces.Length < maxPieces) pieces.Add(new CityPiece { a = Local(s.a, 0).xz, b = Local(s.b, 0).xz, half = s.half, along = s.along, kind = (uint)s.kind });

        ref var d = ref Towns.Raw;
        float dist = (float)math.distance((double2)s.a, here);
        if (s.Kind != RoadSeg.Main || dist > 2600f || !WoodPole(s)) return;
        float3 p = Local(WoodSpot(s), s.levelA);
        var item = new CityItem { pos = p, axis = dir, half = 1f, height = 9f, style = 8 };
        if (dist < ThinSolid + refresh) Add(StructureMeshes.Shape.Pole, item);
        Add(StructureMeshes.Shape.PoleRods, item);
        for (int k = 2; k <= 4; k += 2)
        {
            if (i + k >= d.segs.Length) return;
            RoadSeg n = d.segs[i + k];
            if (n.Road != s.Road) return;
            if (!WoodPole(n)) continue;
            float2 nd = math.normalizesafe(n.b - n.a, new float2(0, 1));
            float3 q = Local(WoodSpot(n), n.levelA);
            for (int w = -1; w <= 1; w++)
            {
                float y = w == 0 ? 9.2f : 8.7f, x = w * 0.95f;
                Wire(p + new float3(dir.y * x, y, -dir.x * x), q + new float3(nd.y * x, y, -nd.x * x), 0.014f, 0.012f);
            }
            return;
        }
    }

    static float2 WoodSpot(in RoadSeg s)
    {
        float2 d = math.normalizesafe(s.b - s.a);
        return s.a + new float2(d.y, -d.x) * ((s.half + 3.2f) * ((s.Road & 1) == 0 ? 1f : -1f));
    }

    // Wooden poles stand by every second piece of main road, if nothing is in the way.
    static bool WoodPole(in RoadSeg s)
    {
        if (s.Kind != RoadSeg.Main || s.IsBridge || (int)math.round(s.along / 32f) % 2 != 0) return false;
        float2 p = WoodSpot(s);
        return Towns.RoadEdge(p.x, p.y) > 1.5f && !Towns.NearBuilding(p.x, p.y, 0.6f) && Rivers.BankDistance(p.x, p.y, out _) > 13f;
    }

    // --- Power lines ---

    void Wire(float3 a, float3 b, float sagShare, float radius) => WireOf(a, b, math.distance(a, b) * sagShare, radius);

    void WireOf(float3 a, float3 b, float sag, float radius)
    {
        if (wires.Length < maxWires) wires.Add(new CityWire { a = a, b = b, sag = sag, radius = radius });
    }

    static float2 AxisOf(in Support s) => new float2(-s.side.y, s.side.x);

    void Power()
    {
        ref var d = ref Towns.Raw;
        for (int i = 0; i < d.supports.Length; i++)
        {
            Support s = d.supports[i];
            float dist = (float)math.distance((double2)s.pos, here);
            if (dist > 12500f + refresh) continue;
            bool solid = dist < ThinSolid + refresh;
            var item = new CityItem { pos = Local(s.pos, s.ground), axis = AxisOf(s), half = s.tall, height = s.tall, style = 7, seed = (uint)i };
            if (s.kind <= Pylons.Small)
            {
                bool big = s.kind == Pylons.Big;
                if (solid) Add(big ? StructureMeshes.Shape.Pylon : StructureMeshes.Shape.Pylon2, item);
                if (dist < 2400f + refresh) Add(big ? StructureMeshes.Shape.PylonRods : StructureMeshes.Shape.Pylon2Rods, item);
                if (dist > 1800f - refresh) Add(big ? StructureMeshes.Shape.PylonFar : StructureMeshes.Shape.Pylon2Far, item);
                if (big && s.tall > 58f && (i & 1) == 0) lamps.Add(new CityLamp { pos = item.pos + new float3(0, s.tall + 0.6f, 0), info = 3u | 8u | 10u << 8 });      // red light for aircraft
            }
            else if (s.kind == Pylons.Pole)
            {
                if (dist > 1900f + refresh) continue;
                item.style = 8; item.half = 1f;
                StreetPole(item, solid, dist);
            }
            else
            {
                bool tube = s.kind == Pylons.Tube;
                if (solid) Add(tube ? StructureMeshes.Shape.Tube : StructureMeshes.Shape.Frame, item);
                if (dist < 7000f) Add(tube ? StructureMeshes.Shape.TubeRods : StructureMeshes.Shape.FrameRods, item);
            }
        }
        for (int i = 0; i < d.spans.Length; i++)
        {
            PowerSpan p = d.spans[i];
            Support a = d.supports[p.a], b = d.supports[p.b];
            float2 mid = (a.pos + b.pos) * 0.5f;
            float dist = (float)math.distance((double2)mid, here) - math.distance(a.pos, b.pos) * 0.5f;
            bool small = a.kind == Pylons.Pole || b.kind == Pylons.Pole;
            if (dist > (small ? 1500f : 5200f) + refresh) continue;
            float2 v = math.normalizesafe(b.pos - a.pos), right = new float2(v.y, -v.x);
            float2 sa = math.dot(a.side, right) < 0f ? -a.side : a.side, sb = math.dot(b.side, right) < 0f ? -b.side : b.side;
            float3 A = Local(a.pos, a.ground), B = Local(b.pos, b.ground);
            bool big = a.kind == Pylons.Big || b.kind == Pylons.Big;
            for (int w = 0; w < (small ? 5 : 8); w++)
            {
                bool earth = w >= 6;
                if (!small && earth && !big && w == 7) continue;
                float2 ha = HangOn(a, small, w), hb = HangOn(b, small, w);
                float3 p0 = A + new float3(sa.x * ha.x, ha.y, sa.y * ha.x), p1 = B + new float3(sb.x * hb.x, hb.y, sb.y * hb.x);
                float sag = earth ? p.sag * 0.8f : p.sag;
                float radius = small ? (w == 4 ? 0.020f : 0.011f) : earth ? 0.012f : big ? 0.022f : 0.018f;
                // Big lines have two wires side by side
                if (big && !earth && dist < 700f + refresh)
                    for (int k = -1; k <= 1; k += 2) WireOf(p0 + new float3(sa.x, 0, sa.y) * (0.2f * k), p1 + new float3(sb.x, 0, sb.y) * (0.2f * k), sag, radius);
                else WireOf(p0, p1, sag, big && !earth ? radius * 1.6f : radius);
            }
        }
    }

    // Street poles carry five wires; where they meet a bigger support the wires come down one side of it.
    static float2 HangOn(in Support s, bool small, int w) =>
        !small || s.kind == Pylons.Pole ? Pylons.Hang(s.kind, w, s.tall) : new float2((w - 1) * 0.6f, math.min(s.tall * 0.5f, 13f) - (w >= 3 ? (w - 2) * 2.5f : 0f));

    void StreetPole(in CityItem item, bool solid, float dist)
    {
        if (solid) Add(StructureMeshes.Shape.StreetPole, item);
        if (solid && math.hash(new int2((int)math.round(item.pos.x), (int)math.round(item.pos.z))) % 6u == 0u) Add(StructureMeshes.Shape.Transformer, item);
        if (dist < 1900f) Add(StructureMeshes.Shape.PoleRods, item);
    }

    // Poles and wires along small roads, on the left side.
    void Poles(int i, in RoadSeg s, float2 dir, float len, float dist)
    {
        if (dist > 1300f || !Posts.HasPoles(s)) return;
        ref var d = ref Towns.Raw;
        float2 right = new float2(dir.y, -dir.x);
        int k0 = (int)math.ceil(s.along / Posts.PoleGap);
        for (int k = k0; k * Posts.PoleGap < s.along + len; k++)
        {
            if (PoleBlocked(s, k)) continue;
            float t = (k * Posts.PoleGap - s.along) / len;
            float3 p = Local(Posts.PoleSpot(s, right, t), math.lerp(s.levelA, s.levelB, t));
            StreetPole(new CityItem { pos = p, axis = dir, half = 1f, height = Posts.PoleTall, style = 8, seed = (uint)(s.Road * 37 + k) | 2u }, dist < ThinSolid + refresh, dist);
            // Wires to the next pole on the same road
            int j = i;
            for (int n = k + 1; n <= k + 2; n++)
            {
                float at = n * Posts.PoleGap;
                RoadSeg q = d.segs[j];
                float qLen = math.distance(q.a, q.b);
                for (int step = 0; step < 24 && at >= q.along + qLen; step++)
                {
                    if (++j >= d.segs.Length) return;
                    q = d.segs[j];
                    qLen = math.distance(q.a, q.b);
                    if (q.Road != s.Road || !Posts.HasPoles(q)) return;
                }
                if (at >= q.along + qLen || at < q.along) return;
                if (PoleBlocked(q, n)) continue;
                float2 qd = (q.b - q.a) / math.max(qLen, 0.01f), qr = new float2(qd.y, -qd.x);
                float u = (at - q.along) / qLen;
                float3 e = Local(Posts.PoleSpot(q, qr, u), math.lerp(q.levelA, q.levelB, u));
                for (int w = 0; w < 5; w++)
                {
                    float2 h = Pylons.Hang(Pylons.Pole, w, Posts.PoleTall);
                    if (w >= 3 || (s.Road & 1) == 0 || w == 1)      // some roads have only one wire on top
                        Wire(p + new float3(right.x * h.x, h.y, right.y * h.x), e + new float3(qr.x * h.x, h.y, qr.y * h.x), w >= 3 ? 0.022f : 0.014f, w == 4 ? 0.022f : 0.010f);
                }
                break;
            }
        }
    }

    static bool PoleBlocked(in RoadSeg s, int k)
    {
        int n = k - (int)math.ceil(s.along / Posts.PoleGap);
        return n > 3 || (s.info >> 20 + n & 1u) != 0;
    }

    // --- Real cities ---

    void House(in Building b)
    {
        if (b.style == 7 || b.style == 8) return;                                      // power lines are drawn from their own list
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

    void Road(int i, in RoadSeg s, ref int near)
    {
        float2 mid = (s.a + s.b) * 0.5f, v = s.b - s.a;
        float dist = (float)math.distance((double2)mid, here), len = math.length(v);
        int c = s.Class;
        if (len < 0.05f) return;
        if (dist < range) Lamps(s, c, v / len, len, dist);
        Poles(i, s, v / len, len, dist);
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
        if (!Posts.Lit(s)) return;
        float2 right = new float2(dir.y, -dir.x);
        float gap = Posts.LampGap(c), tall = Posts.LampTall(c);
        int level = (int)math.clamp(math.log2(math.max(dist - refresh, 1f) / 3500f), 0f, 3f);      // far away fewer, see Lamps.shader
        int k0 = (int)math.ceil(s.along / gap);
        for (int k = k0; k * gap < s.along + len; k++)
        {
            float t = (k * gap - s.along) / len;
            int rank = math.min(math.tzcnt(k), 3);
            if (rank < level || k - k0 > 3 || (s.info >> 16 + k - k0 & 1u) != 0) continue;         // the bit says: on another road
            float2 p = Posts.LampSpot(s, right, t);
            float ground = math.lerp(s.levelA, s.levelB, t);
            var lamp = new CityLamp { pos = Local(p - right * 2.6f, ground + tall + 0.35f), info = (uint)rank | (c <= 1 || (math.hash(new int2(s.Road, 7)) & 3u) == 0u ? 4u : 0u) | (uint)(tall * 10f) << 8 };
            lamps.Add(lamp);
            if (dist > LampPosts) continue;
            if (dist < 1100f) close.Add(lamp);
            var post = new CityItem { pos = Local(p, ground), axis = dir, half = 1f, height = tall, style = 8, seed = 1 };
            if (dist < ThinSolid + refresh) Add(StructureMeshes.Shape.Lamp, post);
            Add(StructureMeshes.Shape.LampRods, post);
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
                if ((lamps[i].info & 8u) != 0) continue;                       // red lights are too high to light the ground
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
