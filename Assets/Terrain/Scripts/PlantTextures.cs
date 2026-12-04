using System.Threading.Tasks;
using UnityEngine;

// Paints the pictures of leaves, bark and grass in code, once, when the game starts.
// Red = brightness / 2, green = 0 wood .. 1 fresh leaf, blue = how much light shines through, alpha = shape.
public static class PlantTextures
{
    public const int Size = 256, Count = 16, Levels = 9;
    public enum Slice { Oak, Birch, Pine, Spruce, Palm, Acacia, Cactus, Shrub, Bark, BirchBark, PineBark, PalmBark, Grass, Seeds, Fern, Flower }

    static Texture2DArray array;

    public static void Use()
    {
        if (!array)
        {
            array = new Texture2DArray(Size, Size, Count, TextureFormat.RGBA32, Levels, true)
            {
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.HideAndDontSave
            };
            var painted = new Color32[Count][][];
            Parallel.For(0, Count, i => painted[i] = new Painter((Slice)i).Mips());
            for (int i = 0; i < Count; i++)
                for (int m = 0; m < Levels; m++) array.SetPixels32(painted[i][m], i, m);
            array.Apply(false, true);
        }
        Shader.SetGlobalTexture("_PlantTex", array);
    }

    class Painter
    {
        const int N = Size;
        readonly Vector4[] px = new Vector4[N * N];
        readonly System.Random rng;
        readonly Slice slice;

        public Painter(Slice s) { slice = s; rng = new System.Random((int)s * 31 + 5); }

        float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
        static Vector2 Dir(float degrees) { float a = degrees * Mathf.PI / 180f; return new Vector2(Mathf.Sin(a), Mathf.Cos(a)); }     // 0 = up

        public Color32[][] Mips()
        {
            Paint();
            // Empty spots get the average colour, so no dark edges appear
            Vector4 sum = Vector4.zero;
            foreach (var p in px) sum += new Vector4(p.x * p.w, p.y * p.w, p.z * p.w, p.w);
            Vector4 mean = sum / Mathf.Max(sum.w, 1e-4f);
            for (int i = 0; i < px.Length; i++)
            {
                float a = px[i].w;
                px[i] = Vector4.Lerp(mean, px[i], Mathf.Clamp01(a * 2f)); px[i].w = a;
            }
            var result = new Color32[Levels][];
            float want = Share(px, 1f);
            var now = px;
            for (int m = 0, n = N; m < Levels; m++, n /= 2)
            {
                if (m > 0)
                {
                    var next = new Vector4[n * n];
                    int w = n * 2;
                    for (int y = 0; y < n; y++)
                        for (int x = 0; x < n; x++)
                        {
                            Vector4 a = now[2 * y * w + 2 * x], b = now[2 * y * w + 2 * x + 1], c = now[(2 * y + 1) * w + 2 * x], d = now[(2 * y + 1) * w + 2 * x + 1];
                            float t = a.w + b.w + c.w + d.w;
                            Vector4 v = t > 1e-3f ? (a * a.w + b * b.w + c * c.w + d * d.w) / t : (a + b + c + d) / 4f;
                            v.w = t / 4f;
                            next[y * n + x] = v;
                        }
                    now = next;
                }
                // Small versions must not look thinner than the big one
                float lo = 0.5f, hi = 8f;
                if (m == 0) lo = hi = 1f;
                else for (int i = 0; i < 14; i++) { float mid = (lo + hi) / 2f; if (Share(now, mid) < want) lo = mid; else hi = mid; }
                float k = (lo + hi) / 2f;
                if (n <= 2) k = 8f;
                var row = new Color32[n * n];
                for (int i = 0; i < row.Length; i++) row[i] = new Color32(B(now[i].x * 0.5f), B(now[i].y), B(now[i].z), B(now[i].w * k));
                result[m] = row;
            }
            return result;
        }

        static float Share(Vector4[] p, float k) { int n = 0; foreach (var v in p) if (v.w * k > 0.4f) n++; return n / (float)p.Length; }
        static byte B(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);

        void Put(int x, int y, float a, float bright, float green, float thin)
        {
            if (a <= 0f || x < 0 || y < 0 || x >= N || y >= N) return;
            a = Mathf.Min(a, 1f);
            int i = y * N + x;
            Vector4 p = px[i];
            float w = a + p.w * (1f - a);
            p = (new Vector4(bright, green, thin, 0f) * a + new Vector4(p.x, p.y, p.z, 0f) * (p.w * (1f - a))) / w;
            p.w = w;
            px[i] = p;
        }

        // Both halves of a leaf catch the light differently.
        void Leaf(Vector2 from, Vector2 dir, float length, float half, float bright, float green, float thin = 0.8f, float bend = 0f)
        {
            Vector2 side = new Vector2(dir.y, -dir.x);
            float reach = length + Mathf.Abs(bend) + half;
            int x0 = Mathf.Max(0, (int)((from.x - reach) * N)), x1 = Mathf.Min(N - 1, (int)((from.x + reach) * N) + 1);
            int y0 = Mathf.Max(0, (int)((from.y - reach) * N)), y1 = Mathf.Min(N - 1, (int)((from.y + reach) * N) + 1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 q = new Vector2((x + 0.5f) / N, (y + 0.5f) / N) - from;
                    float u = Vector2.Dot(q, dir) / length;
                    if (u < 0f || u > 1f) continue;
                    float v = Vector2.Dot(q, side) - bend * u * u;
                    float w = half * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.75f)), 0.8f);
                    float a = (w - Mathf.Abs(v)) * N + 0.5f;
                    if (a <= 0f) continue;
                    float t = v / half;
                    float vein = half * N > 2.5f ? Mathf.Exp(-Mathf.Abs(v) * N * 0.9f) * 0.25f + (half * N > 5f ? 0.06f * Mathf.Sin((u * 9f - Mathf.Abs(t) * 2.2f) * 6.28f) : 0f) : 0f;
                    Put(x, y, a, bright * (1f + 0.14f * t + vein - 0.15f * (1f - u)), green, thin);
                }
        }

        void Stem(Vector2 a, Vector2 b, float ra, float rb, float bright, float green = 0.05f)
        {
            Vector2 d = b - a; float len = d.magnitude;
            if (len < 1e-5f) return;
            d /= len;
            Vector2 side = new Vector2(d.y, -d.x);
            float m = Mathf.Max(ra, rb) + 2f / N;
            int x0 = (int)((Mathf.Min(a.x, b.x) - m) * N), x1 = (int)((Mathf.Max(a.x, b.x) + m) * N) + 1, y0 = (int)((Mathf.Min(a.y, b.y) - m) * N), y1 = (int)((Mathf.Max(a.y, b.y) + m) * N) + 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 q = new Vector2((x + 0.5f) / N, (y + 0.5f) / N) - a;
                    float u = Mathf.Clamp01(Vector2.Dot(q, d) / len), v = (q - d * (u * len)).magnitude, r = Mathf.Lerp(ra, rb, u);
                    Put(x, y, (r - v) * N + 0.5f, bright * (1f + 0.3f * Vector2.Dot(q, side) / Mathf.Max(r, 1e-3f)), green, 0.1f);
                }
        }

        // A twig with side twigs, all carrying leaves. Deep leaves are darker.
        void Spray(int twigs, int leaves, float length, float half, float droop)
        {
            Vector2 root = new Vector2(0.5f, 0.01f);
            Stem(root, root + Vector2.up * 0.62f, 0.010f, 0.005f, 0.8f);
            for (int layer = 0; layer < 3; layer++)
            {
                float bright = 0.62f + 0.22f * layer;
                for (int t = 0; t < twigs; t++)
                {
                    float f = (t + 0.5f) / twigs, at = Mathf.Lerp(0.06f, 0.62f, f);
                    float angle = (t % 2 == 0 ? 1 : -1) * Mathf.Lerp(68f, 12f, f) + R(-12f, 12f);
                    Vector2 a = root + Vector2.up * at, d = Dir(angle);
                    float len = Mathf.Lerp(0.40f, 0.26f, f) * R(0.85f, 1.1f);
                    Stem(a, a + d * len, 0.006f, 0.003f, 0.8f);
                    for (int i = 0; i < leaves; i++)
                    {
                        float g = (i + R(0.2f, 1f)) / leaves;
                        Vector2 p = a + d * (len * g) + new Vector2(R(-0.015f, 0.015f), R(-0.015f, 0.015f));
                        Vector2 ld = Dir(angle + (i % 2 == 0 ? 1 : -1) * R(15f, 70f) + R(-15f, 15f));
                        ld = (ld + Vector2.down * droop).normalized;
                        Vector2 end = p + ld * length;
                        float l = length * R(0.75f, 1.15f);
                        if (end.x < 0.02f || end.x > 0.98f || end.y > 0.98f || end.y < 0.02f) l *= 0.5f;
                        Leaf(p, ld, l, half * R(0.8f, 1.15f), bright * R(0.85f, 1.15f), R(0.45f, 0.9f));
                    }
                }
            }
        }

        void Paint()
        {
            switch (slice)
            {
                case Slice.Oak: Spray(8, 7, 0.135f, 0.036f, 0.1f); break;
                case Slice.Birch: Spray(10, 6, 0.10f, 0.034f, 0.45f); break;
                case Slice.Shrub: Spray(10, 7, 0.10f, 0.026f, 0f); break;
                case Slice.Pine: Pine(); break;
                case Slice.Spruce: Spruce(); break;
                case Slice.Palm: Palm(); break;
                case Slice.Acacia: Acacia(); break;
                case Slice.Cactus: Fill((x, y) => { float r = Mathf.Cos(x * 6.2832f * 8f); return new Vector4(0.85f + 0.2f * r + (r > 0.9f && Mathf.Repeat(y * 24f, 1f) < 0.2f ? 0.5f : 0f), 0.7f, 0f, 1f); }); break;
                case Slice.Bark: Fill((x, y) => { float w = Noise(x, y, 8, 4, 1) * 0.06f, v = Mathf.Abs(Noise(x + w, y, 12, 4, 2) * 0.65f + Noise(x, y, 28, 10, 3) * 0.35f); return Wood(0.5f + 0.75f * Mathf.Pow(Mathf.Clamp01(v * 2.2f), 0.6f) + 0.12f * Noise(x, y, 64, 48, 4)); }); break;
                case Slice.BirchBark: Fill((x, y) => { float n = Noise(x, y, 6, 40, 1) * 0.6f + Noise(x, y, 16, 60, 2) * 0.4f, b = Noise(x, y, 4, 6, 3); return Wood(1.02f + 0.1f * Noise(x, y, 30, 30, 4) - (n > 0.38f ? 0.6f : 0f) - (b > 0.55f ? 0.5f : 0f)); }); break;
                case Slice.PineBark: Fill((x, y) => { float w = Noise(x, y, 8, 8, 1) * 0.05f, v = Mathf.Abs(Noise(x + w, y + w, 9, 7, 2)); return Wood(0.45f + 0.75f * Mathf.Clamp01(v * 4f) + 0.2f * Noise(x, y, 40, 40, 3)); }); break;
                case Slice.PalmBark: Fill((x, y) => { float r = Mathf.Repeat(y * 12f + Noise(x, y, 6, 12, 1) * 0.25f, 1f); return Wood(0.7f + 0.4f * r - (r < 0.12f ? 0.3f : 0f) + 0.15f * Noise(x, y, 48, 12, 2)); }); break;
                case Slice.Grass: Blades(95, 0.98f); break;
                case Slice.Seeds: Blades(55, 0.75f); for (int i = 0; i < 16; i++) SeedHead(); break;
                case Slice.Fern: Fern(); break;
                case Slice.Flower: Flower(); break;
            }
        }

        static Vector4 Wood(float b) => new Vector4(Mathf.Clamp(b, 0.1f, 1.6f), 0f, 0f, 1f);

        void Fill(System.Func<float, float, Vector4> f)
        {
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) px[y * N + x] = f(x / (float)N, y / (float)N);
        }

        // Smooth noise -1..1 that repeats, with cx by cy cells over the picture.
        static float Noise(float x, float y, int cx, int cy, int seed)
        {
            x = Mathf.Repeat(x, 1f) * cx; y = Mathf.Repeat(y, 1f) * cy;
            int ix = (int)x, iy = (int)y; float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float H(int a, int b)
            {
                unchecked
                {
                    uint h = (uint)(a % cx) * 374761393u + (uint)(b % cy) * 668265263u + (uint)seed * 2147483647u;
                    h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
                    return (h & 0xFFFFu) / 32767.5f - 1f;
                }
            }
            return Mathf.Lerp(Mathf.Lerp(H(ix, iy), H(ix + 1, iy), fx), Mathf.Lerp(H(ix, iy + 1), H(ix + 1, iy + 1), fx), fy);
        }

        void Pine()
        {
            Vector2 root = new Vector2(0.5f, 0.01f);
            Stem(root, new Vector2(0.5f, 0.75f), 0.014f, 0.006f, 0.8f);
            for (int layer = 0; layer < 2; layer++)
                for (int t = 0; t < 11; t++)
                {
                    float f = t / 10f, angle = (t % 2 == 0 ? 1 : -1) * Mathf.Lerp(62f, 0f, f);
                    Vector2 a = root + Vector2.up * Mathf.Lerp(0.15f, 0.74f, f), tip = a + Dir(angle) * Mathf.Lerp(0.26f, 0.06f, f);
                    Stem(a, tip, 0.007f, 0.005f, 0.8f);
                    for (int i = 0; i < 48; i++)
                    {
                        Vector2 p = Vector2.Lerp(a, tip, R(0.45f, 1f));
                        Leaf(p, Dir(angle + R(-80f, 80f)), R(0.12f, 0.19f), 0.0050f, (0.6f + 0.4f * layer) * R(0.8f, 1.2f), R(0.35f, 0.8f), 0.4f, R(-0.02f, 0.02f));
                    }
                }
        }

        void Spruce()
        {
            Vector2 root = new Vector2(0.5f, 0.01f);
            void Twig(Vector2 a, Vector2 b, float needle, float bright)
            {
                Stem(a, b, 0.007f, 0.004f, 0.75f);
                Vector2 d = (b - a).normalized; int n = (int)((b - a).magnitude * 130f);
                float angle = Mathf.Atan2(d.x, d.y) * 57.3f;
                for (int i = 0; i < n; i++)
                    for (int s = -1; s <= 1; s++)
                        Leaf(Vector2.Lerp(a, b, (i + R(0f, 1f)) / n), Dir(angle + s * R(40f, 62f) + R(-8f, 8f)), needle * R(0.8f, 1.2f), 0.0055f, bright * R(0.8f, 1.2f), R(0.3f, 0.7f), 0.25f);
            }
            for (int i = 0; i < 30; i++)
            {
                float f = i / 29f, s = i % 2 == 0 ? 1f : -1f;
                Vector2 a = root + Vector2.up * Mathf.Lerp(0.08f, 0.86f, f);
                float len = Mathf.Lerp(0.40f, 0.07f, f) * R(0.8f, 1.05f);
                Twig(a, a + Dir(s * R(48f, 62f)) * len, 0.042f, 0.75f + 0.25f * R(0f, 1f));
            }
            Twig(root, new Vector2(0.5f, 0.95f), 0.045f, 1.05f);
        }

        void Palm()
        {
            for (int i = 0; i < 46; i++)
            {
                float f = (i + 0.5f) / 46f, profile = Mathf.Sin(Mathf.PI * Mathf.Pow(f, 0.65f) * 0.96f + 0.12f);
                for (int s = -1; s <= 1; s += 2)
                {
                    float angle = s * (Mathf.Lerp(72f, 30f, f) + R(-5f, 5f));
                    Leaf(new Vector2(0.5f, 0.03f + f * 0.92f), Dir(angle), 0.48f * Mathf.Max(profile, 0.12f) * R(0.9f, 1.02f), 0.0105f, R(0.75f, 1.15f), R(0.4f, 0.85f), 0.6f);
                }
            }
            Stem(new Vector2(0.5f, 0f), new Vector2(0.5f, 0.97f), 0.014f, 0.004f, 1.15f, 0.45f);
        }

        void Acacia()
        {
            Vector2 root = new Vector2(0.5f, 0.01f);
            Stem(root, new Vector2(0.5f, 0.8f), 0.009f, 0.004f, 0.8f);
            for (int t = 0; t < 16; t++)
            {
                float f = t / 15f, angle = (t % 2 == 0 ? 1 : -1) * Mathf.Lerp(72f, 8f, f) + R(-6f, 6f);
                Vector2 a = root + Vector2.up * Mathf.Lerp(0.05f, 0.78f, f), d = Dir(angle);
                float len = Mathf.Lerp(0.44f, 0.2f, f);
                Stem(a, a + d * len, 0.005f, 0.003f, 0.8f);
                for (int i = 0; i < 18; i++)
                    for (int s = -1; s <= 1; s += 2)
                        Leaf(a + d * (len * (i + 0.8f) / 18f), Dir(angle + s * 62f), R(0.05f, 0.062f), 0.0085f, R(0.7f, 1.2f), R(0.45f, 0.9f));
            }
        }

        void Blades(int n, float tall)
        {
            for (int i = 0; i < n; i++)
            {
                float f = i / (float)n, x = R(0.16f, 0.84f), lean = (x - 0.5f) * 35f + R(-16f, 16f);
                float l = Mathf.Min(tall * Mathf.Lerp(1f, 0.5f, f) * R(0.7f, 1f), 0.95f);
                Blade(new Vector2(x, 0f), Dir(lean), l, R(0.008f, 0.014f), Mathf.Lerp(0.65f, 1.1f, f) * R(0.85f, 1.15f), R(0.15f, 1f), R(-0.10f, 0.10f));
            }
        }

        // Wide at the bottom, sharp at the top
        void Blade(Vector2 from, Vector2 dir, float length, float half, float bright, float green, float bend)
        {
            Vector2 side = new Vector2(dir.y, -dir.x);
            int steps = (int)(length * N * 1.5f);
            for (int i = 0; i < steps; i++)
            {
                float u = i / (float)steps, w = half * (1f - u * u) + 0.001f;
                Vector2 c = from + dir * (u * length) + side * (bend * u * u);
                int y = (int)(c.y * N);
                for (int x = (int)((c.x - w) * N) - 1; x <= (int)((c.x + w) * N) + 1; x++)
                {
                    float v = (x + 0.5f) / N - c.x, a = (w - Mathf.Abs(v)) * N + 0.5f;
                    Put(x, y, a, bright * (0.45f + 0.7f * u) * (1f + 0.2f * v / w), green, 0.7f);
                }
            }
        }

        void SeedHead()
        {
            float x = R(0.2f, 0.8f), h = R(0.75f, 0.97f);
            Vector2 a = new Vector2(x, 0f), b = new Vector2(Mathf.Clamp(x + R(-0.12f, 0.12f), 0.06f, 0.94f), h);
            Stem(a, b, 0.004f, 0.003f, 0.95f, 0.2f);
            Vector2 d = (b - a).normalized; float angle = Mathf.Atan2(d.x, d.y) * 57.3f;
            for (int i = 0; i < 22; i++) Leaf(Vector2.Lerp(a, b, R(0.76f, 0.98f)), Dir(angle + R(-35f, 35f)), 0.035f, 0.006f, R(0.9f, 1.3f), 0.08f, 0.5f);
        }

        void Fern()
        {
            for (int i = 0; i < 21; i++)
            {
                float f = (i + 0.5f) / 21f, len = 0.47f * Mathf.Sin(Mathf.PI * Mathf.Pow(f * 0.96f + 0.03f, 0.6f));
                for (int s = -1; s <= 1; s += 2)
                    Leaf(new Vector2(0.5f, 0.04f + 0.92f * f), Dir(s * (70f - 25f * f) + R(-4f, 4f)), len * R(0.92f, 1.02f), 0.0165f, R(0.75f, 1.15f), R(0.5f, 0.9f));
            }
            Stem(new Vector2(0.5f, 0f), new Vector2(0.5f, 0.97f), 0.009f, 0.004f, 0.9f, 0.35f);
        }

        void Flower()
        {
            Vector2 c = new Vector2(0.5f, 0.5f);
            for (int layer = 0; layer < 2; layer++)
                for (int i = 0; i < 8; i++) Leaf(c, Dir(i * 45f + layer * 22.5f + R(-5f, 5f)), 0.46f - layer * 0.05f, 0.10f, 0.8f + 0.25f * layer, 1f, 0.8f);
            Leaf(c + Vector2.down * 0.12f, Vector2.up, 0.24f, 0.12f, 1.1f, 0f, 0.2f);
        }
    }
}
