// Draws the screen display (see HudDraw.cs): boxes, lines, discs, rings and letters, all in one go.
Shader "Hidden/Custom/Hud"
{
    Properties { _MainTex ("Letters", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Blend One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            struct Item { float4 box, clip, uv; float2 down; uint color; float kind; float4 more; };
            StructuredBuffer<Item> _Items;
            int _First;
            float _ToLinear;
            sampler2D _MainTex;

            struct V
            {
                float4 pos : SV_POSITION;
                float2 p : TEXCOORD0;                      // screen pixels from the top left
                nointerpolation uint id : TEXCOORD1;
                nointerpolation float4 color : TEXCOORD2;
            };

            V Vert(uint vertex : SV_VertexID)
            {
                static const float2 Corner[6] = { float2(0, 0), float2(1, 0), float2(0, 1), float2(0, 1), float2(1, 0), float2(1, 1) };
                V o;
                o.id = (uint)_First + vertex / 6u;
                Item i = _Items[o.id];
                float2 c = Corner[vertex % 6u];
                uint kind = (uint)(i.kind + 0.5);
                float2 lo = i.box.xy, hi = i.box.zw;
                if (kind == 1u)                            // line
                {
                    float2 d = i.box.zw - i.box.xy, along = d / max(length(d), 1e-4), side = float2(-along.y, along.x);
                    float wide = i.more.x + 1.5;
                    o.p = lerp(i.box.xy - along * 1.5, i.box.zw + along * 1.5, c.x) + side * ((c.y * 2 - 1) * wide);
                }
                else
                {
                    float room = 1.5;
                    if (kind == 2u) { lo = i.box.xy - i.more.x; hi = i.box.xy + i.more.x; }
                    if (kind == 3u) { lo = i.box.xy - i.more.x - i.more.y; hi = i.box.xy + i.more.x + i.more.y; }
                    if (kind == 5u) room += max(max(abs(i.more.x), abs(i.more.y)), i.more.w);
                    if (kind == 6u || kind == 0u) room = 0.5;
                    o.p = lerp(lo - room, hi + room, c);
                }
                o.pos = mul(UNITY_MATRIX_VP, float4(o.p, 0, 1));
                o.color = float4(i.color & 255u, i.color >> 8 & 255u, i.color >> 16 & 255u, i.color >> 24) / 255.0;
                if (_ToLinear > 0.5) o.color.rgb = GammaToLinearSpace(o.color.rgb);
                return o;
            }

            float Box(float2 p, float2 lo, float2 hi)
            {
                float2 e = saturate(min(p - lo, hi - p) + 0.5);
                return e.x * e.y;
            }

            // Letter at a pixel. Nothing outside its own box.
            float Letter(Item i, float2 p)
            {
                float2 f = (p - i.box.xy) / max(i.box.zw - i.box.xy, 1e-3);
                if (any(f < 0.0) || any(f > 1.0)) return 0.0;
                return tex2Dlod(_MainTex, float4(i.uv.xy + i.uv.zw * f.x + i.down * f.y, 0, 0)).a;
            }

            float4 Frag(V v) : SV_Target
            {
                Item i = _Items[v.id];
                uint kind = (uint)(i.kind + 0.5);
                float2 p = v.p;
                float cover = 0.0;
                if (kind == 0u) cover = Box(p, i.box.xy, i.box.zw);
                else if (kind == 1u)
                {
                    float2 d = i.box.zw - i.box.xy, o = p - i.box.xy;
                    float len = max(length(d), 1e-4), along = dot(o, d) / len, off = abs(o.x * d.y - o.y * d.x) / len;
                    cover = saturate(i.more.x - off + 0.5) * saturate(min(along, len - along) + 0.5) * min(1.0, i.more.x * 2.0);
                }
                else if (kind == 2u) cover = saturate((i.more.x - length(p - i.box.xy)) / max(i.more.y, 1.0) + 0.5 / max(i.more.y, 1.0));
                else if (kind == 3u)
                {
                    float2 o = p - i.box.xy;
                    float r = length(o);
                    cover = saturate(i.more.y - abs(r - i.more.x) + 0.5);
                    if (i.more.w - i.more.z < 6.28)
                    {
                        float a = atan2(o.x, -o.y);                                // 0 = up, clockwise
                        a = i.more.z + fmod(a - i.more.z + 25.1327412, 6.2831853);
                        float past = min(a - i.more.z, i.more.w - a);
                        if (a > i.more.w) past = -min(a - i.more.w, i.more.z + 6.2831853 - a);
                        cover *= saturate(past * r + 0.5);
                    }
                }
                else if (kind == 4u)
                {
                    float2 half_ = (i.box.zw - i.box.xy) * 0.5, q = abs(p - (i.box.xy + i.box.zw) * 0.5) - half_ + i.more.x;
                    cover = saturate(0.5 - (length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - i.more.x));
                }
                else if (kind == 6u)                                               // dark around a round glass
                {
                    float r = length(p - i.more.xy) / i.more.z, edge = saturate((r - 0.60) / 0.31);
                    cover = Box(p, i.box.xy, i.box.zw) * saturate(max((r - 0.905) * i.more.z, edge * edge * edge * 0.6));
                }
                float clipped = Box(p, i.clip.xy, i.clip.zw);
                if (kind == 5u)
                {
                    float ink = Letter(i, p) * v.color.a, under = 0.0, light = 0.0;
                    if (i.more.w > 0.0)                                            // light edge all round
                    {
                        static const float2 Way[8] = { float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1), float2(0.7, 0.7), float2(-0.7, 0.7), float2(0.7, -0.7), float2(-0.7, -0.7) };
                        for (int k = 0; k < 8; k++) light = max(light, Letter(i, p + Way[k] * i.more.w));
                        light *= i.more.z * v.color.a;
                    }
                    else if (i.more.z > 0.0) under = Letter(i, p - i.more.xy) * i.more.z * v.color.a;       // shadow
                    float below = max(under, light);
                    return float4(v.color.rgb * ink + (light > 0.0 ? 1.0 : 0.0) * below * (1.0 - ink), ink + below * (1.0 - ink)) * clipped;
                }
                float a = cover * v.color.a * clipped;
                return float4(v.color.rgb * a, a);
            }
            ENDHLSL
        }
    }
}
