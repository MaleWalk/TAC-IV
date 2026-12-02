Shader "Custom/River"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-9" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CDLODHeight.hlsl"
            #include "Biome.hlsl"
            #include "Atmosphere.hlsl"

            struct Piece
            {
                float2 a, b, sideA, sideB;
                float levelA, levelB, halfA, halfB, distance, fadeA, fadeB, slopeA, slopeB;
            };
            StructuredBuffer<Piece> _Pieces;
            float _WaveTime;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 flow : TEXCOORD1;       // across, along (metres), slope, fade
            };

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                static const float2 corner[6] = { float2(0, -1), float2(1, -1), float2(0, 1), float2(0, 1), float2(1, -1), float2(1, 1) };
                Piece p = _Pieces[instance];
                float2 c = corner[id];
                float wide = lerp(p.halfA, p.halfB, c.x) + 4.0;             // the edges hide under the banks
                float2 xz = lerp(p.a, p.b, c.x) + lerp(p.sideA, p.sideB, c.x) * (wide * c.y);
                float len = length(p.b - p.a);

                Varyings o;
                o.positionWS = float3(xz.x, lerp(p.levelA, p.levelB, c.x), xz.y);
                o.flow = float4(wide * c.y, p.distance + len * c.x, lerp(p.slopeA, p.slopeB, c.x), lerp(p.fadeA, p.fadeB, c.x));
                // Far ground is simplified, so lift far water a little to keep it in sight
                float away = length(xz - _TerrainCam.xz);
                float3 drawn = o.positionWS + float3(0, max(0, away - 300) * 0.0010 - EarthDrop(xz, _TerrainCam.xz), 0);
                o.positionCS = TransformWorldToHClip(drawn);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 cam = GetCameraPositionWS();
                float dist = length(i.positionWS - cam);
                float bottom = SampleHeight(i.positionWS.xz + _TerrainOrigin.xy, log2(max(dist, 400) / 400));
                float depth = i.positionWS.y - bottom;
                depth = max(depth, saturate((dist - 800) / 1500) * 1.5);       // far ground is too simple to show the bed

                // Ripples carried downstream. Two layers take turns so they never stretch.
                float slope = saturate(i.flow.z * 12), speed = 2.0;      // one speed, or the pattern would tear
                float2 q = float2(i.flow.x, i.flow.y - _WaveTime * speed);
                float e = 0.4;
                float fine = saturate(1 - dist / 400);
                #define RIP(v) (DetailNoise(v, 4) * 0.6 + DetailNoise((v) * float2(1, 1) + _WaveTime * 0.3, 2) * 0.3 * fine + DetailNoise(v, 1) * 0.15 * fine)
                float r0 = RIP(q);
                float2 grad = float2(RIP(q + float2(e, 0)) - r0, RIP(q + float2(0, e)) - r0) / e;
                grad *= (0.10 + 0.25 * slope) * saturate(1.2 - dist / 2500);
                float3 n = normalize(float3(-grad.x, 1, -grad.y));
                float3 view = normalize(cam - i.positionWS);

                float3 sun = _SunColor.rgb * CloudShadow(i.positionWS) * NearShadow(i.positionWS) * HillShadow(i.positionWS, 1);
                float3 light = sun * saturate(_SunDirection.y) * 0.45 + _AmbientTop.rgb;
                float3 water = lerp(SRGB(0.40, 0.47, 0.40), SRGB(0.11, 0.24, 0.25), 1 - exp(-max(depth, 0) * 0.6)) * light * 0.8;

                float fresnel = 0.02 + 0.98 * pow(1 - saturate(dot(n, view)), 5) * 0.8;
                float3 r = reflect(-view, n);
                r.y = abs(r.y);
                float3 color = lerp(water, SkyColor(r), saturate(fresnel));
                float nh = saturate(dot(n, normalize(view + _SunDirection.xyz)));
                color += sun * pow(nh, 400) * 2 * (0.1 + fresnel);

                float foam = smoothstep(0.5, 1.1, r0 * 0.5 + saturate(i.flow.z * 3.5)) * 0.7;                     // rapids
                foam = max(foam, (1 - smoothstep(0.05, 0.35, depth)) * 0.25);
                color = lerp(color, SRGB(0.9, 0.94, 0.95) * light, foam);

                float alpha = saturate(max(max(1 - exp(-max(depth, 0) * 1.6), fresnel), foam)) * smoothstep(0.0, 0.15, depth) * i.flow.w;
                return half4(ApplyFog(color, i.positionWS, cam), alpha);
            }
            ENDHLSL
        }
    }
}
