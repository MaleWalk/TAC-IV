using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Building blocks for the screen display: panels, text, lines, dials, bars and tapes. Everything is in a 900-high picture.
public static class HudParts
{
    public static float W = 1600f, Scale = 1f;
    public const float H = 900f;

    public static readonly Color Ink = new Color(0.94f, 0.97f, 1f), Dim = new Color(0.70f, 0.77f, 0.84f), Back = new Color(0.03f, 0.05f, 0.08f, 0.62f),
        Good = new Color(0.42f, 0.90f, 0.52f), Warn = new Color(1f, 0.76f, 0.26f), Bad = new Color(1f, 0.33f, 0.26f), Blue = new Color(0.36f, 0.70f, 1f), Faint = new Color(1f, 1f, 1f, 0.16f);

    public static void Begin()
    {
        Scale = Screen.height / H;
        W = Screen.width / Scale;
        HudDraw.Unclip();
    }

    // Text. The point is at the left, middle or right of it, depending on the anchor.
    public static void Text(float x, float y, ReadOnlySpan<char> s, float size, Color c, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false, bool shadow = true) =>
        HudDraw.Text(x * Scale, y * Scale, s, size * Scale, c, (int)anchor % 3, (int)anchor / 3, bold, shadow ? 1.2f * Scale : 0f);

    // Dark writing with a light edge, for maps.
    public static void Label(float x, float y, ReadOnlySpan<char> s, float size, Color c, TextAnchor anchor, bool bold) =>
        HudDraw.Text(x * Scale, y * Scale, s, size * Scale, c, (int)anchor % 3, (int)anchor / 3, bold, 0f, Mathf.Max(1f, 1.3f * Scale));

    public static float Width(ReadOnlySpan<char> s, float size, bool bold = false) => HudDraw.Width(s, size * Scale, bold) / Scale;

    // Text in several lines that are not wider than this. Returns the height.
    public static float Lines(float x, float y, float wide, string s, float size, Color c, float step)
    {
        float top = y;
        int from = 0;
        while (from < s.Length)
        {
            int end = from, good = from;
            while (end < s.Length)
            {
                int next = s.IndexOf(' ', end + 1);
                if (next < 0) next = s.Length;
                if (good > from && Width(s.AsSpan(from, next - from), size) > wide) break;
                good = end = next;
            }
            Text(x, y, s.AsSpan(from, good - from), size, c, TextAnchor.UpperLeft);
            y += step;
            from = good + 1;
        }
        return y - top;
    }

    public static void Fill(float x, float y, float w, float h, Color c) => HudDraw.Box(x * Scale, y * Scale, (x + w) * Scale, (y + h) * Scale, c);
    public static void Fill(Rect r, Color c) => Fill(r.x, r.y, r.width, r.height, c);

    // Dark glass with round corners.
    public static void Panel(float x, float y, float w, float h) => Panel(new Rect(x, y, w, h), Back);
    public static void Panel(Rect r, Color c) => HudDraw.Panel(r.xMin * Scale, r.yMin * Scale, r.xMax * Scale, r.yMax * Scale, 8.5f * Scale, c);

    public static void Line(Vector2 a, Vector2 b, float thick, Color c) => HudDraw.Line(a * Scale, b * Scale, Mathf.Max(thick * Scale, 1f), c);
    public static void Bar(Vector2 at, float w, float h, Color c) => Fill(at.x - w * 0.5f, at.y - h * 0.5f, w, h, c);

    // Degrees, 0 = up, clockwise.
    public static Vector2 Around(Vector2 c, float r, float degrees) { float a = degrees * Mathf.Deg2Rad; return c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r; }

    public static void Arc(Vector2 c, float r, float from, float to, float thick, Color col) => HudDraw.Arc(c * Scale, r * Scale, from, to, Mathf.Max(thick * Scale, 1f), col);
    public static void Ring(Vector2 c, float r, float thick, Color col) => Arc(c, r, 0f, 360f, thick, col);

    // soft = width of the fading edge.
    public static void Disc(Vector2 c, float r, Color col, float soft = 0f) => HudDraw.Disc(c * Scale, r * Scale, soft * Scale, col);

    // Dark everywhere but in a round glass.
    public static void Glass(Vector2 c, float r, Color col) => HudDraw.Glass(c * Scale, r * Scale, col);

    // Nothing is drawn outside this box until the next call of Unclip.
    public static void Clip(Rect r) => HudDraw.Clip(new Rect(r.x * Scale, r.y * Scale, r.width * Scale, r.height * Scale));
    public static void Unclip() => HudDraw.Unclip();

    // A picture. Call only while drawing the screen.
    public static void Picture(Rect r, Texture t, Color c)
    {
        if (!t) return;
        HudDraw.Flush();
        GUI.matrix = Matrix4x4.identity;
        GUI.color = c;
        GUI.DrawTexture(new Rect(r.x * Scale, r.y * Scale, r.width * Scale, r.height * Scale), t);
        GUI.color = Color.white;
    }

    public static void Bar(float x, float y, float w, float h, float full, Color c)
    {
        Fill(x, y, w, h, Faint);
        Fill(x, y, w * Mathf.Clamp01(full), h, c);
    }

    public static Color Health(float f) => f > 0.6f ? Good : f > 0.3f ? Warn : Bad;

    // ---- Mouse ----

    static int used = -1;
    public static Vector2 Pointer { get { var m = Mouse.current; if (m == null) return new Vector2(-1f, -1f); Vector2 p = m.position.ReadValue(); return new Vector2(p.x, Screen.height - p.y) / Scale; } }

    // True once for each press of the left mouse button in this box.
    public static bool Clicked(Rect r)
    {
        var m = Mouse.current;
        if (m == null || used == Time.frameCount || !m.leftButton.wasPressedThisFrame || !r.Contains(Pointer)) return false;
        used = Time.frameCount;
        return true;
    }

    public static bool Button(Rect r, ReadOnlySpan<char> s, float size, bool on = false, TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        bool over = r.Contains(Pointer);
        Panel(r, on ? over ? new Color(0.20f, 0.52f, 0.78f, 0.95f) : new Color(0.16f, 0.42f, 0.64f, 0.92f) : over ? new Color(0.26f, 0.35f, 0.44f, 0.95f) : new Color(0.15f, 0.19f, 0.24f, 0.90f));
        Text(anchor == TextAnchor.MiddleLeft ? r.x + 16f : r.center.x, r.center.y, s, size, Ink, anchor);
        return Clicked(r);
    }

    // ---- Instruments ----

    // A round dial. step = between numbers, red = where the red part starts.
    public static void Dial(Vector2 c, float r, float value, float most, float step, float red, float per, string unit, ReadOnlySpan<char> middle, Color middleColor)
    {
        const float a0 = -130f, a1 = 130f;
        // The number first: the text it is in is needed again for the small ones
        Disc(c, r + 12f, Back);
        Text(c.x, c.y + r * 0.42f, middle, 30, middleColor, TextAnchor.MiddleCenter, true);
        Text(c.x, c.y + r * 0.42f + 23f, unit, 12, Dim, TextAnchor.MiddleCenter);
        Arc(c, r, a0, a1, 1.5f, Faint);
        float at = Mathf.Lerp(a0, a1, Mathf.Clamp01(value / most));
        if (red < most) Arc(c, r, Mathf.Lerp(a0, a1, red / most), a1, 3f, new Color(Bad.r, Bad.g, Bad.b, 0.75f));
        Arc(c, r, a0, at, 3.5f, value > red ? Bad : Blue);
        for (float v = 0f; v <= most + 0.01f; v += step / 2f)
        {
            float a = Mathf.Lerp(a0, a1, v / most);
            bool big = Mathf.Abs(v / step - Mathf.Round(v / step)) < 0.01f;
            Line(Around(c, r - (big ? 10f : 6f), a), Around(c, r - 1f, a), big ? 1.6f : 1f, v >= red ? Bad : Dim);
        }
        for (float v = 0f; v <= most + 0.01f; v += step) { Vector2 p = Around(c, r - 21f, Mathf.Lerp(a0, a1, v / most)); Text(p.x, p.y, Words.Say().Num(v / per), 12, Dim, TextAnchor.MiddleCenter); }
        Line(Around(c, 12f, at + 180f), Around(c, r - 12f, at), 2.2f, new Color(1f, 0.45f, 0.25f));
        Disc(c, 6f, Ink);
    }

    static readonly string[] Points = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

    // A strip of directions. body = where the vehicle's nose points.
    public static void Compass(float heading, float body, bool showBody)
    {
        const float w = 520f, perDegree = w / 110f, top = 14f;
        float left = W / 2f - w / 2f;
        Panel(left, top, w, 38f);
        Clip(new Rect(left, top, w, 38f));
        for (int d = Mathf.CeilToInt((heading - 58f) / 5f) * 5; d <= heading + 58f; d += 5)
        {
            float x = w / 2f + (d - heading) * perDegree, fade = Mathf.Clamp01((w / 2f - Mathf.Abs(x - w / 2f)) / 60f);
            int n = ((d % 360) + 360) % 360;
            bool named = n % 45 == 0, number = n % 15 == 0;
            if (named) Text(left + x, top + 14f, Points[n / 45], 19, new Color(n == 0 ? 1f : Ink.r, n == 0 ? 0.5f : Ink.g, n == 0 ? 0.4f : Ink.b, fade), TextAnchor.MiddleCenter, true);
            else if (number) Text(left + x, top + 14f, Words.Say().Num(n, 0, 3), 13, new Color(Dim.r, Dim.g, Dim.b, fade), TextAnchor.MiddleCenter);
            Fill(left + x - 0.75f, top + (number ? 26f : 30f), 1.5f, number ? 12f : 8f, new Color(1f, 1f, 1f, 0.6f * fade));
        }
        if (showBody)
        {
            float x = left + w / 2f + Mathf.DeltaAngle(heading, body) * perDegree;
            Fill(x - 6f, top + 34f, 12f, 4f, Warn);
        }
        Unclip();
        Fill(W / 2f - 1f, top + 22f, 2f, 20f, Good);
        Panel(W / 2f - 29f, top + 42f, 58f, 24f);
        Text(W / 2f, top + 54f, Words.Say().Num((Mathf.RoundToInt(heading + 359f) % 360 + 360) % 360 + 1, 0, 3).Add('°'), 16, Ink, TextAnchor.MiddleCenter, true);
    }

    // A moving scale, like in a jet. right = the numbers are on the right side.
    public static void Tape(float x, float y, float h, float value, float step, float pixelsPerStep, bool right, string title, Color c, float low = float.MinValue)
    {
        const float w = 92f;
        float top = y - h / 2f;
        Panel(new Rect(x, top, w, h), new Color(Back.r, Back.g, Back.b, 0.38f));
        Clip(new Rect(x, top, w, h));
        float perUnit = pixelsPerStep / step;
        for (float v = Mathf.Ceil((value - h * 0.55f / perUnit) / step) * step; v <= value + h * 0.55f / perUnit; v += step)
        {
            float py = h / 2f - (v - value) * perUnit;
            if (v < low) continue;
            float fade = Mathf.Clamp01((h / 2f - Mathf.Abs(py - h / 2f)) / 30f);
            Color k = new Color(c.r, c.g, c.b, fade);
            Fill(x + (right ? 0f : w - 14f), top + py - 0.75f, 14f, 1.5f, k);
            Fill(x + (right ? 0f : w - 8f), top + py + pixelsPerStep / 2f - 0.5f, 8f, 1f, k);
            if (Mathf.Abs(py - h / 2f) > 24f) Text(x + (right ? 20f : w - 20f), top + py, Words.Say().Num(v), 15, k, right ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
        }
        Unclip();
        // The exact number
        Panel(new Rect(x, y - 19f, w, 38f), new Color(0f, 0.03f, 0.02f, 0.9f));
        Fill(right ? x : x + w - 3f, y - 17f, 3f, 34f, c);
        Text(right ? x + w - 10f : x + w - 12f, y, Words.Say().Num(value), 25, c, TextAnchor.MiddleRight, true);
        Text(x + w / 2f, top - 13f, title, 14, c, TextAnchor.MiddleCenter, true);
    }
}
