#ifndef OCEANKIT_FOAM_INCLUDED
#define OCEANKIT_FOAM_INCLUDED
// Foam and stirred-up water left by ships and blasts (OceanKit SeaFoam.cs), and the lace that sea foam is made of.
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

// Two maps of the same marks: a far one around the camera, and a sharp near one (25 cm a texel) where the camera looks.
TEXTURE2D(_OKFoamMarks); TEXTURE2D(_OKFoamMarksNear); TEXTURE2D(_OKFoamLace);
float4 _OKFoamWindow, _OKFoamWindowNear;   // corner, size, 1 / size; all 0 when the map is not used
float4 _OKFoamDrift;                     // how far sea foam has drifted with the wind (m, less than 4096): xy big and fine lace, zw middle
#define OK_FOAM_LIFT 3.0                  // metres for 1 in the b channel, as OceanKit.SeaFoam.Lift

// How much of each map to use here: x = far map, y = near map, which fades out towards its edges. uv: in the far
// map (xy) and the near map (zw).
float2 FoamShares(float2 xz, out float4 uv)
{
    uv = float4((xz - _OKFoamWindow.xy) * _OKFoamWindow.w, (xz - _OKFoamWindowNear.xy) * _OKFoamWindowNear.w);
    float4 e = abs(uv - 0.5);
    float far = _OKFoamWindow.z > 0 ? saturate((0.49 - max(e.x, e.y)) * 25) : 0;
    float near = _OKFoamWindowNear.z > 0 ? saturate((0.49 - max(e.z, e.w)) * 12) : 0;
    return float2(far, near);
}

// The near map, smoothly (cubic B-spline from 4 linear samples), so foam edges close up show no texel steps
float2 NearMarks(float2 uv)
{
    const float size = 2048;            // as OceanKit.SeaFoam's NearSize
    float2 p = uv * size - 0.5, f = frac(p), i = p - f;
    float2 w0 = (1 - f) * (1 - f) * (1 - f) / 6, w1 = (3 * f * f * f - 6 * f * f + 4) / 6, w3 = f * f * f / 6, w2 = 1 - w0 - w1 - w3;
    float2 g0 = w0 + w1, g1 = w2 + w3;
    float2 h0 = (i - 0.5 + w1 / g0) / size, h1 = (i + 1.5 + w3 / g1) / size;
    return g0.y * (g0.x * SAMPLE_TEXTURE2D_LOD(_OKFoamMarksNear, sampler_LinearClamp, h0, 0).rg + g1.x * SAMPLE_TEXTURE2D_LOD(_OKFoamMarksNear, sampler_LinearClamp, float2(h1.x, h0.y), 0).rg)
         + g1.y * (g0.x * SAMPLE_TEXTURE2D_LOD(_OKFoamMarksNear, sampler_LinearClamp, float2(h0.x, h1.y), 0).rg + g1.x * SAMPLE_TEXTURE2D_LOD(_OKFoamMarksNear, sampler_LinearClamp, h1, 0).rg);
}

// r = foam, g = stirred-up water
float2 FoamMarks(float2 xz)
{
    float4 uv;
    float2 share = FoamShares(xz, uv);
    float2 m = 0;
    if (share.y < 1 && share.x > 0) m = SAMPLE_TEXTURE2D_LOD(_OKFoamMarks, sampler_LinearClamp, uv.xy, 0).rg * share.x;
    if (share.y > 0) m = lerp(m, NearMarks(uv.zw), share.y);
    return m;
}

// Height (x) and slope (yz) of the lifted water in one map, as 0..1 of OK_FOAM_LIFT. t: step in uv. perMetre: 1 / (2 t size).
float3 LiftIn(TEXTURE2D_PARAM(marks, smp), float2 uv, float t, float perMetre)
{
    float h = SAMPLE_TEXTURE2D_LOD(marks, smp, uv, 0).b;
    if (h <= 0) return 0;
    float hx = SAMPLE_TEXTURE2D_LOD(marks, smp, uv + float2(t, 0), 0).b - SAMPLE_TEXTURE2D_LOD(marks, smp, uv - float2(t, 0), 0).b;
    float hz = SAMPLE_TEXTURE2D_LOD(marks, smp, uv + float2(0, t), 0).b - SAMPLE_TEXTURE2D_LOD(marks, smp, uv - float2(0, t), 0).b;
    return float3(h, hx * perMetre, hz * perMetre);
}

// Height that bow waves and blast rings lift the water to here, in metres (x), and its slope (yz). The near map steps
// 4 texels (1 m) for the slope: its heights come in steps of 1.2 cm, too coarse for a slope over one texel.
float3 FoamWave(float2 xz)
{
    float4 uv;
    float2 share = FoamShares(xz, uv);
    float3 w = 0;
    if (share.y < 1 && share.x > 0) w = LiftIn(TEXTURE2D_ARGS(_OKFoamMarks, sampler_LinearClamp), uv.xy, 1.0 / 1024, 512 * _OKFoamWindow.w) * share.x;
    if (share.y > 0) w = lerp(w, LiftIn(TEXTURE2D_ARGS(_OKFoamMarksNear, sampler_LinearClamp), uv.zw, 1.0 / 512, 256 * _OKFoamWindowNear.w), share.y);
    return w * OK_FOAM_LIFT;
}

// Only the height, for the vertex shader
float FoamWaveHeight(float2 xz)
{
    float4 uv;
    float2 share = FoamShares(xz, uv);
    float h = 0;
    if (share.y < 1 && share.x > 0) h = SAMPLE_TEXTURE2D_LOD(_OKFoamMarks, sampler_LinearClamp, uv.xy, 0).b * share.x;
    if (share.y > 0) h = lerp(h, SAMPLE_TEXTURE2D_LOD(_OKFoamMarksNear, sampler_LinearClamp, uv.zw, 0).b, share.y);
    return h * OK_FOAM_LIFT;
}

// How white the water is for 'amount' 0..1 of foam: thin lace first, then all of it. px = metres in one pixel.
// Every lace value is equally common, so far away, where the lace blurs, the share of white is the amount itself.
// 'drift' moves the big and fine lace (xy) and the middle one (zw), in metres.
float FoamLaceAt(float2 xz, float4 drift, float amount, float px)
{
    if (amount <= 0.004) return 0;
    // 7 m, 2.6 m and 36 m: whole times into 4096 m, so nothing jumps when the origin moves. The big one breaks up the
    // pattern, so it does not repeat every 7 m.
    const float tile = 4096.0 / 585, tile2 = 4096.0 / 1581, tile3 = 4096.0 / 113;
    float mip = max(log2(px / tile * 512), 0);
    float lace = SAMPLE_TEXTURE2D_LOD(_OKFoamLace, sampler_LinearRepeat, (xz - drift.xy) / tile, mip).r * 0.5
               + SAMPLE_TEXTURE2D_LOD(_OKFoamLace, sampler_LinearRepeat, (xz - drift.zw) / tile2 + 0.5, mip + 1.43).r * 0.2
               + SAMPLE_TEXTURE2D_LOD(_OKFoamLace, sampler_LinearRepeat, (xz - drift.xy) / tile3 + 0.25, max(mip - 2.37, 0) + 1.5).r * 0.3;
    lace = 0.5 + (lace - 0.5) * 1.7;           // as spread out as one sample, so 'amount' still means the share of white
    float sharp = saturate((amount - (1 - lace)) * 5 + amount * 0.15);
    return lerp(sharp, amount, saturate(mip / 5));
}

// Sea foam, drifting with the wind
float FoamLace(float2 xz, float amount, float px) { return FoamLaceAt(xz, _OKFoamDrift, amount, px); }
#endif
