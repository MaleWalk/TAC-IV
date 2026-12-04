Shader "Custom/Effects"
{
    // Tracers, muzzle flashes, dust, smoke and fire.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="AfterClouds" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CDLODHeight.hlsl"
            #include "Atmosphere.hlsl"

            struct Fx { float3 a, b; float size, glow; float4 color; float seed; float3 pad; };    // a == b: round puff, otherwise a streak
            StructuredBuffer<Fx> _Effects;

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float2 uv : TEXCOORD1; float4 color : TEXCOORD2; float2 info : TEXCOORD3; float2 floor : TEXCOORD4; };

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                static const float2 Corner[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
                Fx f = _Effects[instance];
                float2 c = Corner[id];
                float3 cam = GetCameraPositionWS(), p;
                float3 d = f.b - f.a;
                if (dot(d, d) > 1e-4)
                {
                    float3 mid = c.y < 0 ? f.a : f.b, view = mid - cam;
                    float pixel = 2 * length(view) / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);
                    p = mid + normalize(cross(d, view) + 1e-5) * (c.x * max(f.size, pixel * 0.8));
                }
                else
                {
                    float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                    float s = sin(f.seed * 6.28), k = cos(f.seed * 6.28);
                    float2 q = float2(c.x * k - c.y * s, c.x * s + c.y * k);
                    p = f.a + (right * q.x + up * q.y) * f.size;
                }
                Varyings o;
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p - float3(0, EarthDrop(p.xz, _TerrainCam.xz), 0));
                o.uv = c;
                o.color = f.color;
                o.info = float2(f.glow, dot(d, d) > 1e-4 ? -1 : f.seed);
                o.floor = float2(f.pad.x, max(f.size * 0.35, 0.3));        // spray and mist fade out softly at the water
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float a;
                if (i.info.y < 0) a = saturate(1 - abs(i.uv.x));
                else
                {
                    float r = length(i.uv);
                    float n = sin(i.uv.x * 5 + i.info.y * 40) * sin(i.uv.y * 6 + i.info.y * 70) * 0.18;
                    a = smoothstep(1, 0.25, r + n);
                }
                a *= i.color.a * saturate((i.positionWS.y - i.floor.x) / i.floor.y);
                float3 cam = GetCameraPositionWS();
                float3 c = i.color.rgb * lerp(_AmbientTop.rgb + _SunColor.rgb * 0.35 + _Wetness.z * 0.5, 1, saturate(i.info.x));
                float fog = FogAmount(i.positionWS, cam);
                a *= (1 - fog) * ShowsPastClouds(i.positionWS, cam, i.positionCS.xy / _ScaledScreenParams.xy);
                return half4(c * a, a * (1 - saturate(i.info.x) * 0.9));
            }
            ENDHLSL
        }
    }
}
