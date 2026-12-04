using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

// The shape of the world. Depends only on (x, z), so any tile can be made at any time, in any order.
[Serializable]
public struct TerrainGenSettings
{
    public int seed;
    public float heightScale;      // metres stored as 65535
    public float seaLevel;
    public float continentSize;    // metres
    public float mountainSize;
    public float mountainHeight;
    public float hillHeight;
    public int map;                // 0 = made-up world, 1 = Taiwan

    public static TerrainGenSettings Default => new TerrainGenSettings
    {
        seed = 1337, heightScale = 9000f, seaLevel = 400f, continentSize = 130000f,
        mountainSize = 11000f, mountainHeight = 6500f, hillHeight = 450f
    };
}

public static class TerrainGen
{
    public const float MapSize = 524288f;

    static uint Hash(int x, int z, int seed)
    {
        uint h = (uint)x * 374761393u + (uint)z * 668265263u + (uint)seed * 2246822519u;
        h = (h ^ (h >> 13)) * 1274126177u;
        h = (h ^ (h >> 15)) * 2654435761u;
        return h ^ (h >> 16);
    }

    static float Value(int x, int z, int seed) => (Hash(x, z, seed) >> 8) * (2f / 16777215f) - 1f;

    // Noise in -1..1 (x) plus its slope (yz). Doubles keep it exact far from the centre.
    static float3 Noise(double2 p, int seed)
    {
        double2 fl = math.floor(p);
        int2 i = (int2)fl;
        float2 f = (float2)(p - fl);
        float2 u = f * f * f * (f * (f * 6f - 15f) + 10f);
        float2 du = 30f * f * f * (f * (f - 2f) + 1f);
        float a = Value(i.x, i.y, seed), b = Value(i.x + 1, i.y, seed);
        float c = Value(i.x, i.y + 1, seed), d = Value(i.x + 1, i.y + 1, seed);
        float k = a - b - c + d;
        return new float3(a + (b - a) * u.x + (c - a) * u.y + k * u.x * u.y,
                          du.x * ((b - a) + k * u.y), du.y * ((c - a) + k * u.x));
    }

    // Turning each layer hides the noise grid.
    static double2 Rotate(double2 p) => new double2(0.8 * p.x - 0.6 * p.y, 0.6 * p.x + 0.8 * p.y);

    static float Fbm(double2 p, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f;
        for (int o = 0; o < octaves; o++)
        {
            sum += Noise(p, seed + o).x * amp;
            p = Rotate(p) * 2.03; amp *= 0.5f;
        }
        return sum;
    }

    // Sharp ridges with less detail on steep ground, which looks a bit like erosion. About 0..1.
    static float Ridges(double2 p, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f;
        float2 slope = 0f;
        for (int o = 0; o < octaves; o++)
        {
            float3 n = Noise(p, seed + o);
            slope += n.yz * 0.5f;
            float r = 1f - math.sqrt(n.x * n.x + 0.003f);
            sum += amp * r * r / (1f + 0.12f * math.dot(slope, slope));
            p = Rotate(p) * 2.03; amp *= 0.47f;
        }
        return sum;
    }

    static int Octaves(float size, float spacing, int max) =>
        math.clamp((int)math.ceil(math.log2(size / (spacing * 1.5f))), 3, max);

    // Ground with rivers, towns and roads cut into it.
    public static float Height(double x, double z, in TerrainGenSettings s, float spacing = 2f) =>
        Towns.Shape(x, z, Rivers.Carve(x, z, BaseHeight(x, z, s, spacing)));

    // Natural ground before rivers. spacing = distance between samples. Coarse tiles skip bumps too small for them to show.
    public static float BaseHeight(double x, double z, in TerrainGenSettings s, float spacing = 2f)
    {
        if (s.map == 1)
        {
            float real = TaiwanMap.Height(x, z, spacing);
            if (spacing < 24f && real > s.seaLevel + 3f)
            {
                // The data has a point every 32 m. Add small shapes on steep land.
                float rough = math.saturate((TaiwanMap.Slope(x, z) - 0.06f) * 2f);
                if (rough > 0f) real += rough * (Fbm(new double2(x, z) / 75.0, Octaves(75f, spacing, 5), 41) * 9f);
            }
            return math.clamp(real, 0f, s.heightScale);
        }
        var p = new double2(x, z);
        double2 w = p / 40000.0;
        p += new double2(Fbm(w, 3, s.seed + 100), Fbm(w + 37.7, 3, s.seed + 200)) * 9000.0;

        float land = Fbm(p / s.continentSize, 5, s.seed + 300) + 0.12f;
        float inland = math.smoothstep(-0.03f, 0.22f, land);
        float h = s.seaLevel + land * 900f;
        if (inland > 0f)
        {
            float range = math.smoothstep(-0.1f, 0.35f, Fbm(p / (s.continentSize * 0.5f), 3, s.seed + 400));
            h += s.hillHeight * inland * (0.5f + Fbm(p / 5000.0, Octaves(5000f, spacing, 11), s.seed + 500));
            if (range > 0f)
                h += s.mountainHeight * inland * range * Ridges(p / s.mountainSize, Octaves(s.mountainSize, spacing, 12), s.seed + 600);
        }
        return math.clamp(h, 0f, s.heightScale);
    }

    // x = temperature, y = wetness (about 0..1, at sea level), z = forest patches. North (+z) is colder.
    public static float3 Climate(double x, double z, in TerrainGenSettings s)
    {
        if (s.map == 1) return TaiwanMap.Climate(x, z);
        var p = new double2(x, z);
        float t = 0.5f + (0.5f - (float)(z / MapSize)) * 0.7f + Fbm(p / 110000.0, 3, s.seed + 700) * 0.6f;
        float m = 0.5f + Fbm(p / 70000.0, 4, s.seed + 800) * 1.1f;
        float f = Fbm(p / 3000.0, 4, s.seed + 900);
        return new float3(math.saturate(t), math.saturate(m), f);
    }

    // --- The rest matches CDLODHeight.hlsl and Biome.hlsl. Change both together. ---

    public static float Temperature(float seaTemp, float h, float seaLevel) => seaTemp - math.max(0f, h - seaLevel) / 5500f;

    static float DetailHash(int2 i, int period)
    {
        uint2 u = (uint2)(i & (period - 1));
        uint h = u.x * 374761393u + u.y * 668265263u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFFu) / 32767.5f - 1f;
    }

    public static float DetailNoise(double2 p, float cell)
    {
        double2 q = p / cell, fl = math.floor(q);
        int2 i = (int2)fl;
        float2 f = (float2)(q - fl);
        float2 u = f * f * f * (f * (f * 6f - 15f) + 10f);
        int n = (int)(4096f / cell);
        return math.lerp(math.lerp(DetailHash(i, n), DetailHash(i + new int2(1, 0), n), u.x),
                         math.lerp(DetailHash(i + new int2(0, 1), n), DetailHash(i + new int2(1, 1), n), u.x), u.y);
    }

    // How thick the forest is, 0..1.
    public static float Forest(double2 p, float temp, float wet, float patch, float h, float seaLevel)
    {
        float edge = DetailNoise(p, 128f) * 0.10f + DetailNoise(p, 32f) * 0.05f;
        float f = math.smoothstep(-0.02f, 0.16f, patch + (wet - 0.45f) * 1.3f + edge);
        return f * math.smoothstep(0.14f, 0.22f, temp + edge * 0.2f) * math.smoothstep(4f, 12f, h - seaLevel);
    }
}

// Fills one 257x257 height tile.
[BurstCompile(CompileSynchronously = true)]
public struct TileJob : IJob
{
    public TerrainGenSettings settings;
    public double originX, originZ, spacing;
    public int samples;
    [WriteOnly] public NativeArray<float> output;
    [WriteOnly] public NativeArray<Color32> cover;       // what covers the land (real map only): trees, fields, built-up, bare or water
    public const int CoverSamples = 65;

    public void Execute()
    {
        double wide = (samples - 1) * spacing / (CoverSamples - 1);
        for (int i = 0; i < cover.Length; i++)
        {
            if (settings.map != 1) { cover[i] = default; continue; }
            float4 c = TaiwanMap.Cover(originX + i % CoverSamples * wide, originZ + i / CoverSamples * wide, (float)wide);
            c.w = c.w * 0.5f + 0.5f;
            c = math.saturate(c) * 255f + 0.5f;
            cover[i] = new Color32((byte)c.x, (byte)c.y, (byte)c.z, (byte)c.w);
        }
        for (int z = 0; z < samples; z++)
            for (int x = 0; x < samples; x++)
                output[z * samples + x] = TerrainGen.Height(originX + x * spacing, originZ + z * spacing, settings, (float)spacing) / settings.heightScale;
    }
}

// Estimates low/high for each 1 km node from a 64 m grid. Padding covers bumps between samples.
[BurstCompile(CompileSynchronously = true)]
public struct MinMaxJob : IJobParallelFor
{
    public TerrainGenSettings settings;
    public int dim;
    public float nodeSize, padding;
    [WriteOnly] public NativeArray<float2> output;

    public void Execute(int i)
    {
        int gx = i % dim, gz = i / dim;
        float lo = float.MaxValue, hi = float.MinValue;
        for (int z = 0; z <= 16; z++)
            for (int x = 0; x <= 16; x++)
            {
                float h = TerrainGen.Height((gx + x / 16.0) * nodeSize, (gz + z / 16.0) * nodeSize, settings, 64f);
                lo = math.min(lo, h); hi = math.max(hi, h);
            }
        output[i] = new float2(math.max(0f, lo - padding), math.min(settings.heightScale, hi + padding));
    }
}

// Temperature, wetness and forest patches for the whole map.
[BurstCompile(CompileSynchronously = true)]
public struct ClimateJob : IJobParallelFor
{
    public TerrainGenSettings settings;
    public int dim;
    [WriteOnly] public NativeArray<half4> output;

    public void Execute(int i)
    {
        double cell = TerrainGen.MapSize / dim;
        float3 c = TerrainGen.Climate((i % dim + 0.5) * cell, (i / dim + 0.5) * cell, settings);
        output[i] = new half4(new float4(c, 1f));
    }
}
