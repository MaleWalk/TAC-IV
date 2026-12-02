Shader "Custom/Wires"
{
    // Hanging power lines. Never thinner than a pixel: far wires fade instead of flickering.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-5" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="AfterClouds" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CDLODHeight.hlsl"
            #include "Atmosphere.hlsl"

            struct Wire { float3 a, b; float sag, radius; };
            StructuredBuffer<Wire> _Wires;

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float alpha : TEXCOORD1; };

            float3 At(Wire w, float t)
            {
                float3 p = lerp(w.a, w.b, t);
                p.y -= 4 * t * (1 - t) * w.sag;
                p.y -= EarthDrop(p.xz, _TerrainCam.xz);
                return p;
            }

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                Wire w = _Wires[instance];
                static const uint2 Corner[6] = { uint2(0, 0), uint2(1, 0), uint2(0, 1), uint2(0, 1), uint2(1, 0), uint2(1, 1) };
                uint2 k = Corner[id % 6u];
                float t = (id / 6u + k.x) / 10.0;
                float3 p = At(w, t), ahead = At(w, t + 0.02) - At(w, t - 0.02);
                float3 view = p - GetCameraPositionWS();
                float3 side = normalize(cross(ahead, view) + 1e-5);
                float pixel = 2 * length(view) / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);      // metres per pixel here
                float radius = max(w.radius, pixel * 0.6);
                Varyings o;
                o.positionWS = p + side * ((k.y ? 1.0 : -1.0) * radius);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.alpha = saturate(0.1 + 0.9 * w.radius / radius) * saturate(2 - length(view) / 2500.0);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 c = (_AmbientTop.rgb + _SunColor.rgb * 0.2) * 0.06;
                float3 cam = GetCameraPositionWS();
                return half4(ApplyFog(c, i.positionWS, cam), i.alpha * (1 - FogAmount(i.positionWS, cam)) * ShowsPastClouds(i.positionWS, cam, i.positionCS.xy / _ScaledScreenParams.xy));
            }
            ENDHLSL
        }
    }
}
