#ifndef SEA_FOAM_INCLUDED
#define SEA_FOAM_INCLUDED
// Foam and stirred-up water left by ships and blasts (SeaFoam.cs), and the lace that sea foam is made of.
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

TEXTURE2D(_FoamMarks); TEXTURE2D(_FoamLace);
float4 _FoamWindow;                    // corner, size, 1 / size; all 0 when there are no marks

// r = foam, g = stirred-up water
float2 FoamMarks(float2 xz)
{
    float2 uv = (xz - _FoamWindow.xy) * _FoamWindow.w, e = abs(uv - 0.5);
    float inside = saturate((0.49 - max(e.x, e.y)) * 25);
    return inside > 0 ? SAMPLE_TEXTURE2D_LOD(_FoamMarks, sampler_LinearClamp, uv, 0).rg * inside : 0;
}

// How white the water is for 'amount' 0..1 of foam: thin lace first, then all of it. px = metres in one pixel.
// Every lace value is equally common, so far away, where the lace blurs, the share of white is the amount itself.
float FoamLace(float2 xz, float amount, float px)
{
    if (amount <= 0.004) return 0;
    // 7 m, 2.6 m and 36 m: whole times into 4096 m, so nothing jumps when the origin moves. The big one breaks up the
    // pattern, so it does not repeat every 7 m.
    const float tile = 4096.0 / 585, tile2 = 4096.0 / 1581, tile3 = 4096.0 / 113;
    float mip = max(log2(px / tile * 512), 0);
    float2 drift = float2(0.31, 0.17) * _Time.y;
    float lace = SAMPLE_TEXTURE2D_LOD(_FoamLace, sampler_LinearRepeat, (xz + drift) / tile, mip).r * 0.5
               + SAMPLE_TEXTURE2D_LOD(_FoamLace, sampler_LinearRepeat, (xz - drift * 0.6) / tile2 + 0.5, mip + 1.43).r * 0.2
               + SAMPLE_TEXTURE2D_LOD(_FoamLace, sampler_LinearRepeat, (xz + drift * 0.3) / tile3 + 0.25, max(mip - 2.37, 0) + 1.5).r * 0.3;
    lace = 0.5 + (lace - 0.5) * 1.7;           // as spread out as one sample, so 'amount' still means the share of white
    float sharp = saturate((amount - (1 - lace)) * 5 + amount * 0.15);
    return lerp(sharp, amount, saturate(mip / 5));
}
#endif
