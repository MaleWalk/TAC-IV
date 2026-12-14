Shader "Custom/River"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-9" }

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "CDLODHeight.hlsl"
        #include "Biome.hlsl"
        #include "Atmosphere.hlsl"
        #include "Rivers.hlsl"
        #include "SeaFoam.hlsl"

        struct Piece
        {
            float2 a, b, sideA, sideB;
            float levelA, levelB, halfA, halfB, distance, fadeA, fadeB, slopeA, slopeB;
            float4 bed;       // left and right at a, left and right at b
        };
        StructuredBuffer<Piece> _Pieces;
        float4 _MapWindow;    // corner, size, texel

        struct MapVaryings { float4 positionCS : SV_POSITION; float2 p : TEXCOORD0; nointerpolation uint id : TEXCOORD1; };

        MapVaryings MapQuad(uint id, uint instance, float wide)
        {
            static const float2 corner[6] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(-1, 1), float2(1, -1), float2(1, 1) };
            Piece s = _Pieces[instance];
            float2 c = corner[id], v = s.b - s.a;
            float len = max(length(v), 0.01), reach = wide + max(32, _MapWindow.w * 3);
            float2 dir = v / len;
            MapVaryings o;
            o.p = (s.a + s.b) * 0.5 + dir * (c.x * (len * 0.5 + reach)) + float2(dir.y, -dir.x) * (c.y * reach);
            o.id = instance;
            float2 uv = (o.p - _MapWindow.xy) / _MapWindow.z;
            #if UNITY_UV_STARTS_AT_TOP
            uv.y = 1 - uv.y;
            #endif
            o.positionCS = float4(uv * 2 - 1, 0.5, 1);
            if (max(s.halfA, s.halfB) < _MapWindow.w * 0.25) o.positionCS = float4(0, 0, -1, 1);       // too thin for this map
            return o;
        }

        // How far this spot is from a piece: x = past the bank, y = past the bed
        float2 MapDistance(float2 p, Piece s, out float t)
        {
            float2 v = s.b - s.a, o = p - s.a;
            t = saturate(dot(o, v) / max(dot(v, v), 1e-3));
            float2 away = o - v * t;
            float d = length(away);
            bool right = dot(away, float2(v.y, -v.x)) > 0;
            return d - float2(lerp(s.halfA, s.halfB, t), right ? lerp(s.bed.y, s.bed.w, t) : lerp(s.bed.x, s.bed.z, t));
        }
        ENDHLSL

        Pass
        {
            Name "Map"
            Tags { "LightMode"="RiverMap" }        // only RiverRenderer draws this
            ColorMask RGA
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex MapVert
            #pragma fragment Frag
            MapVaryings MapVert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                return MapQuad(id, instance, max(_Pieces[instance].halfA, _Pieces[instance].halfB) + 24);
            }
            float4 Frag(MapVaryings i, out float depth : SV_Depth) : SV_Target
            {
                Piece s = _Pieces[i.id];
                float t;
                float e = MapDistance(i.p, s, t).x, halfWidth = lerp(s.halfA, s.halfB, t), level = lerp(s.levelA, s.levelB, t);
                e += RiverUneven(i.p, halfWidth, level, _MapWindow.w);
                depth = saturate((e + 600) / 2400);       // the nearest piece wins
                #if UNITY_REVERSED_Z
                depth = 1 - depth;
                #endif
                return float4(e, level - RiverLow(halfWidth, level), 0, halfWidth);
            }
            ENDHLSL
        }

        Pass
        {
            Name "MapBed"
            Tags { "LightMode"="RiverMap" }        // only RiverRenderer draws this
            ColorMask B
            BlendOp Min
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex MapVert
            #pragma fragment Frag
            MapVaryings MapVert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                float4 b = _Pieces[instance].bed;
                return MapQuad(id, instance, max(max(b.x, b.y), max(b.z, b.w)));
            }
            float4 Frag(MapVaryings i) : SV_Target
            {
                float t;
                return MapDistance(i.p, _Pieces[i.id], t).y;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 flow : TEXCOORD1;       // across, along (metres), slope, fade
                float3 more : TEXCOORD2;       // half width, side direction
            };

            Varyings Vert(uint id : SV_VertexID, uint instance : SV_InstanceID)
            {
                static const float2 corner[6] = { float2(0, -1), float2(1, -1), float2(0, 1), float2(0, 1), float2(1, -1), float2(1, 1) };
                Piece s = _Pieces[instance];
                float2 c = corner[id];
                float halfWidth = lerp(s.halfA, s.halfB, c.x), wide = halfWidth + 4.0;             // the edges hide under the banks
                float2 side = lerp(s.sideA, s.sideB, c.x);
                float2 xz = lerp(s.a, s.b, c.x) + side * (wide * c.y) + _RiverShift.xz;
                float level = lerp(s.levelA, s.levelB, c.x);

                Varyings o;
                o.positionWS = float3(xz.x, level - RiverLow(halfWidth, level), xz.y);
                o.flow = float4(wide * c.y, s.distance + length(s.b - s.a) * c.x, lerp(s.slopeA, s.slopeB, c.x), lerp(s.fadeA, s.fadeB, c.x));
                o.more = float3(halfWidth, side);
                o.positionCS = TransformWorldToHClip(o.positionWS - float3(0, EarthDrop(xz, _TerrainCam.xz), 0));
                float most = max(s.halfA, s.halfB) + 4.0;           // the same for all corners, or a piece would be torn
                float2 near = clamp(_TerrainCam.xz, min(s.a, s.b) + _RiverShift.xz - most, max(s.a, s.b) + _RiverShift.xz + most);
                if (length(float3(near.x - _TerrainCam.x, _TerrainCam.y, near.y - _TerrainCam.z)) > WATER_FADE_TO + 50) o.positionCS = float4(0, 0, -1, 1);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 cam = GetCameraPositionWS();
                float dist = length(i.positionWS - cam);
                float2 q = i.flow.xy, dx = ddx(q), dy = ddy(q);
                float away = length(float3(i.positionWS.x - _TerrainCam.x, _TerrainCam.y, i.positionWS.z - _TerrainCam.z));
                float show = i.flow.w * saturate((WATER_FADE_TO - away) / (WATER_FADE_TO - WATER_FADE_FROM));
                if (show <= 0) discard;
                float bottom = SampleHeight(i.positionWS.xz + _TerrainOrigin.xy, log2(max(dist, 400) / 400));
                float depth = i.positionWS.y - bottom;

                float3 w = RiverWaves(q, i.flow.z, dist, dx, dy);
                float shallow = 1 - smoothstep(0.1, 0.5, depth), steep = saturate(i.flow.z * 14 - 0.12);
                float2 side = i.more.yz / max(length(i.more.yz), 1e-3);
                float2 g = w.x * side + w.y * float2(-side.y, side.x);
                float3 n = normalize(float3(-g.x, 2.2, -g.y));

                // Foam covers a share of the water that grows with speed. w.z is noise around 0.768; dividing by how much it
                // varies at this distance (far away the texture is blurred) keeps that share the same near and far.
                float falls = saturate(i.flow.z * 3 - 0.4);
                float texels = max(length(dx), length(dy)) * (512.0 / 7.0);
                float spread = 0.094 * exp2(-0.25 * max(log2(max(texels, 1e-4)), 0));
                float share = min(0.012 + steep * steep * 0.24 + falls * 0.22 + shallow * (0.03 + 0.18 * steep), 0.6);
                float foam = saturate(0.5 + ((w.z - 0.768) / spread - log((1 - share) / share) / 1.7) * 0.9) * 0.9;
                float2 marks = FoamMarks(i.positionWS.xz);                 // wakes of ships and splashes
                [branch] if (marks.r > 0.004)
                {
                    // The lace of the marks flows downstream like the river's own foam: two copies take turns, so it never stretches
                    float2 down = float2(-side.y, side.x);
                    float fast = (0.7 + 2.6 * saturate(i.flow.z * 14)) / 0.28, t = _RiverRules.y;
                    float pa = frac(t * 0.28), pb = frac(t * 0.28 + 0.5), wb = abs(pa * 2 - 1), px = max(length(dx), length(dy));
                    float lace = FoamLaceAt(i.positionWS.xz, (down * fast * (pa - 0.5)).xyxy, marks.r, px) * (1 - wb)
                               + FoamLaceAt(i.positionWS.xz + float2(37.3, 11.7), (down * fast * (pb - 0.5)).xyxy, marks.r, px) * wb;
                    foam = max(foam, lace * 0.9);
                }
                float shade = CloudShadow(i.positionWS) * NearShadow(i.positionWS) * HillShadow(i.positionWS, 1);
                float past = abs(i.flow.x) - i.more.x;               // never over dry land
                show *= saturate(1.4 - past);
                half4 c = RiverSurface(i.positionWS, n, depth, i.positionWS.y, foam, dist, cam, shade, saturate(dist / 900) * 0.01);
                return half4(min(max(ApplyFog(c.rgb, i.positionWS, cam), 0), 60), saturate(c.a) * smoothstep(0.0, 0.10, depth) * show);
            }
            ENDHLSL
        }
    }
}
