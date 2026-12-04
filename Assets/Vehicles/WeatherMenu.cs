using UnityEngine;
using UnityEngine.InputSystem;

// Weather and time of day panel. N opens and closes it. Pick with the mouse or the number keys; the game keeps running.
public class WeatherMenu : MonoBehaviour
{
    public static bool IsOpen { get; set; }
    public static WeatherMenu Instance { get; private set; }

    static readonly string[] Names = { "Clear", "Some clouds", "Overcast", "Rain  (snow where it is cold)", "Thunderstorm", "Fog" };
    bool sliding;

    void Awake() => Instance = this;
    void OnEnable() => IsOpen = false;

    static bool Playing => !GameFlow.Covering && VehicleSelect.Instance && !VehicleSelect.Instance.IsOpen && VehicleSelect.Instance.Current;

    void Update()
    {
        var kb = Keyboard.current;
        if (!Playing) { IsOpen = false; return; }
        if (kb == null) return;
        if (kb[Key.N].wasPressedThisFrame) IsOpen = !IsOpen;
        if (!IsOpen) return;
        for (int i = 0; i < Names.Length; i++)
            if (kb[Key.Digit1 + i].wasPressedThisFrame || kb[Key.Numpad1 + i].wasPressedThisFrame) WorldWeather.Instance.Pick((WeatherKind)i);
        if (kb[Key.Digit7].wasPressedThisFrame || kb[Key.Numpad7].wasPressedThisFrame) Auto();
    }

    static void Auto() => WorldWeather.Instance.ChangeByItself(!WorldWeather.Instance.changeByItself);

    public void Draw()
    {
        if (!IsOpen || !Playing) { sliding = false; return; }
        var w = WorldWeather.Instance;
        var box = new Rect(HudParts.W - 400f - (MapView.IsOpen ? MapView.Wide + 20f : 0f), MapView.IsOpen ? 20f : 280f, 380f, 590f);
        HudParts.Panel(box, new Color(0.02f, 0.03f, 0.05f, 0.80f));
        float x = box.x + 18f, y = box.y + 12f;
        HudParts.Text(x, y + 18f, "Weather", 24, HudParts.Ink, TextAnchor.MiddleLeft, true);
        if (HudParts.Button(new Rect(box.xMax - 50f, y, 36, 34), "X", 19)) IsOpen = false;
        y += 48f;
        for (int i = 0; i < Names.Length; i++, y += 50f)
            if (HudParts.Button(new Rect(x, y, 344, 44), Words.Say().Num(i + 1).Add("   ").Add(Names[i]), 19, (int)w.kind == i, TextAnchor.MiddleLeft)) w.Pick((WeatherKind)i);
        y += 6f;
        if (HudParts.Button(new Rect(x, y, 344, 44), Words.Say("7   Changes by itself: ").Add(w.changeByItself ? "on" : "off"), 19, w.changeByItself, TextAnchor.MiddleLeft)) Auto();
        y += 56f;
        HudParts.Text(x, y + 17f, Words.Say("Time of day   ").Clock(WorldWeather.Hour), 24, HudParts.Ink, TextAnchor.MiddleLeft, true);

        // Slide to change the time
        var bar = new Rect(x, y + 40f, 344, 22);
        var mouse = Mouse.current;
        if (HudParts.Clicked(bar)) sliding = true;
        if (mouse == null || !mouse.leftButton.isPressed) sliding = false;
        if (sliding) WorldWeather.Hour = Mathf.Clamp01((HudParts.Pointer.x - bar.x) / bar.width) * 24f;
        float at = bar.x + bar.width * Mathf.Clamp01(WorldWeather.Hour / 24f);
        HudParts.Fill(bar.x, bar.center.y - 2f, bar.width, 4f, HudParts.Faint);
        HudParts.Fill(bar.x, bar.center.y - 2f, at - bar.x, 4f, HudParts.Blue);
        HudParts.Disc(new Vector2(at, bar.center.y), sliding ? 10f : 8f, HudParts.Ink);
        HudParts.Text(x, y + 72f, "Midnight", 15, HudParts.Dim);
        HudParts.Text(x + 172f, y + 72f, "Noon", 15, HudParts.Dim, TextAnchor.MiddleCenter);
        HudParts.Text(x + 344f, y + 72f, "Midnight", 15, HudParts.Dim, TextAnchor.MiddleRight);
        HudParts.Text(x, y + 108f, "Click, or press 1-7.  N or Esc closes.", 15, HudParts.Dim);
    }
}
