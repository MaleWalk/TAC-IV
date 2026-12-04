using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using System.Threading;
using Unity.Mathematics;
using UnityEngine;

// Pictures of the world for the big map. Level 0 is the whole world in one picture; each level splits every picture into four.
// Pictures are drawn on quiet threads of their own, only when they are needed. Unity's jobs are not used, because the game
// sometimes stops to help with those, and you would feel it while driving.
public class MapTiles
{
    public const int Pixels = 512, Deepest = 10;             // level 10: 1 m per pixel
    const int AtOnce = 3, Most = 60;

    class Tile
    {
        public Texture2D picture;
        public DrawWork work;
        public Thread thread;
        public volatile bool done;
        public bool busy;
        public int used;
    }
    readonly Dictionary<int3, Tile> tiles = new Dictionary<int3, Tile>();
    readonly List<int3> wanted = new List<int3>(), old = new List<int3>();
    UnsafeList<int> mainRoads;                               // the bigger roads, so small-scale pictures skip the rest
    int working;

    // Pictures still missing from the last drawing
    public int Waiting => working + wanted.Count;

    public static double Size(int level) => TerrainGen.MapSize / (double)(1 << level);

    public MapTiles()
    {
        draw = BurstCompiler.CompileFunctionPointer<Drawer>(MapDrawer.Draw).Invoke;
        pick = BurstCompiler.CompileFunctionPointer<Picker>(MapDrawer.PickRoads).Invoke;
        mainRoads = new UnsafeList<int>(1 << 16, Allocator.Persistent);
        picker = new Thread(Pick) { IsBackground = true };
        picker.Start();
    }

    readonly Drawer draw;
    readonly Picker pick;
    readonly Thread picker;

    unsafe void Pick() { fixed (UnsafeList<int>* p = &mainRoads) pick((System.IntPtr)p); }
    unsafe void Draw(Tile t) { picker.Join(); t.work.mainRoads = mainRoads; fixed (DrawWork* p = &t.work) draw((System.IntPtr)p); t.done = true; }

    public void Dispose()
    {
        foreach (var t in tiles.Values)
        {
            if (t.busy) { t.thread.Join(); t.work.px.Dispose(); }
            if (t.picture) Object.Destroy(t.picture);
        }
        tiles.Clear();
        picker.Join();
        if (mainRoads.IsCreated) mainRoads.Dispose();
    }

    // The picture, or null if it is not ready. Then it is asked for.
    public Texture2D Get(int3 id, bool ask)
    {
        if (tiles.TryGetValue(id, out var t))
        {
            t.used = Time.frameCount;
            return t.busy ? null : t.picture;
        }
        if (ask && !wanted.Contains(id)) wanted.Add(id);
        return null;
    }

    // Call once per frame, before drawing. The pictures closest to centre are made first.
    public void Tick(double2 centre)
    {
        int finished = 0;
        foreach (var t in tiles.Values)
        {
            if (!t.busy || !t.done) continue;
            if (++finished > 2) break;                       // sending pictures to the graphics card takes time too
            t.thread.Join();
            t.picture = new Texture2D(Pixels, Pixels, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            unsafe { t.picture.LoadRawTextureData((System.IntPtr)t.work.px.Ptr, Pixels * Pixels * 4); }
            t.picture.Apply(false, true);
            t.work.px.Dispose();
            t.busy = false;
            working--;
        }
        wanted.Sort((a, b) => Away(a, centre).CompareTo(Away(b, centre)));
        for (int i = 0; i < wanted.Count && working < AtOnce; i++)
        {
            int3 id = wanted[i];
            var t = new Tile { busy = true, used = Time.frameCount };
            t.work.settings = CDLODTerrain.Instance.settings;
            t.work.corner = new double2(id.y, id.z) * Size(id.x);
            t.work.mpp = (float)(Size(id.x) / Pixels);
            t.work.px = new UnsafeList<Color32>(Pixels * Pixels, Allocator.Persistent);
            t.work.px.Resize(Pixels * Pixels);
            t.thread = new Thread(() => Draw(t)) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal };
            t.thread.Start();
            tiles[id] = t;
            working++;
        }
        wanted.Clear();                                      // asked for again if still needed
        Trim(Most);
    }

    // Forgets the pictures not seen for longest. The whole-world picture stays.
    public void Trim(int keep)
    {
        if (tiles.Count <= keep) return;
        old.Clear();
        foreach (var t in tiles) if (!t.Value.busy && t.Key.x > 0 && t.Value.used < Time.frameCount - 2) old.Add(t.Key);
        old.Sort((a, b) => tiles[a].used.CompareTo(tiles[b].used));
        for (int i = 0; i < old.Count && tiles.Count > keep; i++) { Object.Destroy(tiles[old[i]].picture); tiles.Remove(old[i]); }
    }

    static double Away(int3 id, double2 p) => id.x == 0 ? -1 : math.distancesq((new double2(id.y, id.z) + 0.5) * Size(id.x), p);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void Drawer(System.IntPtr work);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void Picker(System.IntPtr list);

    [BurstCompile]
    static unsafe class MapDrawer
    {
        [BurstCompile(CompileSynchronously = true), AOT.MonoPInvokeCallback(typeof(Drawer))]
        public static void Draw(System.IntPtr work) => ((DrawWork*)work)->Execute();

        [BurstCompile(CompileSynchronously = true), AOT.MonoPInvokeCallback(typeof(Picker))]
        public static void PickRoads(System.IntPtr list)
        {
            ref Towns.Data d = ref Towns.Raw;
            if (d.ready < 2) return;
            for (int i = 0; i < d.segs.Length; i++)
                if (d.segs[i].Kind != RoadSeg.Clearing && DrawWork.ClassOf(d.segs[i]) <= 6) ((UnsafeList<int>*)list)->Add(i);
        }
    }

    struct DrawWork
    {
        public static int ClassOf(in RoadSeg s) => s.IsReal ? s.Class : s.Kind == RoadSeg.Main ? 4 : 8;

        public TerrainGenSettings settings;
        public double2 corner;
        public float mpp;                                    // metres per pixel
        public UnsafeList<int> mainRoads;
        public UnsafeList<Color32> px;

        public void Execute()
        {
            Land();
            var cover = Room<byte>(Pixels * Pixels);
            Water(cover);
            Roads(cover);
            cover.Dispose();
        }

        static UnsafeList<T> Room<T>(int n) where T : unmanaged
        {
            var l = new UnsafeList<T>(n, Allocator.Persistent);
            l.Resize(n, NativeArrayOptions.ClearMemory);
            return l;
        }

        // --- Land, with hill shadows ---

        float Ground(double x, double z)
        {
            if (settings.map != 1) return TerrainGen.BaseHeight(x, z, settings, math.max(mpp, 16f));
            if (mpp < 24f) return TaiwanMap.Height(x, z, 10f);
            int n = mpp >= 512f ? 4 : mpp >= 128f ? 3 : mpp >= 64f ? 2 : 1;
            float sum = 0f;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++) sum += TaiwanMap.Height(x + ((i + 0.5f) / n - 0.5f) * mpp, z + ((j + 0.5f) / n - 0.5f) * mpp, 32f);
            return sum / (n * n);
        }

        void Land()
        {
            int step = settings.map == 1 ? 1 : 2, dim = Pixels / step + 3;
            var h = Room<float>(dim * dim);
            for (int z = 0; z < dim; z++)
                for (int x = 0; x < dim; x++)
                    h[z * dim + x] = Ground(corner.x + ((x - 1) * step + 0.5) * mpp, corner.y + ((z - 1) * step + 0.5) * mpp);

            const int Coarse = 34;
            var climate = Room<float3>(Coarse * Coarse);
            if (settings.map != 1)
                for (int i = 0; i < climate.Length; i++)
                    climate[i] = TerrainGen.Climate(corner.x + (i % Coarse) * 16.0 * mpp, corner.y + (i / Coarse) * 16.0 * mpp, settings);

            float steep = 1.4f * math.max(1f, math.sqrt(mpp / 24f)), wide = 1f / (2f * step * mpp);
            float3 sun = math.normalize(new float3(-0.55f, 1f, 0.55f));          // from the north-west
            for (int z = 0; z < Pixels; z++)
                for (int x = 0; x < Pixels; x++)
                {
                    float gx = x / (float)step + 1f, gz = z / (float)step + 1f;
                    int ix = (int)gx, iz = (int)gz, k = iz * dim + ix;
                    float fx = gx - ix, fz = gz - iz;
                    float y = math.lerp(math.lerp(h[k], h[k + 1], fx), math.lerp(h[k + dim], h[k + dim + 1], fx), fz), up = y - settings.seaLevel;
                    float3 c;
                    if (up <= 0f) c = math.lerp(new float3(0.48f, 0.68f, 0.80f), new float3(0.22f, 0.42f, 0.58f), math.saturate(-up / (settings.map == 1 ? 40f : 180f)));
                    else
                    {
                        double mx = corner.x + (x + 0.5) * mpp, mz = corner.y + (z + 0.5) * mpp;
                        float3 w;
                        float town = 0f;
                        if (settings.map == 1) { w = TaiwanMap.Climate(mx, mz, (float)mpp); town = TaiwanMap.Urban(mx, mz); }
                        else
                        {
                            float cx = x / 16f, cz = z / 16f;
                            int a = (int)cz * Coarse + (int)cx;
                            cx -= (int)cx; cz -= (int)cz;
                            w = math.lerp(math.lerp(climate[a], climate[a + 1], cx), math.lerp(climate[a + Coarse], climate[a + Coarse + 1], cx), cz);
                        }
                        float t = TerrainGen.Temperature(w.x, y, settings.seaLevel);
                        float forest = math.smoothstep(-0.05f, 0.16f, w.z + (w.y - 0.45f) * 1.3f);
                        float3 open = w.y < 0.3f ? (t > 0.56f ? new float3(0.90f, 0.82f, 0.60f) : new float3(0.78f, 0.76f, 0.56f)) : new float3(0.84f, 0.87f, 0.70f);
                        c = math.lerp(open, new float3(0.58f, 0.72f, 0.50f), forest);
                        c = math.lerp(c, new float3(0.72f, 0.70f, 0.64f), 1f - math.smoothstep(0.16f, 0.24f, t));
                        c = math.lerp(c, 0.97f, 1f - math.smoothstep(0.05f, 0.08f, t));
                        c = math.lerp(c, new float3(0.84f, 0.82f, 0.80f), math.saturate(town * 0.9f));
                        float3 n = math.normalize(new float3(-(h[k + 1] - h[k - 1]) * wide * steep, 1f, -(h[k + dim] - h[k - dim]) * wide * steep));
                        c *= math.clamp(math.dot(n, sun) / sun.y, 0.5f, 1.22f) * 0.8f + 0.2f;
                    }
                    px[z * Pixels + x] = Solid(c);
                }
            h.Dispose();
            climate.Dispose();
        }

        static Color32 Solid(float3 c)
        {
            c = math.saturate(c) * 255f + 0.5f;
            return new Color32((byte)c.x, (byte)c.y, (byte)c.z, 255);
        }

        // --- Lines ---

        float2 ToPixel(float2 p) => (float2)(((double2)p - corner) / mpp);

        static bool Outside(float2 a, float2 b, float r) =>
            math.any(math.max(a, b) < -r - 1f) || math.any(math.min(a, b) > Pixels + r + 1f);

        // Keeps the strongest cover of each pixel, so joints and double entries do not show.
        static void Line(UnsafeList<byte> cover, float2 a, float2 b, float ra, float rb, float strength)
        {
            float r = math.max(ra, rb);
            if (Outside(a, b, r)) return;
            int2 lo = math.clamp((int2)math.floor(math.min(a, b) - r - 1f), 0, Pixels - 1), hi = math.clamp((int2)math.ceil(math.max(a, b) + r + 1f), 0, Pixels - 1);
            float2 v = b - a;
            float len = math.max(math.dot(v, v), 1e-6f);
            for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    float2 p = new float2(x, z) + 0.5f - a;
                    float t = math.saturate(math.dot(p, v) / len), e = math.saturate(math.lerp(ra, rb, t) + 0.5f - math.length(p - v * t));
                    byte c = (byte)(e * strength * 255f);
                    int k = z * Pixels + x;
                    if (c > cover[k]) cover[k] = c;
                }
        }

        void Paint(UnsafeList<byte> cover, float3 c)
        {
            c *= 255f;
            for (int i = 0; i < cover.Length; i++)
            {
                if (cover[i] == 0) continue;
                float t = cover[i] / 255f;
                Color32 q = px[i];
                float3 m = math.lerp(new float3(q.r, q.g, q.b), c, t) + 0.5f;
                px[i] = new Color32((byte)m.x, (byte)m.y, (byte)m.z, 255);
                cover[i] = 0;
            }
        }

        void Water(UnsafeList<byte> cover)
        {
            ref RiverData d = ref Rivers.Raw;
            if (d.ready == 0) return;
            float thin = mpp > 600f ? 1e9f : mpp > 200f ? 14f : mpp > 100f ? 9f : mpp > 30f ? 4f : 0f;       // smallest river shown, half width in metres
            for (int i = 0; i < d.segs.Length; i++)
            {
                RiverSeg s = d.segs[i];
                if (math.max(s.halfA, s.halfB) < thin) continue;
                Line(cover, ToPixel(s.a), ToPixel(s.b), math.max(s.halfA / mpp, 0.6f), math.max(s.halfB / mpp, 0.6f), 1f);
            }
            Paint(cover, new float3(0.42f, 0.64f, 0.79f));
        }

        // Drawn from small to big: 0 lanes, 1 secondary, 2 primary, 3 expressways, 4 motorways
        static int Group(int c) => c <= 1 ? 4 : c <= 3 ? 3 : c == 4 ? 2 : c <= 6 ? 1 : 0;

        bool Shown(int c)
        {
            if (c == 0) return true;
            if (c == 2) return mpp <= 512f;
            if (c == 1 || c == 3 || c == 6) return mpp <= 32f;
            if (c == 4) return mpp <= 128f;
            if (c == 5) return mpp <= 64f;
            return mpp <= (c <= 8 ? 8f : 4f);
        }

        // Smallest half width on the picture, in pixels
        float Thinnest(int c)
        {
            float big = math.saturate((7f - math.log2(math.max(mpp, 1f))) / 5f);      // 0 far out .. 1 close
            if (c == 0) return 1.0f + big * 1.1f;
            if (c == 2) return 0.75f + big;
            if (c == 4) return 0.65f + big * 0.9f;
            if (c == 1 || c == 3) return 0.6f + big * 0.5f;
            if (c <= 6) return 0.5f + big * 0.7f;
            return c <= 8 ? 0.55f : 0.4f;
        }

        void Roads(UnsafeList<byte> cover)
        {
            ref Towns.Data d = ref Towns.Raw;
            if (d.ready < 2) return;

            var found = new UnsafeList<int>(4096, Allocator.Persistent);
            if (mpp >= 16f)
            {
                for (int i = 0; i < mainRoads.Length; i++)
                {
                    RoadSeg s = d.segs[mainRoads[i]];
                    if (Shown(ClassOf(s)) && !Outside(ToPixel(s.a), ToPixel(s.b), 8f)) found.Add(mainRoads[i]);
                }
            }
            else
            {
                int grid = Cells(ref d, out int2 lo, out int2 hi);
                for (int z = lo.y; z <= hi.y; z++)
                    for (int x = lo.x; x <= hi.x; x++)
                        for (int k = d.segStart[z * grid + x]; k < d.segStart[z * grid + x + 1]; k++)
                        {
                            RoadSeg s = d.segs[d.segList[k]];
                            if (s.Kind != RoadSeg.Clearing && Shown(ClassOf(s))) found.Add(d.segList[k]);
                        }
            }

            if (mpp <= 4f && d.ready >= 3) Houses(cover, ref d);

            for (int g = 0; g < 5; g++)
                for (int pass = 0; pass < 2; pass++)
                {
                    bool any = false;
                    // A dark edge first, then the road itself
                    float edge = pass == 0 ? (g == 0 ? 0.5f : mpp > 100f ? 0.6f : 0.9f) : 0f;
                    for (int i = 0; i < found.Length; i++)
                    {
                        RoadSeg s = d.segs[found[i]];
                        int c = ClassOf(s);
                        if (Group(c) != g) continue;
                        float r = math.max(s.half / mpp, Thinnest(c)) + edge;
                        Line(cover, ToPixel(s.a), ToPixel(s.b), r, r, s.IsTunnel ? 0.35f : 1f);
                        any = true;
                    }
                    if (!any) continue;
                    float3 fill = g == 4 ? new float3(0.95f, 0.50f, 0.18f) : g == 3 ? new float3(0.97f, 0.68f, 0.28f) : g == 2 ? new float3(0.99f, 0.86f, 0.45f) : g == 1 ? new float3(1f, 0.96f, 0.74f) : new float3(1f, 1f, 1f);
                    float3 dark = g == 4 ? new float3(0.55f, 0.22f, 0.05f) : g == 3 ? new float3(0.62f, 0.36f, 0.08f) : g == 2 ? new float3(0.60f, 0.48f, 0.18f) : new float3(0.60f, 0.57f, 0.50f);
                    Paint(cover, pass == 0 ? dark : fill);
                }
            found.Dispose();
        }

        // Grid squares this picture covers
        int Cells(ref Towns.Data d, out int2 lo, out int2 hi)
        {
            int n = d.grid == 0 ? Towns.WorldSegGrid : d.grid;
            double square = TerrainGen.MapSize / (double)n, pad = 30.0;
            lo = math.clamp((int2)math.floor((corner - pad) / square), 0, n - 1);
            hi = math.clamp((int2)math.floor((corner + Pixels * (double)mpp + pad) / square), 0, n - 1);
            return n;
        }

        void Houses(UnsafeList<byte> cover, ref Towns.Data d)
        {
            int grid = Cells(ref d, out int2 lo, out int2 hi);
            for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                    for (int k = d.buildStart[z * grid + x]; k < d.buildStart[z * grid + x + 1]; k++)
                    {
                        Building b = d.buildings[d.buildList[k]];
                        if (b.style == (int)BuildingStyle.Pylon || b.style == (int)BuildingStyle.Pole) continue;
                        Box(cover, ToPixel(b.pos), b.half / mpp, b.axis);
                    }
            Paint(cover, new float3(0.66f, 0.60f, 0.55f));
        }

        static void Box(UnsafeList<byte> cover, float2 m, float2 half, float2 axis)
        {
            float2 ax = math.abs(axis), r = new float2(ax.y * half.x + ax.x * half.y, ax.x * half.x + ax.y * half.y);
            if (Outside(m - r, m + r, 0f)) return;
            int2 lo = math.clamp((int2)math.floor(m - r - 1f), 0, Pixels - 1), hi = math.clamp((int2)math.ceil(m + r + 1f), 0, Pixels - 1);
            for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    float2 o = new float2(x, z) + 0.5f - m, l = math.abs(new float2(o.x * axis.y - o.y * axis.x, math.dot(o, axis)));
                    float2 e = math.saturate(half + 0.4f - l);
                    byte c = (byte)(e.x * e.y * 255f);
                    int k = z * Pixels + x;
                    if (c > cover[k]) cover[k] = c;
                }
        }
    }
}
