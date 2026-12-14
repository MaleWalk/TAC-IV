Shader "OceanKit/Spray"
{
    // Water thrown up by a splash: lumpy, soft balls lit by the sun, for SplashEffect's particles.
    Properties { }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "Spray"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float4 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float fog : TEXCOORD2; float seed : TEXCOORD3; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color;
                o.uv = v.uv.xy;
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.seed = frac(sin(dot(floor(o.positionWS * 0.37), float3(12.9898, 78.233, 37.719))) * 43758.5453);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 q = i.uv * 2 - 1;
                float r = length(q), s = i.seed * 40;
                float n = sin(q.x * 5 + s) * sin(q.y * 6 + s * 1.7) * 0.16 + sin(q.x * 13 + s * 2.3) * sin(q.y * 11 + s * 1.3) * 0.07;
                float a = smoothstep(1, 0.5, r + n) * i.color.a;
                // Lit like a ball, so up close it has shape; thin edges glow against the sun
                float3 toCam = normalize(GetCameraPositionWS() - i.positionWS);
                float3 normal = normalize((UNITY_MATRIX_V[0].xyz * q.x + UNITY_MATRIX_V[1].xyz * q.y) * 0.9 + toCam * sqrt(saturate(1 - r * r) + 0.05));
                Light sun = GetMainLight();
                float wrap = saturate(dot(normal, sun.direction) * 0.6 + 0.4);
                float through = pow(saturate(dot(-toCam, sun.direction)), 6) * saturate(1.2 - a);
                float3 lit = sun.color * (0.12 + 0.46 * wrap + 0.5 * through) + max(SampleSH(float3(0, 1, 0)), 0);
                return half4(MixFog(i.color.rgb * lit, i.fog), a);
            }
            ENDHLSL
        }
    }
}
