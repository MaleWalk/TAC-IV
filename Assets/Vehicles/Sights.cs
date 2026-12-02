using UnityEngine;

// Crosshairs, scopes and gunner sights, drawn on the screen. Everything is in a 900-high picture.
public static class Sights
{
    static Texture2D ring, glass, dot;
    static GUIStyle small;
    static float range, rangeAt = -99f;
    static float W, H, scale;

    public static void Draw(Vehicle v, VehicleGun gun, float w, float h, float s)
    {
        W = w; H = h; scale = s;
        small ??= new GUIStyle(GUI.skin.label) { fontSize = 15 };
        Vector2 mid = new Vector2(w, h) * 0.5f;
        if (v is Soldier me) OnFoot(me, mid);
        else if (gun) OnVehicle(v, gun, mid);
        HitMark(mid);
        GUI.color = Color.white;
    }

    // ---- On foot ----

    static void OnFoot(Soldier me, Vector2 mid)
    {
        if (me.Scoped && me.WeaponIndex == 2) Sniper(me, mid);
        else if (me.Scoped) RocketSight(me, mid);
        else if (me.FirstPerson && me.WeaponIndex == 0 && me.AimAmount > 0.75f)
        {
            // Red dot: where the bullet goes
            float a = (me.AimAmount - 0.75f) * 4f;
            Picture(Dot(), mid, 22f, new Color(1f, 0.08f, 0.04f, 0.35f * a));
            Picture(Dot(), mid, 7f, new Color(1f, 0.15f, 0.08f, a));
            Picture(Dot(), mid, 3.5f, new Color(1f, 0.75f, 0.6f, a));
        }
        else if (!me.Sprinting)
        {
            float a = me.FirstPerson ? 1f - me.AimAmount * 2f : 1f;
            if (a > 0f && me.Trigger.Progress < 0f) Cross(mid, 4f + Pixels(me.Spread), 9f, new Color(1, 1, 1, 0.85f * a));
        }
        float load = me.Trigger.Progress;
        if (load >= 0f) Bar(mid + new Vector2(0, 110), load, "Reloading");
    }

    static void Sniper(Soldier me, Vector2 mid)
    {
        Look();
        Mask(mid, 1f);
        Color ink = new Color(0.02f, 0.02f, 0.02f, 0.95f);
        const float r = 405f;
        // Thin cross in the middle, thick arms outside
        Line(mid.x - r, mid.y, r * 2f, 1.2f, ink);
        Line(mid.x, mid.y - r, 1.2f, r * 2f, ink);
        foreach (float s in new[] { -1f, 1f })
        {
            Line(mid.x + s * (r + 190f) * 0.5f, mid.y, r - 190f, 5f, ink, true);
            Line(mid.x, mid.y + s * (r + 250f) * 0.5f, 5f, r - 250f, ink, true);
        }
        // Side marks, one per thousandth of the distance
        for (int i = 1; i <= 8; i++)
            foreach (float s in new[] { -1f, 1f })
            {
                float x = Pixels(i * 0.0573f);
                if (x < 185f) Line(mid.x + s * x, mid.y, 1.2f, i % 5 == 0 ? 16f : 9f, ink, true);
            }
        // How far to hold over at each distance. The bullet leaves straight along the line of sight.
        Weapon w = me.Trigger.weapon;
        Color lit = new Color(1f, 0.3f, 0.18f, 0.95f);
        float labelled = 0f;
        for (int m = 200; m <= 1200; m += 100)
        {
            float y = Pixels(Drop(w, m) * Mathf.Rad2Deg);
            if (y > 240f) break;
            bool big = m % 200 == 0;
            Line(mid.x, mid.y + y, big ? 26f : 14f, 1.4f, lit, true);
            if (!big || y - labelled < 15f) continue;
            labelled = y;
            Text(new Rect(mid.x + 18, mid.y + y - 11, 60, 22), m.ToString(), lit, true);
        }
        Picture(Dot(), mid, 5f, new Color(0.9f, 0.1f, 0.05f, 1f));
        
        Text(new Rect(mid.x + 120, mid.y + 170, 220, 24), range > 0f ? $"Range  {range:0} m" : "Range  ---", lit, true);
        Text(new Rect(mid.x + 120, mid.y + 192, 220, 24), $"Zoom  {me.Zoom:0.0}x", lit, true);
        Text(new Rect(mid.x - 250, mid.y + 345, 500, 24), "Shift: hold breath     Scroll: zoom", new Color(0.9f, 0.9f, 0.9f, 0.9f), true, TextAnchor.MiddleCenter);
        if (me.Breath >= 0.99f) return;
        Line(mid.x - 60, mid.y + 335, 120, 4, new Color(1, 1, 1, 0.35f));
        Line(mid.x - 60, mid.y + 335, 120 * me.Breath, 4, ink);
    }

    static void RocketSight(Soldier me, Vector2 mid)
    {
        Look();
        Mask(mid, 0.92f);
        Color ink = new Color(1f, 0.3f, 0.18f, 0.95f);
        Weapon w = me.Trigger.weapon;
        Line(mid.x - 150, mid.y, 110, 2f, ink);
        Line(mid.x + 40, mid.y, 110, 2f, ink);
        Line(mid.x, mid.y - 130, 2f, 100, ink);
        Picture(Dot(), mid, 6f, ink);
        float last = 0f;
        for (int m = 100; m <= 600; m += 100)
        {
            float y = Pixels(Drop(w, m) * Mathf.Rad2Deg);
            if (y > 330f) break;
            if (y - last < 14f) continue;
            last = y;
            Line(mid.x, mid.y + y, 30f, 2f, ink, true);
            Text(new Rect(mid.x + 22, mid.y + y - 12, 60, 24), m.ToString(), ink, true);
        }
        Text(new Rect(mid.x + 110, mid.y + 150, 220, 24), range > 0f ? $"Range  {range:0} m" : "Range  ---", ink, true);
    }

    // Angle below the line of sight, in radians.
    static float Drop(Weapon w, float metres) => w.gravity * metres / (2f * w.speed * w.speed);

    // ---- Vehicles ----

    static void OnVehicle(Vehicle v, VehicleGun gun, Vector2 mid)
    {
        var cam = Guns.Instance.cam;
        float load = gun.Trigger.Progress;
        if (gun.straightAhead)
        {
            Vector3 p = cam.WorldToScreenPoint(v.transform.position + v.transform.forward * 900f);
            if (p.z < 0f) return;
            Vector2 at = new Vector2(p.x, Screen.height - p.y) / scale;
            Color green = new Color(0.45f, 1f, 0.5f, 0.9f);
            Picture(Ring(), at, 74f, green);
            Picture(Dot(), at, 5f, green);
            for (int i = 0; i < 4; i++)
            {
                Vector2 d = i == 0 ? Vector2.right : i == 1 ? Vector2.left : i == 2 ? Vector2.up : Vector2.down;
                Line(at.x + d.x * 38f, at.y + d.y * 38f, d.x != 0 ? 10f : 2f, d.x != 0 ? 2f : 10f, green, true);
            }
            if (load >= 0f) Bar(at + new Vector2(0, 62), load, "Reloading");
            return;
        }

        bool blocked = !gun.turret.CanReach;
        Color c = blocked ? new Color(1f, 0.3f, 0.2f) : new Color(1f, 1f, 1f, 0.85f);
        bool zoomed = cam.fieldOfView < 40f;
        if (zoomed) Gunner(v, gun, mid, c);
        else Cross(mid, 5f, 9f, c);
        // Circle: where the gun will hit now. Green = turned to your aim, red = it cannot turn that far.
        Vector3 hit = cam.WorldToScreenPoint(gun.HitPoint);
        if (hit.z > 0f)
            Picture(Ring(), new Vector2(hit.x / scale, (Screen.height - hit.y) / scale), 30f, blocked ? new Color(1f, 0.3f, 0.2f) : gun.turret.OnTarget ? new Color(0.35f, 1f, 0.4f) : new Color(1f, 0.85f, 0.25f));
        if (load >= 0f) Bar(mid + new Vector2(0, zoomed ? 225 : 46), load, "Reloading");
    }

    static void Gunner(Vehicle v, VehicleGun gun, Vector2 mid, Color c)
    {
        Mask(mid, 1.12f, 0.75f);
        // Cross with an open middle and a dot
        Line(mid.x - 150, mid.y, 110, 2f, c);
        Line(mid.x + 40, mid.y, 110, 2f, c);
        Line(mid.x, mid.y + 90, 2f, 100, c, true);
        Line(mid.x, mid.y - 70, 2f, 60, c, true);
        for (int i = 0; i < 4; i++)                              // corner brackets
        {
            float sx = i % 2 == 0 ? -1f : 1f, sy = i < 2 ? -1f : 1f;
            Line(mid.x + sx * 246f, mid.y + sy * 170f, 48f, 2f, c, true);
            Line(mid.x + sx * 270f, mid.y + sy * 150f, 2f, 40f, c, true);
        }
        for (int i = 1; i <= 5; i++)
            foreach (float s in new[] { -1f, 1f })
            {
                float x = Pixels(i * 0.2865f);                    // every 5 thousandths of the distance
                if (x < 150f && x > 45f) Line(mid.x + s * x, mid.y, 2f, 10f, c, true);
            }
        Picture(Dot(), mid, 4f, c);
        float d = Vector3.Distance(gun.AimPoint, gun.turret.Muzzle);
        Color ink = new Color(0.55f, 1f, 0.55f);
        Text(new Rect(mid.x - 262, mid.y + 178, 260, 24), gun.Trigger.weapon.name, ink, true);
        Text(new Rect(mid.x + 60, mid.y + 178, 202, 24), v is Ship ? $"Range  {d * Vehicle.MetresToNm:0.00} NM" : $"Range  {d:0} m", ink, true, TextAnchor.UpperRight);

        // Small top view: the body (grey) and where the gun points (green)
        Vector2 at = mid + new Vector2(-225, 245);
        Matrix4x4 old = GUI.matrix;
        float look = Guns.Instance.cam.transform.eulerAngles.y;
        Vector3 f = gun.turret.Forward;
        float body = v.transform.eulerAngles.y - look, barrel = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg - look;
        GUI.matrix = old * Matrix4x4.TRS(at, Quaternion.Euler(0, 0, body), Vector3.one);
        Line(-11, -18, 22, 36, new Color(0.7f, 0.7f, 0.7f, 0.55f));
        Line(-11, -18, 22, 4, new Color(1f, 1f, 1f, 0.8f));
        GUI.matrix = old * Matrix4x4.TRS(at, Quaternion.Euler(0, 0, barrel), Vector3.one);
        Line(-2, -32, 4, 32, ink);
        Line(-6, -6, 12, 12, ink);
        GUI.matrix = old;
    }

    // ---- Parts ----

    static void HitMark(Vector2 mid)
    {
        float t = Time.time - Guns.Instance.LastHit;
        if (t > 0.35f) return;
        Color c = Guns.Instance.LastKilled ? new Color(1f, 0.2f, 0.12f) : Color.white;
        c.a = 1f - t / 0.35f;
        Matrix4x4 old = GUI.matrix;
        float grow = Guns.Instance.LastKilled ? 1.4f : 1f;
        for (int i = 0; i < 4; i++)
        {
            GUI.matrix = old * Matrix4x4.TRS(mid, Quaternion.Euler(0, 0, 45 + i * 90), Vector3.one * grow);
            Line(9, -1, 11, 2, c);
        }
        GUI.matrix = old;
    }

    static void Cross(Vector2 at, float gap, float length, Color c)
    {
        Color edge = new Color(0, 0, 0, c.a * 0.5f);
        for (int k = 0; k < 2; k++)
        {
            float e = k == 0 ? 1f : 0f;
            Color col = k == 0 ? edge : c;
            Line(at.x - gap - length - e, at.y - 1 - e, length + e * 2, 2 + e * 2, col);
            Line(at.x + gap - e, at.y - 1 - e, length + e * 2, 2 + e * 2, col);
            Line(at.x - 1 - e, at.y - gap - length - e, 2 + e * 2, length + e * 2, col);
            Line(at.x - 1 - e, at.y + gap - e, 2 + e * 2, length + e * 2, col);
        }
    }

    static void Bar(Vector2 at, float full, string what)
    {
        Line(at.x - 61, at.y - 1, 122, 8, new Color(0, 0, 0, 0.55f));
        Line(at.x - 60, at.y, 120 * full, 6, new Color(1f, 0.85f, 0.3f, 0.95f));
        Text(new Rect(at.x - 100, at.y + 6, 200, 24), what, Color.white, true, TextAnchor.UpperCenter);
    }

    // Distance to what is in the middle, five times a second.
    static void Look()
    {
        if (Time.unscaledTime < rangeAt + 0.2f && Time.unscaledTime >= rangeAt) return;
        rangeAt = Time.unscaledTime;
        var c = Guns.Instance.cam.transform;
        range = Vector3.Distance(Guns.LookPoint(c.position, c.forward, 2500f), c.position);
        if (range > 2490f) range = -1f;
    }

    // Degrees to picture points.
    static float Pixels(float degrees) => Mathf.Tan(degrees * Mathf.Deg2Rad) / Mathf.Tan(Guns.Instance.cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * H * 0.5f;

    static void Line(float x, float y, float w, float h, Color c, bool centred = false)
    {
        GUI.color = c;
        GUI.DrawTexture(centred ? new Rect(x - w * 0.5f, y - h * 0.5f, w, h) : new Rect(x, y, w, h), Texture2D.whiteTexture);
    }

    static void Picture(Texture t, Vector2 at, float size, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(new Rect(at.x - size * 0.5f, at.y - size * 0.5f, size, size), t);
    }

    static void Text(Rect r, string s, Color c, bool shadow, TextAnchor anchor = TextAnchor.UpperLeft)
    {
        small.alignment = anchor;
        if (shadow) { GUI.color = new Color(0, 0, 0, 0.8f); GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), s, small); }
        GUI.color = c;
        GUI.Label(r, s, small);
    }

    // Black round the glass of a scope.
    static void Mask(Vector2 mid, float size, float dark = 1f)
    {
        float d = H * size, x = mid.x - d * 0.5f, y = mid.y - d * 0.5f;
        Color c = new Color(0, 0, 0, dark);
        Picture(Glass(), mid, d, c);
        if (x > 0f) { Line(0, 0, x, H, c); Line(x + d, 0, W - x - d, H, c); }
        if (y > 0f) { Line(x, 0, d, y, c); Line(x, y + d, d, H - y - d, c); }
    }

    static Texture2D Make(int n, System.Func<float, float> alpha)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(alpha(new Vector2((x + 0.5f) / n * 2f - 1f, (y + 0.5f) / n * 2f - 1f).magnitude)));
        t.SetPixels32(px);
        t.Apply();
        return t;
    }

    static Texture2D Ring() => ring ? ring : ring = Make(128, r => 5f - Mathf.Abs(r - 0.86f) * 64f);
    static Texture2D Dot() => dot ? dot : dot = Make(64, r => (0.95f - r) * 4f);
    // Clear in the middle, a soft dark edge, then black
    static Texture2D Glass() => glass ? glass : glass = Make(1024, r => Mathf.Max((r - 0.905f) * 160f, Mathf.Pow(Mathf.Clamp01((r - 0.60f) / 0.31f), 3f) * 0.6f));
}
