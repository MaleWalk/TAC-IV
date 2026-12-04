using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

// Small repeating textures made in code.
public static class SurfaceTextures
{
    [BurstCompile(CompileSynchronously = true)]
    struct RippleJob : IJobParallelFor
    {
        public int size;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<float> height;

        static float2 Grad(int2 c, int period, uint salt)
        {
            uint h = math.hash(new uint3((uint)(c.x & (period - 1)), (uint)(c.y & (period - 1)), salt));
            float a = (h & 0xFFFFu) / 65536f * 2f * math.PI;
            return new float2(math.cos(a), math.sin(a));
        }

        public static float Noise(float2 p, int period, uint salt)
        {
            float2 fl = math.floor(p), f = p - fl, u = f * f * f * (f * (f * 6f - 15f) + 10f);
            int2 i = (int2)fl;
            float a = math.dot(Grad(i, period, salt), f), b = math.dot(Grad(i + new int2(1, 0), period, salt), f - new float2(1, 0));
            float c = math.dot(Grad(i + new int2(0, 1), period, salt), f - new float2(0, 1)), d = math.dot(Grad(i + 1, period, salt), f - 1f);
            return math.lerp(math.lerp(a, b, u.x), math.lerp(c, d, u.x), u.y);
        }

        public void Execute(int i)
        {
            float2 p = new float2(i % size, i / size) / size;
            // Bent a little so the waves get crests instead of round bumps
            float2 bend = new float2(Noise(p * 4f, 4, 91), Noise(p * 4f, 4, 92)) * 0.05f;
            float h = 0f, amp = 1f;
            int n = 4;
            for (uint o = 0; o < 6; o++)
            {
                float v = Noise((p + bend) * n, n, o);
                h += amp * (1f - 2f * math.sqrt(v * v + 0.004f));
                amp *= 0.52f; n *= 2;
            }
            height[i] = h;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    struct NoiseJob : IJobParallelFor
    {
        public int size;
        [WriteOnly] public NativeArray<Color32> pixels;

        // Several sizes of noise added up, spread so that all values 0..1 are used
        static float Sum(float2 p, int cells, int octaves, uint salt)
        {
            float h = 0f, amp = 1f, all = 0f;
            for (uint o = 0; o < octaves; o++)
            {
                h += amp * RippleJob.Noise(p * cells, cells, salt + o);
                all += amp * amp;
                amp *= 0.55f; cells *= 2;
            }
            return math.saturate(0.5f + h / math.sqrt(all) * 0.85f);
        }

        public void Execute(int i)
        {
            float2 p = new float2(i % size, i / size) / size;
            float4 c = new float4(Sum(p, 4, 5, 11), Sum(p, 4, 5, 31), Sum(p, 8, 4, 51), Sum(p, 4, 3, 71)) * 255f + 0.5f;
            pixels[i] = new Color32((byte)c.x, (byte)c.y, (byte)c.z, (byte)c.w);
        }
    }

    // Four smooth noises that repeat, 0..1 each.
    public static Texture2D Noise(int size)
    {
        var px = new NativeArray<Color32>(size * size, Allocator.TempJob);
        new NoiseJob { size = size, pixels = px }.Schedule(size * size, 1024).Complete();
        var t = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "Ground noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
        t.SetPixelData(px, 0);
        t.Apply(true, true);
        px.Dispose();
        return t;
    }

    [BurstCompile(CompileSynchronously = true)]
    struct FoamJob : IJobParallelFor
    {
        public int size;
        [WriteOnly] public NativeArray<float> value;

        static float2 Spot(int2 c, int period, uint salt)
        {
            uint h = math.hash(new uint3((uint)(c.x & (period - 1)), (uint)(c.y & (period - 1)), salt));
            return new float2((h & 0xFFFFu) / 65536f, (h >> 16) / 65536f);
        }

        // Distance to the nearest and the second nearest bubble middle, repeating every 'period' cells.
        static float2 Cells(float2 p, int period, uint salt)
        {
            float2 fl = math.floor(p), f = p - fl;
            int2 i = (int2)fl;
            float d1 = 9f, d2 = 9f;
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    float2 q = new float2(x, y) + Spot(i + new int2(x, y), period, salt) * 0.9f + 0.05f - f;
                    float d = math.dot(q, q);
                    if (d < d1) { d2 = d1; d1 = d; }
                    else if (d < d2) d2 = d;
                }
            return math.sqrt(new float2(d1, d2));
        }

        public void Execute(int i)
        {
            float2 p = new float2(i % size, i / size) / size;
            float2 q = p + new float2(RippleJob.Noise(p * 4f, 4, 11), RippleJob.Noise(p * 4f, 4, 13)) * 0.06f
                         + new float2(RippleJob.Noise(p * 16f, 16, 12), RippleJob.Noise(p * 16f, 16, 14)) * 0.015f;      // bent, so nothing lines up
            // Patches of foam of many sizes, with round holes where bubbles have burst
            float patches = RippleJob.Noise(q * 8f, 8, 1) + RippleJob.Noise(q * 16f, 16, 2) * 0.55f + RippleJob.Noise(q * 32f, 32, 3) * 0.3f + RippleJob.Noise(q * 64f, 64, 4) * 0.15f;
            float holes = math.saturate((Cells(q * 32f, 32, 5).x - 0.08f) / 0.42f);
            value[i] = patches + holes * 0.45f;
        }
    }

    // Lace of sea foam that repeats, 0..1, every value equally common: where it is above 1 - amount, the water is white,
    // so 'amount' is the share of white water.
    public static Texture2D Foam(int size)
    {
        var v = new NativeArray<float>(size * size, Allocator.TempJob);
        new FoamJob { size = size, value = v }.Schedule(size * size, 1024).Complete();
        const int Bins = 4096;
        var count = new int[Bins];
        var rank = new float[Bins];
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < v.Length; i++) { lo = math.min(lo, v[i]); hi = math.max(hi, v[i]); }
        float scale = (Bins - 1) / math.max(hi - lo, 1e-6f);
        for (int i = 0; i < v.Length; i++) count[(int)((v[i] - lo) * scale)]++;
        for (int b = 0, sum = 0; b < Bins; b++) { rank[b] = (sum + count[b] * 0.5f) / v.Length; sum += count[b]; }
        var px = new NativeArray<byte>(v.Length, Allocator.Temp);
        for (int i = 0; i < v.Length; i++) px[i] = (byte)(rank[(int)((v[i] - lo) * scale)] * 255f + 0.5f);
        var t = new Texture2D(size, size, TextureFormat.R8, true, true) { name = "Sea foam", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        t.SetPixelData(px, 0);
        t.Apply(true, true);
        v.Dispose(); px.Dispose();
        return t;
    }

    // Waves that repeat: rg = slope, b = height 0..1, a = specks of foam.
    public static Texture2D Ripples(int size)
    {
        var h = new NativeArray<float>(size * size, Allocator.TempJob);
        new RippleJob { size = size, height = h }.Schedule(size * size, 1024).Complete();
        var px = new NativeArray<Color32>(size * size, Allocator.TempJob);
        new RippleNormalJob { size = size, height = h, pixels = px }.Schedule(size * size, 1024).Complete();
        var t = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "Ripples", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        t.SetPixelData(px, 0);
        t.Apply(true, true);
        h.Dispose(); px.Dispose();
        return t;
    }

    [BurstCompile(CompileSynchronously = true)]
    struct RippleNormalJob : IJobParallelFor
    {
        public int size;
        [ReadOnly] public NativeArray<float> height;
        [WriteOnly] public NativeArray<Color32> pixels;

        float H(int x, int z) => height[(z & (size - 1)) * size + (x & (size - 1))];

        public void Execute(int i)
        {
            int x = i % size, z = i / size;
            float2 g = new float2(H(x + 1, z) - H(x - 1, z), H(x, z + 1) - H(x, z - 1)) * (size / 512f) * 3.2f;
            float h = H(x, z), bend = H(x + 2, z) + H(x - 2, z) + H(x, z + 2) + H(x, z - 2) - 4f * h;
            float foam = math.saturate(0.5f + 0.22f * h - bend * 1.6f);
            float4 c = math.saturate(new float4(g * 0.5f + 0.5f, 0.5f + 0.25f * h, foam)) * 255f + 0.5f;
            pixels[i] = new Color32((byte)c.x, (byte)c.y, (byte)c.z, (byte)c.w);
        }
    }
}
