#ifndef LAMPS_INCLUDED
#define LAMPS_INCLUDED
// Light from street lamps. Lamps near the camera are sorted into squares by RealRoads.cs. Include after Atmosphere.hlsl.

struct Lamp { float3 pos; uint info; };          // info: bits 0-1 rank (see Lamps.shader), bit 2 yellow, bit 3 red, bits 8-15 height in decimetres
StructuredBuffer<Lamp> _LampLights;
StructuredBuffer<uint> _LampStart, _LampList;
#ifndef ROADS_INCLUDED
float4 _ListShift;                               // the lists keep their own origin: add this to their positions
#endif
float4 _LampWindow;                              // xy = corner of the first square, z = squares per side (0 = no lamps), w = square size

#define LAMP_REACH 27.0

float3 LampColor(uint info) { return (info & 4u) ? float3(1.0, 0.60, 0.24) : float3(1.0, 0.84, 0.62); }

// Light falling on a surface. n = surface direction. Fades out towards the edge of the squares.
float3 LampLight(float3 p, float3 n)
{
    if (_TrueSun.w < 0.01 || _LampWindow.z < 1) return 0;
    float2 g = (p.xz - _LampWindow.xy) / _LampWindow.w;
    int2 c = (int2)floor(g);
    int size = (int)_LampWindow.z;
    if (c.x < 0 || c.y < 0 || c.x >= size || c.y >= size) return 0;
    uint from = _LampStart[c.y * size + c.x], to = min(_LampStart[c.y * size + c.x + 1], from + 14u);
    float3 sum = 0;
    for (uint i = from; i < to; i++)
    {
        Lamp l = _LampLights[_LampList[i]];
        float3 v = l.pos + _ListShift.xyz - p;
        float d2 = dot(v, v), reach = saturate(1 - d2 / (LAMP_REACH * LAMP_REACH));
        if (reach <= 0) continue;
        float d = sqrt(max(d2, 1.0));
        float down = smoothstep(-0.05, 0.5, v.y / d);                       // the lamp only shines down
        float height = ((l.info >> 8) & 255u) * 0.1;
        sum += LampColor(l.info) * (reach * reach * down * (0.25 + 0.75 * saturate(dot(n, v) / d)) * height * height * 3.0 / (d2 + 6.0));
    }
    float2 edge = abs(g - size * 0.5) / (size * 0.5);
    return sum * (_TrueSun.w * smoothstep(1.0, 0.85, max(edge.x, edge.y)));
}

// Further away, lit roads only get the average of that light.
float LampsFar(float3 p)
{
    if (_LampWindow.z < 1) return 0;
    float2 edge = abs((p.xz - _LampWindow.xy) / (_LampWindow.w * _LampWindow.z) - 0.5) * 2;
    return _TrueSun.w * smoothstep(0.85, 1.0, max(edge.x, edge.y));
}
#endif
