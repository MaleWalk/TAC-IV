#ifndef RIVERS_INCLUDED
#define RIVERS_INCLUDED
// What every shader knows about rivers. The maps are drawn by RiverRenderer.cs. Include after CDLODHeight.hlsl.
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

TEXTURE2D(_RiverNear); TEXTURE2D(_RiverMid); TEXTURE2D(_RiverFar);
TEXTURE2D(_Ripples);                             // repeats; rg = slope, b = height, a = foam
float4 _RiverNearWindow, _RiverMidWindow, _RiverFarWindow;        // corner, size, 1 / size
float4 _RiverShift;                              // the lists and maps keep their own origin
float4 _RiverRules;                              // x = 1: real rivers, y = time

// Near the camera the water is a surface of its own; further away the ground shader paints it.
#define WATER_FADE_FROM 700.0
#define WATER_FADE_TO 1000.0

// --- The same rules as in Rivers.cs ---

float RiverDepth(float halfWidth) { return _RiverRules.x > 0 ? clamp(0.8 + halfWidth * 0.045, 1.0, 4.2) : clamp(0.9 + halfWidth * 0.10, 1.2, 7.0); }

float RiverLow(float halfWidth, float level)     // how far the water lies below the banks
{
    return _RiverRules.x > 0 ? min(RiverDepth(halfWidth) * 0.3, 1.2) * smoothstep(6, 20, halfWidth) * smoothstep(2, 5, level - _SeaLevel) : 0;
}

float RiverBar(float2 p, float halfWidth, float level, float px)
{
    float most = _RiverRules.x * smoothstep(10, 30, halfWidth) * smoothstep(3, 6, level - _SeaLevel);
    if (most <= 0) return 0;
    float big = saturate(2 - px / 24), small = saturate(2 - px / 6);      // too fine to see from here: use the average
    float n = (big > 0 ? DetailNoise(p, 64) * 0.65 * big : 0) + (small > 0 ? DetailNoise(p, 16) * 0.35 * small : 0);
    return most * lerp(0.22, smoothstep(0.08, 0.34, n), big);
}

float RiverUneven(float2 p, float halfWidth, float level, float px)
{
    float most = _RiverRules.x * min(halfWidth * 0.45, 12) * smoothstep(4, 12, halfWidth) * smoothstep(3, 6, level - _SeaLevel);
    if (most <= 0) return 0;
    float show = saturate(2 - px / 24);          // too fine to see from here: use the average
    return most * lerp(0.36, show > 0 ? smoothstep(-0.35, 0.65, DetailNoise(p, 64) * 0.6 + DetailNoise(p, 32) * 0.4) : 0, show);
}

// Depth of the water, from the rule that made the bed. m = share of the way from the middle to the bank,
// water = height of its surface, px = size of a pixel on the ground.
float RiverRuleDepth(float2 p, float m, float halfWidth, float water, float px)
{
    float low = RiverLow(halfWidth, water), level = water + low, bed = level - RiverDepth(halfWidth) * (1 - m * m), top = water + 0.4;
    if (_RiverRules.x > 0 && top > bed) bed = lerp(bed, top, RiverBar(p, halfWidth, level, px) * (1 - m * m * m * m));
    return water - bed;
}

// --- Where rivers are ---

float4 RiverMap(TEXTURE2D_PARAM(map, samp), float4 window, float2 p, out float inside)
{
    float2 uv = (p - window.xy) * window.w, e = abs(uv - 0.5);
    inside = window.z > 0 ? saturate((0.49 - max(e.x, e.y)) * 12) : 0;
    return inside > 0 ? SAMPLE_TEXTURE2D_LOD(map, samp, uv, 0) : float4(1000, -1000, 1000, 0);
}

// x = distance past the bank (below 0: in the channel), y = height of the water, z = distance past the edge of the stony bed, w = half the width of the water
float4 RiverAt(float2 p)
{
    p -= _RiverShift.xz;
    float a, b, c;
    float4 r = RiverMap(TEXTURE2D_ARGS(_RiverNear, sampler_LinearClamp), _RiverNearWindow, p, a);
    if (a >= 1) return r;
    float4 q = RiverMap(TEXTURE2D_ARGS(_RiverMid, sampler_LinearClamp), _RiverMidWindow, p, b);
    if (b < 1)
    {
        float4 s = RiverMap(TEXTURE2D_ARGS(_RiverFar, sampler_LinearClamp), _RiverFarWindow, p, c);
        q = b > 0.5 ? q : s;
    }
    return a > 0.5 ? r : q;
}

// Small bumps of the ground fade out at the water, so its edge is clean. Matches Rivers.DetailAmount.
float RiverDetail(float4 river) { return river.w > 0.1 ? smoothstep(0.5, 6.0, river.x) : 1; }

// --- How the water looks ---

// Clear and blue-green in the mountains, muddy and green in the lowlands.
void RiverColours(float water, out float3 body, out float3 absorb)
{
    float up = smoothstep(20, 320, water - _SeaLevel);
    body = lerp(SRGB(0.33, 0.35, 0.26), SRGB(0.15, 0.37, 0.38), up);
    absorb = lerp(float3(1.05, 0.80, 1.25), float3(0.55, 0.16, 0.15), up);
}

// The ground lit through water: colour left after the way down and up.
float3 ThroughWater(float3 c, float depth, float water)
{
    float3 body, absorb;
    RiverColours(water, body, absorb);
    return c * exp(-absorb * max(depth, 0) * 1.5);
}

// What a mirror of water sees: hills or sky.
float3 WaterMirror(float3 p, float3 r, float3 cam, float steps)
{
    float3 sky = SkyColor(r);
    float hit = 0, t = 30;
    float3 q = p;
    for (int i = 0; i < (int)steps; i++)
    {
        q = p + r * t;
        float h = SampleLevel(q.xz + _TerrainOrigin.xy, clamp((int)log2(max(t, 64.0) / 64.0) + 1, 1, 6)) + 6;       // trees on top
        hit = max(hit, saturate((h - q.y) / (t * 0.10 + 3) + 0.3));
        if (hit >= 1) break;
        t *= 2.0;
    }
    if (hit <= 0) return sky;
    float3 hill = SRGB(0.25, 0.28, 0.20) * (_AmbientTop.rgb + _SunColor.rgb * saturate(_SunDirection.y) * 0.4);
    float far = saturate(length(q - p) / max(_FogParams.x, 1) * 2.0);
    return lerp(sky, lerp(hill, SkyColor(normalize(float3(r.x, 0.02, r.z))), far), hit);
}

// Colour and cover of the water surface. n = direction of the surface, foam 0..1.
half4 RiverSurface(float3 p, float3 n, float depth, float water, float foam, float dist, float3 cam, float shade, float calm)
{
    float3 view = normalize(cam - p), body, absorb;
    RiverColours(water, body, absorb);
    float3 sun = _SunColor.rgb * shade;
    float3 light = sun * saturate(_SunDirection.y) * 0.45 + _AmbientTop.rgb;
    float murk = dot(absorb, 0.333);
    float thick = 1 - exp(-max(depth, 0) * (0.22 + murk * 0.85));
    float3 inside = body * light * 0.8;

    float nv = saturate(dot(n, view));
    float fresnel = (0.02 + 0.98 * pow(1 - nv, 5) * 0.85) * smoothstep(0, 0.3, depth);        // the thin edge looks like wet stones
    float3 r = reflect(-view, n);
    r.y = abs(r.y) + 0.005;
    float3 mirror = WaterMirror(p, r, cam, dist < 1500 ? 6 : 4);
    float3 hv = normalize(view + _SunDirection.xyz);
    float nh = saturate(dot(n, hv)), m2 = 0.0012 + calm;
    float t2 = (1 - nh * nh) / max(nh * nh, 1e-3);
    float3 glint = sun * min(exp(-t2 / m2) / (12.57 * m2), 14.0) * (0.02 + fresnel) * 1.2;

    float alpha = saturate(max(max(thick, fresnel), foam));
    // What is below shows through where the water is thin
    float3 color = (inside * thick * (1 - fresnel) + mirror * fresnel) / max(alpha, 0.02);
    color = lerp(color, SRGB(0.86, 0.89, 0.88) * light, foam);
    color += glint / max(alpha, 0.1);
    return half4(color, alpha);
}

// Foam and waves moved by the water. q = metres across and along the river, slope = how steep it runs.
float3 RiverWaves(float2 q, float slope, float dist, float2 dx, float2 dy)
{
    float t = _RiverRules.y, fast = 0.7 + 2.6 * saturate(slope * 14);
    float a = frac(t * 0.28), b = frac(t * 0.28 + 0.5), w = abs(a * 2 - 1);
    float2 f = float2(0, fast / 0.28);
    float3 sum = 0;
    float rough = 0.35 + saturate(slope * 22) * 1.3;
    float2 pull = float2(1, 1 / (1 + 2.2 * saturate(slope * 9)));           // fast water is drawn out into streaks
    for (int i = 0; i < 2; i++)
    {
        float ph = i == 0 ? a : b, k = i == 0 ? 1 - w : w;
        float2 o = q - f * (ph - 0.5) + i * float2(37.3, 11.7);
        float4 s = SAMPLE_TEXTURE2D_GRAD(_Ripples, sampler_LinearRepeat, o * pull / 7.0, dx * pull / 7.0, dy * pull / 7.0);
        float4 u = SAMPLE_TEXTURE2D_GRAD(_Ripples, sampler_LinearRepeat, (o * pull).yx / 2.3, (dx * pull).yx / 2.3, (dy * pull).yx / 2.3);
        sum += k * float3((s.rg * 2 - 1) * 0.55 + (u.gr * 2 - 1) * 0.35, s.a * 0.65 + u.a * 0.35);
    }
    // z: the foam noise, around 0.768. Mixing the two phases makes it vary less; undo that so foam does not pulse.
    float z = 0.768 + (sum.z - 0.768) / sqrt((1 - w) * (1 - w) + w * w);
    return float3(sum.xy * (rough * 2.2) * saturate(1.15 - dist / 900), z);
}
#endif
