using UnityEngine;
using UnityEngine.InputSystem;

// Weather and time of day panel. N opens and closes it. Pick with the mouse or the number keys; the game keeps running.
public class WeatherMenu : MonoBehaviour
{
    public static bool IsOpen { get; set; }

    static readonly string[] Names = { "Clear", "Some clouds", "Overcast", "Rain  (snow where it is cold)", "Thunderstorm", "Fog" };
    GUIStyle button, title, small;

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

    void OnGUI()
    {
        if (!IsOpen || !Playing) return;
        float scale = Screen.height / 900f;
        GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
        var w = WorldWeather.Instance;
        button ??= new GUIStyle(GUI.skin.button) { fontSize = 19, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(16, 8, 4, 4) };
        title ??= new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
        small ??= new GUIStyle(GUI.skin.label) { fontSize = 15 };

        var box = new Rect(Screen.width / scale - 400f - (MapView.IsOpen ? MapView.Wide + 20f : 0f), MapView.IsOpen ? 20f : 280f, 380f, 590f);
        GUI.color = new Color(0, 0, 0, 0.72f);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = Color.white;
        float x = box.x + 18f, y = box.y + 12f;
        GUI.Label(new Rect(x, y, 300, 36), "Weather", title);
        if (GUI.Button(new Rect(box.xMax - 50f, y, 36, 34), "X", button)) IsOpen = false;
        y += 48f;
        for (int i = 0; i < Names.Length; i++, y += 50f)
        {
            bool now = (int)w.kind == i;
            GUI.backgroundColor = now ? new Color(0.35f, 0.75f, 1f) : Color.white;
            if (GUI.Button(new Rect(x, y, 344, 44), $"{i + 1}   {Names[i]}{(now ? "   ✓" : "")}", button)) w.Pick((WeatherKind)i);
        }
        y += 6f;
        GUI.backgroundColor = w.changeByItself ? new Color(0.45f, 0.9f, 0.5f) : Color.white;
        if (GUI.Button(new Rect(x, y, 344, 44), $"7   Changes by itself: {(w.changeByItself ? "on" : "off")}", button)) Auto();
        GUI.backgroundColor = Color.white;
        y += 56f;
        float hour = WorldWeather.Hour;
        int minutes = Mathf.RoundToInt(hour * 60f) % 1440;
        GUI.Label(new Rect(x, y, 344, 34), $"Time of day   {minutes / 60:00}:{minutes % 60:00}", title);
        WorldWeather.Hour = GUI.HorizontalSlider(new Rect(x, y + 40f, 344, 22), hour, 0f, 24f);
        GUI.Label(new Rect(x, y + 60f, 344, 24), "Midnight", small);
        GUI.Label(new Rect(x + 154f, y + 60f, 60, 24), "Noon", small);
        GUI.Label(new Rect(x + 283f, y + 60f, 70, 24), "Midnight", small);
        y += 42f;
        GUI.Label(new Rect(x, y + 52f, 344, 28), "Click, or press 1-7.  N or Esc closes.", small);
    }
}
