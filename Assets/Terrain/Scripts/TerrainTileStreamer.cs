using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

// Makes height tiles on worker threads and keeps the useful ones in a GPU texture array.
// Data level 0 = 2 m per sample; each level doubles that. Level 10 is one tile for the whole map.
public class TerrainTileStreamer : IDisposable
{
    public const int TileQuads = 256, TileSamples = 257, DataLevels = 11;
    public const int PinnedFromLevel = 7;        // levels 7..10 (85 tiles) never leave memory
    const int BaseTileSize = 512;

    class Tile { public int table, slot, lastUsed; public bool pinned; }
    class Pending { public JobHandle handle; public NativeArray<float> data; public NativeArray<Color32> cover; }

    readonly TerrainGenSettings settings;
    readonly int maxJobs, maxUploads;
    readonly Texture2DArray atlas, coverAtlas;
    readonly Texture2D staging, coverStaging;
    readonly ComputeBuffer tableBuffer;
    readonly int[] tableStart = new int[DataLevels];
    readonly uint[] table;                       // one entry per possible tile: 0 = absent, else slot + 1

    readonly Dictionary<int, Tile> tiles = new Dictionary<int, Tile>();        // key = table index
    readonly Dictionary<int, Pending> pending = new Dictionary<int, Pending>();
    readonly List<(float dist, int k, int x, int z)> wanted = new List<(float, int, int, int)>();
    readonly List<int> finished = new List<int>();
    readonly Stack<int> freeSlots = new Stack<int>();

    public int TileCount => tiles.Count;
    public int Waiting => pending.Count + wanted.Count;
    public bool Busy => pending.Count > 0 || wanted.Count > 0;

    static int Dim(int k) => 1 << (DataLevels - 1 - k);
    int Index(int k, int x, int z) => tableStart[k] + z * Dim(k) + x;

    public TerrainTileStreamer(TerrainGenSettings settings, int slots, int maxJobs, int maxUploads)
    {
        this.settings = settings; this.maxJobs = maxJobs; this.maxUploads = maxUploads;
        int total = 0;
        for (int k = 0; k < DataLevels; k++) { tableStart[k] = total; total += Dim(k) * Dim(k); }
        table = new uint[total];
        tableBuffer = new ComputeBuffer(total, sizeof(uint));
        tableBuffer.SetData(table);

        atlas = new Texture2DArray(TileSamples, TileSamples, slots, TextureFormat.RFloat, false, true)
        { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        atlas.Apply(false, true);                // GPU only, frees the CPU copy
        staging = new Texture2D(TileSamples, TileSamples, TextureFormat.RFloat, false, true);
        coverAtlas = new Texture2DArray(TileJob.CoverSamples, TileJob.CoverSamples, slots, TextureFormat.RGBA32, false, true)
        { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        coverAtlas.Apply(false, true);
        coverStaging = new Texture2D(TileJob.CoverSamples, TileJob.CoverSamples, TextureFormat.RGBA32, false, true);
        for (int i = slots - 1; i >= 0; i--) freeSlots.Push(i);

        for (int k = PinnedFromLevel; k < DataLevels; k++)
            for (int z = 0; z < Dim(k); z++)
                for (int x = 0; x < Dim(k); x++) StartJob(k, x, z);
        JobHandle.ScheduleBatchedJobs();
    }

    // Waits for the tiles that always stay in memory. Must finish before the first Tick.
    public IEnumerator Finish()
    {
        bool all = false;
        while (!all)
        {
            all = true;
            foreach (var kv in pending) all &= kv.Value.handle.IsCompleted;
            if (!all) yield return null;
        }
        foreach (var kv in pending) { Upload(kv.Key, kv.Value, true); kv.Value.data.Dispose(); kv.Value.cover.Dispose(); }
        pending.Clear();
        Publish();          // so scripts that run before the terrain in the first frame (towns) already have it
    }

    void StartJob(int k, int x, int z)
    {
        double size = BaseTileSize << k;
        var data = new NativeArray<float>(TileSamples * TileSamples, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        var cover = new NativeArray<Color32>(TileJob.CoverSamples * TileJob.CoverSamples, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        var job = new TileJob
        {
            settings = settings, originX = x * size, originZ = z * size,
            spacing = size / TileQuads, samples = TileSamples, output = data, cover = cover
        };
        pending[Index(k, x, z)] = new Pending { handle = job.Schedule(), data = data, cover = cover };
    }

    // Wants every tile in a circle around the camera, so turning around never shows blurry ground.
    public void Tick(double camX, double camZ, float camHeight, float[] radiusForLevel)
    {
        int frame = Time.frameCount;
        wanted.Clear();
        for (int k = 0; k < PinnedFromLevel; k++)
        {
            float size = BaseTileSize << k, radius = radiusForLevel[k];
            if (camHeight > radius) continue;
            int last = Dim(k) - 1;
            int x0 = Mathf.Max(0, (int)Math.Floor((camX - radius) / size)), x1 = Mathf.Min(last, (int)Math.Floor((camX + radius) / size));
            int z0 = Mathf.Max(0, (int)Math.Floor((camZ - radius) / size)), z1 = Mathf.Min(last, (int)Math.Floor((camZ + radius) / size));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    int key = Index(k, x, z);
                    if (tiles.TryGetValue(key, out var t)) t.lastUsed = frame;
                    else if (!pending.ContainsKey(key))
                    {
                        float dx = (float)((x + 0.5) * size - camX), dz = (float)((z + 0.5) * size - camZ);
                        wanted.Add((dx * dx + dz * dz, k, x, z));
                    }
                }
        }

        finished.Clear();
        foreach (var kv in pending)
            if (finished.Count < maxUploads && kv.Value.handle.IsCompleted) finished.Add(kv.Key);
        foreach (int key in finished)
        {
            var done = pending[key];
            Upload(key, done, false);
            done.data.Dispose(); done.cover.Dispose();
            pending.Remove(key);
        }

        // Coarse tiles first because they cover the most ground. Then nearest first.
        wanted.Sort((a, b) => a.k != b.k ? b.k.CompareTo(a.k) : a.dist.CompareTo(b.dist));
        foreach (var w in wanted)
        {
            if (pending.Count >= maxJobs) break;
            StartJob(w.k, w.x, w.z);
        }
        JobHandle.ScheduleBatchedJobs();
        Publish();
    }

    void SetTable(int key, uint value)
    {
        table[key] = value;
        tableBuffer.SetData(table, key, key, 1);
    }

    void Upload(int key, Pending p, bool pinned)
    {
        p.handle.Complete();
        int slot = AcquireSlot();
        if (slot < 0) return;                    // every slot is in use; asked for again next frame
        staging.SetPixelData(p.data, 0);
        staging.Apply(false);
        Graphics.CopyTexture(staging, 0, 0, atlas, slot, 0);
        coverStaging.SetPixelData(p.cover, 0);
        coverStaging.Apply(false);
        Graphics.CopyTexture(coverStaging, 0, 0, coverAtlas, slot, 0);
        tiles[key] = new Tile { table = key, slot = slot, lastUsed = Time.frameCount, pinned = pinned };
        SetTable(key, (uint)(slot + 1));
    }

    // Free slot, or the one unused for longest.
    int AcquireSlot()
    {
        if (freeSlots.Count > 0) return freeSlots.Pop();
        Tile victim = null;
        foreach (var t in tiles.Values)
            if (!t.pinned && t.lastUsed < Time.frameCount && (victim == null || t.lastUsed < victim.lastUsed)) victim = t;
        if (victim == null) return -1;
        SetTable(victim.table, 0);
        tiles.Remove(victim.table);
        return victim.slot;
    }

    void Publish()
    {
        Shader.SetGlobalTexture("_HeightAtlas", atlas);
        Shader.SetGlobalTexture("_CoverAtlas", coverAtlas);
        Shader.SetGlobalVector("_CoverRules", new Vector4(settings.map == 1 ? 1f : 0f, 0f));
        Shader.SetGlobalBuffer("_TileTable", tableBuffer);
        Shader.SetGlobalFloat("_HeightScale", settings.heightScale);
        Shader.SetGlobalFloat("_SeaLevel", settings.seaLevel);
    }

    public void Dispose()
    {
        foreach (var p in pending.Values) { p.handle.Complete(); p.data.Dispose(); p.cover.Dispose(); }
        pending.Clear();
        tableBuffer.Release();
        UnityEngine.Object.Destroy(atlas);
        UnityEngine.Object.Destroy(staging);
        UnityEngine.Object.Destroy(coverAtlas);
        UnityEngine.Object.Destroy(coverStaging);
    }
}
