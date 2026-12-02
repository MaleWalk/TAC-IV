#ifndef ATMOSPHERE_INCLUDED
#define ATMOSPHERE_INCLUDED
// Sky, fog, sunlight and shadows shared by every shader here. Values come from WorldWeather.cs.

float4 _SunDirection;       // towards the sun
float4 _TrueSun;            // towards the real sun, even when it is down (then _SunDirection is the moon). w = night 0..1
float4 _SunColor;           // includes lightning-free weather dimming
float4 _SkyTop, _SkyHorizon, _SkyGlow;    // glow = colour around the sun
float4 _AmbientTop, _AmbientBottom;
float4 _FogParams;          // x = distance where everything is gone, y = how high fog reaches up the sky
float4 _CloudLayer;         // base height, top height, coverage 0..1, thickness
float4 _CloudMapParams;     // xy offset, z = 1 / size
float4 _Beach;              // sand ends between these heights above the sea
float4 _Wetness;            // x wet ground, y snow cover, z lightning flash
TEXTURE2D(_CloudMap); SAMPLER(sampler_CloudMap);

#define EARTH_RADIUS 6371000.0

// The sky in one direction, without the sun's disc.
float3 SkyColor(float3 d)
{
    float up = max(d.y, 0);
    float sun = saturate(dot(d, _TrueSun.xyz));
    float3 low = _SkyHorizon.rgb + _SkyGlow.rgb * (0.35 * pow(sun, 5) + 0.9 * pow(sun, 60));
    float3 c = lerp(_SkyTop.rgb, low, exp(-up / _FogParams.y));
    return c + _SkyGlow.rgb * 0.25 * pow(sun, 300) + _Wetness.z * 0.25;
}

// Fog always has the colour of the sky right behind it, so far things vanish completely.
float FogAmount(float3 positionWS, float3 cameraWS)
{
    float d = length(positionWS.xz - cameraWS.xz);
    return smoothstep(0.0, 1.0, saturate(d / _FogParams.x * 1.03 - 0.02));
}

float3 ApplyFog(float3 c, float3 positionWS, float3 cameraWS)
{
    float f = FogAmount(positionWS, cameraWS);
    return f <= 0 ? c : lerp(c, SkyColor(normalize(positionWS - cameraWS)), f);
}

// The Earth drops away with distance.
float EarthDrop(float2 xz, float2 cameraXZ)
{
    float2 d = xz - cameraXZ;
    return dot(d, d) / (2.0 * EARTH_RADIUS);
}

// How much cloud is over a spot, 0..1. The map holds evenly spread values, so coverage is the real share of cloudy sky.
float CloudCover(float mapValue)
{
    float edge = 1.0 - _CloudLayer.z;
    return smoothstep(edge - 0.06, edge + 0.22, mapValue) * step(0.001, _CloudLayer.z);
}

float CloudShadow(float3 positionWS)
{
    float t = max(0, (_CloudLayer.x + 300 - positionWS.y) / max(_SunDirection.y, 0.15));
    float2 p = positionWS.xz + _SunDirection.xz * t;
    float c = CloudCover(SAMPLE_TEXTURE2D_LOD(_CloudMap, sampler_CloudMap, p * _CloudMapParams.z + _CloudMapParams.xy, 0).r);
    float under = saturate((_CloudLayer.y - positionWS.y) / 400.0);   // high peaks stick out above the clouds
    return 1 - 0.7 * smoothstep(0.1, 0.8, c) * under;
}

float3 Ambient(float3 n) { return lerp(_AmbientBottom.rgb, _AmbientTop.rgb, n.y * 0.5 + 0.5) * (1 + _Wetness.z * 2); }

// Light from all around, with bounced light from RealtimeGI when it is on.
#ifdef _REALTIME_GI
#define BOUNCE_GUESS 0.35      // the real thing replaces most of the guess
Texture2D<float4> _GITex;
float3 AmbientAt(float3 n, float2 pixel)
{
    float4 g = _GITex[(uint2)pixel];
    return Ambient(n) * g.a + g.rgb;
}
#else
#define BOUNCE_GUESS 1.0
float3 AmbientAt(float3 n, float2 pixel) { return Ambient(n); }
#endif

#if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
#define HAS_SUN_SHADOWS
#endif

// Shadows of trees and vehicles near the camera.
float NearShadow(float3 positionWS)
{
#ifdef HAS_SUN_SHADOWS
    float s = MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS));
    return lerp(s, 1, GetMainLightShadowFade(positionWS));
#else
    return 1;
#endif
}

#ifdef CDLOD_HEIGHT_INCLUDED
// Shadow of hills and mountains: walk towards the sun and see if the ground gets in the way.
float HillShadow(float3 positionWS, float lod)
{
    float s = 1, t = 12 * exp2(lod);
    for (int i = 0; i < 9; i++)
    {
        float3 p = positionWS + _SunDirection.xyz * t;
        int k = clamp((int)log2(max(t, 64.0) / 64.0) + 1, 1, 6);
        float h = SampleLevel(p.xz + _TerrainOrigin.xy, k);
        s = min(s, 0.6 + (p.y - h) / (t * 0.10 + 1));
        if (s <= 0) return 0;
        t *= 1.75;
    }
    return smoothstep(0, 1, saturate(s));
}
#endif
// For see-through things drawn after the clouds: how much of them shows past clouds that are really in front.
TEXTURE2D(_CloudsSeen);
SAMPLER(sampler_CloudsSeen);
float ShowsPastClouds(float3 positionWS, float3 cam, float2 screen)     // screen = 0..1
{
    float3 d = positionWS - cam;
    float len = length(d), y0 = min(cam.y, positionWS.y), y1 = max(cam.y, positionWS.y);
    float inLayer = max(0, min(y1, _CloudLayer.y) - max(y0, _CloudLayer.x)) / max(y1 - y0, 0.01);
    if (y1 - y0 < 1) inLayer = (cam.y > _CloudLayer.x && cam.y < _CloudLayer.y) ? 1 : 0;
    float clear = SAMPLE_TEXTURE2D_LOD(_CloudsSeen, sampler_CloudsSeen, screen, 0).a;
    return lerp(1, clear, saturate(inLayer * len / 400));
}

#endif
