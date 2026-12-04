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
        #include "GroundTextures.hlsl"

        struct Tree { float3 pos; uint data; };
        struct TreeVert { float4 pos, normal, uv; };
        TEXTURE2D_ARRAY(_PlantTex); SAMPLER(sampler_PlantTex);
        StructuredBuffer<Tree> _Trees;
        StructuredBuffer<TreeVert> _TreeVerts;
        int _VertsPerTree;

        static const float3 Colors[16] =
        {
            SRGB(0.275, 0.355, 0.180), SRGB(0.41, 0.36, 0.30),   // oak: leaf, trunk
            SRGB(0.38, 0.45, 0.23), SRGB(0.78, 0.76, 0.70),   // birch
            SRGB(0.25, 0.36, 0.21), SRGB(0.39, 0.31, 0.25),   // pine
            SRGB(0.22, 0.32, 0.23), SRGB(0.29, 0.23, 0.19),   // spruce
            SRGB(0.30, 0.385, 0.185), SRGB(0.50, 0.42, 0.31),   // palm
            SRGB(0.44, 0.47, 0.22), SRGB(0.36, 0.29, 0.22),   // acacia
            SRGB(0.31, 0.43, 0.25), SRGB(0.31, 0.43, 0.25),   // cactus
            SRGB(0.33, 0.38, 0.21), SRGB(0.35, 0.28, 0.20)    // shrub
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
            float3 uv : TEXCOORD6;                          // z = picture, -1 = none
        };

        Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
        {
            Tree t = _Trees[instance];
            uint kind = t.data & 7u;
            float size = 0.65 + 0.7 * ((t.data >> 8) & 0xFFu) / 255.0;
            float turn = ((t.data >> 16) & 0xFFu) / 255.0 * 6.2832;
            float random = (t.data >> 24) / 255.0;
            uint variant = (t.data >> 29) & 1u;
            TreeVert v = _TreeVerts[(kind + 8 * variant) * (uint)_VertsPerTree + id];

            float s, c;
            sincos(turn, s, c);
            float3 p = v.pos.xyz * size;
            p.xz *= 0.88 + 0.24 * ((t.data >> 25) & 15u) / 15.0;        // some are slim, some are wide
            p = float3(p.x * c - p.z * s, p.y, p.x * s + p.z * c);
            float3 n = float3(v.normal.x * c - v.normal.z * s, v.normal.y, v.normal.x * s + v.normal.z * c);

            // 0.0506213 fits a whole number of times into 4096 m, so origin moves do not show
            float sway = p.y * p.y * 0.0007;
            p.x += sin(_Time.y * 1.3 + t.pos.x * 0.0506213) * sway;
            p.z += cos(_Time.y * 1.1 + t.pos.z * 0.0506213) * sway;

            float quiver = v.uv.w * 0.05 * size;
            p += quiver * float3(sin(_Time.y * 3.1 + v.pos.x * 2 + random * 40), 0.7 * sin(_Time.y * 3.7 + v.pos.z * 2 + random * 40), sin(_Time.y * 2.7 + v.pos.y * 2 + random * 40));

            Varyings o;
            o.uv = v.uv.xyz;
            o.positionWS = t.pos + p;
            o.snow = 1 - smoothstep(0.3, 0.4, SampleClimate(t.pos.xz + _TerrainOrigin.xy, t.pos.y).x);
            o.shade = 1 - ((t.data >> 3) & 31u) / 31.0;
            o.positionCS = TransformWorldToHClip(o.positionWS - float3(0, EarthDrop(o.positionWS.xz, _TerrainCam.xz), 0));
            o.normalWS = n;
            o.leaf = ((uint)(v.normal.w + 0.5) & 1u) == 0 ? 1 : 0;
            o.color = Colors[(uint)(v.normal.w + 0.5) & 15u] * v.pos.w * (0.8 + 0.4 * random);
            // No two woods have the same green: some are more yellow, some darker and more blue
            if (o.leaf > 0.5)
            {
                float4 wood = SAMPLE_TEXTURE2D_LOD(_GroundNoise, sampler_TrilinearRepeat, t.pos.xz / 1024, 0);
                float hue = (frac(random * 7.3) - 0.5) * 1.1 + (wood.x - 0.5) * 2.0;
                o.color *= hue > 0 ? lerp(1, float3(1.28, 1.05, 0.82), min(hue, 1)) : lerp(1, float3(0.70, 0.83, 0.86), min(-hue, 1));
                o.color *= 0.84 + 0.26 * frac(random * 3.7) + (wood.y - 0.5) * 0.3;
            }
            return o;
        }

        // The picture: brightness, green, light through, shape. Cuts away the empty part.
        float4 Plant(float3 uv)
        {
            float4 c = float4(0.5, 0.35, 0.6, 1);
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
                float4 pic = Plant(i.uv);
                float bright = pic.r * 2;
                float3 n = normalize(i.normalWS + float3(0, 0.25 * i.leaf, 0));
                // Bumps from the picture's own light and dark
                [branch] if (i.uv.z > -0.5 && i.leaf < 0.5)
                {
                    float3 px3 = ddx(i.positionWS), py3 = ddy(i.positionWS);
                    float hx = ddx(bright), hy = ddy(bright), bump = 0.03;
                    float3 g = cross(py3, n) * hx + cross(n, px3) * hy;
                    float det = dot(px3, cross(py3, n));
                    float3 slope = g * sign(det) / max(abs(det), 1e-9) * bump;
                    n = normalize(n - slope / (1 + length(slope)) * saturate(1.5 - length(px3) * 12));
                }
                // Leaves: from dry wood to fresh green. Twigs inside are brown.
                i.color *= bright;
                if (i.leaf > 0.5) i.color = lerp(SRGB(0.36, 0.28, 0.20) * bright * 0.8, i.color * lerp(float3(0.86, 0.92, 0.95), float3(1.14, 1.06, 0.85), pic.g), smoothstep(0.0, 0.3, pic.g));
                float3 cam = GetCameraPositionWS();
                float3 sun = _SunColor.rgb * i.shade;
                [branch] if (i.shade > 0 && dot(i.positionWS - cam, i.positionWS - cam) < 1230.0 * 1230.0) sun *= NearShadow(i.positionWS + n * 0.15);
                float wrapped = saturate(dot(n, _SunDirection.xyz) * 0.75 + 0.25);          // soft light through leaves
                float3 look = normalize(i.positionWS - cam);
                float through = (pow(saturate(dot(look, _SunDirection.xyz)), 4) * 0.6 + 0.14 * saturate(dot(-n, _SunDirection.xyz) + 0.4)) * pic.b * i.leaf;
                float shine = i.leaf * 0.05 * pow(saturate(dot(n, normalize(_SunDirection.xyz - look))), 22) * bright;
                float3 ambient = AmbientAt(normalize(n + float3(0, 0.7 * i.leaf, 0)), i.positionCS.xy) * (1 + 0.35 * i.leaf * pic.b);      // light from the sky also shines through leaves
                #ifdef _SCREEN_SPACE_OCCLUSION
                ambient *= GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS)).indirectAmbientOcclusion;
                #endif
                // Clumps of leaves: light and dark specks
                float px = length(fwidth(i.positionWS));
                float2 q = i.positionWS.xz + i.positionWS.y * float2(0.8, -0.6);
                float speck = 0;
                [branch] if (i.uv.z < -0.5 && px < 0.6) speck = DetailNoise(q, 0.5) * saturate(1.2 - px * 4) + DetailNoise(q, 1) * saturate(1.2 - px * 2);
                i.color *= 1 + 0.22 * speck * i.leaf;
                float3 c = lerp(i.color, SRGB(0.9, 0.93, 0.96), _Wetness.y * 0.7 * saturate(n.y) * i.snow);
                float3 lit = c * (sun * (wrapped + through * float3(1.25, 1.15, 0.5)) + ambient) + sun * shine;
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

            struct Caster { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; };
            Caster ShadowVert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                Varyings v = Vert(id, instance);
                Caster o;
                o.uv = v.uv;
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(v.positionWS, v.normalWS, _LightDirection)));
                return o;
            }
            half4 Frag(Caster i) : SV_Target { Plant(i.uv); return 0; }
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
