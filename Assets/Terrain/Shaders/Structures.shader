Shader "Custom/Structures"
{
    // Buildings, bridges, pylons and poles. Shapes come from StructureMeshes.cs.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+5" }
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "CDLODHeight.hlsl"
        #include "Biome.hlsl"
        #include "Atmosphere.hlsl"
        #include "Roads.hlsl"
        #include "Lamps.hlsl"
        #include "Broken.hlsl"
        #pragma multi_compile_local _ _PICKED _DAMAGED

        struct Part { float4 unit, offset, normal; };     // unit.w = material, offset.w = how much of the roof height
        struct Item { float3 pos; float2 axis, halfSize; float height, roof, pitch; uint style, seed; };
        StructuredBuffer<Part> _Parts;
        StructuredBuffer<Item> _Items;
        float4 _ItemShift;                                // where the list's origin is now
        StructuredBuffer<float4> _Seen;                   // from CityCull.compute: item number, sun, size, snow
        struct Extra { uint first, count; float sink, cut; float2 lean; float hurt, up; };      // from Destruction.cs
        StructuredBuffer<Extra> _Extra;
        StructuredBuffer<float4> _Marks;                  // holes: place inside the building, size
        TEXTURE2D_ARRAY(_SignText); SAMPLER(sampler_SignText);
        float4 _SignCells;

        struct Varyings
        {
            precise float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS : TEXCOORD1;
            float3 local : TEXCOORD2;
            nointerpolation float3 localNormal : TEXCOORD3;
            nointerpolation float4 size : TEXCOORD4;      // half x, half z, height, along
            nointerpolation uint3 info : TEXCOORD5;       // material, style, seed
            float shade : TEXCOORD6;
            float snow : TEXCOORD7;
            #ifdef _DAMAGED
            float3 inside : TEXCOORD8;                    // place inside the building
            nointerpolation uint2 marks : TEXCOORD9;
            nointerpolation float2 damage : TEXCOORD10;   // height of broken walls, damage 0..1
            #endif
        };

        Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
        {
            #ifdef _PICKED
            float4 seen = _Seen[instance];
            Item b = _Items[(uint)seen.x];
            b.pos += _ItemShift.xyz;
            b.height *= seen.z; b.roof *= seen.z;
            #else
            Item b = _Items[instance];
            b.pos += _ItemShift.xyz;
            #ifndef _DAMAGED
            // Broken ones are drawn by Destruction.cs. Thin things turn into soft strips further away (Wires.shader)
            if (b.style <= 9u && IsBroken(b.seed, b.halfSize.x, b.axis.x) || (b.style == 7u || b.style == 8u) && distance(b.pos, _WorldSpaceCameraPos) > 260)
            {
                Varyings none = (Varyings)0;
                none.positionCS = float4(2, 2, 2, 1);
                return none;
            }
            #endif
            #endif
            if (b.style <= 6u || b.style == 9u)          // no two buildings quite the same size, so walls that touch never fight
            {
                uint h = b.seed * 2654435761u;
                b.halfSize += 0.02 + 0.10 * float2(h >> 8 & 255u, h >> 16 & 255u) / 255.0;
                b.height += 0.30 * (h >> 24) / 255.0;
            }
            Part v = _Parts[id];
            float3 p = v.unit.xyz * float3(b.halfSize.x, b.height, b.halfSize.y) + v.offset.xyz;
            if (b.style == 10u && b.height > 0) p.y *= b.height;                 // low tunnels
            p.y += v.offset.w * b.roof * (b.style == 10u ? 0 : 1) + b.pitch * p.z;
            float3 n = v.normal.xyz;
            if (v.unit.w == 1) n = normalize(float3(n.x * b.roof, n.y * b.halfSize.x, n.z * b.roof) + float3(0, 1e-4, 0));
            float2 side = float2(b.axis.y, -b.axis.x);

            Varyings o;
            o.local = p;
            #ifdef _DAMAGED
            Extra x = _Extra[instance];
            o.inside = p + float3(0, x.up, 0);
            o.marks = uint2(x.first, x.count);
            o.damage = float2(x.cut, x.hurt);
            if (b.style == 13u) p.y -= b.height * 0.5;
            if (b.style == 14u)                           // loose pieces tumble
            {
                float s = sin(b.roof), k = cos(b.roof);
                p.y -= b.height * 0.5;
                p = float3(p.x, p.y * k - p.z * s, p.y * s + p.z * k);
                n = float3(n.x, n.y * k - n.z * s, n.y * s + n.z * k);
            }
            p.xz += x.lean * max(o.inside.y, 0);
            p.y -= x.sink;
            #endif
            o.localNormal = v.normal.xyz;
            o.positionWS = b.pos + float3(side.x * p.x + b.axis.x * p.z, p.y, side.y * p.x + b.axis.y * p.z);
            o.normalWS = float3(side.x * n.x + b.axis.x * n.z, n.y, side.y * n.x + b.axis.y * n.z);
            o.positionCS = TransformWorldToHClip(o.positionWS - float3(0, EarthDrop(o.positionWS.xz, _TerrainCam.xz), 0));
            o.size = float4(b.halfSize, b.height, b.roof);
            o.info = uint3((uint)(v.unit.w + 0.5), b.style, b.seed);
            #ifdef _PICKED
            o.shade = seen.y;
            o.snow = seen.w;
            #else
            o.shade = HillShadow(b.pos + float3(0, max(b.height * 0.6, 3), 0), 1);
            o.snow = 1 - smoothstep(0.3, 0.4, SampleClimate(b.pos.xz + _TerrainOrigin.xy, b.pos.y).x);
            #endif
            return o;
        }

        #ifdef _DAMAGED
        // x: below 0 = nothing left here. y = distance to the closest hole.
        float2 HoleEdge(Varyings i)
        {
            float3 p = i.inside;
            if (i.info.y == 13u) return 0.07 * (0.75 + 0.25 * sin(atan2(i.local.y - 0.07, i.local.x) * 5 + i.info.z)) - length(i.local.xy - float2(0, 0.07));
            if (i.info.y >= 14u) return 100;
            // Edges follow broken bricks: work in little blocks along the wall
            float3 cell = float3(0.30, 0.16, 0.30), free = step(abs(i.localNormal), 0.5);
            float3 q = lerp(p, (floor(p / cell) + 0.5) * cell, free);
            float wob = 0.4 * sin(dot(q, float3(2.1, 3.3, 1.7))) + 0.3 * sin(dot(q, float3(-4.7, 3.9, 5.1))) + 0.5 * (frac(sin(dot(floor(p / cell * 0.5) * free, float3(12.99, 78.23, 37.72))) * 437.5) - 0.5);
            float d = 100, soft = 100, keep = i.info.y == 12u ? 0.75 : 1;                      // floors stick out of the hole
            for (uint k = 0; k < i.marks.y; k++)
            {
                float4 m = _Marks[i.marks.x + k];
                d = min(d, length(q - m.xyz) - m.w * keep * (1 + 0.22 * wob));
                soft = min(soft, length(p - m.xyz) - m.w * keep * (1 + 0.16 * wob));
            }
            float2 block = floor((p.xz + 0.4) / 1.3) * free.xz;
            float jag = 0.55 * (frac(sin(dot(block, float2(12.99, 78.23)) + i.info.z % 63u) * 437.5) - 0.6) + 0.12 * wob;
            float left = i.damage.x * (1 + jag) - q.y;
            soft = min(soft, i.damage.x - p.y);
            return float2(min(d, left), soft);
        }
        #endif
        float Cut(Varyings i)
        {
            #ifdef _DAMAGED
            float2 e = HoleEdge(i);
            clip(e.x);
            return max(e.y, 0.02);
            #else
            return 100;
            #endif
        }

        float Rand(uint seed, uint k) { return frac((float)((seed ^ (k * 2654435761u)) & 0xFFFFu) * 0.000157 + k * 0.371); }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REALTIME_GI

            // Share of a box [lo, hi] covered by a pixel of size px at x
            float Band(float x, float lo, float hi, float px) { return saturate((min(x + px * 0.5, hi) - max(x - px * 0.5, lo)) / px); }

            // Rows of windows. Returns coverage; far away it turns into an even tint.
            static float2 WindowCell = 0;      // which window the last call was in
            float Windows(float u, float v, float2 cell, float2 size, float px)
            {
                WindowCell = floor(float2(u, v) / cell);
                float2 f = float2(frac(u / cell.x), frac(v / cell.y)) * cell;
                float2 lo = (cell - size) * 0.5;
                float sharp = Band(f.x, lo.x, lo.x + size.x, px) * Band(f.y, lo.y, lo.y + size.y, px);
                return lerp(sharp, size.x * size.y / (cell.x * cell.y), smoothstep(0.3, 1.0, px / min(cell.x, cell.y) * 2.2));
            }

            static const float3 HouseWalls[6] = { SRGB(0.86, 0.82, 0.74), SRGB(0.78, 0.70, 0.60), SRGB(0.66, 0.45, 0.36), SRGB(0.82, 0.80, 0.78), SRGB(0.72, 0.74, 0.70), SRGB(0.85, 0.76, 0.58) };
            static const float3 Roofs[4] = { SRGB(0.52, 0.30, 0.24), SRGB(0.36, 0.34, 0.34), SRGB(0.46, 0.36, 0.30), SRGB(0.40, 0.26, 0.23) };
            static const float3 Blocks[4] = { SRGB(0.70, 0.67, 0.62), SRGB(0.62, 0.50, 0.42), SRGB(0.76, 0.74, 0.70), SRGB(0.58, 0.58, 0.58) };
            static const float3 Metals[4] = { SRGB(0.60, 0.63, 0.65), SRGB(0.38, 0.48, 0.56), SRGB(0.55, 0.28, 0.23), SRGB(0.48, 0.52, 0.44) };

            half4 Frag(Varyings i) : SV_Target
            {
                float edge = Cut(i);
                uint mat = i.info.x, style = i.info.y, seed = i.info.z;
                float3 n = normalize(i.normalWS);
                float3 cam = GetCameraPositionWS();
                float3 view = normalize(cam - i.positionWS);
                if (mat >= 2 && dot(n, view) < 0 && (style == 7 || style == 8)) n = -n;      // thin beams have two sides
                bool onX = abs(i.localNormal.x) > 0.5;
                float u = onX ? i.local.z : i.local.x;                // metres along the wall
                float y = i.local.y;
                float px = max(length(fwidth(i.positionWS)), 0.01);
                float grain = DetailNoise(i.positionWS.xz + i.positionWS.y, 1) * saturate(1 - px * 2);

                float3 c = SRGB(0.6, 0.6, 0.6);
                float glass = 0, metal = 0;
                if (mat == 0)
                {
                    float width = 2 * (onX ? i.size.y : i.size.x);
                    if (style == 0)                                    // house
                    {
                        c = HouseWalls[seed % 6u];
                        float w = Windows(u + width * 0.5, y, float2(width / max(2, round(width / 3.4)), 2.9), float2(1.1, 1.25), px);
                        float door = Band(u, -0.55, 0.55, px) * step(y, 2.1) * step(0, y) * step(i.localNormal.x, -0.5);
                        w *= step(y, i.size.z) * step(0.2, y);
                        float frame = Windows(u + width * 0.5, y, float2(width / max(2, round(width / 3.4)), 2.9), float2(1.4, 1.55), px) * step(y, i.size.z) * step(0.2, y);
                        c = lerp(c, SRGB(0.92, 0.91, 0.88), frame * 0.9);
                        glass = w * (1 - door);
                        c = lerp(c, SRGB(0.35, 0.22, 0.16), door);
                    }
                    else if (style == 1)                               // flats
                    {
                        c = Blocks[seed % 4u];
                        float w = width / max(2, round(width / 3.2));
                        glass = Windows(u + width * 0.5, y, float2(w, 3.1), float2(1.6, 1.5), px) * step(0.2, y);
                        c = lerp(c, c * 0.8, Band(frac(y / 3.1) * 3.1, 0, 0.18, px));
                    }
                    else if (style == 2)                               // office: bands or a curtain of glass
                    {
                        bool curtain = (seed & 1u) == 0 || i.size.z > 130;
                        c = i.size.z > 380 ? SRGB(0.36, 0.52, 0.48) : curtain ? SRGB(0.45, 0.47, 0.50) : Blocks[(seed >> 2) % 4u];
                        float w = width / max(2, round(width / (curtain ? 1.8 : 3.2)));
                        glass = Windows(u + width * 0.5, y, float2(w, 3.4), curtain ? float2(w - 0.16, 2.9) : float2(w - 0.7, 1.9), px);
                        if (y < 4) glass = max(glass, Windows(u + width * 0.5, y, float2(w * 2, 4), float2(w * 2 - 0.4, 3.2), px));
                    }
                    else if (style == 3)                               // shop: big panes downstairs
                    {
                        c = lerp(Blocks[(seed >> 1) % 4u], HouseWalls[seed % 6u], 0.5);
                        if (y < 3.1)
                        {
                            float w = width / max(2, round(width / 4.5));
                            glass = Windows(u + width * 0.5, y + 0.15, float2(w, 3.4), float2(w - 0.7, 2.2), px) * step(0.2, y);
                            float3 sign = 0.5 + 0.35 * cos(6.2832 * (Rand(seed, 3) + float3(0, 0.33, 0.67)));
                            c = lerp(c, sign * sign, Band(y, 2.65, 3.1, px));
                        }
                        else glass = Windows(u + width * 0.5, y, float2(width / max(2, round(width / 3)), 3.1), float2(1.2, 1.5), px);
                    }
                    else if (style == 4)                               // warehouse or barn
                    {
                        c = Metals[seed % 4u] * (1 + 0.10 * sin(u * 12) * saturate(1 - px * 6));
                        float door = (Band(u, -2.4, 2.4, px)) * step(y, 4.2) * step(0.0, y) * (onX ? 0 : 1);
                        c = lerp(c, SRGB(0.42, 0.42, 0.42) * (1 + 0.1 * sin(y * 16) * saturate(1 - px * 6)), door);
                    }
                    else if (style == 5 || style == 6)                 // church
                    {
                        c = SRGB(0.68, 0.64, 0.56) * (1 + 0.06 * grain);
                        float w = style == 5 ? Windows(u + width * 0.5, y, float2(width / max(2, round(width / 4.5)), 9), float2(1.1, 4.2), px)
                                             : Band(u, -0.5, 0.5, px) * Band(y, i.size.z - 5, i.size.z - 2, px);
                        glass = w;
                    }
                    else { c = SRGB(0.46, 0.50, 0.47); metal = 0.4; }  // electric boxes
                    c *= lerp(0.75, 1, smoothstep(-0.3, 1.2, y)) * (1 + 0.06 * grain);       // dirty at the bottom
                }
                else if (mat == 1)                                     // roof
                {
                    bool flatRoof = style == 1 || style == 2 || style == 3 || style == 9;
                    c = style == 4 ? Metals[(seed >> 3) % 4u] * 0.9 : flatRoof ? SRGB(0.45, 0.44, 0.43) : style >= 5 ? SRGB(0.34, 0.36, 0.38) : Roofs[(seed >> 4) % 4u];
                    if (!flatRoof) c *= 1 + 0.10 * sin((style == 4 ? i.local.z * 10 : i.local.y * 18)) * saturate(1 - px * 8);
                    c *= 1 + 0.1 * grain;
                }
                else if (mat == 2) { c = SRGB(0.58, 0.60, 0.61); metal = 0.3; }                                // steel
                else if (mat == 3) c = SRGB(0.38, 0.29, 0.22) * (1 + 0.2 * grain);                              // wood
                else if (mat == 4)                                                                              // concrete
                {
                    c = SRGB(0.64, 0.63, 0.60) * (1 + 0.10 * grain);
                    if (style == 8u && y > 0.5 && y < 1.9)                                                      // yellow and black band of a street pole
                        c = lerp(SRGB(0.10, 0.10, 0.10), SRGB(0.86, 0.66, 0.08), Band(frac(y / 0.35 + atan2(i.local.z, i.local.x) * 0.32) * 0.35, 0, 0.175, px));
                }
                else if (mat == 5)                                                                              // bridge road
                {
                    c = Tarmac(grain);
                    float halfWidth = i.size.x - 0.6;
                    if ((seed & 0x8000u) != 0)                                                                  // real roads
                    {
                        halfWidth = i.size.x - (style == 10 && (seed & 0x400u) != 0 ? 0.9 : 0.5);
                        c *= 1 - 0.08 * exp(-pow((abs(i.local.x) - halfWidth * 0.5) / 0.9, 2));
                        float4 l = RealLines(i.local.x, halfWidth, i.local.z + i.size.w, px, seed);
                        c = lerp(c, l.rgb, l.a);
                    }
                    else c = lerp(c, SRGB(0.82, 0.81, 0.76), RoadLines(i.local.x, halfWidth, i.local.z + i.size.w, px, true));
                }
                else if (mat == 8)                                                                              // motorway sign
                {
                    float2 cell = float2((i.local.x - i.size.x + 7.4) / 6.4, (i.local.y - i.size.z + 0.1) / 2.0);
                    uint per = (uint)(_SignCells.x * _SignCells.y), k = seed % per;
                    float2 at = float2(k % (uint)_SignCells.x, (uint)_SignCells.y - 1 - k / (uint)_SignCells.x);
                    float ink = SAMPLE_TEXTURE2D_ARRAY(_SignText, sampler_SignText, (at + saturate(cell)) / _SignCells.xy, seed / per).r;
                    c = lerp(SRGB(0.02, 0.40, 0.24), SRGB(0.95, 0.95, 0.95), ink);
                    metal = 0.2;
                }
                else if (mat == 9)                                                                              // inside a tunnel
                {
                    c = y < 3.2 ? SRGB(0.82, 0.83, 0.80) * lerp(0.75, 1, smoothstep(0, 1.2, y)) : SRGB(0.42, 0.42, 0.42);
                    c *= 1 + 0.06 * grain;
                }
                else if (mat == 10)                                                                             // noise wall
                {
                    float f = frac(i.local.z / 4), frame = 1 - Band(f * 4, 0.12, 4, px);
                    c = lerp(lerp(SRGB(0.45, 0.55, 0.52), SRGB(0.62, 0.66, 0.66), step(1.2, y)), SRGB(0.40, 0.42, 0.42), frame);
                }
                else if (mat == 12)                                                                             // rubble
                {
                    uint was = seed & 15u;
                    c = was == 0u ? HouseWalls[(seed >> 4) % 6u] * 0.7 : was == 4u ? Metals[(seed >> 4) % 4u] * 0.7 : Blocks[(seed >> 4) % 4u] * 0.62;
                    c = lerp(c, SRGB(0.45, 0.43, 0.40), 0.55 + 0.35 * DetailNoise(i.positionWS.xz, 2) * saturate(1 - px)) * (0.85 + 0.35 * grain);
                }
                else if (mat == 11) c = SRGB(0.95, 0.94, 0.88);
                else if (mat == 6) c = SRGB(0.30, 0.22, 0.18);                                                  // insulators
                else c = SRGB(0.50, 0.33, 0.27);                                                                // brick

                #ifdef _DAMAGED
                float inner = 0;
                if (style <= 6u)
                {
                    float hurt = i.damage.y;
                    if (mat <= 1u && dot(n, view) < 0)                                           // looking at a wall from inside
                    {
                        inner = 1;
                        n = -n;
                        glass = 0;
                        c = SRGB(0.40, 0.37, 0.34) * (1 + 0.15 * grain);
                    }
                    float raw = 1 - smoothstep(0.12, 0.35, edge);                                // bare brick and concrete around a hole
                    float brick = saturate(Band(frac(i.inside.y / 0.22) * 0.22, 0, 0.03, px) * 0.35);
                    c = lerp(c, SRGB(0.50, 0.41, 0.35) * (1 - brick), raw);
                    glass *= smoothstep(0.35, 0.45, edge);
                    // Broken windows
                    float gone = step(Rand(seed + (uint)(WindowCell.x + 500) * 7u + (uint)max(WindowCell.y + 1, 0) * 131u, 5), hurt * 1.1) * (glass > 0.01 ? 1 : 0);
                    c = lerp(c, SRGB(0.07, 0.07, 0.07), gone * glass);
                    glass *= 1 - gone;
                    // Cracks
                    float2 q = float2(onX ? i.inside.z : i.inside.x, i.inside.y);
                    float along = q.x + 0.6 * DetailNoise(q * 1.3, 1) + 0.22 * DetailNoise(q * 5 + 7, 1) + 0.08 * DetailNoise(q * 15, 1);
                    float crack = abs(frac(along / 5 + Rand(seed, 2)) - 0.5) * 5;
                    float thin = 0.018 * (0.4 + 0.6 * saturate(DetailNoise(q * 0.6 + 31, 1) + 0.5));
                    c *= 1 - 0.75 * saturate(hurt * 2 - edge * 0.12) * saturate((thin + px * 0.5 - crack) / max(px, 0.004)) * saturate(thin / px) * (mat == 0 ? 1 : 0);
                }
                if (style == 12u) { inner = 1; c = SRGB(0.48, 0.47, 0.45) * (1 + 0.12 * grain); }
                if (style == 13u) c = SRGB(0.10, 0.10, 0.10);
                else if (style == 14u || style == 15u) c *= 0.85;
                else c *= lerp(0.22, 1, smoothstep(0, 1.9, edge + 0.6 * grain + 0.3 * DetailNoise(i.inside.xy * 3 + i.inside.z, 1)));                    // burnt
                #endif
                float snow = _Wetness.y * 0.85 * smoothstep(0.4, 0.8, n.y) * i.snow * (mat == 5 ? 0.35 : 1);
                c = lerp(c, SRGB(0.70, 0.74, 0.79), snow);
                float wet = _Wetness.x * (1 - snow);
                c *= 1 - 0.25 * wet;

                float facing = saturate(dot(n, _SunDirection.xyz));
                float shade = i.shade * CloudShadow(i.positionWS);
                if (facing > 0) shade *= NearShadow(i.positionWS + n * 0.08);
                float3 ambient = AmbientAt(n, i.positionCS.xy);
                #ifdef _SCREEN_SPACE_OCCLUSION
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                ambient *= ao.indirectAmbientOcclusion;
                #endif
                #ifdef _DAMAGED
                ambient *= 1 - 0.80 * inner;
                #endif
                float3 sun = _SunColor.rgb * shade;
                float3 lit = c * (sun * facing + ambient + _SunColor.rgb * _SunDirection.y * 0.05 * BOUNCE_GUESS);
                float3 hv = normalize(view + _SunDirection.xyz);
                float shine = pow(saturate(dot(n, hv)), 80) * facing;
                lit += sun * shine * (metal + wet * 0.3);

                if (style == 10 && (seed & 0x8400u) == 0x8400u && mat != 4)                                     // lamps in tunnels
                {
                    float lamp = Band(abs(i.local.x), i.size.x * 0.72 - 0.35, i.size.x * 0.72 + 0.05, px) * step(4, y) * step(frac((i.local.z + i.size.w) / 6), 0.5);
                    lit = c * (0.85 + 0.35 * saturate(n.y)) * float3(1, 0.93, 0.80) + lamp * float3(2.2, 2.0, 1.6) * (mat == 9 ? 1 : 0);
                }
                if (glass > 0)
                {
                    float3 r = reflect(-view, n);
                    float f = 0.06 + 0.7 * pow(1 - saturate(dot(n, view)), 4);
                    float room = lerp(0.5 + 0.5 * Rand(seed + (uint)(abs(floor(u / 1.7)) + 31 * abs(floor(y / 3.0))), 7), 0.75, smoothstep(0.25, 0.8, px));
                    float3 g = SRGB(0.16, 0.18, 0.21) * room * (ambient + sun * facing * 0.3) + SkyColor(normalize(float3(r.x, abs(r.y) + 0.05, r.z))) * f + sun * shine * 2;
                    lit = lerp(lit, g, glass);
                }
                // Night: lights on behind some of the windows, and street lamps glow
                [branch] if (_TrueSun.w > 0.01)
                {
                    if (mat == 0 && glass > 0.01)
                    {
                        uint room = seed * 1597334677u + (uint)(WindowCell.x + 500) * 3812015801u + (uint)max(WindowCell.y + 1, 0) * 2912667907u + (onX ? 17u : 0u) + (n.x + n.z > 0 ? 31u : 0u);
                        room = (room ^ (room >> 15)) * 2246822519u; room ^= room >> 13;
                        float on = lerp(step(0.6, (room & 1023u) / 1023.0), 0.06 + 0.30 * Rand(seed, 11), smoothstep(0.4, 1.3, px));
                        float3 tint = lerp(float3(1.0, 0.62, 0.28), float3(0.85, 0.92, 1.0), style == 2 ? 0.6 : lerp(step(0.7, (room >> 10 & 1023u) / 1023.0), 0.3, smoothstep(0.4, 1.3, px)) * 0.8);
                        lit += tint * glass * on * _TrueSun.w * (style == 3 && y < 3.1 ? 0.9 : 0.45)
                        #ifdef _DAMAGED
                        * (i.damage.y > 0.15 ? 0 : 1)                                           // the power is out
                        #endif
                        ;
                    }
                    lit += c * LampLight(i.positionWS, n);
                    if (mat == 5 && (seed & 15u) <= 3u) lit += c * float3(1.0, 0.75, 0.48) * (1.0 * LampsFar(i.positionWS));
                    if (mat == 11) lit += float3(6.0, 4.6, 3.0) * _TrueSun.w;
                }
                return half4(ApplyFog(lit, i.positionWS, cam), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment Frag
            float3 _LightDirection;
            #ifdef _DAMAGED
            Varyings ShadowVert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                Varyings v = Vert(id, instance);
                v.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(v.positionWS, v.normalWS, _LightDirection)));
                return v;
            }
            half4 Frag(Varyings i) : SV_Target { Cut(i); return 0; }
            #else
            float4 ShadowVert(uint id : SV_VertexID, uint instance : SV_InstanceID) : SV_POSITION
            {
                Varyings v = Vert(id, instance);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(v.positionWS, v.normalWS, _LightDirection)));
            }
            half4 Frag() : SV_Target { return 0; }
            #endif
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { Cut(i); return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { Cut(i); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
