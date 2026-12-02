Shader "Custom/Sky"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Atmosphere.hlsl"

            float4 _SunDisc;        // rgb brightness
            float4 _Disc;           // towards the sun or moon. w = it is the moon
            float4 _Stars;          // x brightness, y how far the sky has turned

            float Hash3(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

            float Stars(float3 d)
            {
                // The sky turns around the north star
                float s, c; sincos(_Stars.y, s, c);
                const float3 pole = float3(0, 0.4067, 0.9135);
                d = d * c + cross(pole, d) * s + pole * dot(pole, d) * (1 - c);
                float3 q = d * 130, cell = floor(q);
                float r = Hash3(cell);
                if (r < 0.94) return 0;
                float3 at = cell + 0.2 + 0.6 * float3(Hash3(cell + 7.1), Hash3(cell + 13.7), Hash3(cell + 29.3));
                float off = length(q - at), w = max(fwidth(q.x) + fwidth(q.y) + fwidth(q.z), 0.12) * 0.7;
                return saturate(1 - off / w) * (0.25 + pow((r - 0.94) / 0.06, 6) * 1.6);
            }

            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.dir = positionOS;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 c = SkyColor(d);
                float a = dot(d, _Disc.xyz);
                float disc = (_Disc.w > 0.5 ? smoothstep(0.99987, 0.99990, a) : smoothstep(0.99994, 0.99998, a)) * saturate(d.y * 20 + 0.3);
                [branch] if (_Stars.x > 0.01 && disc < 0.5) c += Stars(d) * _Stars.x * smoothstep(0.0, 0.25, d.y) * float3(0.85, 0.92, 1.0);
                c += _SunDisc.rgb * _Disc.w * 0.10 * pow(saturate(a), 900);                    // haze around the moon
                return half4(c + _SunDisc.rgb * disc, 1);
            }
            ENDHLSL
        }
    }
}
