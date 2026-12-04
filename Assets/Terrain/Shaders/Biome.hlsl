#ifndef BIOME_INCLUDED
#define BIOME_INCLUDED
// Needs CDLODHeight.hlsl first.

#define SRGB(r, g, b) (float3(r, g, b) * float3(r, g, b))   // close enough to real sRGB

// x temperature (with height), y wetness, z forest patches. cover comes from SampleCover.
float3 SampleClimate(float2 map, float h, float4 cover)
{
    float3 c = SAMPLE_TEXTURE2D_LOD(_ClimateMap, sampler_ClimateMap, map / 524288.0, 0).rgb;
    c.x -= max(0, h - _SeaLevel) / 5500.0;
    if (_CoverRules.x > 0) c.z = (cover.x - 0.42) * 0.55 - (c.y - 0.45) * 1.3;       // the satellites say where the forest is
    return c;
}

float3 SampleClimate(float2 map, float h) { return SampleClimate(map, h, 0); }       // when the forest does not matter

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
    float3 cold = lerp(SRGB(0.47, 0.45, 0.37), SRGB(0.38, 0.40, 0.29), m);
    float3 mild = lerp(SRGB(0.57, 0.53, 0.36), SRGB(0.345, 0.385, 0.225), smoothstep(0.2, 0.6, m));
    float3 hot = lerp(SRGB(0.76, 0.65, 0.46), SRGB(0.56, 0.52, 0.31), smoothstep(0.22, 0.42, m));
    hot = lerp(hot, SRGB(0.335, 0.37, 0.205), smoothstep(0.42, 0.7, m));
    return lerp(lerp(cold, mild, smoothstep(0.2, 0.36, t)), hot, smoothstep(0.52, 0.72, t));
}

// Grass is not the same everywhere: greener and drier patches. a = two slow noises, about -1..1.
float3 GrassColor(float3 climate, float2 a)
{
    float3 c = GroundColor(climate);
    c = lerp(c, c * float3(1.32, 1.10, 0.95), saturate(a.x * 0.9));          // dry
    c = lerp(c, c * float3(0.78, 0.92, 0.80), saturate(-a.x * 0.8));         // lush
    return c * (1 + a.y * 0.14);
}

float3 CanopyColor(float3 climate)
{
    float3 c = lerp(SRGB(0.17, 0.25, 0.19), SRGB(0.25, 0.33, 0.18), smoothstep(0.25, 0.45, climate.x));
    return lerp(c, SRGB(0.215, 0.305, 0.145), smoothstep(0.55, 0.75, climate.x));
}

// --- Farm fields: long plots in blocks, with lanes between. Repeats every 4096 m. ---

struct Field
{
    float3 color;        // of the crop or the bare soil
    float grows;         // 0 = bare soil, 1 = full crop
    float tall;          // metres
    float water;         // 1 = flooded
    float lane;          // 1 = farm lane or path
    float bank;          // 1 = low grass bank between plots
    float rows;          // metres across the rows
    float dry;           // straw
};

uint FieldHash(int2 c, uint salt)
{
    uint h = (uint)c.x * 374761393u + (uint)c.y * 668265263u + salt * 2246822519u;
    h = (h ^ (h >> 13)) * 1274126177u;
    return h ^ (h >> 16);
}

// Towns: straight lots between the houses, paved or a garden. The ground and the grass both use it. Repeats every 4096 m.
// x = 1 paved, 0 garden or open land, y = tarmac instead of concrete, z = how light (-1..1), w = metres to the edge of the lot
float4 Lot(float2 p, float built, float px)
{
    float garden = lerp(0.70, 0.04, smoothstep(0.35, 0.80, built)), town = smoothstep(0.30, 0.52, built + DetailNoise(p, 16) * 0.05);
    float far = smoothstep(5, 14, px);
    if (far >= 1) return float4(town * (1 - garden), 0.4, 0, 10);
    float2 q = p + float2(DetailNoise(p, 512), DetailNoise(p.yx + 256, 512)) * 42;
    int2 block = (int2)floor(q / 64.0);
    float2 l = q - (float2)block * 64.0;
    uint b = FieldHash(block & 63, 5u);
    if (b & 1u) l = l.yx;
    int row = (int)floor(l.y / 32.0);
    uint cut = (b >> (4 + row * 2)) & 3u;
    float wide = cut == 0u ? 32.0 : cut == 1u ? 16.0 : cut == 2u ? 21.3333 : 12.8;
    int col = (int)floor(l.x / wide);
    uint h = FieldHash(int2((block.x & 63) * 8 + col, (block.y & 63) * 4 + row), 11u);
    float2 at = float2(l.x - col * wide, l.y - row * 32.0);
    float edge = min(min(at.x, wide - at.x), min(at.y, 32.0 - at.y));
    float paved = (h & 1023u) / 1023.0 < garden ? 0 : 1;
    return float4(town * lerp(paved, 1 - garden, far), lerp(((h >> 10) & 255u) < 102u ? 1.0 : 0.0, 0.4, far), (((h >> 18) & 255u) / 127.5 - 1) * (1 - far), edge);
}

// Small bumps of the ground end where towns begin. Matches TaiwanMap.TownDetail.
float TownDetail(float built) { return 1 - smoothstep(0.30, 0.55, built); }

// px = size of a pixel on the ground. Far away everything turns into its average.
Field FieldAt(float2 p, float px)
{
    Field f = (Field)0;
    float2 q = p + float2(DetailNoise(p, 1024), DetailNoise(p.yx + 512, 1024)) * 95 + float2(DetailNoise(p, 256), DetailNoise(p.yx + 128, 256)) * 7;
    int2 block = (int2)floor(q / 256.0);
    float2 l = q - (float2)block * 256.0;
    uint b = FieldHash(block & 15, 1u);
    if (b & 1u) l = l.yx;
    float len = (b & 2u) ? 128.0 : 64.0;
    int row = (int)floor(l.y / len);
    float wide = ((b >> (4 + row * 2)) & 3u) == 0u ? 32.0 : ((b >> (4 + row * 2)) & 3u) == 1u ? 12.8 : 21.333;
    int col = (int)floor(l.x / wide);
    uint h = FieldHash(int2((block.x & 15) * 64 + col, (block.y & 15) * 64 + row), 7u);
    float region = DetailNoise(p.yx + 256, 512) * 0.5 + 0.5;                 // neighbours grow much the same
    float pick = frac(((h & 1023u) / 1023.0) * 0.55 + region * 0.9), shade = ((h >> 10) & 255u) / 255.0;
    f.grows = 1; f.tall = 0.5;
    if (pick < 0.20) { f.color = SRGB(0.325, 0.40, 0.195); f.tall = 0.35; }                     // young rice
    else if (pick < 0.46) { f.color = SRGB(0.28, 0.355, 0.165); f.tall = 0.75; }                // full rice
    else if (pick < 0.56) { f.color = SRGB(0.47, 0.45, 0.235); f.tall = 0.75; f.dry = 0.5; }   // ripening
    else if (pick < 0.63) { f.color = SRGB(0.55, 0.47, 0.265); f.tall = 0.7; f.dry = 1; }      // ripe
    else if (pick < 0.71) { f.color = SRGB(0.46, 0.40, 0.27); f.grows = 0.35; f.tall = 0.15; f.dry = 1; }      // cut
    else if (pick < 0.80) { f.color = SRGB(0.39, 0.33, 0.25); f.grows = 0; f.tall = 0; }                       // ploughed
    else if (pick < 0.86) { f.color = SRGB(0.27, 0.26, 0.21); f.grows = 0.12; f.tall = 0.2; f.water = 1; }     // flooded
    else if (pick < 0.94) { f.color = SRGB(0.25, 0.32, 0.165); f.grows = 0.6; f.tall = 0.35; }                  // vegetables
    else { f.color = SRGB(0.35, 0.365, 0.21); f.grows = 0.9; f.tall = 0.5; }                                    // left to the weeds
    f.color *= 0.86 + 0.28 * shade;
    f.rows = l.x - col * wide;
    float2 e = min(float2(l.x - col * wide, l.y - row * len), float2((col + 1) * wide - l.x, (row + 1) * len - l.y));
    float2 outer = min(l, 256.0 - l);
    float lane = min(min(outer.x - 2.2, outer.y - 2.2), e.y - 1.1);          // block edges 4.4 m wide, between rows 2.2 m
    f.lane = saturate(0.5 - lane / max(px, 0.4)) * saturate(2.5 / max(px, 0.5));
    f.bank = saturate(0.5 - (e.x - 0.35) / max(px, 0.25)) * saturate(0.7 / max(px, 0.3)) * (1 - f.lane);
    float far = smoothstep(10, 32, px);
    f.color = lerp(f.color, SRGB(0.36, 0.37, 0.215), far);
    f.water *= 1 - far; f.grows = lerp(f.grows, 0.75, far); f.dry = lerp(f.dry, 0.3, far);
    return f;
}
#endif
