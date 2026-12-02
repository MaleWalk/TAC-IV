using System.Collections;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

// Low/high heights per quadtree node, always in memory. Used to skip nodes the camera can't see.
public class MinMaxPyramid
{
    public const int BaseLevel = 4;              // 64 m * 2^4 = 1024 m nodes
    readonly int topLevel;
    readonly float2[][] bounds;                  // [level][gz * dim + gx], metres

    public MinMaxPyramid(int topLevel)
    {
        this.topLevel = topLevel;
        bounds = new float2[topLevel + 1][];
    }

    public IEnumerator Build(float leafSize, float padding, TerrainGenSettings settings)
    {
        int dim = 1 << (topLevel - BaseLevel);
        using (var result = new NativeArray<float2>(dim * dim, Allocator.Persistent))
        {
            yield return WorldLoader.Wait(new MinMaxJob
            {
                settings = settings, dim = dim, nodeSize = leafSize * (1 << BaseLevel),
                padding = padding, output = result
            }.Schedule(dim * dim, 256));
            bounds[BaseLevel] = result.ToArray();
        }

        for (int l = BaseLevel + 1; l <= topLevel; l++)
        {
            int d = 1 << (topLevel - l);
            bounds[l] = new float2[d * d];
            for (int z = 0; z < d; z++)
                for (int x = 0; x < d; x++)
                {
                    var m = new float2(float.MaxValue, float.MinValue);
                    for (int c = 0; c < 4; c++)
                    {
                        float2 b = bounds[l - 1][(z * 2 + (c >> 1)) * d * 2 + x * 2 + (c & 1)];
                        m = new float2(math.min(m.x, b.x), math.max(m.y, b.y));
                    }
                    bounds[l][z * d + x] = m;
                }
        }
    }

    // Finer nodes use their 1 km ancestor's bounds.
    public float2 Get(int level, int gx, int gz)
    {
        if (level < BaseLevel)
        {
            int s = BaseLevel - level;
            gx >>= s; gz >>= s; level = BaseLevel;
        }
        return bounds[level][(gz << (topLevel - level)) + gx];
    }
}
