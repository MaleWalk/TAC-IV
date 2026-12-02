Shader "Custom/Trees"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "CDLODHeight.hlsl"
        #include "Biome.hlsl"
        #include "Atmosphere.hlsl"
        #include "Lamps.hlsl"

        struct Tree { float3 pos; uint data; };
        struct TreeVert { float4 pos, normal; };
        StructuredBuffer<Tree> _Trees;
        StructuredBuffer<TreeVert> _TreeVerts;
        int _VertsPerTree;

        static const float3 Colors[16] =
        {
            SRGB(0.27, 0.40, 0.17), SRGB(0.33, 0.26, 0.19),   // oak: leaf, trunk
            SRGB(0.38, 0.48, 0.21), SRGB(0.78, 0.76, 0.70),   // birch
            SRGB(0.20, 0.33, 0.19), SRGB(0.40, 0.28, 0.20),   // pine
            SRGB(0.16, 0.27, 0.21), SRGB(0.29, 0.23, 0.19),   // spruce
            SRGB(0.30, 0.46, 0.17), SRGB(0.50, 0.42, 0.31),   // palm
            SRGB(0.44, 0.47, 0.22), SRGB(0.36, 0.29, 0.22),   // acacia
            SRGB(0.31, 0.43, 0.25), SRGB(0.31, 0.43, 0.25),   // cactus
            SRGB(0.40, 0.43, 0.23), SRGB(0.35, 0.28, 0.20)    // shrub
        };

        struct Varyings
        {
            precise float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 color : TEXCOORD2;
            float shade : TEXCOORD3;
            float snow : TEXCOORD4;
            float leaf : TEXCOORD5;
        };

        Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
        {
            Tree t = _Trees[instance];
            uint kind = t.data & 7u;
            float size = 0.65 + 0.7 * ((t.data >> 8) & 0xFFu) / 255.0;
            float turn = ((t.data >> 16) & 0xFFu) / 255.0 * 6.2832;
            float random = (t.data >> 24) / 255.0;
            TreeVert v = _TreeVerts[kind * (uint)_VertsPerTree + id];

            float s, c;
            sincos(turn, s, c);
            float3 p = v.pos.xyz * size;
            p = float3(p.x * c - p.z * s, p.y, p.x * s + p.z * c);
            float3 n = float3(v.normal.x * c - v.normal.z * s, v.normal.y, v.normal.x * s + v.normal.z * c);

            // 0.0506213 fits a whole number of times into 4096 m, so origin moves do not show
            float sway = p.y * p.y * 0.0007;
            p.x += sin(_Time.y * 1.3 + t.pos.x * 0.0506213) * sway;
            p.z += cos(_Time.y * 1.1 + t.pos.z * 0.0506213) * sway;

            Varyings o;
            o.positionWS = t.pos + p;
            o.snow = 1 - smoothstep(0.3, 0.4, SampleClimate(t.pos.xz + _TerrainOrigin.xy, t.pos.y).x);
            o.shade = 1 - ((t.data >> 3) & 31u) / 31.0;
            o.positionCS = TransformWorldToHClip(o.positionWS - float3(0, EarthDrop(o.positionWS.xz, _TerrainCam.xz), 0));
            o.normalWS = n;
            o.leaf = ((uint)(v.normal.w + 0.5) & 1u) == 0 ? 1 : 0;
            o.color = Colors[(uint)(v.normal.w + 0.5) & 15u] * v.pos.w * (0.8 + 0.4 * random);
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REALTIME_GI
            Varyings VertLit(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                Varyings o = Vert(id, instance);
                o.shade *= CloudShadow(o.positionWS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS + float3(0, 0.25, 0));
                float3 cam = GetCameraPositionWS();
                float3 sun = _SunColor.rgb * i.shade;
                [branch] if (i.shade > 0 && dot(i.positionWS - cam, i.positionWS - cam) < 1230.0 * 1230.0) sun *= NearShadow(i.positionWS + n * 0.15);
                float wrapped = saturate(dot(n, _SunDirection.xyz) * 0.75 + 0.25);          // soft light through leaves
                float through = pow(saturate(dot(normalize(i.positionWS - cam), _SunDirection.xyz)), 4) * 0.35;
                float3 ambient = AmbientAt(n, i.positionCS.xy);
                #ifdef _SCREEN_SPACE_OCCLUSION
                ambient *= GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS)).indirectAmbientOcclusion;
                #endif
                // Clumps of leaves: light and dark specks
                float px = length(fwidth(i.positionWS));
                float2 q = i.positionWS.xz + i.positionWS.y * float2(0.8, -0.6);
                float speck = 0;
                [branch] if (px < 0.6) speck = DetailNoise(q, 0.5) * saturate(1.2 - px * 4) + DetailNoise(q, 1) * saturate(1.2 - px * 2);
                i.color *= 1 + 0.22 * speck * i.leaf;
                float3 c = lerp(i.color, SRGB(0.9, 0.93, 0.96), _Wetness.y * 0.7 * saturate(n.y) * i.snow);
                float3 lit = c * (sun * (wrapped + through) + ambient);
                [branch] if (_TrueSun.w > 0.01) lit += c * LampLight(i.positionWS, n);
                return half4(ApplyFog(lit, i.positionWS, cam), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment Frag
            float3 _LightDirection;

            float4 ShadowVert(uint id : SV_VertexID, uint instance : SV_InstanceID) : SV_POSITION
            {
                Varyings v = Vert(id, instance);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(v.positionWS, v.normalWS, _LightDirection)));
            }
            half4 Frag() : SV_Target { return 0; }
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
            half4 Frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
