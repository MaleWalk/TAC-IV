Shader "Custom/Rain"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" }
        Pass
        {
            Tags { "LightMode"="AfterClouds" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Atmosphere.hlsl"

            #define BOX 32.0             // must divide 4096 so drops don't jump when the origin moves
            float4 _Fallen;              // how far drops have fallen, wrapped to the box
            float4 _Streak;              // xyz = streak direction and length, w = 1 for snow
            float _Amount;

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float alpha : TEXCOORD1; };

            float3 Hash3(uint n)
            {
                uint3 v = n * uint3(1597334673u, 3812015801u, 2798796415u);
                v = (v ^ (v >> 15)) * 2246822519u;
                v = (v ^ (v >> 13)) * 3266489917u;
                return (float3)((v ^ (v >> 16)) & 0xFFFFu) / 65536.0;
            }

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                static const float2 corner[6] = { float2(-1, 0), float2(1, 0), float2(-1, 1), float2(-1, 1), float2(1, 0), float2(1, 1) };
                float2 c = corner[id];
                float3 cam = _WorldSpaceCameraPos;
                float3 p = Hash3(instance + 7) * BOX + _Fallen.xyz;
                float snow = _Streak.w;
                p.xz += snow * 0.4 * sin(_Time.y * 1.5 + instance * float2(0.7, 1.3));
                p = cam + (frac((p - cam) / BOX) - 0.5) * BOX;
                float away = length(p - cam);

                float3 view = (p - cam) / max(away, 0.01);
                float3 along = _Streak.xyz;
                float3 side = normalize(cross(view, along) + 1e-5) * (snow > 0.5 ? 0.025 : 0.006 + away * 0.0006);
                if (snow > 0.5 && length(along) < 0.12) along = normalize(cross(side, view)) * 0.05;
                float3 w = p + side * c.x + along * (c.y - 0.5);

                Varyings o;
                o.positionCS = TransformWorldToHClip(w);
                o.uv = float2(c.x, c.y * 2 - 1);
                o.alpha = saturate((away - 0.6) / 1.5) * saturate((BOX * 0.5 - away) / 5) * (snow > 0.5 ? 0.85 : 0.28);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float soft = saturate(1 - dot(i.uv * float2(1, 0.9), i.uv * float2(1, 0.9)));
                float3 c = _SkyHorizon.rgb * 0.9 + _SunColor.rgb * 0.05 + 0.08 * lerp(1, 0.12, _TrueSun.w) + _Wetness.z;
                if (_Streak.w > 0.5) c = _AmbientTop.rgb * 1.3 + _SunColor.rgb * 0.25;
                return half4(c, i.alpha * soft * saturate(_Amount * 2));
            }
            ENDHLSL
        }
    }
}
