#ifndef OCEANKIT_FOAM_INCLUDED
#define OCEANKIT_FOAM_INCLUDED
// Foam and stirred-up water left by ships and blasts (OceanKit SeaFoam.cs), and the lace that sea foam is made of.
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

TEXTURE2D(_OKFoamMarks); TEXTURE2D(_OKFoamLace);
float4 _OKFoamWindow;                    // corner, size, 1 / size; all 0 when there are no marks
float4 _OKFoamDrift;                     // how far sea foam has drifted with the wind (m, less than 4096): xy big and fine lace, zw middle
#define OK_FOAM_LIFT 3.0                  // metres for 1 in the b channel, as OceanKit.SeaFoam.Lift

// r = foam, g = stirred-up water
float2 FoamMarks(float2 xz)
{
    float2 uv = (xz - _OKFoamWindow.xy) * _OKFoamWindow.w, e = abs(uv - 0.5);
    float inside = saturate((0.49 - max(e.x, e.y)) * 25);
    return inside > 0 ? SAMPLE_TEXTURE2D_LOD(_OKFoamMarks, sampler_LinearClamp, uv, 0).rg * inside : 0;
}

// Height that bow waves and blast rings lift the water to here, in metres (x), and its slope (yz).
float3 FoamWave(float2 xz)
{
    float2 uv = (xz - _OKFoamWindow.xy) * _OKFoamWindow.w, e = abs(uv - 0.5);
    float inside = saturate((0.49 - max(e.x, e.y)) * 25);
    if (inside <= 0) return 0;
    float h = SAMPLE_TEXTURE2D_LOD(_OKFoamMarks, sampler_LinearClamp, uv, 0).b;
    if (h <= 0) return 0;
    const float t = 1.0 / 1024;
    float hx = SAMPLE_TEXTURE2D_LOD(_OKFoamMarks, sampler_LinearClamp, uv + float2(t, 0), 0).b - SAMPLE_TEXTURE2D_LOD(_OKFoamMarks, sampler_LinearClamp, uv - float2(t, 0), 0).b;
    float hz = SAMPLE_TEXTURE2D_LOD(_OKFoamMarks, sampler_LinearClamp, uv + float2(0, t), 0).b - SAMPLE_TEXTURE2D_LOD(_OKFoamMarks, sampler_LinearClamp, uv - float2(0, t), 0).b;
    return float3(h, hx * (512 * _OKFoamWindow.w), hz * (512 * _OKFoamWindow.w)) * (OK_FOAM_LIFT * inside);
}

// Only the height, for the vertex shader
float FoamWaveHeight(float2 xz)
{
    float2 uv = (xz - _OKFoamWindow.xy) * _OKFoamWindow.w, e = abs(uv - 0.5);
    float inside = saturate((0.49 - max(e.x, e.y)) * 25);
    return inside > 0 ? SAMPLE_TEXTURE2D_LOD(_OKFoamMarks, sampler_LinearClamp, uv, 0).b * (OK_FOAM_LIFT * inside) : 0;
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
