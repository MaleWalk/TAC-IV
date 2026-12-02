using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

// The real Taiwan, true size. Heights: Copernicus DEM. Trees and built-up land: ESA WorldCover. Roads, rivers, houses: OpenStreetMap.
// Files are in StreamingAssets/Taiwan, made by the Python tools in Tools/Taiwan.
public static class TaiwanMap
{
    public struct Place { public string kind, name, english; public float2 pos; public int people; }

    public struct Data
    {
        public UnsafeList<ushort> height;      // tiles of 256 x 256 samples, 32 m apart, in 0.1 m
        public UnsafeList<int> tile;           // 64 x 64, -1 = deep sea
        public UnsafeList<ushort> low;         // average of each tile
        public UnsafeList<byte> tree, urban;   // 4096 x 4096, 128 m
        public int ready;
    }
    class Key { }
    static readonly SharedStatic<Data> shared = SharedStatic<Data>.GetOrCreate<Key>();
    public static ref Data Raw => ref shared.Data;

    public const float Cell = 32f;
    const int N = 16384, Tiles = 64, Size = 256, Land = 4096;

    public static List<Place> Places;
    public struct Sign { public float2 pos; public float level; public float2 dir; public float half; public int text; }
    public static Sign[] Signs;
    public static int SignCellsX, SignCellsY;
    static byte[] signPixels;
    static int signW, signH, signLayers;

    static string Folder => Path.Combine(Application.streamingAssetsPath, "Taiwan");
    public static bool Exists => File.Exists(Path.Combine(Folder, "heights.bin"));

    // --- Questions ---

    static float At(int x, int z, in Data d)
    {
        x = math.clamp(x, 0, N - 1); z = math.clamp(z, 0, N - 1);
        int k = (z >> 8) * Tiles + (x >> 8), t = d.tile[k];
        return (t < 0 ? d.low[k] : d.height[t * Size * Size + (z & 255) * Size + (x & 255)]) * 0.1f;
    }

    public static float Height(double x, double z, float spacing)
    {
        ref Data d = ref shared.Data;
        if (d.ready == 0) return 0f;
        double gx = x / Cell, gz = z / Cell;
        int ix = (int)math.floor(gx), iz = (int)math.floor(gz);
        float fx = (float)(gx - ix), fz = (float)(gz - iz);
        if (spacing >= 24f)
            return math.lerp(math.lerp(At(ix, iz, d), At(ix + 1, iz, d), fx), math.lerp(At(ix, iz + 1, d), At(ix + 1, iz + 1, d), fx), fz);
        float4 wx = Spline(fx), wz = Spline(fz);
        float h = 0f;
        for (int j = 0; j < 4; j++)
            h += wz[j] * math.dot(wx, new float4(At(ix - 1, iz + j - 1, d), At(ix, iz + j - 1, d), At(ix + 1, iz + j - 1, d), At(ix + 2, iz + j - 1, d)));
        return h;
    }

    static float4 Spline(float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return new float4(-0.5f * t + t2 - 0.5f * t3, 1f - 2.5f * t2 + 1.5f * t3, 0.5f * t + 2f * t2 - 1.5f * t3, 0.5f * (t3 - t2));
    }

    // Rise per metre, roughly.
    public static float Slope(double x, double z)
    {
        float dx = Height(x + 24, z, 32f) - Height(x - 24, z, 32f), dz = Height(x, z + 24, 32f) - Height(x, z - 24, 32f);
        return math.sqrt(dx * dx + dz * dz) / 48f;
    }

    static float Share(in UnsafeList<byte> a, double x, double z)
    {
        double gx = x / 128.0 - 0.5, gz = z / 128.0 - 0.5;
        int ix = (int)math.floor(gx), iz = (int)math.floor(gz);
        float fx = (float)(gx - ix), fz = (float)(gz - iz);
        int x0 = math.clamp(ix, 0, Land - 1), x1 = math.clamp(ix + 1, 0, Land - 1), z0 = math.clamp(iz, 0, Land - 1) * Land, z1 = math.clamp(iz + 1, 0, Land - 1) * Land;
        return math.lerp(math.lerp(a[z0 + x0], a[z0 + x1], fx), math.lerp(a[z1 + x0], a[z1 + x1], fx), fz) / 255f;
    }

    // Share of the land that is built up, 0..1.
    public static float Urban(double x, double z) => shared.Data.ready == 0 ? 0f : Share(shared.Data.urban, x, z);

    // Warm and wet everywhere, a bit cooler in the north. The satellites say where the forest is.
    public static float3 Climate(double x, double z)
    {
        const float wet = 0.74f;
        float tree = shared.Data.ready == 0 ? 0f : Share(shared.Data.tree, x, z);
        float t = 0.80f - 0.05f * math.saturate((float)(z / TerrainGen.MapSize));
        return new float3(t, wet, (tree - 0.42f) * 0.55f - (wet - 0.45f) * 1.3f);
    }

    // --- Loading ---

    static byte[] Read(string name)
    {
        using var f = File.OpenRead(Path.Combine(Folder, name));
        var head = new byte[8];
        f.Read(head, 0, 8);
        var data = new byte[System.BitConverter.ToInt64(head, 0)];
        using var z = new DeflateStream(f, CompressionMode.Decompress);
        int at = 0, n;
        while (at < data.Length && (n = z.Read(data, at, data.Length - at)) > 0) at += n;
        if (at < data.Length) throw new InvalidDataException($"{name} is cut off");
        return data;
    }

    static UnsafeList<T> New<T>(int n) where T : unmanaged
    {
        var l = new UnsafeList<T>(math.max(n, 1), Allocator.Persistent);
        l.Resize(n, NativeArrayOptions.UninitializedMemory);
        return l;
    }

    [BurstCompile(CompileSynchronously = true)]
    struct HeightJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<byte> raw;
        public int from, count;
        public UnsafeList<ushort> height;

        public void Execute(int t)
        {
            int first = t * Size * Size, row = 0;
            for (int z = 0; z < Size; z++)
            {
                int v = row;
                for (int x = 0; x < Size; x++)
                {
                    int i = first + z * Size + x;
                    int u = raw[from + i] | raw[from + count + i] << 8;
                    v = (v + ((u >> 1) ^ -(u & 1))) & 0xFFFF;
                    if (x == 0) row = v;
                    height[i] = (ushort)v;
                }
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    struct LandJob : IJob
    {
        [ReadOnly] public NativeArray<byte> raw;
        public UnsafeList<byte> tree, urban;
        public void Execute()
        {
            for (int i = 0; i < Land * Land; i++) { tree[i] = raw[i]; urban[i] = raw[Land * Land + i]; }
        }
    }

    public static IEnumerator Load()
    {
        Clear();
        WorldLoader.Say(0.03f, "Reading the shape of Taiwan");
        yield return null;
        byte[] h = null, l = null;
        yield return WorldLoader.Thread(() => { h = Read("heights.bin"); l = Read("land.bin"); });
        int tiles = System.BitConverter.ToInt32(h, 0);
        MakeRoom(h, tiles);
        using (var raw = new NativeArray<byte>(h, Allocator.Persistent))
        using (var land = new NativeArray<byte>(l, Allocator.Persistent))
        {
            var j = new HeightJob { raw = raw, from = 4 + Tiles * Tiles * 6, count = tiles * Size * Size, height = Raw.height }.Schedule(tiles, 8);
            j = new LandJob { raw = land, tree = Raw.tree, urban = Raw.urban }.Schedule(j);
            yield return WorldLoader.Wait(j);
        }
        ReadPlaces();
    }

    static void MakeRoom(byte[] h, int tiles)
    {
        ref Data d = ref shared.Data;
        d.height = New<ushort>(tiles * Size * Size); d.tile = New<int>(Tiles * Tiles); d.low = New<ushort>(Tiles * Tiles);
        d.tree = New<byte>(Land * Land); d.urban = New<byte>(Land * Land);
        for (int i = 0; i < Tiles * Tiles; i++)
        {
            d.tile[i] = System.BitConverter.ToInt32(h, 4 + i * 4);
            d.low[i] = System.BitConverter.ToUInt16(h, 4 + Tiles * Tiles * 4 + i * 2);
        }
        d.ready = 1;
    }

    public static void ReadPlaces()
    {
        Places = new List<Place>();
        var c = System.Globalization.CultureInfo.InvariantCulture;
        foreach (var line in File.ReadAllLines(Path.Combine(Folder, "places.txt")))
        {
            var p = line.Split('\t');
            if (p.Length < 6) continue;
            Places.Add(new Place { kind = p[0], pos = new float2(float.Parse(p[1], c), float.Parse(p[2], c)), name = p[3], english = p[4], people = int.Parse(p[5], c) });
        }
    }

    public static void Clear()
    {
        ref Data d = ref shared.Data;
        if (d.ready != 0) { d.height.Dispose(); d.tile.Dispose(); d.low.Dispose(); d.tree.Dispose(); d.urban.Dispose(); }
        d = default;
        Places = null; Signs = null; signPixels = null;
    }

    // --- Roads and houses ---

    // How far each kind of road shapes the ground beside it.
    static float ReachOf(int c) => c <= 1 ? 45f : c <= 3 ? 40f : c <= 5 ? 32f : c == 6 ? 24f : c == 7 ? 18f : 13f;

    [BurstCompile(CompileSynchronously = true)]
    struct RoadJob : IJob
    {
        [ReadOnly] public NativeArray<byte> raw;
        public UnsafeList<RoadSeg> segs;

        int Int(int at) => raw[at] | raw[at + 1] << 8 | raw[at + 2] << 16 | raw[at + 3] << 24;

        public void Execute()
        {
            int ways = Int(0), n = Int(4);
            int cnt = 8, info = cnt + ways * 4, half = info + ways * 4, x0 = half + ways * 4, z0 = x0 + ways * 4, l0 = z0 + ways * 4;
            int dx = l0 + ways * 4, dz = dx + n * 2, dl = dz + n * 2, bits = dl + n * 2, k = 0;
            for (int w = 0; w < ways; w++)
            {
                int c = Int(cnt + w * 4);
                uint f = (uint)Int(info + w * 4);
                int cls = (int)(f & 15u);
                bool bridge = (f >> 9 & 1u) != 0, tunnel = (f >> 10 & 1u) != 0;
                float hw = Int(half + w * 4) * 0.01f, along = 0f;
                int x = Int(x0 + w * 4), z = Int(z0 + w * 4), l = Int(l0 + w * 4);
                for (int i = 0; i < c; i++, k++)
                {
                    var a = new float2(x * 0.1f, z * 0.1f);
                    float la = l * 0.02f;
                    x += Delta(dx, n, k); z += Delta(dz, n, k); l += Delta(dl, n, k);
                    byte b = raw[bits + k];
                    var s = new RoadSeg
                    {
                        a = a, b = new float2(x * 0.1f, z * 0.1f), levelA = la, levelB = l * 0.02f, half = hw, along = along,
                        info = f & 0x7FFu | (uint)(b & 15) << 11 | RoadSeg.Real,
                        kind = (cls <= 6 ? RoadSeg.Main : RoadSeg.Street) | (bridge ? RoadSeg.Bridge : 0) | w << 3,
                        reach = (b & 4) != 0 || tunnel ? 0f : ReachOf(cls)
                    };
                    along += math.distance(s.a, s.b);
                    segs[k] = s;
                }
            }
        }

        int Delta(int from, int n, int k)
        {
            int u = raw[from + k] | raw[from + n + k] << 8;
            return (u >> 1) ^ -(u & 1);
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    struct HouseJob : IJob
    {
        [ReadOnly] public NativeArray<byte> raw;
        public UnsafeList<Building> list;

        int U(int field, int n, int k)
        {
            int at = 4 + 2048 * 2048 * 2 + field * n * 2 + k;
            return raw[at] | raw[at + n] << 8;
        }

        public void Execute()
        {
            int n = raw[0] | raw[1] << 8 | raw[2] << 16 | raw[3] << 24, at = 4 + 2048 * 2048 * 2, k = 0;
            for (int c = 0; c < 2048 * 2048; c++)
            {
                int m = raw[4 + c * 2] | raw[5 + c * 2] << 8;
                for (int i = 0; i < m; i++, k++)
                {
                    float a = raw[at + 12 * n + k] / 255f * math.PI;
                    int style = raw[at + 13 * n + k];
                    var half = new float2(U(2, n, k), U(3, n, k)) * 0.05f;
                    list[k] = new Building
                    {
                        pos = new float2((c % 2048) * 256f + U(0, n, k) / 256f, (c / 2048) * 256f + U(1, n, k) / 256f), half = half,
                        axis = new float2(math.sin(a), math.cos(a)), ground = U(4, n, k) * 0.1f, height = U(5, n, k) * 0.1f,
                        roof = style == 0 ? math.min(half.x, half.y) * 0.8f : style == 4 ? math.min(half.x * 0.22f, 3f) : 0f,
                        style = style, seed = math.hash(new int2(k, 91))
                    };
                }
            }
        }
    }

    // Sorts things into squares. Two passes: count, then fill.
    [BurstCompile(CompileSynchronously = true)]
    struct IndexJob : IJob
    {
        public int grid;
        public bool houses;
        public UnsafeList<RoadSeg> segs;
        public UnsafeList<Building> list;
        public UnsafeList<int> start;
        public NativeReference<UnsafeList<int>> output;

        void Box(int i, out int2 lo, out int2 hi, out RoadSeg s, out float pad)
        {
            float square = TerrainGen.MapSize / grid;
            float2 a, b;
            s = default; pad = 0f;
            if (houses)
            {
                Building q = list[i];
                float2 ax = math.abs(q.axis), r = new float2(ax.y * q.half.x + ax.x * q.half.y, ax.x * q.half.x + ax.y * q.half.y) + 4f;
                a = q.pos - r; b = q.pos + r;
            }
            else
            {
                s = segs[i];
                pad = s.half + math.max(s.reach, 8f);
                a = math.min(s.a, s.b) - pad; b = math.max(s.a, s.b) + pad;
            }
            lo = math.max((int2)math.floor(a / square), 0); hi = math.min((int2)math.floor(b / square), grid - 1);
        }

        bool Touches(in RoadSeg s, float pad, int x, int z)
        {
            if (houses) return true;
            float square = TerrainGen.MapSize / grid;
            float2 m = (new float2(x, z) + 0.5f) * square, v = s.b - s.a;
            float t = math.saturate(math.dot(m - s.a, v) / math.max(math.dot(v, v), 1e-3f)), r = pad + square * 0.7072f;
            return math.distancesq(m, s.a + v * t) <= r * r;
        }

        public void Execute()
        {
            int n = houses ? list.Length : segs.Length;
            for (int i = 0; i <= grid * grid; i++) start[i] = 0;
            for (int i = 0; i < n; i++)
            {
                Box(i, out int2 lo, out int2 hi, out RoadSeg s, out float pad);
                for (int z = lo.y; z <= hi.y; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                        if (Touches(s, pad, x, z)) start[z * grid + x] = start[z * grid + x] + 1;
            }
            int sum = 0;
            for (int i = 0; i <= grid * grid; i++) { int c = start[i]; start[i] = sum; sum += c; }
            var o = new UnsafeList<int>(math.max(sum, 1), Allocator.Persistent);
            o.Resize(math.max(sum, 1));
            for (int i = 0; i < n; i++)
            {
                Box(i, out int2 lo, out int2 hi, out RoadSeg s, out float pad);
                for (int z = lo.y; z <= hi.y; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                        if (Touches(s, pad, x, z)) { int k = z * grid + x; o[start[k]] = i; start[k] = start[k] + 1; }
            }
            for (int i = grid * grid; i > 0; i--) start[i] = start[i - 1];
            start[0] = 0;
            output.Value = o;
        }
    }

    // Room inside each tunnel: lower where a road crosses just above it. Kept in reach.
    [BurstCompile(CompileSynchronously = true)]
    struct RoofJob : IJobParallelFor
    {
        public UnsafeList<RoadSeg> segs;
        [ReadOnly] public NativeArray<int> none;
        public UnsafeList<int> start, list;

        public void Execute(int i)
        {
            RoadSeg s = segs[i];
            if (!s.IsTunnel) return;
            float roof = Towns.TunnelHeight, square = TerrainGen.MapSize / SegGrid;
            for (int k = 0; k < 9; k++)
            {
                float t = k / 8f, level = math.lerp(s.levelA, s.levelB, t);
                float2 p = math.lerp(s.a, s.b, t);
                int2 g = math.clamp((int2)math.floor(p / square), 0, SegGrid - 1);
                for (int q = start[g.y * SegGrid + g.x]; q < start[g.y * SegGrid + g.x + 1]; q++)
                {
                    RoadSeg o = segs[list[q]];
                    if (o.IsTunnel || o.IsBridge) continue;
                    float2 ap = p - o.a, v = o.b - o.a;
                    float u = math.saturate(math.dot(ap, v) / math.max(math.dot(v, v), 1e-3f)), up = math.lerp(o.levelA, o.levelB, u) - level;
                    if (up > 1.5f && up < 7f && math.length(ap - v * u) < o.half + s.half + 2f) roof = math.min(roof, up - 0.35f);
                }
            }
            s.reach = math.max(roof, 2.4f);
            segs[i] = s;
        }
    }

    public const int SegGrid = 4096;

    public static IEnumerator BuildTowns()
    {
        WorldLoader.Say(0.28f, "Reading every road in Taiwan");
        yield return null;
        byte[] r = null, b = null;
        yield return WorldLoader.Thread(() => r = Read("roads.bin"));
        var segs = New<RoadSeg>(System.BitConverter.ToInt32(r, 4));
        using (var raw = new NativeArray<byte>(r, Allocator.Persistent)) yield return WorldLoader.Wait(new RoadJob { raw = raw, segs = segs }.Schedule());
        r = null;
        var start = New<int>(SegGrid * SegGrid + 1);
        using (var o = new NativeReference<UnsafeList<int>>(Allocator.Persistent))
        {
            WorldLoader.Say(0.36f, "Sorting roads");
            yield return WorldLoader.Wait(new IndexJob { grid = SegGrid, segs = segs, start = start, output = o }.Schedule());
            using (var none = new NativeArray<int>(1, Allocator.Persistent)) yield return WorldLoader.Wait(new RoofJob { segs = segs, start = start, list = o.Value, none = none }.Schedule(segs.Length, 4096));
            RoadsDone(segs, start, o.Value);
        }

        WorldLoader.Say(0.52f, "Building cities");
        yield return null;
        yield return WorldLoader.Thread(() => b = Read("buildings.bin"));
        var houses = New<Building>(System.BitConverter.ToInt32(b, 0));
        using (var raw = new NativeArray<byte>(b, Allocator.Persistent)) yield return WorldLoader.Wait(new HouseJob { raw = raw, list = houses }.Schedule());
        b = null;
        var first = New<int>(SegGrid * SegGrid + 1);
        using (var o = new NativeReference<UnsafeList<int>>(Allocator.Persistent))
        {
            WorldLoader.Say(0.62f, null);
            yield return WorldLoader.Wait(new IndexJob { grid = SegGrid, houses = true, list = houses, start = first, output = o }.Schedule());
            HousesDone(houses, first, o.Value);
        }

        WorldLoader.Say(0.72f, "Putting up road signs");
        yield return null;
        yield return WorldLoader.Thread(() => ReadSigns(Read("signs.bin")));
    }

    static void RoadsDone(UnsafeList<RoadSeg> segs, UnsafeList<int> start, UnsafeList<int> list)
    {
        ref Towns.Data d = ref Towns.Raw;
        d.towns = New<Town>(0);
        d.townStart = New<int>(Towns.TownGrid * Towns.TownGrid + 1);
        for (int i = 0; i < d.townStart.Length; i++) d.townStart[i] = 0;
        d.townList = New<int>(1);
        d.segs = segs; d.segStart = start; d.segList = list; d.grid = SegGrid; d.real = 1;
        d.ready = 2;
    }

    static void HousesDone(UnsafeList<Building> houses, UnsafeList<int> start, UnsafeList<int> list)
    {
        ref Towns.Data d = ref Towns.Raw;
        d.buildings = houses; d.buildStart = start; d.buildList = list;
        d.ready = 3;
    }

    static void ReadSigns(byte[] s)
    {
        int I(int k) => System.BitConverter.ToInt32(s, k * 4);
        int n = I(0);
        signW = I(1) * I(3); signH = I(2) * I(4); SignCellsX = I(3); SignCellsY = I(4); signLayers = I(5);
        var list = new Sign[n];
        for (int i = 0; i < n; i++)
        {
            float F(int k) => System.BitConverter.ToSingle(s, 24 + (i * 7 + k) * 4);
            list[i] = new Sign { pos = new float2(F(0), F(1)), level = F(2) + 400f, dir = new float2(F(3), F(4)), half = F(5), text = (int)F(6) };
        }
        signPixels = new byte[signW * signH * signLayers];
        // Pictures are stored top row first; Unity wants the bottom row first
        int at = 24 + n * 28;
        for (int l = 0; l < signLayers; l++)
            for (int y = 0; y < signH; y++)
                System.Buffer.BlockCopy(s, at + (l * signH + y) * signW, signPixels, (l * signH + signH - 1 - y) * signW, signW);
        Signs = list;
    }

    // Writing for the road signs.
    public static Texture2DArray SignTexture()
    {
        if (signPixels == null) return null;
        var t = new Texture2DArray(signW, signH, signLayers, TextureFormat.R8, true, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
        var layer = new byte[signW * signH];
        for (int l = 0; l < signLayers; l++)
        {
            System.Buffer.BlockCopy(signPixels, l * layer.Length, layer, 0, layer.Length);
            t.SetPixelData(layer, 0, l);
        }
        t.Apply(true, true);
        signPixels = null;
        return t;
    }

    // --- Rivers: chains of points, upstream first ---
    public static IEnumerator ReadRivers(System.Action<int[], float4[]> done)
    {
        byte[] r = null;
        yield return WorldLoader.Thread(() => r = Read("rivers.bin"));
        int n = System.BitConverter.ToInt32(r, 0), total = System.BitConverter.ToInt32(r, 4);
        var counts = new int[n];
        var flat = new float[total * 4];
        System.Buffer.BlockCopy(r, 8, counts, 0, n * 4);
        System.Buffer.BlockCopy(r, 8 + n * 4, flat, 0, total * 16);
        var pts = new float4[total];
        for (int i = 0; i < total; i++) pts[i] = new float4(flat[i * 4], flat[i * 4 + 1], flat[i * 4 + 2], flat[i * 4 + 3]);
        done(counts, pts);
    }
}
