#ifndef BROKEN_INCLUDED
#define BROKEN_INCLUDED
// Damaged buildings are drawn by Destruction.cs. Everything else skips them by looking in this table.
StructuredBuffer<uint> _BrokenKeys;

bool IsBroken(uint seed, float halfX, float axisX)
{
    uint key = max(1u, seed ^ (asuint(halfX) * 2654435761u) ^ (asuint(axisX) * 1597334677u));
    uint at = (key * 2654435761u) >> 19;
    for (uint i = 0; i < 64; i++)
    {
        uint k = _BrokenKeys[(at + i) & 8191u];
        if (k == 0) return false;
        if (k == key) return true;
    }
    return false;
}
#endif
