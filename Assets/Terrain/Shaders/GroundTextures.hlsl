#ifndef GROUND_TEXTURES_INCLUDED
#define GROUND_TEXTURES_INCLUDED
// Photos of grass, soil, stones and rock (Tools/Textures). Every size used here divides 4096 m, the step the origin moves by.
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

TEXTURE2D_ARRAY(_GroundColour); SAMPLER(sampler_GroundColour);
TEXTURE2D_ARRAY(_GroundShape);
TEXTURE2D(_GroundNoise);                 // four smooth noises, 0..1, repeat

#define L_GRASS 0
#define L_WILD 1
#define L_DRY 2
#define L_LEAVES 3
#define L_SOIL 4
#define L_STONES 5
#define L_GRAVEL 6
#define L_CLIFF 7
#define L_ROCK 8
#define L_MOSSY 9
#define L_SAND 10
#define L_SNOW 11
#define L_TARMAC 12
#define L_CONCRETE 13
#define L_CANOPY 14
#define TINT_MEAN 0.30                   // average of the layers that get their colour from the place (grass and forest)

struct Layer { float3 color; float2 slope; float height; };

float4 GroundNoise(float2 p, float size, float px) { return SAMPLE_TEXTURE2D_LOD(_GroundNoise, sampler_TrilinearRepeat, p / size, max(0, log2(px * 256.0 / size))); }

// Dry and lush patches in grass (see GrassColor)
float2 GrassPatches(float4 slow, float4 middle) { return float2((slow.x - 0.5) * 2.6 + (middle.y - 0.5) * 1.6, (middle.x - 0.5) * 2.2); }

// Where grass grows on the stones of river beds
float RiverGreen(float4 middle, float4 small) { return smoothstep(0.60, 0.70, middle.z * 0.65 + small.z * 0.35); }

Layer ReadLayer(float2 uv, float2 dx, float2 dy, float layer)
{
    float3 c = SAMPLE_TEXTURE2D_ARRAY_GRAD(_GroundColour, sampler_GroundColour, uv, layer, dx, dy).rgb;
    float3 s = SAMPLE_TEXTURE2D_ARRAY_GRAD(_GroundShape, sampler_GroundColour, uv, layer, dx, dy).rgb;
    Layer l;
    l.color = c; l.slope = s.rg * 2 - 1; l.height = s.b;
    return l;
}

Layer Mix(Layer a, Layer b, float t)
{
    Layer l;
    l.color = lerp(a.color, b.color, t); l.slope = lerp(a.slope, b.slope, t); l.height = lerp(a.height, b.height, t);
    return l;
}

// Two copies, moved by different amounts and mixed by slow noise (pick), hide the repeating.
Layer ReadMixed(float2 p, float2 dx, float2 dy, float tile, float layer, float pick)
{
    float2 uv = p / tile;
    dx /= tile; dy /= tile;
    float l = pick * 10.0, i = floor(l), f = l - i;
    Layer a = ReadLayer(uv + sin(float2(3.0, 7.0) * i), dx, dy, layer);
    Layer b = ReadLayer(uv + sin(float2(3.0, 7.0) * (i + 1)), dx, dy, layer);
    return Mix(a, b, smoothstep(0.25, 0.75, f + (b.height - a.height) * 0.35));
}

// Near: real size. Further away: the same photo eight times as big, so it still shows something.
Layer GroundLayer(float2 p, float2 dx, float2 dy, float tile, float layer, float pick, float close)
{
    Layer a = (Layer)0;
    if (close > 0) a = ReadMixed(p, dx, dy, tile, layer, pick);
    if (close < 1)
    {
        float t = tile * 8.0;
        Layer b = ReadLayer(p / t, dx / t, dy / t, layer);
        b.slope *= 0.8;
        if (close > 0) a = Mix(b, a, close); else a = b;
    }
    return a;
}

// Rock on steep ground, seen from the side. Returns how it bends the surface.
Layer CliffLayer(float3 w, float3 n, float3 dx, float3 dy, float tile, float layer, out float3 bend)
{
    float2 k = pow(abs(n.xz), 4);
    k /= max(k.x + k.y, 1e-4);
    Layer l = (Layer)0;
    bend = 0;
    if (k.x > 0.02)
    {
        Layer a = ReadLayer(w.zy / tile, dx.zy / tile, dy.zy / tile, layer);
        l.color += a.color * k.x; l.height += a.height * k.x;
        bend += float3(0, a.slope.y, a.slope.x) * k.x;
    }
    if (k.y > 0.02)
    {
        Layer a = ReadLayer(w.xy / tile + 0.37, dx.xy / tile, dy.xy / tile, layer);
        l.color += a.color * k.y; l.height += a.height * k.y;
        bend += float3(a.slope.x, a.slope.y, 0) * k.y;
    }
    return l;
}

// One layer over another. Where they meet, the high parts of both stick out.
void Over(inout Layer m, Layer t, float3 tint, float w)
{
    float edge = saturate(min(w, 1 - w) * 4);
    float a = saturate(w + (t.height - m.height) * 0.55 * edge);
    a = lerp(a, smoothstep(0.2, 0.8, a), 0.7);
    m.color = lerp(m.color, t.color * tint, a);
    m.slope = lerp(m.slope, t.slope, a);
    m.height = lerp(m.height, t.height, a);
}
#endif
