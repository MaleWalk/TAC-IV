Shader "Custom/CDLODTerrain"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "CDLODHeight.hlsl"
        #include "Biome.hlsl"
        #include "Atmosphere.hlsl"
        #include "Roads.hlsl"
        #include "Lamps.hlsl"

        struct NodeData { float2 offset; float size, lod, morphStart, morphEnd; };
        StructuredBuffer<NodeData> _Nodes;

        struct Varyings
        {
            precise float4 positionCS : SV_POSITION;      // same in every pass, to the last bit
            float3 positionWS : TEXCOORD0;
            float lod : TEXCOORD1;
        };

        Varyings Vert(float3 grid : POSITION, uint id : SV_InstanceID)
        {
            NodeData n = _Nodes[id];
            float cell = n.size / 64.0;
            float2 p = n.offset + grid.xz * cell;
            float3 d = float3(p.x - _TerrainCam.x, _TerrainCam.y, p.y - _TerrainCam.z);
            float morph = saturate((length(d) - n.morphStart) / (n.morphEnd - n.morphStart));
            float2 odd = frac(grid.xz * 0.5) * 2.0;
            p -= odd * cell * morph;         // slide odd vertices onto the coarser grid

            Varyings o;
            o.lod = n.lod + morph;
            float h = SampleHeight(p + _TerrainOrigin.xy, o.lod);
            if (o.lod < 2) h += Detail(p, o.lod) * RoadDetail(p);
            o.positionWS = float3(p.x, h, p.y);
            o.positionCS = TransformWorldToHClip(o.positionWS - float3(0, EarthDrop(p, _TerrainCam.xz), 0));
            return o;
        }

        float3 TerrainNormal(float2 p, float lod)
        {
            float2 t = p + _TerrainOrigin.xy;
            float e = 2.0 * exp2(clamp(lod - 1.0, 0.0, 10.0));
            float gx = (SampleHeight(t + float2(e, 0), lod) - SampleHeight(t - float2(e, 0), lod)) / (2 * e);
            float gz = (SampleHeight(t + float2(0, e), lod) - SampleHeight(t - float2(0, e), lod)) / (2 * e);
            if (lod < 2)
            {
                float smooth = RoadDetail(p);
                if (smooth > 0)
                {
                    float b = Detail(p, lod);
                    gx += (Detail(p + float2(0.5, 0), lod) - b) * 2 * smooth;
                    gz += (Detail(p + float2(0, 0.5), lod) - b) * 2 * smooth;
                }
            }
            return normalize(float3(-gx, 1, -gz));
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

            struct Lit
            {
                precise float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float lod : TEXCOORD1;
                float4 slow : TEXCOORD2;        // hill shadow, cloud shadow, broad colour patches, rock layer wobble
                float4 climate : TEXCOORD3;       // temperature, wetness, forest patches, forest edge
            };

            // Things that change slowly over the ground are worked out per corner, not per pixel.
            Lit VertLit(float3 grid : POSITION, uint id : SV_InstanceID)
            {
                Varyings v = Vert(grid, id);
                Lit o;
                o.positionCS = v.positionCS; o.positionWS = v.positionWS; o.lod = v.lod;
                float2 p = v.positionWS.xz;
                float dist = length(v.positionWS - GetCameraPositionWS());
                o.slow.x = HillShadow(v.positionWS, v.lod);
                o.slow.y = CloudShadow(v.positionWS);
                o.slow.z = DetailNoise(p, 256) * 0.35 + DetailNoise(p, 64) * 0.3 * saturate(1 - dist / 8000);
                o.slow.w = DetailNoise(p, 512) * 3;
                o.climate.xyz = SampleClimate(p + _TerrainOrigin.xy, v.positionWS.y);
                o.climate.w = DetailNoise(p, 128) * 0.10;
                return o;
            }

            half4 Frag(Lit i) : SV_Target
            {
                float2 p = i.positionWS.xz;
                float y = i.positionWS.y;
                float3 n = TerrainNormal(p, i.lod);
                float steep = 1 - n.y;
                float dist = length(i.positionWS - GetCameraPositionWS());

                // Colour variation, with small grain only up close
                float near = saturate(1 - dist / 600), mid = saturate(1 - dist / 6000);
                float grain = i.slow.z;
                [branch] if (mid > 0) grain += DetailNoise(p, 16) * 0.25 * mid;
                [branch] if (near > 0) grain += (DetailNoise(p, 4) * 0.25 + DetailNoise(p, 1) * 0.25) * near;
                float tiny = saturate(1 - dist / 80);
                [branch] if (tiny > 0) grain += DetailNoise(p, 0.25) * 0.2 * tiny;

                float3 cl = i.climate.xyz;
                float forest = ForestFrom(i.climate.w + (mid > 0 ? DetailNoise(p, 32) * 0.05 * mid : 0), cl, y) * (1 - smoothstep(0.22, 0.34, steep));
                float3 c = GroundColor(cl);
                c = lerp(c, CanopyColor(cl), forest * lerp(0.95, 0.65, near));
                float built = BuiltUp(p + _TerrainOrigin.xy) * (1 - forest);
                c = lerp(c, SRGB(0.50, 0.49, 0.46) * (1 + grain * 0.15), smoothstep(0.35, 0.75, built + grain * 0.12) * 0.75);

                float3 rock = lerp(SRGB(0.47, 0.45, 0.43), SRGB(0.62, 0.48, 0.36), smoothstep(0.55, 0.75, cl.x) * (1 - smoothstep(0.3, 0.5, cl.y)));
                rock *= 1 + 0.06 * sin(y * 0.025 + i.slow.w + grain * 2) * mid;               // rock layers
                float rocky = smoothstep(0.16, 0.30, steep + grain * 0.05);
                rocky = max(rocky, (1 - smoothstep(0.07, 0.15, cl.x + grain * 0.03)) * 0.7);
                c = lerp(c, rock, rocky);
                float snow = (1 - smoothstep(0.0, 0.06, cl.x + grain * 0.04 - _Wetness.y * 0.28)) * (1 - smoothstep(0.28, 0.45, steep));
                c = lerp(c, SRGB(0.70, 0.74, 0.79), snow);

                // Beach and sea bed
                c = lerp(SRGB(0.76, 0.69, 0.54), c, smoothstep(_Beach.x, _Beach.y, y - _SeaLevel + grain * _Beach.x));
                c *= lerp(0.55, 1, smoothstep(-1.0, 0.8, y - _SeaLevel));   // wet sand
                c *= 1 + grain * 0.22;

                float px = max(max(length(ddx(p)), length(ddy(p))), 0.02);
                float road = PaintRoads(p, px, grain, snow, c);
                forest *= 1 - road;

                float wet = _Wetness.x * (1 - snow);
                c *= 1 - 0.4 * wet;

                float3 cam = GetCameraPositionWS();
                float3 sun = _SunColor.rgb * i.slow.y;
                float facing = saturate(dot(n, _SunDirection.xyz));
                float shade = i.slow.x;
                [branch] if (facing > 0 && shade > 0) shade *= dist < 1230 ? NearShadow(i.positionWS) : 1; else shade = 0;
                float3 ambient = AmbientAt(n, i.positionCS.xy);
                #ifdef _SCREEN_SPACE_OCCLUSION
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                ambient *= ao.indirectAmbientOcclusion; shade *= ao.directAmbientOcclusion;
                #endif
                // Under far trees the ground is darker; near trees cast real shadows
                ambient *= 1 - 0.35 * forest;
                float3 bounce = _SunColor.rgb * _SunDirection.y * c * (0.12 * BOUNCE_GUESS);                   // light from the ground around
                float3 lit = c * (sun * facing * shade + ambient + bounce);

                [branch] if (_TrueSun.w > 0.01) lit += c * (LampLight(i.positionWS, n) + float3(1.0, 0.75, 0.48) * (1.0 * RoadIsLit * LampsFar(i.positionWS)));

                // Shine on wet ground and snow
                float3 view = normalize(cam - i.positionWS), hv = normalize(view + _SunDirection.xyz);
                float gloss = max(wet * 0.6, snow * 0.25);
                float fres = 0.04 + 0.5 * pow(1 - saturate(dot(n, view)), 5);
                [branch] if (gloss > 0.001) lit += gloss * fres * (sun * shade * facing * 6 * pow(saturate(dot(n, hv)), 60) + SkyColor(reflect(-view, n)) * 0.5);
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
            #pragma multi_compile_fragment _ _TUNNELS
            half4 Frag(Varyings i) : SV_Target
            {
                #ifdef _TUNNELS
                if (TunnelCut(i.positionWS)) discard;
                #endif
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _TUNNELS
            half4 Frag(Varyings i) : SV_Target
            {
                #ifdef _TUNNELS
                if (TunnelCut(i.positionWS)) discard;
                #endif
                return half4(TerrainNormal(i.positionWS.xz, i.lod), 0);
            }
            ENDHLSL
        }
    }
}
