Shader "Custom/Ocean"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }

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

            #define WAVES 28
            #define BIG_WAVES 12
            float4 _Waves[WAVES];       // kx, kz, height, speed
            float _WaveTime, _Roughness;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 flat : TEXCOORD1;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                float3 p = TransformObjectToWorld(positionOS);
                float2 xz = p.xz;
                float spacing = max(0.5, length(positionOS.xz) * 0.0395);   // gap between rings here
                float away = length(positionOS.xz);
                float shore = SampleHeight(xz + _TerrainOrigin.xy, log2(max(away, 400) / 400));
                float calm = smoothstep(0, 10, p.y - shore);               // waves die down in shallow water
                for (int i = 0; i < BIG_WAVES; i++)
                {
                    float4 w = _Waves[i];
                    float k = length(w.xy);
                    float fade = saturate(2.0 - spacing * k * 0.65);       // drop waves too small for the mesh
                    if (fade <= 0) continue;
                    float s, c;
                    sincos(dot(w.xy, xz) - w.w * _WaveTime, s, c);
                    float h = w.z * _Roughness * fade * calm;
                    p.y += h * s;
                    p.xz += w.xy / k * (h * c * 0.8);                      // sharpens wave tops
                }
                Varyings o;
                o.flat = xz;
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p - float3(0, EarthDrop(xz, _TerrainCam.xz), 0));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 xz = i.flat;
                float3 cam = GetCameraPositionWS();
                float dist = length(i.positionWS - cam);
                float pixel = max(fwidth(xz.x), fwidth(xz.y)) + 1e-4;

                float bottom = SampleHeight(xz + _TerrainOrigin.xy, log2(max(dist, 400) / 400));
                float depth = max(0, i.positionWS.y - bottom);
                float calm = lerp(0.15, 1, smoothstep(0, 10, depth));

                // Wave slopes. Waves smaller than a pixel become roughness instead of sparkle.
                float2 slope = 0;
                float hidden = 0.0015, crest = 0;
                for (int w = 0; w < WAVES; w++)
                {
                    float4 v = _Waves[w];
                    float k = length(v.xy), a = v.z * _Roughness * calm;
                    float fade = saturate(1.6 - pixel * k * 0.8);
                    float s, c;
                    sincos(dot(v.xy, xz) - v.w * _WaveTime, s, c);
                    slope += v.xy * (a * c * fade);
                    crest += a * k * s * fade;
                    hidden += 0.5 * a * a * k * k * (1 - fade * fade);
                }
                float3 n = normalize(float3(-slope.x, 1, -slope.y));
                float3 view = normalize(cam - i.positionWS);
                if (dot(n, view) < 0.02) n = normalize(n + view * (0.03 - dot(n, view)));

                // Water colour: light passes through shallow water, deep water is dark blue
                float3 sun = _SunColor.rgb * CloudShadow(i.positionWS) * NearShadow(i.positionWS);
                float3 light = sun * saturate(_SunDirection.y) * 0.45 + _AmbientTop.rgb;
                float3 shallow = SRGB(0.22, 0.56, 0.58), deep = SRGB(0.04, 0.16, 0.27);
                float3 water = lerp(shallow, deep, 1 - exp(-depth * 0.10)) * light * 0.9;
                water += SRGB(0.10, 0.32, 0.32) * saturate(crest * 1.5) * light * 0.6;   // glow in wave tops

                // Reflection
                float rough = saturate(sqrt(hidden) * 2);
                float fresnel = 0.02 + 0.98 * pow(1 - saturate(dot(n, view)), 5) * (1 - 0.55 * rough);
                float3 r = reflect(-view, n);
                r.y = abs(r.y);
                float3 color = lerp(water, SkyColor(r), saturate(fresnel));

                // Sun glitter, wider when waves are hidden
                float3 hv = normalize(view + _SunDirection.xyz);
                float nh = saturate(dot(n, hv));
                float m2 = hidden * 2 + 0.0004;
                float t2 = (1 - nh * nh) / max(nh * nh, 1e-3);
                color += sun * min(exp(-t2 / m2) / (12.57 * m2), 10.0) * fresnel * 0.6;

                // Foam on wave tops and along the shore
                float noise = DetailNoise(xz + _WaveTime * 0.4, 4) * 0.5 + DetailNoise(xz - _WaveTime * 0.3, 1) * 0.5 * saturate(1 - dist / 500);
                float foam = smoothstep(0.17, 0.30, crest + noise * 0.05) * 0.6 * saturate(1 - dist / 5000);
                float lap = sin(depth * 2.2 + _WaveTime * 1.1 + noise * 2) * 0.5 + 0.5;
                foam = max(foam, (1 - smoothstep(0.2, 2.2, depth + noise * 0.6)) * (0.45 + 0.4 * lap) * saturate(1 - dist / 12000));
                color = lerp(color, SRGB(0.92, 0.95, 0.96) * light, foam);

                float alpha = saturate(max(max(1 - exp(-depth * 0.35), fresnel), foam));
                alpha *= smoothstep(0.0, 0.25, depth);
                return half4(ApplyFog(color, i.positionWS, cam), alpha);
            }
            ENDHLSL
        }
    }
}
