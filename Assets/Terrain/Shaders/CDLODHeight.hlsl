#ifndef CDLOD_HEIGHT_INCLUDED
#define CDLOD_HEIGHT_INCLUDED

TEXTURE2D_ARRAY(_HeightAtlas);
SAMPLER(sampler_HeightAtlas);
TEXTURE2D(_ClimateMap);
SAMPLER(sampler_ClimateMap);
StructuredBuffer<uint> _TileTable;     // one entry per tile, levels 0..10 in order; slot + 1, 0 = absent
float _HeightScale, _SeaLevel;
float4 _TerrainOrigin;                 // map position of Unity's (0,0)
float4 _TerrainCam;                    // x, height above ground, z, first LOD range

// Height from data level k. If that tile isn't loaded, use a coarser one. Levels 7..10 always exist.
float SampleLevel(float2 p, int k)
{
    int start = (int)((4194304u - (1u << (uint)(22 - 2 * k))) / 3u);
    for (; k <= 10; k++)
    {
        int dim = 1024 >> k;
        float tileSize = 512.0 * (float)(1 << k);
        int2 t = clamp((int2)floor(p / tileSize), 0, dim - 1);
        uint e = _TileTable[start + t.y * dim + t.x];
        if (e != 0)
        {
            float2 local = saturate((p - (float2)t * tileSize) / tileSize);
            float2 uv = (local * 256.0 + 0.5) / 257.0;
            return SAMPLE_TEXTURE2D_ARRAY_LOD(_HeightAtlas, sampler_HeightAtlas, uv, e - 1, 0).r * _HeightScale;
        }
        start += dim * dim;
    }
    return 0;
}

// lod is the fractional mesh LOD. Mesh LOD L uses data level L - 1.
float SampleHeight(float2 p, float lod)
{
    float l = clamp(lod - 1.0, 0.0, 10.0);
    int k = (int)floor(l);
    float f = l - k;
    float h = SampleLevel(p, k);
    if (f > 0) h = lerp(h, SampleLevel(p, min(k + 1, 10)), f);
    return h;
}

// What covers the land on the real map: x trees, y fields, z built-up, w bare (above 0) or water (below 0). All 0 in the made-up world.
TEXTURE2D_ARRAY(_CoverAtlas);
float4 _CoverRules;                    // x = 1: real map

float4 CoverLevel(float2 p, int k)
{
    int start = (int)((4194304u - (1u << (uint)(22 - 2 * k))) / 3u);
    for (; k <= 10; k++)
    {
        int dim = 1024 >> k;
        float tileSize = 512.0 * (float)(1 << k);
        int2 t = clamp((int2)floor(p / tileSize), 0, dim - 1);
        uint e = _TileTable[start + t.y * dim + t.x];
        if (e != 0)
        {
            float2 uv = (saturate((p - (float2)t * tileSize) / tileSize) * 64.0 + 0.5) / 65.0;
            return SAMPLE_TEXTURE2D_ARRAY_LOD(_CoverAtlas, sampler_HeightAtlas, uv, e - 1, 0) * float4(1, 1, 1, 2) - float4(0, 0, 0, 1);
        }
        start += dim * dim;
    }
    return 0;
}

float4 SampleCover(float2 p, float lod)
{
    if (_CoverRules.x <= 0) return 0;
    float l = clamp(lod - 1.0, 0.0, 10.0);
    int k = (int)floor(l);
    float f = l - k;
    float4 c = CoverLevel(p, k);
    if (f > 0) c = lerp(c, CoverLevel(p, min(k + 1, 10)), f);
    return c;
}

// Small bumps finer than the 2 m data. Repeats every 4096 m, the same step the origin moves by,
// so it can use precise positions near the camera. Matches TerrainGen.DetailNoise.
float DetailHash(int2 i, int period)
{
    uint2 u = (uint2)(i & (period - 1));
    uint h = u.x * 374761393u + u.y * 668265263u;
    h = (h ^ (h >> 13)) * 1274126177u;
    return (float)((h ^ (h >> 16)) & 0xFFFFu) / 32767.5 - 1.0;
}

float DetailNoise(float2 p, float cell)
{
    float2 q = p / cell;
    int2 i = (int2)floor(q);
    float2 f = q - floor(q);
    float2 u = f * f * f * (f * (f * 6 - 15) + 10);
    int n = (int)(4096.0 / cell);
    return lerp(lerp(DetailHash(i, n), DetailHash(i + int2(1, 0), n), u.x),
                lerp(DetailHash(i + int2(0, 1), n), DetailHash(i + int2(1, 1), n), u.x), u.y);
}

float Detail(float2 p, float lod)
{
    float fade = saturate(1.0 - lod / 2.0);
    if (fade <= 0) return 0;
    return fade * (DetailNoise(p, 8) * 0.18 + DetailNoise(p, 4) * 0.12 + DetailNoise(p, 2) * 0.06);
}
#endif
