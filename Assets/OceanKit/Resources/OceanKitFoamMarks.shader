Shader "Hidden/OceanKit/FoamMarks"
{
    // Draws the marks of SeaFoam.cs from above into its map: r = foam, g = stirred-up water, b = water lifted by waves.
    SubShader
    {
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            struct Piece { float2 a, b; float wa, wb, fa, fb, ra, rb, round, lift; };    // a strip from a to b, a round patch around a (1), or a ring wave (2)
            StructuredBuffer<Piece> _Pieces;
            float4 _OKFoamWindow;                    // corner, size, 1 / size

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float2 amount : TEXCOORD1; nointerpolation float2 round : TEXCOORD2; float2 world : TEXCOORD3; };

            // Smooth noise 0..1 with cells of 1, repeating every (mask + 1) cells. Cells * (mask + 1) must fit whole times
            // into 4096 m, so moving the origin changes nothing.
            float Hash(float2 c, uint mask)
            {
                uint2 u = (uint2)(int2)c & mask;
                uint h = u.x * 374761393u + u.y * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / 4294967295.0;
            }
            float Smooth(float2 p, uint mask)
            {
                float2 i = floor(p), f = p - i, u = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i, mask), Hash(i + float2(1, 0), mask), u.x), lerp(Hash(i + float2(0, 1), mask), Hash(i + 1, mask), u.x), u.y);
            }

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                static const float2 Corner[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
                Piece p = _Pieces[instance];
                float2 c = Corner[id], w;
                Varyings o;
                if (p.round > 0.5)
                {
                    w = p.a + c * p.wa;
                    o.amount = float2(p.fa, p.ra);
                }
                else
                {
                    float2 d = p.b - p.a;
                    float grow = p.lift > 0 ? 3 : 1;          // the wave is wider than the foam on it
                    float len = max(length(d), 1e-3), t = c.y * 0.5 + 0.5, reach = max(p.wa, p.wb) * 0.5;      // a little longer, so the joints have no gaps
                    float2 along = d / len, side = float2(-along.y, along.x);
                    w = lerp(p.a - along * reach, p.b + along * reach, t) + side * (c.x * grow * lerp(p.wa, p.wb, t));
                    c.x *= grow;
                    o.amount = lerp(float2(p.fa, p.ra), float2(p.fb, p.rb), t);
                }
                float2 uv = (w - _OKFoamWindow.xy) * _OKFoamWindow.w;
                #if UNITY_UV_STARTS_AT_TOP
                uv.y = 1 - uv.y;
                #endif
                o.positionCS = float4(uv * 2 - 1, 0.5, 1);
                o.uv = c;
                o.round = float2(p.round, p.lift);
                o.world = w;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float n = Smooth(i.world / 16, 255) * 0.45 + Smooth(i.world / 4 + 17, 1023) * 0.35 + Smooth(i.world / 2 + 41, 1023) * 0.2;   // ragged edges, patches
                // Waves: a smooth ridge along the bow wave, or a ring running out from a blast
                float across = i.round.x > 0.5 ? length(i.uv) : abs(i.uv.x);
                float ridge = i.round.x > 1.5 ? pow(saturate(1 - abs(across - 0.8) / 0.2), 2) : pow(saturate(1 - across * across / 9), 3);
                float lift = i.round.y * ridge;
                if (i.round.x > 1.5) return float4(0, 0, lift, 0);
                float r = across + (n - 0.5) * (i.round.x > 0.5 ? 0.45 : 0.6);
                float edge = smoothstep(1, 0.3, r);
                float rim = i.round.x > 0.5 ? lerp(0.5, 1, smoothstep(0.4, 0.85, r)) : 1;        // a blast pushes the foam out into a ring
                return float4(i.amount.x * edge * rim * lerp(0.4, 1.2, n), i.amount.y * edge * lerp(0.6, 1.1, n), lift, 0);
            }
            ENDHLSL
        }
    }
}
