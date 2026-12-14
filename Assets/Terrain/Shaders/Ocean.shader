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
            #include "SeaFoam.hlsl"

            #define BIG_WAVES 12
            float4 _Waves[BIG_WAVES];   // the biggest waves, one by one: kx, kz, height, speed
            float _WaveTime, _Roughness;
            // All smaller waves, made with an FFT by Ocean.cs (OceanWaves.compute). Two sizes that repeat every 64 m and 8 m.
            // Disp: sideways x, up, sideways z, foam that stays. Slopes: slope x, slope z, slope x² + slope z², crest.
            TEXTURE2D(_OceanDisp0); TEXTURE2D(_OceanSlopes0); TEXTURE2D(_OceanSlopes1);
            #define TILE0 64.0
            #define TILE1 8.0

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
                // The smaller waves, only as far as the mesh can show them
                float lod = log2(spacing / (TILE0 / 256));
                if (lod < 7) p += SAMPLE_TEXTURE2D_LOD(_OceanDisp0, sampler_LinearRepeat, xz / TILE0, lod).xyz * (calm * saturate(7 - lod));
                // Bow waves of ships and rings from blasts
                p.y += FoamWaveHeight(xz) * saturate(3 - spacing / 4);
                Varyings o;
                o.flat = xz;
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p - float3(0, EarthDrop(xz, _TerrainCam.xz), 0));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 xz = i.flat, gx = ddx(xz), gy = ddy(xz);
                float3 cam = GetCameraPositionWS();
                float dist = length(i.positionWS - cam);
                float pixel = max(fwidth(xz.x), fwidth(xz.y)) + 1e-4;

                float bottom = SampleHeight(xz + _TerrainOrigin.xy, log2(max(dist, 400) / 400));
                float depth = max(0, i.positionWS.y - bottom);
                float calm = lerp(0.15, 1, smoothstep(0, 10, depth));
                float2 marks = FoamMarks(xz);                  // r = foam left by ships and blasts, g = stirred-up water

                // Wave slopes. Waves smaller than a pixel become roughness instead of sparkle.
                float2 slope = 0;
                float hidden = 0.0015, crest = 0;
                for (int w = 0; w < BIG_WAVES; w++)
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

                // The smaller waves from the FFT. The blurred texture far away still knows how rough the water is: the
                // average of slope² minus the square of the average slope.
                float4 f0 = SAMPLE_TEXTURE2D_GRAD(_OceanSlopes0, sampler_LinearRepeat, xz / TILE0, gx / TILE0, gy / TILE0);
                float4 f1 = SAMPLE_TEXTURE2D_GRAD(_OceanSlopes1, sampler_LinearRepeat, xz / TILE1, gx / TILE1, gy / TILE1);
                float stays = SAMPLE_TEXTURE2D_GRAD(_OceanDisp0, sampler_LinearRepeat, xz / TILE0, gx / TILE0, gy / TILE0).w;
                slope += (f0.xy + f1.xy) * calm;
                hidden += (max(f0.z - dot(f0.xy, f0.xy), 0) + max(f1.z - dot(f1.xy, f1.xy), 0)) * calm * calm;
                crest += (f0.w + f1.w * 0.5) * calm;
                // Bow waves and blast rings
                float3 lift = FoamWave(xz);
                slope += lift.yz;
                crest += lift.x * 0.05;
                float stir = marks.g * 0.0025;        // stirred-up water is rougher; it changes the reflection of the sky, not the sun's

                float3 n = normalize(float3(-slope.x, 1, -slope.y));
                float3 view = normalize(cam - i.positionWS);
                if (dot(n, view) < 0.02) n = normalize(n + view * (0.03 - dot(n, view)));

                // Water colour: light passes through shallow water, deep water is dark blue
                float3 sun = _SunColor.rgb * CloudShadow(i.positionWS) * NearShadow(i.positionWS);
                float3 light = sun * saturate(_SunDirection.y) * 0.45 + _AmbientTop.rgb;
                float3 shallow = SRGB(0.22, 0.56, 0.58), deep = SRGB(0.04, 0.16, 0.27);
                if (_CoverRules.x > 0) { shallow = lerp(SRGB(0.40, 0.43, 0.35), SRGB(0.15, 0.36, 0.38), smoothstep(0.5, 12, depth)); deep = SRGB(0.045, 0.15, 0.25); }      // muddy by the coast of Taiwan
                float3 water = lerp(shallow, deep, 1 - exp(-depth * 0.10)) * light * 0.9;
                water += SRGB(0.10, 0.32, 0.32) * saturate(crest * 1.5) * light * 0.6;   // glow in wave tops
                // Sunlight through the tops of the waves, seen when looking towards the sun
                float toward = pow(saturate(dot(normalize(float3(-view.x, 0.3, -view.z)), _SunDirection.xyz)), 4);
                water += SRGB(0.08, 0.42, 0.40) * sun * toward * saturate(crest * 3 + 0.15) * smoothstep(-0.02, 0.1, _SunDirection.y) * 0.5;
                // Stirred-up water is lighter and greener: bubbles under the surface
                water = lerp(water, SRGB(0.32, 0.55, 0.55) * light, saturate(marks.g * 0.2));

                // Reflection of the sky
                float nv = saturate(dot(n, view));
                float rough = saturate(sqrt(hidden + stir) * 2);
                float fresnel = 0.02 + 0.98 * pow(1 - nv, 5) * (1 - 0.55 * rough);
                float3 r = reflect(-view, n);
                r.y = abs(r.y);
                float3 color = lerp(water, SkyColor(r), saturate(fresnel));

                // The sun on the water: its mirror image, spread out by waves too small to see. Much brighter than anything
                // around it, so it glows. Measured in sunlight on white ground.
                float3 hv = normalize(view + _SunDirection.xyz);
                float nh = max(dot(n, hv), 1e-3), vh = saturate(dot(view, hv));
                float m2 = hidden * 2 + 0.0003, nh2 = nh * nh, t2 = (1 - nh2) / nh2;
                float spread = exp(-t2 / m2) / (PI * m2 * nh2 * nh2);
                float mirror = 0.02 + 0.98 * pow(1 - vh, 5);
                float glare = min(mirror * spread * PI / (4 * max(nv, 0.05)), 60.0) * smoothstep(-0.03, 0.05, _SunDirection.y);
                color += sun * glare;

                // Foam: white caps on steep waves in a strong wind, a band along the shore, and what ships and blasts leave
                float noise = DetailNoise(xz + _WaveTime * 0.4, 4) * 0.5 + DetailNoise(xz - _WaveTime * 0.3, 1) * 0.5 * saturate(1 - dist / 500);
                float caps = smoothstep(0.13, 0.30, crest + noise * 0.05 + stays * 0.12) * saturate(1 - dist / 5000);
                float lap = sin(depth * 2.2 + _WaveTime * 1.1 + noise * 2) * 0.5 + 0.5;
                float shore = (1 - smoothstep(0.2, 2.2, depth + noise * 0.6)) * (0.45 + 0.4 * lap) * saturate(1 - dist / 12000);
                float foam = FoamLace(xz, max(max(caps, shore), marks.r), pixel) * 0.95;
                // Foam is lit on the slopes of the small waves under it, so big white patches are not flat
                float3 foamLight = sun * saturate(dot(n, _SunDirection.xyz) * 0.8 + _SunDirection.y * 0.2) * 0.45 + _AmbientTop.rgb;
                color = lerp(color, SRGB(0.92, 0.95, 0.96) * foamLight, foam);

                float alpha = saturate(max(max(1 - exp(-depth * (_CoverRules.x > 0 ? 0.6 : 0.35)), fresnel), foam));
                alpha *= smoothstep(0.0, 0.25, depth);
                return half4(ApplyFog(color, i.positionWS, cam), alpha);
            }
            ENDHLSL
        }
    }
}
