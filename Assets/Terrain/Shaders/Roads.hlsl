#ifndef ROADS_INCLUDED
#define ROADS_INCLUDED
// Roads near the camera, sorted into 64 m squares by TownRenderer.cs.

struct RoadPiece { float2 a, b; float halfWidth, along; uint kind; float pad; };
StructuredBuffer<RoadPiece> _RoadPieces;
StructuredBuffer<uint> _RoadStart, _RoadList;
float4 _RoadWindow;        // xy = corner of the first square, z = squares per side, w = square size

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
    if (!RoadRange(p, from, to)) return 1;
    float e = 1000, t;
    for (uint i = from; i < to; i++)
    {
        RoadPiece r = _RoadPieces[_RoadList[i]];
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

// Paints roads onto ground colour c. px = size of a pixel on the ground, in metres. Returns how much is road.
float PaintRoads(float2 p, float px, float grain, float snow, inout float3 c)
{
    uint from, to;
    if (!RoadRange(p, from, to)) return 0;
    float best = 1000, across = 0, along = 0, t;
    float2 dir = 0;
    RoadPiece road = (RoadPiece)0;
    float street = 1000;
    uint i;
    for (i = from; i < to; i++)
    {
        RoadPiece r = _RoadPieces[_RoadList[i]];
        float e = RoadDistance(p, r, t) - r.halfWidth;
        if ((r.kind & 3u) == 1u) street = min(street, e);
        if (e >= best - 0.02) continue;
        best = e; road = r;
        float2 v = r.b - r.a;
        float len = max(length(v), 0.01);
        dir = v / len;
        along = r.along + t * len;
        across = dot(p - r.a, float2(dir.y, -dir.x));
    }
    if (best > 4) return 0;
    float other = 1000;                                          // closest road going another way: no lines at crossings
    for (i = from; i < to; i++)
    {
        RoadPiece r = _RoadPieces[_RoadList[i]];
        float2 d = normalize(r.b - r.a + 1e-4);
        if (abs(dot(d, dir)) < 0.9) other = min(other, RoadDistance(p, r, t) - r.halfWidth);
    }
    float2 edge = float2(best, best) / px;
    float3 verge = SRGB(0.50, 0.47, 0.41) * (1 + grain * 0.3);
    c = lerp(c, verge, saturate(0.5 - (best - 1.1) / max(px, 0.5)) * 0.8);
    c = lerp(c, SRGB(0.58, 0.57, 0.55) * (1 + grain * 0.1), saturate(0.5 - (street - 2.2) / px));           // pavement
    c = lerp(c, SRGB(0.68, 0.67, 0.65), saturate(0.5 - (street - 0.2) / px) * saturate(0.25 / px));         // kerb
    float on = saturate(0.5 - best / px);
    float3 tar = Tarmac(grain);
    tar *= 1 - 0.08 * exp(-pow((abs(across) - road.halfWidth * 0.5) / 0.9, 2));                             // worn lanes
    if (other > 1.2)
        tar = lerp(tar, SRGB(0.82, 0.81, 0.76), RoadLines(across, road.halfWidth, along, px, (road.kind & 3u) == 0u && street > 1) * step(4.0, road.halfWidth));
    tar = lerp(tar, SRGB(0.70, 0.74, 0.79), snow * 0.35);
    c = lerp(c, tar, on);
    return on;
}
#endif
