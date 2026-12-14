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
                float3 cam = GetCameraPositionWS(), toCam = normalize(cam - i.positionWS);
                float lit = 0.35;
                if (i.info.y < 0) a = pow(saturate(1 - abs(i.uv.x)), 1.5) * smoothstep(1, 0.3, abs(i.uv.y));      // a streak, thin and soft at both ends
                else
                {
                    // A lumpy ball: a big and a small wobble make a crisp, billowing edge
                    float r = length(i.uv);
                    float n = sin(i.uv.x * 5 + i.info.y * 40) * sin(i.uv.y * 6 + i.info.y * 70) * 0.16
                            + sin(i.uv.x * 13 + i.info.y * 90) * sin(i.uv.y * 11 + i.info.y * 50) * 0.07;
                    a = smoothstep(1, 0.5, r + n);
                    // Lit like a ball: the side towards the sun is brighter, so up close it has shape. Turned as the quad was.
                    float s = sin(i.info.y * 6.28), k = cos(i.info.y * 6.28);
                    float2 q = float2(i.uv.x * k - i.uv.y * s, i.uv.x * s + i.uv.y * k);
                    float3 n3 = normalize((UNITY_MATRIX_V[0].xyz * q.x + UNITY_MATRIX_V[1].xyz * q.y) * 0.9 + toCam * sqrt(saturate(1 - r * r) + 0.05));
                    float wrap = saturate(dot(n3, _SunDirection.xyz) * 0.6 + 0.4);
                    float through = pow(saturate(dot(-toCam, _SunDirection.xyz)), 6) * saturate(1.2 - a);     // thin edges glow against the sun
                    lit = 0.12 + 0.46 * wrap + 0.5 * through;
                }
                a *= i.color.a * saturate((i.positionWS.y - i.floor.x) / i.floor.y);
                float3 c = i.color.rgb * lerp(_AmbientTop.rgb + _SunColor.rgb * lit + _Wetness.z * 0.5, 1, saturate(i.info.x));
                float fog = FogAmount(i.positionWS, cam);
                a *= (1 - fog) * ShowsPastClouds(i.positionWS, cam, i.positionCS.xy / _ScaledScreenParams.xy);
                return half4(c * a, a * (1 - saturate(i.info.x) * 0.9));
            }
            ENDHLSL
        }
    }
}
