Shader "Custom/CDLODTerrain"
{
    Properties
    {
        [NoScaleOffset] _GroundColour ("Ground photos: colour", 2DArray) = "" {}
        [NoScaleOffset] _GroundShape ("Ground photos: shape", 2DArray) = "" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "CDLODHeight.hlsl"
        #include "Biome.hlsl"
        #include "Atmosphere.hlsl"
        #include "Roads.hlsl"
        #include "Lamps.hlsl"
        #include "Rivers.hlsl"
        #include "GroundTextures.hlsl"

        struct NodeData { float2 offset; float size, lod, morphStart, morphEnd; };
        StructuredBuffer<NodeData> _Nodes;

        struct Varyings
        {
            precise float4 positionCS : SV_POSITION;      // same in every pass, to the last bit
            float3 positionWS : TEXCOORD0;
            float lod : TEXCOORD1;
            float bumps : TEXCOORD2;      // 0 = smooth ground
        };

        Varyings Vert(float3 grid : POSITION, uint id : SV_InstanceID)
        {
            NodeData n = _Nodes[id];
            float cell = n.size / 64.0;
            float2 p = n.offset + grid.xz * cell;
            float3 d = float3(p.x - _TerrainCam.x, _TerrainCam.y, p.y - _TerrainCam.z);
            float morph = saturate((length(d) - n.morphStart) / (n.morphEnd - n.morphStart));
            float2 odd = frac(grid.xz * 0.5) * 2.0;
            p -= odd * cell * morph;         // slide odd vertices onto the coarser grid

            Varyings o;
            o.lod = n.lod + morph;
            float h = SampleHeight(p + _TerrainOrigin.xy, o.lod);
            o.bumps = 1;
            if (o.lod < 2)
            {
                o.bumps = RoadDetail(p) * RiverDetail(RiverAt(p)) * TownDetail(SampleCover(p + _TerrainOrigin.xy, 0).z);
                h += Detail(p, o.lod) * o.bumps;
            }
            o.positionWS = float3(p.x, h, p.y);
            o.positionCS = TransformWorldToHClip(o.positionWS - float3(0, EarthDrop(p, _TerrainCam.xz), 0));
            return o;
        }

        float3 TerrainNormal(float2 p, float lod, float smooth)
        {
            float2 t = p + _TerrainOrigin.xy;
            float e = 2.0 * exp2(clamp(lod - 1.0, 0.0, 10.0));
            float gx = (SampleHeight(t + float2(e, 0), lod) - SampleHeight(t - float2(e, 0), lod)) / (2 * e);
            float gz = (SampleHeight(t + float2(0, e), lod) - SampleHeight(t - float2(0, e), lod)) / (2 * e);
            if (lod < 2 && smooth > 0)
            {
                float b = Detail(p, lod);
                gx += (Detail(p + float2(0.5, 0), lod) - b) * 2 * smooth;
                gz += (Detail(p + float2(0, 0.5), lod) - b) * 2 * smooth;
            }
            return normalize(float3(-gx, 1, -gz));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex VertLit
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REALTIME_GI

            struct Lit
            {
                precise float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float lod : TEXCOORD1;
                float bumps : TEXCOORD6;
                float4 slow : TEXCOORD2;        // hill shadow, cloud shadow, distance of the water surface, rock layer wobble
                float4 climate : TEXCOORD3;     // temperature, wetness, forest patches, forest edge
                float4 cover : TEXCOORD4;       // trees, fields, built-up, bare or water
                float4 river : TEXCOORD5;       // see RiverAt
            };

            // Things that change slowly over the ground are worked out per corner, not per pixel.
            Lit VertLit(float3 grid : POSITION, uint id : SV_InstanceID)
            {
                Varyings v = Vert(grid, id);
                Lit o;
                o.positionCS = v.positionCS; o.positionWS = v.positionWS; o.lod = v.lod; o.bumps = v.bumps;
                float2 p = v.positionWS.xz;
                o.slow.x = HillShadow(v.positionWS, v.lod);
                o.slow.y = CloudShadow(v.positionWS);
                o.slow.z = length(float3(p.x - _TerrainCam.x, _TerrainCam.y, p.y - _TerrainCam.z));
                o.slow.w = DetailNoise(p, 512) * 3;
                o.cover = SampleCover(p + _TerrainOrigin.xy, v.lod);
                o.climate.xyz = SampleClimate(p + _TerrainOrigin.xy, v.positionWS.y, o.cover);
                o.climate.w = DetailNoise(p, 128) * 0.10;
                o.river = RiverAt(p);
                return o;
            }

            half4 Frag(Lit i) : SV_Target
            {
                float2 p = i.positionWS.xz;
                float y = i.positionWS.y, up = y - _SeaLevel;
                float3 cam = GetCameraPositionWS();
                float dist = length(i.positionWS - cam);
                float3 wx = ddx(i.positionWS), wy = ddy(i.positionWS);
                float px = max(max(length(wx.xz), length(wy.xz)), 0.02), sharp = exp2(_GlobalMipBias.x);
                wx *= sharp; wy *= sharp;
                float2 dx = wx.xz, dy = wy.xz;

                RoadHit way = FindRoad(p);
                float3 n = TerrainNormal(p, i.lod, i.bumps);
                float steep = 1 - n.y;

                // Slow noises for colour and edges, and what picks the copy of a photo
                float4 na = GroundNoise(p, 2048, px), nb = GroundNoise(p, 256, px), nc = GroundNoise(p, 32, px);
                float pick = nb.w, close = saturate(1.9 - dist / 38), mid = saturate(1 - dist / 6000);
                float grain = (nb.x - 0.5) * 1.1 + (nc.y - 0.5) * 1.3;
                float taiwan = _CoverRules.x;

                // --- What is here ---
                float3 cl = i.climate.xyz;
                float forest = ForestFrom(i.climate.w + (mid > 0 ? DetailNoise(p, 32) * 0.05 * mid : 0), cl, y) * (1 - smoothstep(0.24 + 0.06 * taiwan, 0.36 + 0.08 * taiwan, steep));
                float open = 1 - forest;
                float built = i.cover.z * open;
                float4 lot = built > 0.22 ? Lot(p, built, px) : 0;
                float paved = lot.x;
                float field = smoothstep(0.42, 0.58, i.cover.y + (nc.z - 0.5) * 0.3) * open * (1 - smoothstep(0.015, 0.06, steep)) * (1 - paved);
                float bare = smoothstep(0.38, 0.62, i.cover.w + (nc.w - 0.5) * 0.5) * open;
                float4 river = i.river;
                float rough = (nc.x - 0.5) * 10 + (nb.z - 0.5) * 18;
                float bed = saturate(0.5 - (river.z + rough * saturate(river.w * 0.04 + step(river.w, 0)) ) / 5) * step(river.z, 500);
                float near = saturate(1 - max(river.x, 0) / 3.0) * step(0.1, river.w);                                  // right at the water
                bed = max(bed, near * 0.8) * (1 - smoothstep(0.14, 0.30, steep + grain * 0.04));
                float pond = taiwan * smoothstep(0.30, 0.62, -i.cover.w + (nc.y - 0.5) * 0.12) * (1 - smoothstep(0.006, 0.03, steep)) * step(0.5, up) * saturate(river.z / 25) * step(40, river.x) * (1 - paved);
                field *= 1 - bed; bare *= 1 - bed;

                // --- Layers of ground, one over the other ---
                // Through water the ground seems to move
                float inRiver = step(0.1, river.w) * step(river.x, 30), below = river.y - y, under = inRiver * step(river.x, 4) * saturate(below / 0.05);
                float2 ground = p;
                [branch] if (under > 0 && dist < 80)
                {
                    float t = _RiverRules.y;
                    float2 w = SAMPLE_TEXTURE2D_LOD(_Ripples, sampler_LinearRepeat, p / 5.3 + float2(t * 0.06, t * 0.05), 1).rg + SAMPLE_TEXTURE2D_LOD(_Ripples, sampler_LinearRepeat, p / 3.7 - float2(t * 0.07, t * 0.04), 1).rg - 1;
                    ground += w * min(below, 1.5) * 0.16 * saturate(1.6 - dist / 50);
                }
                float3 grass = GrassColor(cl, GrassPatches(na, nb));
                float wild = smoothstep(0.44, 0.60, nb.z * 0.65 + nc.z * 0.35);
                Layer m;
                [branch] if (wild < 1) m = GroundLayer(p, dx, dy, 2, L_GRASS, pick, close);
                [branch] if (wild > 0)
                {
                    Layer t = GroundLayer(p, dx, dy, 4, L_WILD, pick, close);
                    if (wild < 1) m = Mix(m, t, saturate(wild + (t.height - m.height) * 0.4 * saturate(min(wild, 1 - wild) * 4))); else m = t;
                }
                m.color *= grass / TINT_MEAN;
                float dry = 1 - smoothstep(0.25, 0.48, cl.y + (nb.x - 0.5) * 0.15);
                [branch] if (dry > 0.01) Over(m, GroundLayer(p, dx, dy, 2, L_DRY, pick, close), grass / TINT_MEAN, dry);
                float grassy = 1;

                // Between the blades of grass you see darker, brown ground
                float soil = saturate(1.15 - dist / 30) * smoothstep(0.22, 0.45, cl.y) * smoothstep(0.12, 0.24, cl.x) * 0.7;

                float shine = 0;
                [branch] if (field > 0.01)
                {
                    Field fd = FieldAt(p, px);
                    Layer crop = GroundLayer(p, dx, dy, 2, L_GRASS, pick, close), earth = GroundLayer(p, dx, dy, 2, L_SOIL, pick, close);
                    crop.color *= fd.color / TINT_MEAN;
                    float rows = cos(fd.rows * 6.2832 / 0.8) * saturate(0.25 / px - 0.35) * 0.5;
                    earth.color *= 1 + rows * 0.35;
                    float lush = saturate(fd.grows * 1.25 - 0.12 + rows * 0.5 * fd.grows + (crop.height - 0.5) * 0.5);
                    Layer f = Mix(earth, crop, lush * step(0.01, fd.grows));
                    if (fd.grows < 0.05) f.color = lerp(f.color, fd.color, 0.5);
                    float wet = fd.water * saturate(0.75 - f.height * 0.5 - lush);
                    f.color *= 1 - 0.45 * wet;
                    f.slope *= 1 - wet;
                    shine = max(shine, wet * field);
                    f.color = lerp(f.color, grass * (0.8 + 0.4 * crop.height), fd.bank);
                    f.color = lerp(f.color, SRGB(0.50, 0.46, 0.38) * (0.7 + 0.6 * earth.height), fd.lane * 0.85);
                    Over(m, f, 1, field);
                    grassy *= 1 - field;
                }

                float floorShow = forest * (1 - smoothstep(300, 1100, dist));
                [branch] if (floorShow > 0.01)
                {
                    // Dead leaves and low plants; from above mostly the plants show
                    Layer t = GroundLayer(p, dx, dy, 2, L_LEAVES, pick, close);
                    float plants = saturate(0.35 + (nc.y - 0.5) * 1.5 + smoothstep(25, 120, dist) * 0.45);
                    t.color = lerp(t.color * (0.8 + 0.5 * nc.x), CanopyColor(cl) * (0.45 + 0.7 * t.height), plants);
                    Over(m, t, 1, floorShow * (0.6 + 0.4 * saturate(nc.y * 2 - 0.5)));
                }
                float canopy = forest * smoothstep(300, 1100, dist);
                [branch] if (canopy > 0.01)
                {
                    float nearer = 1 - smoothstep(1500, 4500, dist);
                    Layer t = (Layer)0, u = ReadLayer(p / 512 + 0.31, dx / 512, dy / 512, L_CANOPY);
                    if (nearer > 0) t = ReadLayer(p / 64, dx / 64, dy / 64, L_CANOPY);
                    u.color = lerp(TINT_MEAN, u.color, 0.55); u.slope *= 0.55;
                    if (nearer > 0) t = Mix(u, t, nearer * 0.75); else t = u;
                    float3 tint = CanopyColor(cl);
                    tint = lerp(tint, tint * float3(1.35, 1.15, 0.85), saturate((na.y - 0.5) * 2.2 + (nb.x - 0.5) * 1.2));
                    tint *= 1 + (nb.y - 0.5) * 0.45 + (na.z - 0.5) * 0.5;
                    t.color *= tint / TINT_MEAN * (0.72 + 0.42 * t.height);
                    Over(m, t, 1, canopy);
                }
                grassy *= open;

                [branch] if (paved > 0.01)
                {
                    Layer t = (Layer)0;
                    if (lot.y < 1) { t = GroundLayer(p, dx, dy, 4, L_CONCRETE, pick, close); t.color *= 0.66; }
                    [branch] if (lot.y > 0) { Layer a = GroundLayer(p, dx, dy, 4, L_TARMAC, pick, close); a.color *= 1.7; if (lot.y < 1) t = Mix(t, a, lot.y); else t = a; }
                    float stains = (nb.z - 0.5) * 0.35 + (nc.y - 0.5) * 0.3 * saturate(1.5 - dist / 200);
                    t.color *= (1 + lot.z * 0.14) * (1 + stains) * (1 - 0.30 * saturate(1 - lot.w / max(0.12, px)) * saturate(0.35 / px));
                    t.slope *= 0.6;
                    m.color = lerp(m.color, t.color, paved); m.slope = lerp(m.slope, t.slope, paved); m.height = lerp(m.height, t.height, paved);
                    grassy *= 1 - paved;
                }

                // Bare ground: sand by the sea, gravel and broken rock in the hills
                float beach = max(1 - smoothstep(_Beach.x, _Beach.y, up + grain * _Beach.x), bare * (1 - smoothstep(5, 9, up))) * (1 - smoothstep(0.18, 0.34, steep));
                float scree = bare * (1 - beach);
                [branch] if (scree > 0.01)
                {
                    Layer t = GroundLayer(p, dx, dy, 4, L_GRAVEL, pick, close);
                    Over(m, t, 0.9 + 0.4 * (nb.y - 0.5), scree);
                    grassy *= 1 - scree;
                }

                // Rock where it is too steep for earth to stay
                // Rock layers: bands that wave, lean and come and go, so a big wall is not evenly striped.
                // They fade out where one pixel spans too much height to show them.
                float bands = y + (nb.x - 0.5) * 30 + (na.y - 0.5) * 140 + i.slow.w * 9;
                float tall = max(length(float2(wx.y, wy.y)), 0.01);               // metres of height in one pixel
                float layers = 0.07 * sin(bands * 0.21 + grain * 1.5) * smoothstep(0.35, 0.65, nb.z) * saturate(2.5 - tall * 0.5)
                             + 0.05 * sin(bands * 0.031 + grain * 2) * saturate(2.5 - tall * 0.07);
                float rocky = smoothstep(lerp(0.16, 0.26, taiwan), lerp(0.30, 0.40, taiwan), steep + grain * 0.06);
                rocky = max(rocky, (1 - smoothstep(0.07, 0.15, cl.x + grain * 0.03)) * 0.7);
                float3 bend = 0;
                [branch] if (rocky > 0.01)
                {
                    float3 b1, b2;
                    float hot = smoothstep(0.55, 0.75, cl.x) * (1 - smoothstep(0.3, 0.5, cl.y));
                    Layer t = CliffLayer(i.positionWS, n, wx, wy, 16, L_CLIFF, b1);
                    float fine = saturate(1.6 - dist / 120);
                    bend = b1 * 1.1;
                    [branch] if (fine > 0)
                    {
                        Layer u = CliffLayer(i.positionWS, n, wx, wy, 4, L_ROCK, b2);
                        t.color = lerp(t.color, u.color * 1.15, 0.55 * fine); t.height = lerp(t.height, u.height, 0.6 * fine);
                        bend += b2 * 0.8 * fine;
                    }
                    float moss = taiwan * smoothstep(0.35, 0.65, nb.z * 0.5 + nc.w * 0.5 + (0.45 - steep) * 0.8);
                    [branch] if (moss > 0.01) { Layer u = CliffLayer(i.positionWS, n, wx, wy, 4, L_MOSSY, b2); float w = moss * 0.8 * saturate(0.4 + t.height); t.color = lerp(t.color, u.color, w); bend += b2 * 0.5 * w; }
                    t.color *= lerp(float3(1, 1, 1), float3(1.45, 1.05, 0.72), hot) * (1 + layers * mid);
                    Over(m, t, 1, rocky);
                    bend *= rocky; grassy *= 1 - rocky;
                }

                [branch] if (beach > 0.01)
                {
                    Layer t = GroundLayer(p, dx, dy, 4, L_SAND, pick, close);
                    Over(m, t, taiwan > 0 ? float3(0.86, 0.86, 0.88) : float3(1.35, 1.35, 1.30), beach);
                    grassy *= 1 - beach;
                }

                // River beds: round stones, gravel and sand, with a little grass far from the water
                [branch] if (bed > 0.01)
                {
                    float kind = nb.y * 0.55 + nc.y * 0.45, high = saturate((river.x - 8) / 40);
                    Layer t = GroundLayer(ground, dx, dy, 2, L_STONES, pick, close), u = GroundLayer(ground, dx, dy, 4, L_GRAVEL, pick, close);
                    float sandy = smoothstep(0.50, 0.62, kind);
                    u.color = lerp(u.color, SRGB(0.50, 0.48, 0.42) * (0.75 + 0.5 * u.height), 0.5);
                    t = Mix(t, u, saturate(sandy + (u.height - t.height) * 0.5 * saturate(min(sandy, 1 - sandy) * 4)));
                    t.color *= 0.88 + 0.5 * (nb.x - 0.5) + 0.3 * (na.w - 0.5);
                    float green = RiverGreen(nb, nc) * high * 0.85;
                    t.color = lerp(t.color, m.color, green * step(0.3, t.height + green * 0.6));
                    Over(m, t, 1, bed);
                    grassy *= 1 - bed * (1 - green);
                }

                float snow = (1 - smoothstep(0.0, 0.06, cl.x + grain * 0.04 - _Wetness.y * 0.28)) * (1 - smoothstep(0.28, 0.45, steep));
                [branch] if (snow > 0.01) { Over(m, GroundLayer(p, dx, dy, 4, L_SNOW, pick, close), 0.92, snow); bend *= 1 - snow; grassy *= 1 - snow; }

                m.color = lerp(m.color, m.color * 0.45 + SRGB(0.26, 0.21, 0.14) * 0.36, soil * grassy);
                m.color *= lerp(0.55, 1, smoothstep(-1.0, 0.8, up));   // wet sand

                // --- Under and beside water ---
                float damp = inRiver * saturate(1 - max(-below, 0) / 0.45) * saturate(1 - river.x / 5);
                m.color *= 1 - 0.42 * damp;
                [branch] if (under > 0 && dist < 1200)
                {
                    float3 through = ThroughWater(m.color, below, river.y);
                    // Light gathered by the waves
                    float t = _RiverRules.y;
                    float a = SAMPLE_TEXTURE2D_LOD(_Ripples, sampler_LinearRepeat, p / 3.1 + float2(t * 0.11, t * 0.07), log2(max(px * 165, 1))).b;
                    float b = SAMPLE_TEXTURE2D_LOD(_Ripples, sampler_LinearRepeat, p / 2.3 - float2(t * 0.09, t * 0.12), log2(max(px * 220, 1))).b;
                    float net = pow(saturate(1 - abs(a - b) * 7), 3) * exp(-max(below, 0) * 0.5) * saturate(below * 3) * saturate(1.3 - dist / 120);
                    through *= 1 + net * 1.1 * i.slow.y * saturate(_SunDirection.y * 2);
                    m.color = lerp(m.color, through, under);
                }

                float tarmac = 1, concrete = 1;
                [branch] if (way.pick < 4 && dist < 250)
                {
                    float keep = saturate(1.6 - dist / 150);
                    tarmac = lerp(1, ReadMixed(p, dx, dy, 4, L_TARMAC, pick).color.g / 0.072, keep);
                    concrete = lerp(1, ReadLayer(p / 4, dx / 4, dy / 4, L_CONCRETE).color.g / 0.262, keep);
                }
                float3 c = m.color;
                float road = PaintRoads(way, p, px, grain, snow, tarmac, concrete, c);
                forest *= 1 - road; pond *= 1 - road;
                float2 slope = m.slope * (1 - road * 0.85) * (1 - 0.6 * under);
                n = normalize(n + float3(slope.x, 0, slope.y) * 0.9 + bend * (1 - road));

                float wet = saturate(_Wetness.x + damp * 0.8) * (1 - snow);
                c *= 1 - 0.4 * _Wetness.x * (1 - snow);

                // --- Light ---
                float3 sun = _SunColor.rgb * i.slow.y;
                float facing = saturate(dot(n, _SunDirection.xyz));
                float shade = i.slow.x;
                [branch] if (facing > 0 && shade > 0) shade *= dist < 1230 ? NearShadow(i.positionWS) : 1; else shade = 0;
                float3 ambient = AmbientAt(n, i.positionCS.xy);
                #ifdef _SCREEN_SPACE_OCCLUSION
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                ambient *= ao.indirectAmbientOcclusion; shade *= ao.directAmbientOcclusion;
                #endif
                ambient *= lerp(1, 0.72 + 0.45 * m.height, saturate(1.3 - dist / 260) * (1 - road));          // hollows between stones and blades
                // Under far trees the ground is darker; near trees cast real shadows
                ambient *= 1 - 0.30 * forest;
                float3 bounce = _SunColor.rgb * _SunDirection.y * c * (0.12 * BOUNCE_GUESS);                   // light from the ground around
                float3 lit = c * (sun * facing * shade + ambient + bounce);

                [branch] if (_TrueSun.w > 0.01) lit += c * (LampLight(i.positionWS, n) + float3(1.0, 0.75, 0.48) * (1.0 * RoadIsLit * LampsFar(i.positionWS)));

                // Shine on wet ground and snow
                float3 view = normalize(cam - i.positionWS), hv = normalize(view + _SunDirection.xyz);
                float gloss = max(max(wet * 0.6, snow * 0.25), shine);
                float fres = 0.04 + 0.5 * pow(1 - saturate(dot(n, view)), 5);
                [branch] if (gloss > 0.001) lit += gloss * fres * (sun * shade * facing * 6 * pow(saturate(dot(n, hv)), 60) + SkyColor(reflect(-view, n)) * 0.5);

                // --- Water painted on: rivers too far away to have a surface of their own, and ponds ---
                float paint = smoothstep(WATER_FADE_FROM, WATER_FADE_TO, i.slow.z) * step(0.1, river.w) * saturate(0.5 - river.x / max(px, 0.5));
                [branch] if (max(paint, pond) > 0.003)
                {
                    float depth = 1.3 * pond, level = y, calm = 0.004;
                    if (paint > pond)
                    {
                        depth = RiverRuleDepth(p, saturate(1 + river.x / river.w), river.w, river.y, px);
                        level = river.y; calm = 0.012;
                    }
                    float3 surface = float3(p.x, level, p.y);
                    float4 w = SAMPLE_TEXTURE2D_LOD(_Ripples, sampler_LinearRepeat, p / 16 + _RiverRules.y * float2(0.02, 0.013), log2(max(px * 32, 1)));
                    float3 wn = normalize(float3((0.5 - w.rg) * 0.10, 1).xzy);
                    half4 s = RiverSurface(surface, wn, depth, level, 0, dist, cam, i.slow.y * shade, calm);
                    lit = lerp(lit, s.rgb, s.a * smoothstep(0.0, 0.12, depth) * max(paint, pond));
                }
                return half4(ApplyFog(lit, i.positionWS, cam), 1);
            }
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
            #pragma multi_compile_fragment _ _TUNNELS
            half4 Frag(Varyings i) : SV_Target
            {
                #ifdef _TUNNELS
                if (TunnelCut(i.positionWS)) discard;
                #endif
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _TUNNELS
            half4 Frag(Varyings i) : SV_Target
            {
                #ifdef _TUNNELS
                if (TunnelCut(i.positionWS)) discard;
                #endif
                return half4(TerrainNormal(i.positionWS.xz, i.lod, i.bumps), 0);
            }
            ENDHLSL
        }
    }
}
