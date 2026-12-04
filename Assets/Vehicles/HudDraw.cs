using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

// Collects everything the screen display shows (boxes, lines, discs, letters) and draws it in one go.
// Unity's own GUI text costs one or two thousandths of a second per frame and leaves garbage; this does not.
// All positions are screen pixels from the top left.
public static unsafe class HudDraw
{
    [StructLayout(LayoutKind.Sequential)]
    struct Item { public Vector4 box, clip, uv; public Vector2 down; public uint color; public float kind; public Vector4 more; }
    const int Most = 8192, Bytes = 80;
    const float KindBox = 0f, KindLine = 1f, KindDisc = 2f, KindArc = 3f, KindPanel = 4f, KindLetter = 5f, KindGlass = 6f;

    static NativeArray<Item> items;
    static GraphicsBuffer buffer;
    static Material material;
    static int first, count, frame;
    static Vector4 clip = NoClip;
    static readonly Vector4 NoClip = new Vector4(-1e5f, -1e5f, 1e5f, 1e5f);
    static readonly int ItemsId = Shader.PropertyToID("_Items"), FirstId = Shader.PropertyToID("_First"), LinearId = Shader.PropertyToID("_ToLinear"), LettersId = Shader.PropertyToID("_MainTex");

    static bool Ready()
    {
        if (!material)
        {
            var shader = Resources.Load<Shader>("Hud");
            if (!shader) return false;
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        if (buffer == null || !buffer.IsValid()) buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Most, Bytes);
        if (!items.IsCreated) items = new NativeArray<Item>(Most, Allocator.Persistent);
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Begin() { Application.quitting -= Release; Application.quitting += Release; first = count = 0; clip = NoClip; wanted.Clear(); }

    static void Release()
    {
        buffer?.Release(); buffer = null;
        if (items.IsCreated) items.Dispose();
        faces.Clear(); last = null;
        if (font) Font.textureRebuilt -= Rebuilt;
        font = null;
    }

    static Item* Next()
    {
        if (frame != Time.frameCount) { frame = Time.frameCount; first = count = 0; }
        if (!Ready()) return null;
        if (first + count >= Most) { Flush(); if (first >= Most) first = 0; }
        var i = (Item*)items.GetUnsafePtr() + first + count++;
        i->clip = clip;
        return i;
    }

    static uint Pack(Color c)
    {
        Color32 q = c;
        return (uint)(q.r | q.g << 8 | q.b << 16 | q.a << 24);
    }

    // Draws what has been collected so far. Needed before anything that is drawn in another way.
    public static void Flush()
    {
        if (count == 0) return;
        buffer.SetData(items, first, first, count);
        material.SetBuffer(ItemsId, buffer);
        material.SetInteger(FirstId, first);
        material.SetFloat(LinearId, QualitySettings.activeColorSpace == ColorSpace.Linear && GL.sRGBWrite ? 1f : 0f);
        material.SetTexture(LettersId, Letters());
        GL.PushMatrix();
        GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
        material.SetPass(0);
        Graphics.DrawProceduralNow(MeshTopology.Triangles, count * 6);
        GL.PopMatrix();
        first += count;
        count = 0;
    }

    // Nothing is drawn outside this box until it is taken away.
    public static void Clip(Rect r) => clip = new Vector4(r.xMin, r.yMin, r.xMax, r.yMax);
    public static void Unclip() => clip = NoClip;

    public static void Box(float x0, float y0, float x1, float y1, Color c)
    {
        if (c.a <= 0f || x1 <= x0 || y1 <= y0) return;
        var i = Next();
        if (i == null) return;
        i->box = new Vector4(x0, y0, x1, y1); i->kind = KindBox; i->color = Pack(c); i->more = default;
    }

    public static void Panel(float x0, float y0, float x1, float y1, float round, Color c)
    {
        var i = Next();
        if (i == null) return;
        i->box = new Vector4(x0, y0, x1, y1); i->kind = KindPanel; i->color = Pack(c); i->more = new Vector4(round, 0f, 0f, 0f);
    }

    public static void Line(Vector2 a, Vector2 b, float thick, Color c)
    {
        if (c.a <= 0f) return;
        var i = Next();
        if (i == null) return;
        i->box = new Vector4(a.x, a.y, b.x, b.y); i->kind = KindLine; i->color = Pack(c); i->more = new Vector4(thick * 0.5f, 0f, 0f, 0f);
    }

    // soft = how many pixels the edge takes to fade.
    public static void Disc(Vector2 at, float r, float soft, Color c)
    {
        var i = Next();
        if (i == null) return;
        i->box = new Vector4(at.x, at.y, 0f, 0f); i->kind = KindDisc; i->color = Pack(c); i->more = new Vector4(r, soft, 0f, 0f);
    }

    // Degrees, 0 = up, clockwise.
    public static void Arc(Vector2 at, float r, float from, float to, float thick, Color c)
    {
        if (to < from) { float x = from; from = to; to = x; }
        if (to - from < 0.01f) return;
        var i = Next();
        if (i == null) return;
        i->box = new Vector4(at.x, at.y, 0f, 0f); i->kind = KindArc; i->color = Pack(c); i->more = new Vector4(r, thick * 0.5f, from * Mathf.Deg2Rad, to * Mathf.Deg2Rad);
    }

    // Dark everywhere but in a round glass.
    public static void Glass(Vector2 middle, float r, Color c)
    {
        var i = Next();
        if (i == null) return;
        i->box = new Vector4(-1f, -1f, Screen.width + 1f, Screen.height + 1f); i->kind = KindGlass; i->color = Pack(c); i->more = new Vector4(middle.x, middle.y, r, 0f);
    }

    // --- Letters ---

    struct Glyph { public float x0, y0, x1, y1, advance; public Vector2 uv, across, down; public bool here; }
    sealed class Face
    {
        public int size; public FontStyle style;
        public int version = -1;
        public readonly Glyph[] plain = new Glyph[256];
        public readonly Dictionary<char, Glyph> rest = new Dictionary<char, Glyph>();
    }

    const string Plain = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~°©×·";
    static Font font;
    static int version;
    static readonly Dictionary<int, Face> faces = new Dictionary<int, Face>();
    static Face last;

    static void Rebuilt(Font f) { if (f == font) version++; }

    static Texture Letters()
    {
        if (!font) return Texture2D.blackTexture;
        var t = font.material.mainTexture;
        return t ? t : Texture2D.blackTexture;
    }

    static Face Get(int size, bool bold)
    {
        size = Mathf.Clamp(size, 6, 200);
        if (last != null && last.version == version && last.size == size && (last.style == FontStyle.Bold) == bold) return last;
        if (!font)
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Font.textureRebuilt -= Rebuilt;
            Font.textureRebuilt += Rebuilt;
        }
        int key = size * 2 + (bold ? 1 : 0);
        if (!faces.TryGetValue(key, out var f)) faces[key] = f = new Face { size = size, style = bold ? FontStyle.Bold : FontStyle.Normal };
        if (f.version != version) Fill(f);
        return last = f;
    }

    // Looks up all the letters of one size. Makes them first if they are new.
    static void Fill(Face f)
    {
        Flush();                                             // the picture with all the letters can change now
        for (int tries = 0; tries < 4; tries++)
        {
            font.RequestCharactersInTexture(Plain, f.size, f.style);
            int now = version;
            foreach (char c in Plain) f.plain[c] = Read(c, f);
            f.rest.Clear();
            f.version = now;
            if (now == version) return;
        }
    }

    static Glyph Read(char c, Face f)
    {
        if (!font.GetCharacterInfo(c, out CharacterInfo i, f.size, f.style)) return default;
        return new Glyph
        {
            x0 = i.minX, x1 = i.maxX, y0 = -i.maxY, y1 = -i.minY, advance = i.advance, here = true,
            uv = i.uvTopLeft, across = i.uvTopRight - i.uvTopLeft, down = i.uvBottomLeft - i.uvTopLeft
        };
    }

    static Glyph Find(char c, Face f)
    {
        if (c < 256 && f.plain[c].here) return f.plain[c];
        if (f.rest.TryGetValue(c, out Glyph g)) return g;
        Flush();
        int before = version;
        font.RequestCharactersInTexture(c.ToString(), f.size, f.style);
        if (version != before) Fill(f);
        return f.rest[c] = Read(c, f);
    }

    // Letters that will be needed (null = the usual ones).
    static readonly List<(string letters, int size, bool bold)> wanted = new List<(string, int, bool)>();
    public static void Want(string letters, float size, bool bold) => wanted.Add((string.IsNullOrEmpty(letters) ? Plain : letters, Mathf.Clamp(Mathf.RoundToInt(size), 6, 200), bold));

    // Makes all of them at once, so that nothing has to wait for them later. It has to be all at once: when the picture
    // with the letters grows, Unity only keeps those that were asked for in the same frame.
    public static void MakeLetters()
    {
        if (!Ready()) return;
        Get(12, false);                                      // loads the font
        for (int tries = 0; tries < 4; tries++)
        {
            int before = version;
            foreach (var w in wanted) font.RequestCharactersInTexture(w.letters, w.size, w.bold ? FontStyle.Bold : FontStyle.Normal);
            if (version == before) break;
        }
        foreach (var w in wanted)
        {
            var f = Get(w.size, w.bold);
            if (w.letters != Plain) foreach (char c in w.letters) Find(c, f);
        }
    }

    public static int LetterPictureSize => font && font.material.mainTexture ? font.material.mainTexture.width * 10000 + font.material.mainTexture.height : 0;    // for tests

    public static float Width(ReadOnlySpan<char> s, float size, bool bold)
    {
        var f = Get(Mathf.RoundToInt(size), bold);
        float w = 0f;
        for (int i = 0; i < s.Length; i++) w += Find(s[i], f).advance;
        return w;
    }

    // Column: 0 = the point is at the left, 1 = middle, 2 = right. Row: 0 = at the top, 1 = middle, 2 = bottom.
    // shadow = how far it falls, in pixels. edge = width of a light edge all round instead.
    public static void Text(float x, float y, ReadOnlySpan<char> s, float size, Color c, int column, int row, bool bold, float shadow, float edge = 0f)
    {
        if (s.Length == 0 || c.a <= 0.004f || !Ready()) return;
        var f = Get(Mathf.RoundToInt(size), bold);
        if (column > 0)
        {
            float w = 0f;
            for (int i = 0; i < s.Length; i++) w += Find(s[i], f).advance;
            x -= column == 1 ? w * 0.5f : w;
        }
        x = Mathf.Round(x);
        y = Mathf.Round(row == 0 ? y + f.size * 0.91f : row == 1 ? y + f.size * 0.34f : y - f.size * 0.22f);
        uint color = Pack(c);
        var more = edge > 0f ? new Vector4(0f, 0f, 0.8f, edge) : shadow > 0f ? new Vector4(shadow, shadow, 0.75f, 0f) : default;
        for (int k = 0; k < s.Length; k++)
        {
            Glyph g = Find(s[k], f);
            if (!g.here) continue;
            if (g.x1 > g.x0)
            {
                var i = Next();
                if (i == null) return;
                i->box = new Vector4(x + g.x0, y + g.y0, x + g.x1, y + g.y1);
                i->uv = new Vector4(g.uv.x, g.uv.y, g.across.x, g.across.y);
                i->down = g.down;
                i->color = color; i->kind = KindLetter; i->more = more;
            }
            x += g.advance;
        }
    }
}

// Puts a short text together without leaving garbage. One at a time: use it before starting the next.
public sealed class Words
{
    readonly char[] c = new char[160];
    int n;

    static readonly Words shared = new Words();
    public static Words Say(string s = null) { shared.n = 0; return shared.Add(s); }

    public static implicit operator ReadOnlySpan<char>(Words w) => new ReadOnlySpan<char>(w.c, 0, w.n);
    public int Length => n;

    public Words Add(string s)
    {
        if (s != null) for (int i = 0; i < s.Length && n < c.Length; i++) c[n++] = s[i];
        return this;
    }

    public Words Add(char x) { if (n < c.Length) c[n++] = x; return this; }

    // decimals = how many. least = at least this many digits before the point. plus = with a sign in front if it is above 0.
    // few = leaves zeros out at the end.
    public Words Num(double v, int decimals = 0, int least = 1, bool plus = false, bool few = false)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) return Add('-');
        long unit = 1;
        for (int i = 0; i < decimals; i++) unit *= 10;
        long all = (long)Math.Round(Math.Min(Math.Abs(v), 1e15) * unit, MidpointRounding.AwayFromZero);
        if (v < 0 && all > 0) Add('-'); else if (plus && all > 0) Add('+');
        long whole = all / unit, part = all % unit;
        int digits = 1;
        for (long q = whole; q >= 10; q /= 10) digits++;
        for (int i = digits; i < least; i++) Add('0');
        long step = 1;
        for (int i = 1; i < digits; i++) step *= 10;
        for (; step > 0; step /= 10) Add((char)('0' + whole / step % 10));
        if (decimals <= 0 || few && part == 0) return this;
        Add('.');
        for (step = unit / 10; step > 0 && !(few && part == 0); step /= 10) { Add((char)('0' + part / step)); part %= step; }
        return this;
    }

    // Hours and minutes of the day.
    public Words Clock(float hour)
    {
        int m = Mathf.RoundToInt(hour * 60f) % 1440;
        return Num(m / 60, 0, 2).Add(':').Num(m % 60, 0, 2);
    }
}
