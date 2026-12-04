using System;
using UnityEngine;

// Crosshairs, scopes and gunner sights, drawn on the screen. Everything is in a 900-high picture.
public static class Sights
{
    static float range, rangeAt = -99f;
    static float W => HudParts.W;
    static float Scale => HudParts.Scale;
    const float H = HudParts.H;

    public static void Draw(Vehicle v, VehicleGun gun)
    {
        Vector2 mid = new Vector2(W, H) * 0.5f;
        if (v is Soldier me) OnFoot(me, mid);
        else if (gun) OnVehicle(v, gun, mid);
        HitMark(mid);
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
            Dot(mid, 22f, new Color(1f, 0.08f, 0.04f, 0.35f * a));
            Dot(mid, 7f, new Color(1f, 0.15f, 0.08f, a));
            Dot(mid, 3.5f, new Color(1f, 0.75f, 0.6f, a));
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
        for (float s = -1f; s <= 1f; s += 2f)
        {
            Line(mid.x + s * (r + 190f) * 0.5f, mid.y, r - 190f, 5f, ink, true);
            Line(mid.x, mid.y + s * (r + 250f) * 0.5f, 5f, r - 250f, ink, true);
            // Side marks, one per thousandth of the distance
            for (int i = 1; i <= 8; i++)
            {
                float x = Pixels(i * 0.0573f);
                if (x < 185f) Line(mid.x + s * x, mid.y, 1.2f, i % 5 == 0 ? 16f : 9f, ink, true);
            }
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
            Text(mid.x + 18, mid.y + y, Words.Say().Num(m), lit);
        }
        Dot(mid, 5f, new Color(0.9f, 0.1f, 0.05f, 1f));
        Text(mid.x + 120, mid.y + 182, Range(), lit);
        Text(mid.x + 120, mid.y + 204, Words.Say("Zoom  ").Num(me.Zoom, 1).Add('x'), lit);
        Text(mid.x, mid.y + 357, "Shift: hold breath     Scroll: zoom", new Color(0.9f, 0.9f, 0.9f, 0.9f), TextAnchor.MiddleCenter);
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
        Dot(mid, 6f, ink);
        float last = 0f;
        for (int m = 100; m <= 600; m += 100)
        {
            float y = Pixels(Drop(w, m) * Mathf.Rad2Deg);
            if (y > 330f) break;
            if (y - last < 14f) continue;
            last = y;
            Line(mid.x, mid.y + y, 30f, 2f, ink, true);
            Text(mid.x + 22, mid.y + y, Words.Say().Num(m), ink);
        }
        Text(mid.x + 110, mid.y + 162, Range(), ink);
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
            if (v is SimpleAircraft plane && plane.Bombs && plane.Bombs.HasAim) BombSight(v, plane.Bombs);
            if (p.z < 0f) return;
            Vector2 at = new Vector2(p.x, Screen.height - p.y) / Scale;
            Color green = new Color(0.45f, 1f, 0.5f, 0.9f);
            Ring(at, 74f, green);
            Dot(at, 5f, green);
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
            Ring(new Vector2(hit.x, Screen.height - hit.y) / Scale, 30f, blocked ? new Color(1f, 0.3f, 0.2f) : gun.turret.OnTarget ? new Color(0.35f, 1f, 0.4f) : new Color(1f, 0.85f, 0.25f));
        if (load >= 0f) Bar(mid + new Vector2(0, zoomed ? 225 : 46), load, "Reloading");
    }

    // Where a bomb dropped now would land, with a line down from the flight path.
    static void BombSight(Vehicle v, BombRack bombs)
    {
        var cam = Guns.Instance.cam;
        Vector3 q = cam.WorldToScreenPoint(bombs.AimPoint), f = cam.WorldToScreenPoint(v.transform.position + v.Velocity.normalized * 2000f);
        if (q.z < 1f) return;
        Vector2 at = new Vector2(q.x, Screen.height - q.y) / Scale, from = new Vector2(f.x, Screen.height - f.y) / Scale;
        Color c = new Color(1f, 0.82f, 0.25f, 0.95f);
        if (f.z > 1f && (at - from).magnitude > 60f)
        {
            Vector2 d = (at - from).normalized;
            float length = Mathf.Min((at - from).magnitude - 62f, 2000f);
            HudParts.Line(from + d * 45f, from + d * (45f + length), 1.5f, new Color(c.r, c.g, c.b, 0.6f));
        }
        bool below = at.y > H - 90f;
        at = new Vector2(Mathf.Clamp(at.x, 40f, W - 40f), Mathf.Clamp(at.y, 40f, H - 90f));
        Ring(at, 34f, c);
        Dot(at, 5f, c);
        Text(at.x + 24f, at.y, Words.Say(below ? "Below the screen  " : "").Num(bombs.FallTime, 1).Add(" s"), c);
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
        {
            float x = Pixels(i * 0.2865f);                        // every 5 thousandths of the distance
            if (x >= 150f || x <= 45f) continue;
            Line(mid.x + x, mid.y, 2f, 10f, c, true);
            Line(mid.x - x, mid.y, 2f, 10f, c, true);
        }
        Dot(mid, 4f, c);
        float d = Vector3.Distance(gun.AimPoint, gun.turret.Muzzle);
        Color ink = new Color(0.55f, 1f, 0.55f);
        Text(mid.x - 262, mid.y + 190, gun.Trigger.weapon.name, ink);
        Text(mid.x + 262, mid.y + 190, v is Ship ? Words.Say("Range  ").Num(d * Vehicle.MetresToNm, 2).Add(" NM") : Words.Say("Range  ").Num(d).Add(" m"), ink, TextAnchor.MiddleRight);

        // Small top view: the body (grey) and where the gun points (green)
        Vector2 at = mid + new Vector2(-225, 245);
        float look = Guns.Instance.cam.transform.eulerAngles.y;
        Vector3 f = gun.turret.Forward;
        float body = v.transform.eulerAngles.y - look, barrel = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg - look;
        Vector2 ahead = HudParts.Around(Vector2.zero, 1f, body), way = HudParts.Around(Vector2.zero, 1f, barrel);
        HudParts.Line(at - ahead * 18f, at + ahead * 18f, 22f, new Color(0.7f, 0.7f, 0.7f, 0.55f));
        HudParts.Line(at + ahead * 14f, at + ahead * 18f, 22f, new Color(1f, 1f, 1f, 0.8f));
        HudParts.Line(at, at + way * 32f, 4f, ink);
        HudParts.Line(at - way * 6f, at + way * 6f, 12f, ink);
    }

    // ---- Parts ----

    static void HitMark(Vector2 mid)
    {
        float t = Time.time - Guns.Instance.LastHit;
        if (t > 0.35f) return;
        Color c = Guns.Instance.LastKilled ? new Color(1f, 0.2f, 0.12f) : Color.white;
        c.a = 1f - t / 0.35f;
        float grow = Guns.Instance.LastKilled ? 1.4f : 1f;
        for (int i = 0; i < 4; i++) HudParts.Line(HudParts.Around(mid, 9f * grow, 45f + i * 90f), HudParts.Around(mid, 20f * grow, 45f + i * 90f), 2f * grow, c);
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
        Text(at.x, at.y + 18, what, Color.white, TextAnchor.MiddleCenter);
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

    static Words Range() => range > 0f ? Words.Say("Range  ").Num(range).Add(" m") : Words.Say("Range  ---");

    // Degrees to picture points.
    static float Pixels(float degrees) => Mathf.Tan(degrees * Mathf.Deg2Rad) / Mathf.Tan(Guns.Instance.cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * H * 0.5f;

    static void Line(float x, float y, float w, float h, Color c, bool centred = false) => HudParts.Fill(centred ? x - w * 0.5f : x, centred ? y - h * 0.5f : y, w, h, c);

    static void Dot(Vector2 at, float size, Color c) => HudParts.Disc(at, size * 0.48f, c, size * 0.12f);
    static void Ring(Vector2 at, float size, Color c) => HudParts.Ring(at, size * 0.43f, Mathf.Max(size * 0.05f, 1.6f), c);
    static void Text(float x, float y, ReadOnlySpan<char> s, Color c, TextAnchor anchor = TextAnchor.MiddleLeft) => HudParts.Text(x, y, s, 15, c, anchor);

    // Black round the glass of a scope.
    static void Mask(Vector2 mid, float size, float dark = 1f) => HudParts.Glass(mid, H * size * 0.5f, new Color(0f, 0f, 0f, dark));
}
