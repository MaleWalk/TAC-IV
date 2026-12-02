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
        #pragma multi_compile_local _ _PICKED

        struct Part { float4 unit, offset, normal; };     // unit.w = material, offset.w = how much of the roof height
        struct Item { float3 pos; float2 axis, halfSize; float height, roof, pitch; uint style, seed; };
        StructuredBuffer<Part> _Parts;
        StructuredBuffer<Item> _Items;
        StructuredBuffer<float4> _Seen;                   // from CityCull.compute: item number, sun, size, snow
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
        };

        Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
        {
            #ifdef _PICKED
            float4 seen = _Seen[instance];
            Item b = _Items[(uint)seen.x];
            b.height *= seen.z; b.roof *= seen.z;
            #else
            Item b = _Items[instance];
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
                else if (mat == 4) c = SRGB(0.64, 0.63, 0.60) * (1 + 0.10 * grain);                             // concrete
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
                else if (mat == 11) c = SRGB(0.95, 0.94, 0.88);
                else if (mat == 6) c = SRGB(0.30, 0.22, 0.18);                                                  // insulators
                else c = SRGB(0.50, 0.33, 0.27);                                                                // brick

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
                        lit += tint * glass * on * _TrueSun.w * (style == 3 && y < 3.1 ? 0.9 : 0.45);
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
            float4 ShadowVert(uint id : SV_VertexID, uint instance : SV_InstanceID) : SV_POSITION
            {
                Varyings v = Vert(id, instance);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(v.positionWS, v.normalWS, _LightDirection)));
            }
            half4 Frag() : SV_Target { return 0; }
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
            half4 Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
