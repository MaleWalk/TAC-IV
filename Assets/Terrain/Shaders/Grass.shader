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
            int _BladeVerts;          // 9 up close, 3 far away
            float _Widen;

            struct Varyings
            {
                precise float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 color : TEXCOORD2;
                float shade : TEXCOORD3;
            };

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                Tuft g = _Tufts[instance];
                uint kind = g.data & 255u, random = g.data >> 8;
                uint blade = id / (uint)_BladeVerts, k = id % (uint)_BladeVerts;

                // side (-1..1) and height (0..1) along the blade
                static const float2 Near[9] = { float2(-1, 0), float2(1, 0), float2(-0.7, 0.5), float2(-0.7, 0.5), float2(1, 0), float2(0.7, 0.5), float2(-0.7, 0.5), float2(0.7, 0.5), float2(0, 1) };
                static const float2 Far[3] = { float2(-1, 0), float2(1, 0), float2(0, 1) };
                float2 b = _BladeVerts == 9 ? Near[k] : Far[k];

                float height = kind == 1 ? 0.75 : kind == 2 ? 0.6 : kind == 3 ? 0.42 : 0.34;
                float width = (kind == 2 ? 0.075 : kind == 1 ? 0.018 : 0.022) * _Widen;
                float lean = kind == 2 ? 1.1 : kind == 1 ? 0.35 : 0.45;
                float a = g.turn + blade * (kind == 2 ? 1.57 : 2.4) + random;
                float2 dir = float2(cos(a), sin(a)), side = float2(-dir.y, dir.x);
                bool petal = kind == 3 && blade == 0;                 // one blade of a flower carries the bloom
                float tall = height * g.size * (0.75 + 0.25 * frac(blade * 0.618 + random * 0.31));
                if (petal) tall = height * g.size * 1.1;

                float up = b.y * tall, out1 = b.y * b.y * lean * tall;
                float3 p = float3(dir.x, 0, dir.y) * (0.05 * g.size + out1);
                p.y = up * (kind == 2 ? 1 - 0.45 * b.y * b.y : 1);
                float w = width * (0.6 + 0.4 * g.size);
                if (kind == 2 && k > 1) w *= 1.5;
                if (petal && b.y > 0.4) w = 0.05;
                p.xz += side * (b.x * w);
                if (petal && b.y > 0.9) p.y -= 0.03;

                float gust = sin(_Time.y * 1.7 + g.pos.x * 0.20248546 + g.pos.z * 0.10124273) + 0.5 * sin(_Time.y * 3.9 + g.pos.x * 0.80994186);
                p.xz += gust * 0.05 * b.y * b.y * tall * 2;
                p.y += dot(p.xz, g.slope);

                Varyings o;
                o.positionWS = g.pos + p;
                o.positionCS = TransformWorldToHClip(o.positionWS - float3(0, EarthDrop(o.positionWS.xz, _TerrainCam.xz), 0));
                o.normalWS = normalize(float3(-g.slope.x, 1, -g.slope.y) + float3(dir.x, 0, dir.y) * 0.25 * b.y);
                float3 c = g.color * (kind == 2 ? float3(0.75, 1.05, 0.7) : kind == 1 ? float3(1.15, 1.08, 0.85) : 1);
                c *= lerp(0.55, 1.2, b.y);
                if (petal && b.y > 0.4)
                {
                    uint f = random & 3u;
                    c = f == 0 ? SRGB(0.90, 0.85, 0.30) : f == 1 ? SRGB(0.88, 0.87, 0.85) : f == 2 ? SRGB(0.60, 0.42, 0.75) : SRGB(0.80, 0.25, 0.22);
                }
                o.color = lerp(c, SRGB(0.8, 0.83, 0.87), _Wetness.y * 0.6 * b.y);
                o.shade = g.shade;
                return o;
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
                float3 n = normalize(i.normalWS), cam = GetCameraPositionWS();
                float3 sun = _SunColor.rgb * i.shade * NearShadow(i.positionWS);
                float through = 0.3 * pow(saturate(dot(normalize(i.positionWS - cam), _SunDirection.xyz)), 3);
                float3 lit = i.color * (sun * (saturate(dot(n, _SunDirection.xyz)) + through) + AmbientAt(n, i.positionCS.xy) + _SunColor.rgb * _SunDirection.y * i.color * (0.12 * BOUNCE_GUESS));
                [branch] if (_TrueSun.w > 0.01) lit += i.color * LampLight(i.positionWS, n);
                lit *= 1 - 0.3 * _Wetness.x;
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
            half4 Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { return half4(i.normalWS, 0); }
            ENDHLSL
        }
    }
}
