Shader "Custom/Rocks"
{
    // Rocks placed by RockPlace.compute.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+5" }
        Cull Back

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "CDLODHeight.hlsl"
        #include "Biome.hlsl"
        #include "Atmosphere.hlsl"
        #include "Lamps.hlsl"
        #include "Rivers.hlsl"
        #include "GroundTextures.hlsl"

        struct Rock { float3 pos; float size; float3 up; uint data; float3 tint; float water; };
        struct RockVert { float3 pos, normal; };
        StructuredBuffer<Rock> _Rocks;
        StructuredBuffer<RockVert> _RockVerts;
        int _VertsPerRock;

        struct Varyings
        {
            precise float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 uv : TEXCOORD2;                          // place on the rock, in photos
            nointerpolation float4 tint : TEXCOORD3;        // w = how many metres one photo covers
            nointerpolation float4 more : TEXCOORD4;        // light, moss, snow, height of the water
            float high : TEXCOORD5;                         // height above the ground, in sizes of the rock
        };

        Varyings Rocky(uint id, uint instance, float grow)
        {
            Rock r = _Rocks[instance];
            RockVert v = _RockVerts[(r.data & 7u) * (uint)_VertsPerRock + id];
            float turn = ((r.data >> 3) & 255u) / 255.0 * 6.2832, random = (r.data >> 26) / 63.0, s, c;
            sincos(turn, s, c);
            float3 side = normalize(cross(r.up, float3(s, 0.1, c))), ahead = cross(side, r.up);
            float3 l = v.pos * grow;
            float lift = lerp(0.06, 0.20, frac(random * 5.7));                                      // the rest is in the ground
            float3 rel = (side * l.x + r.up * (l.y + lift) + ahead * l.z) * r.size;
            Varyings o;
            o.positionWS = r.pos + rel;
            o.positionCS = TransformWorldToHClip(o.positionWS - float3(0, EarthDrop(o.positionWS.xz, _TerrainCam.xz), 0));
            o.normalWS = side * v.normal.x + r.up * v.normal.y + ahead * v.normal.z;
            float tile = clamp(r.size * 1.5, 0.7, 4.0);
            o.uv = rel / tile + float3(random * 7.3, random * 3.9, turn * 1.7);
            o.tint = float4(r.tint, tile);
            o.more = float4(((r.data >> 11) & 31u) / 31.0, ((r.data >> 16) & 31u) / 31.0, ((r.data >> 21) & 31u) / 31.0, r.water);
            o.high = dot(rel, r.up) / max(r.size, 1e-3);
            return o;
        }

        Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID) { return Rocky(id, instance, 1); }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REALTIME_GI

            half4 Frag(Varyings i) : SV_Target
            {
                float3 cam = GetCameraPositionWS();
                float dist = distance(i.positionWS, cam), sharp = exp2(_GlobalMipBias.x);
                float3 dx = ddx(i.uv) * sharp, dy = ddy(i.uv) * sharp, n = normalize(i.normalWS);

                // The photo from three sides
                float3 k = pow(abs(n), 4);
                k /= k.x + k.y + k.z;
                Layer m = (Layer)0;
                float3 bend = 0;
                [branch] if (k.x > 0.04) { Layer a = ReadLayer(i.uv.zy, dx.zy, dy.zy, L_ROCK); m.color += a.color * k.x; m.height += a.height * k.x; bend += float3(0, a.slope.y, a.slope.x) * k.x; }
                [branch] if (k.y > 0.04) { Layer a = ReadLayer(i.uv.xz, dx.xz, dy.xz, L_ROCK); m.color += a.color * k.y; m.height += a.height * k.y; bend += float3(a.slope.x, 0, a.slope.y) * k.y; }
                [branch] if (k.z > 0.04) { Layer a = ReadLayer(i.uv.xy + 0.37, dx.xy, dy.xy, L_ROCK); m.color += a.color * k.z; m.height += a.height * k.z; bend += float3(a.slope.x, a.slope.y, 0) * k.z; }
                float3 c = lerp(dot(m.color, float3(0.3, 0.55, 0.15)), m.color, 0.55) * i.tint.rgb;
                float3 bumped = normalize(n + bend * 0.75);

                // Moss on top, snow
                float moss = i.more.y;
                [branch] if (moss > 0.02)
                {
                    Layer a = ReadLayer(i.uv.xz * 0.5, dx.xz * 0.5, dy.xz * 0.5, L_MOSSY);
                    float w = smoothstep(0.35, 0.75, n.y * 0.8 + moss * 0.6 + (m.height - 0.5) * 0.7 - 0.35) * saturate(moss * 1.6);
                    c = lerp(c, a.color * 1.1, w);
                }
                float snow = i.more.z * smoothstep(0.35, 0.65, bumped.y + (m.height - 0.5) * 0.3);
                c = lerp(c, SRGB(0.88, 0.90, 0.93), snow);

                // Wet and under water
                float below = i.more.w - i.positionWS.y, near = step(-1e5, i.more.w);
                float damp = near * saturate(1 - max(-below, 0) / 0.35);
                c *= 1 - 0.45 * damp;
                float wet = saturate(_Wetness.x + damp) * (1 - snow);
                c *= 1 - 0.4 * _Wetness.x * (1 - snow);
                [branch] if (near * below > 0) c = ThroughWater(c, below, i.more.w);

                // --- Light ---
                n = bumped;
                float facing = saturate(dot(n, _SunDirection.xyz)), shade = i.more.x;
                [branch] if (facing > 0 && shade > 0) shade *= dist < 1230 ? NearShadow(i.positionWS + normalize(i.normalWS) * 0.03) : 1; else shade = 0;
                float3 sun = _SunColor.rgb, ambient = AmbientAt(n, i.positionCS.xy);
                #ifdef _SCREEN_SPACE_OCCLUSION
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                ambient *= ao.indirectAmbientOcclusion; shade *= ao.directAmbientOcclusion;
                #endif
                ambient *= lerp(0.55, 1, smoothstep(-0.02, 0.22, i.high)) * lerp(0.80, 1.15, m.height);      // darker near the ground and in cracks
                float3 bounce = _SunColor.rgb * saturate(_SunDirection.y) * i.more.x * (0.07 * (1 - n.y) + 0.01) * BOUNCE_GUESS;     // from the sunny ground around
                float3 lit = c * (sun * facing * shade + ambient + bounce);
                [branch] if (_TrueSun.w > 0.01) lit += c * LampLight(i.positionWS, n);
                float3 view = normalize(cam - i.positionWS), hv = normalize(view + _SunDirection.xyz);
                float gloss = max(wet * 0.6, snow * 0.2) + 0.05, fres = 0.04 + 0.5 * pow(1 - saturate(dot(n, view)), 5);
                lit += gloss * fres * (sun * shade * facing * 6 * pow(saturate(dot(n, hv)), 50) + SkyColor(reflect(-view, n)) * 0.45 * wet);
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
                // Pushed away from the sun by a third of its size: the shadow on the ground stays the same, but the rock no
                // longer darkens its own sunny side (the shadow map is too coarse for small rocks).
                Varyings v = Rocky(id, instance, 1);
                float3 p = v.positionWS - _LightDirection * (_Rocks[instance].size * 0.35);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p, v.normalWS, _LightDirection)));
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
