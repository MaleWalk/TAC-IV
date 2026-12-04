using UnityEngine;
using static HudParts;

// The instruments of each kind of vehicle.
public static class VehicleGauges
{
    static readonly Color Green = new Color(0.45f, 1f, 0.55f);

    public static void Draw(Vehicle v, VehicleGun gun)
    {
        bool glass = v is Soldier s && s.Scoped;                  // looking through a scope: keep it empty
        if (!glass && !(v is SimpleAircraft))
        {
            float look = Guns.Instance.cam.transform.eulerAngles.y;
            Compass(look, v.transform.eulerAngles.y, !(v is Soldier));
        }
        Status(v);
        if (Stats.IsOpen) return;                                 // the page lies over the instruments
        float right = W - 20f;                                    // everything on the right side is placed from here
        if (v is SimpleAircraft jet) Jet(jet);
        else if (v is Car car) right = CarDials(car, right);
        else if (v is Ship ship) right = ShipDials(ship, right);
        if (v is Soldier me) OnFoot(me, right);
        else if (gun) Arms(v, gun, right);
    }

    // ---- Every vehicle ----

    // Bottom left: name and health.
    static void Status(Vehicle v)
    {
        const float x = 20f, w = 270f, h = 72f, y = H - 20f - h;
        Panel(x, y, w, h);
        float f = v.invincible ? 1f : Mathf.Clamp01(v.Health / v.maxHealth);
        Text(x + 14f, y + 19f, v.title, 17, Ink, TextAnchor.MiddleLeft, true);
        Text(x + w - 14f, y + 19f, v.invincible ? Words.Say("Safe") : Words.Say().Num(Mathf.CeilToInt(f * 100f)).Add('%'), 17, v.invincible ? Blue : HudParts.Health(f), TextAnchor.MiddleRight, true);
        Bar(x + 14f, y + 37f, w - 28f, 9f, f, v.invincible ? Blue : HudParts.Health(f));
        for (int i = 1; i < 4; i++) Fill(x + 14f + (w - 28f) * i / 4f - 1f, y + 37f, 2f, 9f, new Color(0, 0, 0, 0.55f));
        Text(x + 14f, y + 59f, v is Soldier me ? me.Crouched ? "Crouching" : me.Sprinting ? "Running" : "Standing" : v.invincible ? "Cannot be damaged" : f > 0.6f ? "Good" : f > 0.3f ? "Damaged" : "Nearly destroyed", 13, Dim);
        if (v is Soldier) Text(x + w - 14f, y + 59f, Words.Say().Num(new Vector2(v.Velocity.x, v.Velocity.z).magnitude * 3.6f).Add(" km/h"), 13, Dim, TextAnchor.MiddleRight);
    }

    // One weapon: name, rounds, and a bar that fills while loading.
    static void Rounds(float x, float y, float w, Trigger t, bool chosen, string key)
    {
        Color c = t.Reloading ? Warn : t.Rounds * 5 <= t.weapon.magazine && t.weapon.magazine > 1 ? Bad : Ink;
        if (!chosen) c.a = 0.55f;
        Panel(new Rect(x, y, w, 64f), new Color(Back.r, Back.g, Back.b, chosen ? Back.a : 0.35f));
        if (chosen) Fill(x, y + 8f, 3f, 48f, Good);
        Text(x + 14f, y + 18f, Words.Say(key).Add(t.weapon.name), 15, new Color(Dim.r, Dim.g, Dim.b, chosen ? 1f : 0.6f), TextAnchor.MiddleLeft, chosen);
        if (t.Reloading) Text(x + 14f, y + 42f, Words.Say("Loading  ").Num(t.Progress * 100f).Add('%'), 15, Warn);
        else if (t.weapon.magazine == 1) Text(x + 14f, y + 42f, "Ready", 15, Good);
        Text(x + w - 62f, y + 32f, Words.Say().Num(t.Rounds), 32, c, TextAnchor.MiddleRight, true);
        Text(x + w - 56f, y + 34f, Words.Say("/ ").Num(t.weapon.magazine), 15, Dim);
        Bar(x + 14f, y + 55f, w - 28f, 4f, t.Reloading ? t.Progress : t.Rounds / (float)t.weapon.magazine, c);
    }

    static void Arms(Vehicle v, VehicleGun gun, float right)
    {
        const float w = 320f;
        float x = right - w, y = H - 20f - 64f;
        if (gun.HasTwo)
        {
            Rounds(x, y, w, gun.Coax, gun.Trigger == gun.Coax, "2   ");
            Rounds(x, y - 70f, w, gun.Cannon, gun.Trigger == gun.Cannon, "1   ");
            y -= 70f;
        }
        else
        {
            Rounds(x, y, w, gun.Trigger, true, "");
            if (gun.Second != null) { y -= 70f; Rounds(x, y, w, gun.Second, false, "Rear:  "); }
        }
        if (v is SimpleAircraft jet && jet.Bombs) { y -= 70f; Bombs(x, y, w, jet.Bombs); }
        if (gun.turret) TopView(v, gun, new Vector2(x - 58f, H - 20f - 60f));
    }

    // The hull from above, and where the gun points.
    static void TopView(Vehicle v, VehicleGun gun, Vector2 c)
    {
        Disc(c, 50f, Back);
        float look = Guns.Instance.cam.transform.eulerAngles.y;
        Vector3 f = gun.turret.Forward;
        float body = v.transform.eulerAngles.y - look, barrel = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg - look;
        float lengthHalf = v is Ship ? 34f : 24f, half = v is Ship ? 9f : 14f;
        Vector2 a = Around(c, lengthHalf, body), side = Around(Vector2.zero, half, body + 90f), back = Around(c, lengthHalf, body + 180f), nose = v is Ship ? Around(c, lengthHalf * 0.45f, body) : a;
        Color hull = new Color(0.75f, 0.8f, 0.85f, 0.9f);
        Line(nose + side, back + side, 1.5f, hull); Line(nose - side, back - side, 1.5f, hull); Line(back + side, back - side, 1.5f, hull);
        if (v is Ship) { Line(nose + side, a, 1.5f, hull); Line(nose - side, a, 1.5f, hull); }
        else Line(a + side, a - side, 3f, hull);
        Color g = !gun.turret.CanReach ? Bad : gun.turret.OnTarget ? Good : Warn;
        Line(c, Around(c, 44f, barrel), 2.5f, g);
        Disc(c, 7f, g);
    }

    static void Bombs(float x, float y, float w, BombRack b)
    {
        Panel(x, y, w, 64f);
        Text(x + 14f, y + 18f, "Mk 82 bombs", 15, Dim, TextAnchor.MiddleLeft, true);
        Text(x + w - 14f, y + 18f, b.Left > 0 ? Words.Say("Space") : Words.Say("Loading  ").Num(b.Rearm * 100f).Add('%'), 13, b.Left > 0 ? Dim : Warn, TextAnchor.MiddleRight);
        for (int i = 0; i < BombRack.Most; i++)
        {
            float cx = x + 30f + i * (w - 60f) / (BombRack.Most - 1);
            bool full = i < b.Left;
            Color c = full ? new Color(0.62f, 0.72f, 0.42f) : new Color(1f, 1f, 1f, 0.13f);
            Line(new Vector2(cx, y + 34f), new Vector2(cx, y + 52f), 5f, c);
            Line(new Vector2(cx - 6f, y + 55f), new Vector2(cx + 6f, y + 55f), 1.6f, c);
            if (full) Line(new Vector2(cx - 4.5f, y + 37f), new Vector2(cx + 4.5f, y + 37f), 1.2f, Warn);
        }
        if (b.Left == 0) Bar(x + 14f, y + 59f, w - 28f, 3f, b.Rearm, Warn);
    }

    // ---- Jet ----

    static void Jet(SimpleAircraft j)
    {
        Color c = j.Notice != null ? Bad : Green;
        var cam = Guns.Instance.cam;
        Ladder(j, cam);
        float mid = H * 0.5f, off = Mathf.Min(420f, W * 0.5f - 130f);
        Tape(W / 2f - off - 92f, mid, 300f, j.Ias * Vehicle.MsToKnots, 20f, 42f, false, "SPEED  kt", Green, 0f);
        Tape(W / 2f + off, mid, 300f, (j.transform.position.y - j.SeaHeight) * Vehicle.MetresToFeet, 200f, 42f, true, "HEIGHT  ft", c);
        Compass(j.transform.eulerAngles.y, 0f, false);

        // Left: Mach, G, engine
        float x = W / 2f - off - 92f, y = mid + 165f;
        Panel(new Rect(x - 26f, y, 118f, 78f), new Color(Back.r, Back.g, Back.b, 0.38f));
        Pair(x - 16f, y + 15f, 98f, "Mach", Words.Say().Num(j.Mach, 2), Green);
        Pair(x - 16f, y + 38f, 98f, "G", Words.Say().Num(j.GForce, 1), j.GForce > j.maxG * 0.85f ? Warn : Green);
        Pair(x - 16f, y + 61f, 98f, "Engine", Words.Say().Num(j.Throttle * 100f).Add('%'), Green);
        Fill(x - 26f, mid - 150f, 12f, 300f, Faint);                       // throttle
        Fill(x - 26f, mid + 150f - 300f * j.Throttle, 12f, 300f * j.Throttle, j.Throttle > 0.97f ? Warn : Green);

        // Right: height above the ground, climb
        x = W / 2f + off;
        Panel(new Rect(x, y, 130f, 78f), new Color(Back.r, Back.g, Back.b, 0.38f));
        bool low = j.HeightAboveGround < 150f;
        Pair(x + 10f, y + 15f, 110f, "Ground", Words.Say().Num(j.HeightAboveGround * Vehicle.MetresToFeet).Add(" ft"), low ? Warn : Green);
        Pair(x + 10f, y + 38f, 110f, "Climb", Words.Say().Num(j.Velocity.y * Vehicle.MetresToFeet * 60f, 0, 1, true), Green);
        Pair(x + 10f, y + 61f, 110f, "True", Words.Say().Num(j.Speed * Vehicle.MsToKnots).Add(" kt"), Green);
        float up = Mathf.Clamp(j.Velocity.y / 100f, -1f, 1f) * 150f;        // climb bar
        Fill(x + 98f, mid - 150f, 8f, 300f, Faint);
        Fill(x + 98f, up > 0f ? mid - up : mid, 8f, Mathf.Abs(up), Green);
        Fill(x + 96f, mid - 1f, 12f, 2f, Green);
        if (j.Ias < 75f && Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.3f && j.Notice == null) Text(W / 2f, 250f, "TOO SLOW", 30, Warn, TextAnchor.MiddleCenter, true);
    }

    static void Pair(float x, float y, float w, string a, System.ReadOnlySpan<char> b, Color c)
    {
        Text(x + w, y, b, 16, c, TextAnchor.MiddleRight, true);
        Text(x, y, a, 14, new Color(c.r, c.g, c.b, 0.75f));
    }

    // Lines that stay level with the real horizon, and a mark for where the jet is really going.
    static void Ladder(SimpleAircraft j, Camera cam)
    {
        Vector3 nose = j.transform.forward;
        float yaw = Mathf.Atan2(nose.x, nose.z) * Mathf.Rad2Deg, pitch = Mathf.Asin(Mathf.Clamp(nose.y, -1f, 1f)) * Mathf.Rad2Deg;
        if (Mathf.Abs(pitch) > 82f) return;
        Vector2 centre = Screen(cam, nose, out bool seen);
        if (!seen) return;
        for (int p = -80; p <= 80; p += 10)
        {
            if (Mathf.Abs(p - pitch) > 24f) continue;
            float narrow = Mathf.Cos(p * Mathf.Deg2Rad), wide = (p == 0 ? 13f : 6.5f) / narrow, gap = 2.6f / narrow;
            Vector2 a = Screen(cam, Way(yaw - wide, p), out bool s0), b = Screen(cam, Way(yaw - gap, p), out bool s1), c = Screen(cam, Way(yaw + gap, p), out bool s2), d = Screen(cam, Way(yaw + wide, p), out bool s3);
            if (!(s0 && s1 && s2 && s3)) continue;
            float fade = Mathf.Clamp01((330f - ((b + c) * 0.5f - centre).magnitude) / 90f) * (p == 0 ? 0.85f : 0.6f);
            if (fade <= 0.02f) continue;
            Color k = new Color(Green.r, Green.g, Green.b, fade);
            if (p >= 0) { Line(a, b, 1.3f, k); Line(c, d, 1.3f, k); }
            else Dashes(a, b, c, d, k);
            if (p == 0) continue;
            Vector2 down = ((c - b).normalized); down = new Vector2(-down.y, down.x) * (p > 0 ? 8f : -8f);
            Line(a, a + down, 1.3f, k); Line(d, d + down, 1.3f, k);
            Text(a.x - 12f, a.y, Words.Say().Num(Mathf.Abs(p)), 13, k, TextAnchor.MiddleRight);
            Text(d.x + 12f, d.y, Words.Say().Num(Mathf.Abs(p)), 13, k);
        }
        if (j.Speed < 20f) return;
        Vector2 way = Screen(cam, j.Velocity.normalized, out seen);
        if (!seen) return;
        Arc(way, 9f, 0f, 360f, 1.5f, Green);
        Vector2 side = (Screen(cam, (j.Velocity.normalized + j.transform.right * 0.05f).normalized, out _) - way).normalized, over = new Vector2(side.y, -side.x);
        Line(way + side * 9f, way + side * 24f, 1.5f, Green); Line(way - side * 9f, way - side * 24f, 1.5f, Green); Line(way + over * 9f, way + over * 18f, 1.5f, Green);
    }

    static void Dashes(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color k)
    {
        for (int i = 0; i < 3; i++)
        {
            float f0 = i / 3f, f1 = (i + 0.6f) / 3f;
            Line(Vector2.Lerp(b, a, f0), Vector2.Lerp(b, a, f1), 1.3f, k);
            Line(Vector2.Lerp(c, d, f0), Vector2.Lerp(c, d, f1), 1.3f, k);
        }
    }

    static Vector3 Way(float yaw, float pitch) => Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;

    static Vector2 Screen(Camera cam, Vector3 direction, out bool seen)
    {
        Vector3 p = cam.WorldToScreenPoint(cam.transform.position + direction * 5000f);
        seen = p.z > 1f;
        return new Vector2(p.x, UnityEngine.Screen.height - p.y) / Scale;
    }

    // ---- Cars and tank ----

    static float CarDials(Car car, float right)
    {
        const float r = 78f;
        float kmh = Mathf.Abs(car.ForwardSpeed) * 3.6f, most = Mathf.Ceil(car.topSpeedKmh / 20f) * 20f, step = most > 260f ? 60f : most > 130f ? 40f : 20f;
        most = Mathf.Ceil(most / step) * step;
        var c = new Vector2(right - r - 12f, H - 20f - r - 12f);
        Dial(c, r, kmh, most, step, most + 1f, 1f, "km/h", Words.Say().Num(kmh), Ink);
        Lamp(c.x, c.y - 38f, "BRAKE", car.Handbrake, Bad);
        Lamp(c.x, c.y - 23f, "REVERSE", car.ForwardSpeed < -0.5f, Warn);
        right = c.x - r - 24f;
        if (car.parts)
        {
            var g = car.gearbox;
            c = new Vector2(right - r, c.y);
            float top = Mathf.Ceil(g.redRpm / 1000f + 0.4f) * 1000f;
            bool shift = g.Rpm > g.redRpm * 0.92f && !g.automatic;
            Dial(c, r, g.Rpm, top, 1000f, g.redRpm, 1000f, "x1000 rpm", g.GearName, shift && Mathf.Repeat(Time.unscaledTime, 0.2f) < 0.1f ? Bad : Ink);
            Text(c.x, c.y - 24f, g.automatic ? "AUTO" : "MANUAL", 12, g.automatic ? Blue : Dim, TextAnchor.MiddleCenter, true);
            right = c.x - r - 24f;
        }
        // Slope of the ground, and wheels in the air
        Vector3 f = car.transform.forward, s = car.transform.right;
        float x = right - 104f, y = H - 20f - 72f;
        Panel(x, y, 104f, 72f);
        Pair(x + 10f, y + 16f, 84f, "Slope", Words.Say().Num(Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg, 0, 1, true).Add('°'), Ink);
        Pair(x + 10f, y + 36f, 84f, "Lean", Words.Say().Num(Mathf.Asin(Mathf.Clamp(-s.y, -1f, 1f)) * Mathf.Rad2Deg, 0, 1, true).Add('°'), Ink);
        for (int i = 0; i < 4; i++) Fill(x + 12f + i * 21f, y + 54f, 16f, 7f, i < car.WheelsOnGround ? Good : Faint);
        return x - 12f;
    }

    static void Lamp(float x, float y, string s, bool on, Color c) => Text(x, y, s, 11, on ? c : new Color(1f, 1f, 1f, 0.18f), TextAnchor.MiddleCenter, true, on);

    // ---- Ships ----

    static float ShipDials(Ship s, float right)
    {
        const float r = 78f;
        float kt = Mathf.Abs(s.SpeedNow) * Vehicle.MsToKnots, most = Mathf.Ceil(s.topSpeedKnots * 1.1f / 10f) * 10f;
        var c = new Vector2(right - r - 12f, H - 20f - r - 12f);
        Dial(c, r, kt, most, most > 50f ? 20f : 10f, most + 1f, 1f, "knots", Words.Say().Num(kt, 1), Ink);
        right = c.x - r - 24f;

        // Engine lever and rudder
        const float w = 190f, h = 150f;
        float x = right - w, y = H - 20f - h;
        Panel(x, y, w, h);
        Text(x + 34f, y + 16f, "Engine", 13, Dim, TextAnchor.MiddleCenter);
        float top = y + 30f, len = 88f, zero = top + len * (1f / 1.3f);
        Fill(x + 28f, top, 12f, len, Faint);
        float t = s.Throttle;
        if (t >= 0f) Fill(x + 28f, zero - t * len / 1.3f, 12f, t * len / 1.3f, Good); else Fill(x + 28f, zero, 12f, -t * len / 1.3f, Warn);
        Fill(x + 22f, zero - 1f, 24f, 2f, Ink);
        Fill(x + 20f, zero - t * len / 1.3f - 2.5f, 28f, 5f, Ink);
        Text(x + 34f, y + h - 17f, t < -0.01f ? Words.Say("Back ").Num(-t * 100f).Add('%') : Words.Say().Num(t * 100f).Add('%'), 14, t < -0.01f ? Warn : Ink, TextAnchor.MiddleCenter, true);
        var q = new Vector2(x + 127f, y + 40f);
        Text(q.x, y + 16f, "Rudder", 13, Dim, TextAnchor.MiddleCenter);
        Arc(q, 46f, 145f, 215f, 2f, Faint);
        for (int d = -35; d <= 35; d += 35) Line(Around(q, 42f, 180f - d), Around(q, 50f, 180f - d), 1.2f, Dim);
        float a = 180f - s.Rudder * 35f;
        Line(q, Around(q, 46f, a), 3f, Mathf.Abs(s.Rudder) > 0.02f ? Warn : Ink);
        Text(q.x, y + h - 39f, Mathf.Abs(s.Rudder) < 0.02f ? Words.Say("Middle") : Words.Say().Num(Mathf.Abs(s.Rudder) * 35f).Add(s.Rudder > 0f ? "° right" : "° left"), 14, Ink, TextAnchor.MiddleCenter, true);
        Text(q.x, y + h - 17f, Words.Say("Turn ").Num(s.TurnRate * Mathf.Rad2Deg * 60f, 0, 1, true).Add("°/min"), 12, Dim, TextAnchor.MiddleCenter);
        right = x - 10f;

        // Water under the ship
        float under = s.WaterDepth - s.draught;
        x = right - 108f; y = H - 20f - 150f;
        Panel(x, y, 108f, 150f);
        Text(x + 54f, y + 16f, "Water below", 13, Dim, TextAnchor.MiddleCenter);
        Color k = under < s.draught * 0.5f ? Bad : under < s.draught * 1.5f ? Warn : Good;
        Text(x + 54f, y + 48f, under > 999f ? Words.Say("999+ m") : Words.Say().Num(Mathf.Max(0f, under), 1, 1, false, true).Add(" m"), 22, k, TextAnchor.MiddleCenter, true);
        float deep = Mathf.Clamp01(under / (s.draught * 5f + 5f)) * 44f;
        Line(new Vector2(x + 30f, y + 78f), new Vector2(x + 78f, y + 78f), 4f, Ink);                   // hull
        Line(new Vector2(x + 14f, y + 73f), new Vector2(x + 94f, y + 73f), 1f, Blue);
        Line(new Vector2(x + 14f, y + 86f + deep), new Vector2(x + 94f, y + 86f + deep), 2.5f, k);     // bottom
        if (s.Aground) Text(x + 54f, y + 138f, "AGROUND", 13, Bad, TextAnchor.MiddleCenter, true);
        else Text(x + 54f, y + 138f, Words.Say("Depth ").Num(s.WaterDepth).Add(" m"), 12, Dim, TextAnchor.MiddleCenter);
        return x - 10f;
    }

    // ---- On foot ----

    static void OnFoot(Soldier me, float right)
    {
        const float w = 300f;
        float x = right - w, y = H - 20f - 64f;
        Rounds(x, y, w, me.Trigger, true, "");
        float each = (w - 18f) / 4f;
        for (int i = 0; i < 4; i++)
        {
            Trigger t = me.Slot(i);
            bool on = i == me.WeaponIndex;
            float sx = x + i * (each + 6f), sy = y - 50f;
            Panel(new Rect(sx, sy, each, 44f), new Color(Back.r, Back.g, Back.b, on ? 0.75f : 0.4f));
            if (on) Fill(sx + 8f, sy + 41f, each - 16f, 3f, Good);
            Text(sx + 8f, sy + 13f, Words.Say().Num(i + 1), 12, on ? Good : Dim, TextAnchor.MiddleLeft, true);
            Text(sx + each - 8f, sy + 13f, Words.Say().Num(t.Rounds), 12, t.Rounds == 0 ? Bad : Dim, TextAnchor.MiddleRight);
            Text(sx + each / 2f, sy + 30f, Short[i], 13, on ? Ink : Dim, TextAnchor.MiddleCenter, on);
        }
    }
    static readonly string[] Short = { "Rifle", "MG", "Sniper", "Rocket" };
}
