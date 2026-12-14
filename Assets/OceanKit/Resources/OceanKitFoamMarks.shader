Shader "Hidden/OceanKit/FoamMarks"
{
    // Draws the marks of SeaFoam.cs from above into one of its maps: r = foam, g = stirred-up water, b = water lifted by waves.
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

            // round: a strip from a to b (0), foam pushed out into a ring around a (1), a ring wave (2), a round patch (3).
            // da, db: metres along the ship's path at a and b. churn: how broken up the white water is.
            struct Piece { float2 a, b; float wa, wb, fa, fb, ra, rb, round, lift, da, db, churn, pad; };
            StructuredBuffer<Piece> _Pieces;
            float4 _OKMarkTarget;                    // the map drawn now: corner, size, 1 / size
            float _OKMarkTexel;                      // metres in one of its texels

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 amount : TEXCOORD1;
                nointerpolation float3 kind : TEXCOORD2;     // round, lift, churn
                float2 world : TEXCOORD3;
                float2 local : TEXCOORD4;                    // metres across the piece, and along the ship's path
                float3 ends : TEXCOORD5;                     // metres along a strip from a, its length, how far its foam reaches past the ends
            };

            // Smooth noise 0..1 with cells of 1, repeating every (mask + 1) cells. In world positions, cells * (mask + 1)
            // must fit whole times into 4096 m, so moving the origin changes nothing.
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
                    o.local = c * p.wa;
                    o.ends = float3(0, 1, 1);                 // no ends to fade
                }
                else
                {
                    float2 d = p.b - p.a;
                    float grow = p.lift > 0 ? 3 : 1;          // the wave is wider than the foam on it
                    // A little longer than a to b, so the joints have no gaps, and fading out past its ends. A wave reaches
                    // further, so where it ends (in front of the bow) the water slopes down instead of dropping in a step.
                    float len = max(length(d), 1e-3), t = c.y * 0.5 + 0.5, reach = max(p.wa, p.wb) * 0.5, past = p.lift > 0 ? reach * 4 : reach;
                    float2 along = d / len, side = float2(-along.y, along.x);
                    float halfWidth = grow * lerp(p.wa, p.wb, t), s = t * (len + 2 * past) - past;
                    w = lerp(p.a - along * past, p.b + along * past, t) + side * (c.x * halfWidth);
                    o.local = float2(c.x * halfWidth, lerp(p.da, p.db, s / len));
                    o.ends = float3(s, len, reach);
                    c.x *= grow;
                    o.amount = lerp(float2(p.fa, p.ra), float2(p.fb, p.rb), t);
                }
                float2 uv = (w - _OKMarkTarget.xy) * _OKMarkTarget.w;
                #if UNITY_UV_STARTS_AT_TOP
                uv.y = 1 - uv.y;
                #endif
                o.positionCS = float4(uv * 2 - 1, 0.5, 1);
                o.uv = c;
                o.kind = float3(p.round, p.lift, p.churn);
                o.world = w;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                // Waves: a smooth ridge along the bow wave, or a ring running out from a blast
                float across = i.kind.x > 0.5 ? length(i.uv) : abs(i.uv.x);
                float ridge = i.kind.x > 1.5 && i.kind.x < 2.5 ? pow(saturate(1 - abs(across - 0.8) / 0.2), 2) : pow(saturate(1 - across * across / 9), 3);
                // Past the ends of a strip: the foam fades out over 'reach', the lifted water over 4 times as far. Where a
                // strip joins the next one, the next one covers this fully.
                float beyond = max(-i.ends.x, i.ends.x - i.ends.y);
                float lift = i.kind.y * ridge * (1 - smoothstep(0, i.ends.z * 4, beyond));
                if (i.kind.x > 1.5 && i.kind.x < 2.5) return float4(0, 0, lift, 0);
                float ends = 1 - smoothstep(0, i.ends.z, beyond);

                // Ragged edges and patches. Small eddies only where this map is fine enough to hold them (the near map);
                // the far map gets their average.
                float fine = saturate(1.5 - _OKMarkTexel * 2);
                float n = Smooth(i.world / 16, 255) * 0.45 + Smooth(i.world / 4 + 17, 1023) * 0.35 + Smooth(i.world / 2 + 41, 1023) * 0.2;
                float eddies = Smooth(i.world + 3, 4095) * 0.6 + Smooth(i.world * 2 + 7, 8191) * 0.4;
                n = lerp(n, n * 0.65 + eddies * 0.35, fine);
                // Churned water: long streaks along the ship's path, which stay where they are on the water
                float churn = i.kind.z, body = n;
                if (churn > 0)
                {
                    float streaks = Smooth(i.local / float2(1.8, 10) + 5, 0xFFFFFFFFu) * 0.6
                                  + lerp(0.5, Smooth(i.local / float2(0.6, 3) + 23, 0xFFFFFFFFu), fine) * 0.4;
                    body = lerp(n, n * 0.4 + streaks * 0.6, churn);
                    body = saturate((body - 0.5) * lerp(1, 2.2, churn) + 0.5);      // as spread out as one noise
                }
                float r = across + (body - 0.5) * (i.kind.x > 0.5 ? 0.45 : lerp(0.6, 0.9, churn));
                float edge = smoothstep(1, 0.3, r) * ends;
                float rim = abs(i.kind.x - 1) < 0.5 ? lerp(0.5, 1, smoothstep(0.4, 0.85, r)) : 1;        // a blast pushes the foam out into a ring
                float a = i.amount.x * edge * rim;
                // Churned water is white where the noise is above 1 - amount: patches and streaks with blue water between
                // them, and 'amount' is still the share of white
                float patches = saturate((a - (1 - body)) * 2 + a * 0.3);       // soft, so the water shader's lace makes the edges
                float foam = lerp(a * lerp(0.4, 1.2, body), patches, churn);
                return float4(foam, i.amount.y * edge * lerp(0.6, 1.1, n), lift, 0);
            }
            ENDHLSL
        }
    }
}
