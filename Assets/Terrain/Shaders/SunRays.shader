Shader "Hidden/Custom/SunRays"
{
    // Rays of light around the sun, and a little lens flare. Used by PictureEffects.cs.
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
        float4 _SunSpot;        // where the sun is on the screen, strength of the rays, strength of the flare
        float4 _RayStep;        // share of the way to the sun, width / height

        float SkyHere(float2 uv)
        {
            float raw = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
            return raw <= 0.0 ? 1 : 0;
            #else
            return raw >= 1.0 ? 1 : 0;
            #endif
        }
        ENDHLSL

        Pass   // 0: open sky around the sun
        {
            Name "Sky"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float2 t = _BlitTexture_TexelSize.xy, uv = i.texcoord;
                float2 px = 1.0 / _ScaledScreenParams.xy;
                float sky = (SkyHere(uv + px * float2(-1, -1)) + SkyHere(uv + px * float2(1, -1)) + SkyHere(uv + px * float2(-1, 1)) + SkyHere(uv + px * float2(1, 1))) * 0.25;
                if (sky <= 0) return 0;
                float2 d = (uv - _SunSpot.xy) * float2(_RayStep.y, 1);
                float away = length(d);
                float clear = SAMPLE_TEXTURE2D_LOD(_CloudsSeen, sampler_CloudsSeen, uv, 0).a;
                float glow = exp(-away * 5.0) * 0.8 + exp(-away * 22.0) * 1.2;
                return sky * clear * glow * smoothstep(0.75, 0.45, away);
            }
            ENDHLSL
        }

        Pass   // 1: smear it away from the sun
        {
            Name "Smear"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord, v = (_SunSpot.xy - uv) * _RayStep.x / 12.0;
                float sum = 0, all = 0, w = 1;
                for (int k = 0; k < 12; k++)
                {
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + v * k, 0).r * w;
                    all += w;
                    w *= 0.93;
                }
                return sum / all;
            }
            ENDHLSL
        }

        Pass   // 2: add it to the picture
        {
            Name "Add"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float Ghost(float2 d, float2 at, float size, float soft) { return smoothstep(size, size * soft, length(d - at)); }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float rays = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).r;
                float far = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float3 c = _SkyGlow.rgb * rays * _SunSpot.z * lerp(0.12, 1, saturate(far / 350));       // less of it in front of near things
                [branch] if (_SunSpot.w > 0.001)
                {
                    float seen = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, _SunSpot.xy, 0).r * 0.5;
                    float2 a = float2(_RayStep.y, 1), p = (uv - 0.5) * a, s = (_SunSpot.xy - 0.5) * a;
                    float3 f = float3(1.0, 0.75, 0.45) * Ghost(p, -s * 0.45, 0.055, 0.6) * 0.020;
                    f += float3(0.45, 0.9, 0.6) * Ghost(p, -s * 0.75, 0.10, 0.85) * 0.010;
                    f += float3(0.5, 0.6, 1.0) * Ghost(p, -s * 1.15, 0.17, 0.9) * 0.008;
                    f += float3(1.0, 0.6, 0.4) * Ghost(p, s * 0.35, 0.03, 0.4) * 0.018;
                    float ring = length(p - s);
                    f += float3(1.0, 0.8, 0.6) * exp(-pow((ring - 0.42) * 16, 2)) * 0.006;
                    c += f * _SkyGlow.rgb * seen * _SunSpot.w;
                }
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
}
