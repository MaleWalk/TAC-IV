Shader "Custom/Wires"
{
    // Hanging power lines, and (_RODS) the steel of far pylons, poles and lamp posts.
    // Never thinner than a pixel: thin things fade instead of flickering.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-5" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="AfterClouds" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _RODS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CDLODHeight.hlsl"
            #include "Biome.hlsl"
            #include "Atmosphere.hlsl"

            struct Wire { float3 a, b; float sag, radius; };
            StructuredBuffer<Wire> _Wires;
            struct Part { float4 unit, offset, normal; };                  // rods: two ends, normal.x = half the width
            struct Item { float3 pos; float2 axis, halfSize; float height, roof, pitch; uint style, seed; };
            StructuredBuffer<Part> _Parts;
            StructuredBuffer<Item> _Items;
            float4 _ItemShift;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 line_ : TEXCOORD1;           // alpha, across -1..1, half the width in pixels, shade
                nointerpolation float3 color : TEXCOORD2;
            };

            float3 At(Wire w, float t)
            {
                float3 p = lerp(w.a, w.b, t);
                p.y -= 4 * t * (1 - t) * w.sag;
                return p;
            }

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                static const uint2 Corner[6] = { uint2(0, 0), uint2(1, 0), uint2(0, 1), uint2(0, 1), uint2(1, 0), uint2(1, 1) };
                uint2 k = Corner[id % 6u];
                float3 cam = GetCameraPositionWS(), p, ahead;
                float radius, fade = 1;
                Varyings o;
                #ifdef _RODS
                Item b = _Items[instance];
                b.pos += _ItemShift.xyz;
                float3 size = float3(b.halfSize.x, b.height, b.halfSize.y);
                Part e0 = _Parts[id / 6u * 2u], e1 = _Parts[id / 6u * 2u + 1u];
                float3 l0 = e0.unit.xyz * size + e0.offset.xyz, l1 = e1.unit.xyz * size + e1.offset.xyz, l = k.x ? l1 : l0, d = l1 - l0;
                float2 side = float2(b.axis.y, -b.axis.x);
                p = b.pos + float3(side.x * l.x + b.axis.x * l.z, l.y, side.y * l.x + b.axis.y * l.z);
                ahead = float3(side.x * d.x + b.axis.x * d.z, d.y, side.y * d.x + b.axis.y * d.z);
                radius = e0.normal.x;
                uint mat = (uint)(e0.unit.w + 0.5);
                o.color = mat == 2u ? (b.style == 7u ? SRGB(0.50, 0.52, 0.53) : SRGB(0.46, 0.48, 0.49)) : mat == 3u ? SRGB(0.36, 0.28, 0.21) : mat == 6u ? SRGB(0.34, 0.25, 0.21) : SRGB(0.58, 0.57, 0.54);
                // Solid shapes take over close by (Structures.shader), and the simple shape far away
                float away = length(b.pos - cam), far = b.style == 8u ? 1500.0 : e0.normal.y;
                fade = saturate((away - 130) / 90);
                if (b.style == 8u) fade *= saturate(4 - away / 450);
                else fade *= saturate(12 - away / 1000);
                #else
                Wire w = _Wires[instance];
                w.a += _ItemShift.xyz; w.b += _ItemShift.xyz;
                float t = (id / 6u + k.x) / 12.0;
                p = At(w, t);
                ahead = At(w, t + 0.02) - At(w, t - 0.02);
                radius = w.radius;
                o.color = SRGB(0.17, 0.17, 0.18);
                fade = saturate(2 - length(p - cam) / 2500.0);
                #endif
                p.y -= EarthDrop(p.xz, _TerrainCam.xz);
                float3 view = p - cam;
                float dist = length(view);
                float3 across = normalize(cross(ahead, view) + 1e-5);
                float pixel = 2 * dist / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);      // metres per pixel here
                float drawn = max(radius, pixel * 0.9) + pixel * 0.35;                         // a soft edge on both sides
                o.positionWS = p + across * ((k.y ? 1.0 : -1.0) * drawn) + (view / max(dist, 1)) * -0.02;
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.line_ = float4(saturate(radius / (pixel * 0.62)) * fade, (k.y ? 1.0 : -1.0), drawn / pixel, 1);
                // Looking straight along a rod it has no side to show
                o.line_.x *= saturate(length(cross(normalize(ahead + 1e-6), view / max(dist, 0.1))) * 30);
                if (fade <= 0) o.positionCS = float4(2, 2, 2, 1);
                #ifdef _RODS
                // Sunny side and shaded side of the steel
                float3 n = normalize(cross(across, normalize(ahead + 1e-6)));
                if (dot(n, view) > 0) n = -n;
                o.line_.w = saturate(dot(n, _SunDirection.xyz)) * 0.55 + 0.25;
                #else
                o.line_.w = 0.35;
                #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 cam = GetCameraPositionWS();
                float3 c = i.color * (_AmbientTop.rgb * 0.75 + _AmbientBottom.rgb * 0.25 + _SunColor.rgb * i.line_.w * CloudShadow(i.positionWS));
                float edge = saturate((1 - abs(i.line_.y)) * i.line_.z);
                float alpha = i.line_.x * edge * (1 - FogAmount(i.positionWS, cam)) * ShowsPastClouds(i.positionWS, cam, i.positionCS.xy / _ScaledScreenParams.xy);
                return half4(ApplyFog(c, i.positionWS, cam), alpha);
            }
            ENDHLSL
        }
    }
}
