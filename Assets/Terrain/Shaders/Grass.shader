Shader "Custom/Grass"
{
    // Grass, ferns and flowers. Each tuft is built from blades in the vertex shader.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+20" }
        Cull Off

        HLSLINCLUDE
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CDLODHeight.hlsl"
            #include "Biome.hlsl"
            #include "Atmosphere.hlsl"
        #include "Lamps.hlsl"

            struct Tuft { float3 pos; float2 slope; float shade, size; float3 color; uint data; float turn; };
            StructuredBuffer<Tuft> _Tufts;
            float _Cards;             // 0 = blades up close, 1 = cards with a picture
            TEXTURE2D_ARRAY(_PlantTex); SAMPLER(sampler_PlantTex);

            struct Varyings
            {
                precise float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 color : TEXCOORD2;
                float shade : TEXCOORD3;
                float4 uv : TEXCOORD4;                 // z = picture, -1 = none, w = height 0..1
            };

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                Tuft g = _Tufts[instance];
                uint kind = g.data & 255u, random = (g.data >> 8) & 255u;
                float wide = (g.data >> 16) * 0.125;                    // spacing of this ring in metres
                float3 p, c = g.color;
                float3 n = 0;
                float tip, away = distance(g.pos, GetCameraPositionWS()), far = smoothstep(18, 90, away);
                float4 uv = float4(0, 0, -1, 0);
                static const float2 Corner[6] = { float2(-1, 0), float2(-1, 1), float2(1, 0), float2(1, 0), float2(-1, 1), float2(1, 1) };
                float bushy = 0.75 + 0.5 * frac(random * 0.618);

                if (_Cards > 0.5)
                {
                    float2 k = Corner[id % 6];
                    float a = g.turn + (id / 6) * 1.5708 + random;
                    float2 dir = float2(cos(a), sin(a));
                    float tall = (kind == 1 ? 0.95 : kind == 2 ? 0.55 : 0.42) * g.size, broad = tall * (kind == 1 ? 0.4 : 0.55) * (1 + 0.8 * far);
                    p = float3(dir.x, 0, dir.y) * (k.x * broad);
                    p.y = k.y * tall * bushy;
                    p.xz += float2(-dir.y, dir.x) * (k.y * 0.12 * tall * (id < 6 ? 1 : -1));
                    uv = float4(k.x * 0.5 + 0.5, k.y * 0.985 + 0.005, kind == 1 ? 13 : 12, k.y);
                    tip = k.y;
                    c *= lerp(lerp(0.75, 1.12, k.y), 1, far);                  // dark between the roots, like the blades
                    n = float3(dir.x, 0, dir.y) * k.x * 0.3;
                    if (kind == 1) c *= float3(1.12, 1.05, 0.85);
                    else if (kind == 2) c *= float3(0.82, 0.86, 0.7);
                }
                else
                {
                    uint blade = id / 15, k = id % 15;
                    float r = frac(blade * 0.618 + random * 0.137), r2 = frac(blade * 0.377 + random * 0.731);
                    float a = g.turn + blade * 2.4 + random;
                    float2 dir = float2(cos(a), sin(a)), side = float2(-dir.y, dir.x);
                    bool fern = kind == 2, bloom = kind == 3 && blade < 2 && k >= 9;
                    // side (-1..1) and height (0..1) along the blade: two squares and a tip
                    float2 b = k < 6 ? float2(Corner[k].x, Corner[k].y * 0.38) : k < 12 ? float2(Corner[k - 6].x, 0.38 + Corner[k - 6].y * 0.34) : float2(k == 12 ? -1 : k == 13 ? 0 : 1, k == 13 ? 1 : 0.72);
                    if (kind == 3 && blade < 2 && k < 9) b = k < 6 ? float2(Corner[k].x, Corner[k].y * 0.6) : float2(k == 6 ? -1 : k == 7 ? 0 : 1, k == 7 ? 1 : 0.6);
                    if (fern && blade > 6) b = 0;
                    float tall = (kind == 1 ? 0.8 : fern ? 0.75 : 0.36) * g.size * (0.55 + 0.6 * r);
                    if (kind == 3 && blade < 2) tall = 0.5 * g.size * (0.8 + 0.4 * r);
                    float lean = fern ? 1.0 : 0.25 + 0.75 * r2;
                    float w = fern ? tall * 0.24 : (kind == 1 ? 0.0055 : 0.0065) * (0.7 + 0.6 * r2) * (1 + g.size);
                    float taper = fern ? 1 : 1 - b.y * b.y * 0.85;
                    float2 root = dir * (fern ? 0.03 : 0.10 * sqrt(r)) + side * ((r2 - 0.5) * 0.16 * (fern ? 0 : 1));
                    // A curve: rises, then bends over
                    float over = lean * b.y * b.y;
                    p = float3(0, tall * b.y * (1 - 0.38 * over), 0);
                    p.xz = root + dir * (tall * over * 0.75) + side * (b.x * w * taper);
                    p.y += fern ? 0 : abs(b.x) * w * 0.6;                        // a fold along the middle
                    tip = b.y;
                    n = float3(side.x, 0, side.y) * b.x * 0.35 + float3(dir.x, 0, dir.y) * 0.3 * b.y;
                    if (fern) { uv = float4(b.x * 0.5 + 0.5, b.y * 0.985 + 0.005, 14, b.y); c *= float3(0.82, 0.86, 0.7); }
                    else
                    {
                        uv = float4(0, 0, -1, b.y);
                        float dry = frac(blade * 0.754 + random * 0.31);
                        if (dry > 0.93) c = lerp(c, SRGB(0.58, 0.53, 0.34), 0.5);   // dead blades
                        c *= (0.82 + 0.36 * r) * (kind == 1 ? float3(1.1, 1.04, 0.85) : 1);
                        c *= lerp(0.5, 1.2, smoothstep(0, 0.85, b.y));            // dark between the roots
                    }
                    if (bloom)
                    {
                        float2 q = float2(Corner[k - 9].x, Corner[k - 9].y * 2 - 1);
                        float size = 0.028 * (0.8 + 0.5 * r);
                        p = float3(0, tall * (1 - 0.38 * lean), 0); p.xz = root + dir * (tall * lean * 0.75) + (side * q.x + dir * q.y) * size; p.y += q.y * size * -0.4;
                        uv = float4(q * 0.5 + 0.5, 15, 1);
                        uint f = random & 3u;
                        c = f == 0 ? SRGB(0.88, 0.78, 0.25) : f == 1 ? SRGB(0.86, 0.85, 0.82) : f == 2 ? SRGB(0.58, 0.43, 0.72) : SRGB(0.85, 0.55, 0.62);
                    }
                }

                float gust = sin(_Time.y * 1.7 + g.pos.x * 0.20248546 + g.pos.z * 0.10124273) + 0.5 * sin(_Time.y * 3.9 + g.pos.x * 0.80994186) + 0.25 * sin(_Time.y * 6.1 + random);
                p.xz += float2(1, 0.55) * gust * 0.09 * tip * tip * max(p.y, 0);
                p.y += dot(p.xz, g.slope);

                if (uv.z < 14.5) c = lerp(lerp(dot(c, float3(0.35, 0.5, 0.15)), c, 0.86) * float3(1.06, 1, 0.9), c, far);      // a calmer green
                Varyings o;
                o.positionWS = g.pos + p;
                o.positionCS = TransformWorldToHClip(o.positionWS - float3(0, EarthDrop(o.positionWS.xz, _TerrainCam.xz), 0));
                o.normalWS = normalize(float3(-g.slope.x, 1, -g.slope.y) + n);
                o.color = lerp(c, SRGB(0.8, 0.83, 0.87), _Wetness.y * 0.6 * tip);
                o.shade = g.shade;
                o.uv = uv;
                return o;
            }

            float4 Plant(float4 uv)
            {
                float4 c = float4(0.5, 0.6, 0.7, 1);
                float2 dx = ddx(uv.xy), dy = ddy(uv.xy);
                [branch] if (uv.z > -0.5)
                {
                    c = SAMPLE_TEXTURE2D_ARRAY_GRAD(_PlantTex, sampler_PlantTex, uv.xy, round(uv.z), dx, dy);
                    clip(c.a - 0.4);
                }
                return c;
            }

        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex VertLit
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _REALTIME_GI
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            Varyings VertLit(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                Varyings o = Vert(id, instance);
                o.shade *= CloudShadow(o.positionWS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float4 pic = Plant(i.uv);
                float far = smoothstep(18, 90, distance(i.positionWS, GetCameraPositionWS()));      // far away it takes the colour of the ground
                i.color *= lerp(pic.r * 2, 1, far * 0.8);
                if (i.uv.z > 14.5) i.color = lerp(SRGB(0.75, 0.55, 0.12), i.color, smoothstep(0.2, 0.6, pic.g));      // yellow middle of a flower
                else if (i.uv.z > -0.5) i.color *= lerp(lerp(float3(1.2, 1.02, 0.72), float3(0.94, 1.02, 0.95), smoothstep(0.1, 0.6, pic.g)), 1, far * 0.8);
                float3 n = normalize(i.normalWS), cam = GetCameraPositionWS();
                float3 look = normalize(i.positionWS - cam);
                float3 sun = _SunColor.rgb * i.shade * NearShadow(i.positionWS);
                float through = 0.45 * pow(saturate(dot(look, _SunDirection.xyz)), 3) * i.uv.w;
                float shine = 0.06 * pow(saturate(dot(n, normalize(_SunDirection.xyz - look))), 18) * i.uv.w;
                float3 lit = i.color * (sun * (saturate(dot(n, _SunDirection.xyz)) + through * float3(1.2, 1.1, 0.5)) + AmbientAt(n, i.positionCS.xy) + _SunColor.rgb * _SunDirection.y * i.color * (0.12 * BOUNCE_GUESS));
                [branch] if (_TrueSun.w > 0.01) lit += i.color * LampLight(i.positionWS, n);
                lit = lit * (1 - 0.3 * _Wetness.x) + sun * shine * (1 + _Wetness.x);
                return half4(ApplyFog(lit, i.positionWS, cam), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { Plant(i.uv); return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { Plant(i.uv); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
