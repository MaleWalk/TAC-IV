#ifndef BIOME_INCLUDED
#define BIOME_INCLUDED
// Needs CDLODHeight.hlsl first.

#define SRGB(r, g, b) (float3(r, g, b) * float3(r, g, b))   // close enough to real sRGB

// x temperature (with height), y wetness, z forest patches
float3 SampleClimate(float2 map, float h)
{
    float3 c = SAMPLE_TEXTURE2D_LOD(_ClimateMap, sampler_ClimateMap, map / 524288.0, 0).rgb;
    c.x -= max(0, h - _SeaLevel) / 5500.0;
    return c;
}

// Share of the land that is built up
float BuiltUp(float2 map) { return 1 - SAMPLE_TEXTURE2D_LOD(_ClimateMap, sampler_ClimateMap, map / 524288.0, 0).a; }

// Matches TerrainGen.Forest
float ForestFrom(float edge, float3 climate, float h)
{
    float f = smoothstep(-0.02, 0.16, climate.z + (climate.y - 0.45) * 1.3 + edge);
    return f * smoothstep(0.14, 0.22, climate.x + edge * 0.2) * smoothstep(4, 12, h - _SeaLevel);
}

float ForestAmount(float2 p, float3 climate, float h)
{
    return ForestFrom(DetailNoise(p, 128) * 0.10 + DetailNoise(p, 32) * 0.05, climate, h);
}

float3 GroundColor(float3 climate)
{
    float t = climate.x, m = climate.y;
    float3 cold = lerp(SRGB(0.50, 0.48, 0.40), SRGB(0.40, 0.43, 0.32), m);
    float3 mild = lerp(SRGB(0.60, 0.57, 0.37), SRGB(0.36, 0.46, 0.23), smoothstep(0.2, 0.6, m));
    float3 hot = lerp(SRGB(0.80, 0.68, 0.47), SRGB(0.58, 0.55, 0.31), smoothstep(0.22, 0.42, m));
    hot = lerp(hot, SRGB(0.28, 0.42, 0.18), smoothstep(0.42, 0.7, m));
    return lerp(lerp(cold, mild, smoothstep(0.2, 0.36, t)), hot, smoothstep(0.52, 0.72, t));
}

float3 CanopyColor(float3 climate)
{
    float3 c = lerp(SRGB(0.17, 0.27, 0.20), SRGB(0.25, 0.36, 0.18), smoothstep(0.25, 0.45, climate.x));
    return lerp(c, SRGB(0.18, 0.34, 0.14), smoothstep(0.55, 0.75, climate.x));
}
#endif
