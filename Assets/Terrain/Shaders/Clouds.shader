Shader "Hidden/Custom/Clouds"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Atmosphere.hlsl"
        ENDHLSL

        Pass   // 0: walk through the clouds at half resolution
        {
            Name "March"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE3D(_CloudNoise); SAMPLER(sampler_CloudNoise);
            float4 _CloudNoiseOffset;    // xyz, w = 1 / size

            float Density(float3 p, bool fine)
            {
                float h = (p.y - _CloudLayer.x) / (_CloudLayer.y - _CloudLayer.x);
                if (h <= 0 || h >= 1) return 0;
                float c = CloudCover(SAMPLE_TEXTURE2D_LOD(_CloudMap, sampler_CloudMap, p.xz * _CloudMapParams.z + _CloudMapParams.xy, 0).r);
                if (c <= 0) return 0;
                float shape = saturate(h / 0.10) * saturate((lerp(0.35, 1.0, c) - h) / 0.30);     // flat bottom, round top
                float3 uv = p * _CloudNoiseOffset.w + _CloudNoiseOffset.xyz;
                float n = SAMPLE_TEXTURE3D_LOD(_CloudNoise, sampler_CloudNoise, uv, 0).r;
                float cut = 1 - c * shape;
                float d = saturate((n - cut * 0.85) / 0.35);
                if (fine && d > 0)
                    d = saturate(d - (1 - d) * 0.5 * SAMPLE_TEXTURE3D_LOD(_CloudNoise, sampler_CloudNoise, uv * 5.0, 0).g);
                return d;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float raw = SampleSceneDepth(uv);
                float3 world = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                float3 cam = GetCameraPositionWS();
                float3 ray = world - cam;
                float limit = length(ray);
                float3 d = ray / limit;
                #if UNITY_REVERSED_Z
                bool sky = raw <= 0.0;
                #else
                bool sky = raw >= 1.0;
                #endif
                if (sky || FogAmount(world, cam) > 0.97) limit = 1e6;      // what's there is lost in the fog anyway

                // Part of the view line inside the cloud layer
                float t0 = 0, t1;
                if (abs(d.y) < 1e-4)
                {
                    if (cam.y < _CloudLayer.x || cam.y > _CloudLayer.y) return half4(0, 0, 0, 1);
                    t1 = 60000;
                }
                else
                {
                    float a = (_CloudLayer.x - cam.y) / d.y, b = (_CloudLayer.y - cam.y) / d.y;
                    t0 = max(0, min(a, b)); t1 = max(a, b);
                }
                t1 = min(min(t1, limit), max(20000, _FogParams.x));
                if (t1 <= t0 || _CloudLayer.z <= 0.001) return half4(0, 0, 0, 1);

                float noise = InterleavedGradientNoise(i.positionCS.xy, 0);
                float most = max((t1 - t0) / 6, 1);                          // several steps even when something is close
                float t = t0 + min(40 + t0 * 0.008, most) * noise;
                bool inside = false;
                float clear = 1, mean = 0, weight = 0;
                float3 light = 0;
                float cosSun = dot(d, _SunDirection.xyz);
                // Clouds glow when the sun is behind them
                float phase = lerp(0.8, 1.0, cosSun * 0.5 + 0.5) + 1.6 * pow(saturate(cosSun), 8);
                [loop] for (int s = 0; s < 144 && t < t1 && clear > 0.02; s++)
                {
                    float3 p = cam + d * t;
                    float stepLen = min(40 + t * 0.008 + max(0, t - 12000) * 0.012, most);
                    float den = Density(p, true);
                    if (den > 0.001)
                    {
                        if (!inside && s > 0)
                        {
                            // Just hit a cloud after a long stride: go back so its surface is smooth
                            inside = true;
                            t -= stepLen * 1.5;
                            continue;
                        }
                        float shade = 0, lt = 40;
                        for (int k = 0; k < 4; k++) { shade += Density(p + _SunDirection.xyz * lt, false) * lt * 0.8; lt *= 1.8; }
                        float thick = _CloudLayer.w;
                        float beer = max(exp(-shade * thick), 0.35 * exp(-shade * thick * 0.2));
                        float h = saturate((p.y - _CloudLayer.x) / (_CloudLayer.y - _CloudLayer.x));
                        float3 col = _SunColor.rgb * beer * phase * 0.42 + _AmbientTop.rgb * lerp(0.45, 1.0, h) + _Wetness.z * float3(0.7, 0.75, 1.0);
                        float a = 1 - exp(-den * thick * stepLen);
                        light += col * a * clear;
                        mean += t * a * clear; weight += a * clear;
                        clear *= 1 - a;
                    }
                    else if (inside) inside = false;
                    else stepLen *= 2.2;
                    t += stepLen;
                }
                float alpha = 1 - clear;
                if (alpha < 0.004) return half4(0, 0, 0, 1);
                // Far clouds melt into the haze
                float far = mean / max(weight, 1e-4);
                float reach = 7500 * saturate(_FogParams.x / 6000) + 800 + 0.5 * max(0, _FogParams.x - 6000);
                float haze = 1 - exp(-pow(far / reach, 2));
                light = lerp(light, SkyColor(d) * alpha, haze);
                return half4(min(light, 30), clear);
            }
            ENDHLSL
        }

        Pass   // 1: put them on the picture without smearing over edges
        {
            Name "Combine"
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float2 size = _BlitTexture_TexelSize.zw, texel = _BlitTexture_TexelSize.xy;
                float here = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float2 base = floor(uv * size - 0.5), part = uv * size - 0.5 - base;
                float4 sum = 0;
                float total = 0;
                for (int k = 0; k < 4; k++)
                {
                    float2 o = float2(k & 1, k >> 1), q = (base + o + 0.5) * texel;
                    float2 w = lerp(1 - part, part, o);
                    float there = LinearEyeDepth(SampleSceneDepth(q), _ZBufferParams);
                    float same = (w.x * w.y + 0.01) / (0.02 + abs(there - here) / max(here, 1));
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, saturate(q), 0) * same;
                    total += same;
                }
                return sum / max(total, 1e-5);
            }
            ENDHLSL
        }

        Pass   // 2: soften the grain while still small
        {
            Name "Soften"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord, texel = _BlitTexture_TexelSize.xy;
                float here = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float4 sum = 0;
                float total = 0;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 q = uv + float2(x, y) * texel;
                        float w = (2 - abs(x)) * (2 - abs(y));
                        float there = LinearEyeDepth(SampleSceneDepth(q), _ZBufferParams);
                        w /= 0.02 + abs(there - here) / max(here, 1);
                        sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, saturate(q), 0) * w;
                        total += w;
                    }
                return sum / max(total, 1e-5);
            }
            ENDHLSL
        }
    }
}
