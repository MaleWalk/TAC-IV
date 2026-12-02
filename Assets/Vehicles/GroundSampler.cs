using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

// Ground under wheels. Uses the same 2 m grid the graphics card draws, so wheels touch what you see.
public static class GroundSampler
{
    const float Cell = 2f;
    const int MaxCached = 30000;
    static readonly Dictionary<long, float> cache = new Dictionary<long, float>();
    static TerrainGenSettings cachedFor;

    static float Corner(int x, int z, in TerrainGenSettings s)
    {
        long key = ((long)x << 32) | (uint)z;
        if (cache.TryGetValue(key, out float h)) return h;
        h = TerrainGen.Height(x * (double)Cell, z * (double)Cell, s);
        cache[key] = h;
        return h;
    }

    static float At(double x, double z, in TerrainGenSettings s)
    {
        double gx = x / Cell, gz = z / Cell;
        int ix = (int)math.floor(gx), iz = (int)math.floor(gz);
        float fx = (float)(gx - ix), fz = (float)(gz - iz);
        float h = math.lerp(math.lerp(Corner(ix, iz, s), Corner(ix + 1, iz, s), fx),
                            math.lerp(Corner(ix, iz + 1, s), Corner(ix + 1, iz + 1, s), fx), fz);
        // Small bumps added by the shader. Matches Detail() in CDLODHeight.hlsl.
        var p = new double2(x, z);
        float smooth = Towns.DetailAmount(x, z);             // roads have no bumps
        if (smooth <= 0f) return h;
        return h + smooth * (TerrainGen.DetailNoise(p, 8f) * 0.18f + TerrainGen.DetailNoise(p, 4f) * 0.12f + TerrainGen.DetailNoise(p, 2f) * 0.06f);
    }

    // Height and facing direction of the ground at a Unity position.
    public static float Sample(Vector3 world, out Vector3 normal)
    {
        var s = CDLODTerrain.Instance.settings;
        if (cache.Count > MaxCached || !cachedFor.Equals(s)) { cache.Clear(); cachedFor = s; }
        double3 p = FloatingOrigin.Instance.ToMap(world);
        const double e = 0.5;
        if (Towns.Raw.real == 0 && Towns.BridgeDeck(p.x, p.z, out float deck) && world.y > deck - 1.2f && At(p.x, p.z, s) < deck)
        {
            float ex = Towns.BridgeDeck(p.x + e, p.z, out float hx) ? hx - deck : 0f, ez = Towns.BridgeDeck(p.x, p.z + e, out float hz) ? hz - deck : 0f;
            normal = new Vector3(-ex * 2f, 1f, -ez * 2f).normalized;
            return deck;
        }
        if (Towns.Raw.real != 0)
        {
            float land = At(p.x, p.z, s);
            if (Towns.Deck(p.x, p.z, world.y, land, out deck))
            {
                float ex = Towns.Deck(p.x + e, p.z, world.y, land, out float hx) ? hx - deck : 0f, ez = Towns.Deck(p.x, p.z + e, world.y, land, out float hz) ? hz - deck : 0f;
                normal = new Vector3(-ex * 2f, 1f, -ez * 2f).normalized;
                return deck;
            }
        }
        float dx = At(p.x + e, p.z, s) - At(p.x - e, p.z, s), dz = At(p.x, p.z + e, s) - At(p.x, p.z - e, s);
        normal = new Vector3(-dx, 1f, -dz).normalized;
        return At(p.x, p.z, s);
    }
}
