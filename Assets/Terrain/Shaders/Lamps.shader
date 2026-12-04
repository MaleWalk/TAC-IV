Shader "Custom/Lamps"
{
    // The glow of street lamps, seen from any distance. Never smaller than a pixel, so far lamps do not flicker.
    // Far away fewer lamps are drawn, and those shine brighter. Rank = how long a lamp stays.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-4" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="AfterClouds" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CDLODHeight.hlsl"
            #include "Atmosphere.hlsl"
            #include "Lamps.hlsl"

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 color : TEXCOORD1; float2 at : TEXCOORD2; float near : TEXCOORD3; };

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                static const float2 Corner[6] = { float2(-1, -1), float2(-1, 1), float2(1, -1), float2(1, -1), float2(-1, 1), float2(1, 1) };
                Lamp l = _LampLights[instance];
                float3 p = l.pos + _ListShift.xyz;
                p.y -= EarthDrop(p.xz, _TerrainCam.xz);
                float3 view = GetCameraPositionWS() - p;
                float d = length(view);
                view /= max(d, 0.01);

                bool red = (l.info & 8u) != 0;                       // warning lights for aircraft blink slowly
                float level = clamp(log2(max(d, 1.0) / 3500.0), 0, 3), rank = l.info & 3u;
                float stays = rank >= 3 ? 1 : saturate(rank + 1 - level);
                float bright = stays * exp2(level * 0.8);

                float pixel = 2 * d / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);      // metres per pixel here
                float small = 1.5, radius = max(small, pixel * 1.6);
                bright *= max(small * small / (radius * radius), 0.07 * saturate(2 - d / 30000.0));

                // Seen from above the shade hides part of the lamp
                bright *= red ? (frac(_Time.y * 0.5 + instance * 0.37) < 0.5 ? 1.2 : 0.02) : lerp(1, 0.6, saturate(view.y));
                float3 right = normalize(cross(float3(0, 1, 0), view) + float3(1e-4, 0, 0)), up = cross(view, right);
                Varyings o;
                o.at = Corner[id % 6u];
                o.positionWS = p + view * 0.4 + (right * o.at.x + up * o.at.y) * (bright > 0 ? radius : 0);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.near = saturate(1.6 - pixel * 1.6 / small * 1.6);
                o.color = (red ? float3(1.0, 0.05, 0.02) : LampColor(l.info)) * (bright * 7.0 * _TrueSun.w);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float r = saturate(1 - dot(i.at, i.at));
                float3 cam = GetCameraPositionWS();
                float see = (1 - FogAmount(i.positionWS, cam)) * ShowsPastClouds(i.positionWS, cam, i.positionCS.xy / _ScaledScreenParams.xy);
                return half4(i.color * (lerp(pow(r, 4), 0.6 * pow(r, 40) + 0.05 * r * r * r, i.near) * see), 0);
            }
            ENDHLSL
        }
    }
}
