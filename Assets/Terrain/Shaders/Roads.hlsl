#ifndef ROADS_INCLUDED
#define ROADS_INCLUDED
// Roads near the camera, sorted into squares by TownRenderer.cs. The lists have their own origin: positions are moved there first.

struct RoadPiece { float2 a, b; float halfWidth, along; uint kind, info; };      // tunnels (kind 3): along and info are heights
StructuredBuffer<RoadPiece> _RoadPieces;
StructuredBuffer<uint> _RoadStart, _RoadList;
float4 _RoadWindow;        // xy = corner of the first square, z = squares per side, w = square size
#ifndef LAMPS_INCLUDED
float4 _ListShift;
#endif
float2 ToRoads(float2 p) { return p - _ListShift.xz; }

bool RoadRange(float2 p, out uint from, out uint to)
{
    from = to = 0;
    int2 c = (int2)floor((p - _RoadWindow.xy) / max(_RoadWindow.w, 1));
    int n = (int)_RoadWindow.z;
    if (c.x < 0 || c.y < 0 || c.x >= n || c.y >= n) return false;
    from = _RoadStart[c.y * n + c.x];
    to = _RoadStart[c.y * n + c.x + 1];
    return from < to;
}

float RoadDistance(float2 p, RoadPiece r, out float t)
{
    float2 v = r.b - r.a, o = p - r.a;
    t = saturate(dot(o, v) / max(dot(v, v), 1e-3));
    return length(o - v * t);
}

// Small terrain bumps fade out on roads. Matches Towns.DetailAmount.
float RoadDetail(float2 p)
{
    uint from, to;
    p = ToRoads(p);
    if (!RoadRange(p, from, to)) return 1;
    float e = 1000, t;
    for (uint i = from; i < to; i++)
    {
        RoadPiece r = _RoadPieces[_RoadList[i]];
        if ((r.kind & 3u) == 3u) continue;
        e = min(e, RoadDistance(p, r, t) - r.halfWidth);
    }
    return smoothstep(1.0, 5.0, e);
}

float3 Tarmac(float grain) { return SRGB(0.30, 0.30, 0.31) * (1 + grain * 0.25); }

// Painted lines: x = distance from the middle, half = half the road's width.
float RoadLines(float x, float halfWidth, float along, float px, bool edges)
{
    float thin = saturate(0.16 / px);                            // far away, lines get paler instead of flickering
    float dash = lerp(step(frac(along / 8.0), 0.45), 0.45, saturate(px * 0.6));
    float l = saturate((0.08 - abs(x)) / px + 0.5) * dash;
    if (edges) l = max(l, saturate((0.08 - abs(abs(x) - halfWidth + 0.4)) / px + 0.5));
    return l * thin;
}

// Lines on real roads, as painted in Taiwan. x = metres right of the middle. Returns colour and how much of it.
float Stripe(float x, float at, float wide, float px) { return saturate((wide * 0.5 - abs(x - at)) / px + 0.5) * saturate(wide / px); }

float4 RealLines(float x, float h, float along, float px, uint info)
{
    uint cls = info & 15u, lanes = max((info >> 5) & 15u, 1u);
    bool one = (info & 16u) != 0;
    const float3 white = float3(0.72, 0.72, 0.70), yellow = float3(0.80, 0.52, 0.06);
    float soft = saturate(px * 0.35);
    float dash = lerp(step(frac(along / 10.0), 0.4), 0.4, soft);                        // 4 m line, 6 m gap
    float w = 0, y = 0;
    if (cls >= 8u || cls == 7u && lanes < 2u) return 0;
    if (one)
    {
        float left = cls == 0u ? 1.2 : cls == 1u ? 0.9 : cls <= 3u ? 0.9 : 0.4, right = cls == 0u ? 3.0 : cls == 1u ? 1.7 : cls <= 3u ? 1.3 : 0.6;
        float lane = (2 * h - left - right) / lanes, from = -h + left;
        float edge = cls <= 3u ? 0.18 : 0.12;
        y = Stripe(x, from - 0.1, edge, px) * (cls <= 3u ? 1 : 0);
        w = max(w, Stripe(x, h - right + 0.1, edge, px));
        if (cls > 3u) w = max(w, Stripe(x, from - 0.1, edge, px));
        float k = round((x - from) / lane);
        if (k > 0.5 && k < (float)lanes) w = max(w, Stripe(x, from + k * lane, 0.13, px) * dash);
    }
    else
    {
        float edge = lanes >= 4u ? 1.0 : 0.45;
        if (cls <= 4u || lanes >= 4u) y = max(Stripe(x, 0.14, 0.11, px), Stripe(x, -0.14, 0.11, px));
        else y = Stripe(x, 0, 0.12, px) * dash;
        if (cls <= 6u) w = Stripe(abs(x), h - edge, 0.12, px);
        uint side = lanes / 2u;
        if (side >= 2u)
        {
            float lane = (h - edge) / side, k = round(abs(x) / lane);
            if (k > 0.5 && k < (float)side) w = max(w, Stripe(abs(x), k * lane, 0.12, px) * dash);
        }
    }
    return float4(lerp(white, yellow, step(w, y)), max(w, y));
}

// Is this spot of land inside a tunnel's opening? Then it must not be drawn.
bool TunnelCut(float3 p)
{
    uint from, to;
    p.xz = ToRoads(p.xz);
    if (!RoadRange(p.xz, from, to)) return false;
    float t;
    for (uint i = from; i < to; i++)
    {
        RoadPiece r = _RoadPieces[_RoadList[i]];
        if ((r.kind & 3u) != 3u || RoadDistance(p.xz, r, t) > r.halfWidth + 0.2) continue;
        float y = lerp(r.along, asfloat(r.info), t);
        if (p.y > y - 1.2 && p.y < y + (r.kind >> 3) * 0.05 - 0.02) return true;
    }
    return false;
}

static float RoadIsLit = 0;        // set by PaintRoads: how much of this spot is a road with street lamps

// The closest road to a spot.
struct RoadHit
{
    RoadPiece road;
    float edge;              // distance past its edge, 1000 = none near
    float pick;              // the same, but for the one that is painted
    float street;            // distance past the edge of the closest town street
    float across, along;
    float2 dir;
};

RoadHit FindRoad(float2 p)
{
    RoadHit o = (RoadHit)0;
    o.edge = o.pick = o.street = 1000;
    uint from, to;
    p = ToRoads(p);
    if (!RoadRange(p, from, to)) return o;
    float t;
    for (uint i = from; i < to; i++)
    {
        RoadPiece r = _RoadPieces[_RoadList[i]];
        if ((r.kind & 3u) == 3u) continue;
        float e = RoadDistance(p, r, t) - r.halfWidth;
        o.edge = min(o.edge, e);
        bool actual = (r.info & 0x8000u) != 0;
        if (actual ? (r.info & 0x4000u) != 0 && (r.info & 15u) >= 4u && (r.info & 15u) <= 6u : (r.kind & 3u) == 1u) o.street = min(o.street, e);
        if (e >= o.pick - 0.02) continue;
        o.pick = e; o.road = r;
        float2 v = r.b - r.a;
        float len = max(length(v), 0.01);
        o.dir = v / len;
        o.along = r.along + t * len;
        o.across = dot(p - r.a, float2(o.dir.y, -o.dir.x));
    }
    return o;
}

// Paints roads onto ground colour c. px = size of a pixel on the ground, in metres. tarmac and concrete = their texture here, 1 on average. Returns how much is road.
float PaintRoads(RoadHit h, float2 p, float px, float grain, float snow, float tarmac, float concrete, inout float3 c)
{
    float best = h.pick;
    if (best > 4) return 0;
    RoadPiece road = h.road;
    float other = 1000;                                          // closest road going another way: no lines at crossings
    [branch] if (best < 1 && px < 1.5)
    {
        uint from, to;
        float t;
        float2 q = ToRoads(p);
        if (RoadRange(q, from, to))
            for (uint i = from; i < to; i++)
            {
                RoadPiece r = _RoadPieces[_RoadList[i]];
                if ((r.kind & 3u) == 3u) continue;
                float2 d = normalize(r.b - r.a + 1e-4);
                if (abs(dot(d, h.dir)) < 0.9) other = min(other, RoadDistance(q, r, t) - r.halfWidth);
            }
    }
    float3 verge = SRGB(0.47, 0.44, 0.38) * (1 + grain * 0.3) * lerp(1, concrete, 0.7);
    bool isReal = (road.info & 0x8000u) != 0;
    if (isReal && (road.info & 15u) >= 8u && (road.info & 15u) < 11u && (road.info & 0x4000u) != 0) verge = SRGB(0.50, 0.50, 0.49) * concrete;
    c = lerp(c, verge, saturate(0.5 - (best - 1.1) / max(px, 0.5)) * 0.8);
    c = lerp(c, SRGB(0.58, 0.57, 0.55) * concrete * (1 + grain * 0.1), saturate(0.5 - (h.street - 2.2) / px));           // pavement
    c = lerp(c, SRGB(0.68, 0.67, 0.65), saturate(0.5 - (h.street - 0.2) / px) * saturate(0.25 / px));         // kerb
    float on = saturate(0.5 - best / px);
    float3 tar = Tarmac(grain) * tarmac;
    if (isReal && (road.info & 15u) == 11u) tar = SRGB(0.47, 0.42, 0.34) * (1 + grain * 0.3) * concrete;               // dirt track
    else
    {
        float wheel = exp(-pow((abs(h.across) - road.halfWidth * 0.5) / 0.9, 2));                             // worn lanes
        tar *= 1 - 0.08 * wheel + 0.10 * smoothstep(0.35, 0.0, abs(best + 0.35)) * concrete;                  // dust along the edge
    }
    if (isReal)
    {
        float4 l = RealLines(h.across, road.halfWidth, h.along, px, road.info);
        if (other > 0.8) tar = lerp(tar, l.rgb * lerp(1, tarmac, 0.4), l.a * 0.92);
    }
    else if (other > 1.2)
        tar = lerp(tar, SRGB(0.82, 0.81, 0.76) * lerp(1, tarmac, 0.4), RoadLines(h.across, road.halfWidth, h.along, px, (road.kind & 3u) == 0u && h.street > 1) * step(4.0, road.halfWidth));
    tar = lerp(tar, SRGB(0.70, 0.74, 0.79), snow * 0.35);
    c = lerp(c, tar, on);
    uint kind = road.info & 15u;
    bool town = (road.info & 0x4000u) != 0;
    if (isReal && (kind == 1u || town && (kind <= 6u || kind == 8u))) RoadIsLit = saturate(0.5 - (best - 2.5) / max(px, 2));
    return on;
}
#endif
