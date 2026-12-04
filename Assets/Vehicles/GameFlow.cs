using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Main menu and loading screen. The world starts switched off and is built step by step after "Play".
[DefaultExecutionOrder(-900)]
public class GameFlow : MonoBehaviour
{
    public enum State { Menu, Loading, Playing }
    enum Page { Main, Controls, Settings }

    public Camera cam;
    public CDLODTerrain terrain;
    public GameObject[] world;                   // switched on when loading is done, terrain first
    public Texture2D[] pictures;

    // Where to start on the Taiwan map
    public static readonly (string name, float x, float z)[] Cities =
    {
        ("Taipei", 319060f, 418695f),
        ("Taoyuan", 292529f, 414257f),
        ("Hsinchu", 258970f, 393501f),
        ("Taichung", 226356f, 322242f),
        ("Chiayi", 206218f, 246687f),
        ("Tainan", 180640f, 192762f),
        ("Kaohsiung", 190211f, 150588f),
        ("Kenting", 241279f, 76736f),
        ("Hualien", 323862f, 301753f),
        ("Taitung", 277199f, 166416f),
        ("Yilan", 338302f, 388216f),
        ("Sun Moon Lake", 252978f, 289219f),
        ("Hehuan Mountain", 289788f, 319366f),
        ("Penghu", 117181f, 256933f)
    };
    static int map = -1, city;                   // map: 0 = made-up world, 1 = Taiwan. Kept when the scene is loaded again.
    static bool playNow;
    public static int Map
    {
        get { if (map < 0) map = PlayerPrefs.GetInt("Map", 1); return TaiwanMap.Exists ? map : 0; }
        set { map = value; PlayerPrefs.SetInt("Map", value); }
    }
    public static int City { get => city; set => city = (value % Cities.Length + Cities.Length) % Cities.Length; }

    public static GameFlow Instance { get; private set; }
    public static bool Covering => Instance && Instance.Now != State.Playing;
    public State Now { get; private set; } = State.Menu;
    public bool WorldReady { get; private set; }
    public float SlowestStep { get; private set; }          // seconds, for tests
    public string SlowestText { get; private set; } = "";

    static readonly string[] Tips =
    {
        "Press M for a bigger map. It follows you while you drive.",
        "Press N any time to change the weather.",
        "Press Tab to see your statistics and the controls.",
        "Turret guns follow your mouse. The circle shows where the gun points now. Green means ready.",
        "Hold the right mouse button to zoom in with turret guns.",
        "Big ship guns need time to turn. Aim early.",
        "Blue dots are friends. Don't shoot them.",
        "Rifle bullets can't hurt the tank, but enemy rockets can.",
        "The tank's cannon takes 5 seconds to reload. Press 2 for the machine gun.",
        "Crouch with Ctrl to shoot straighter.",
        "Jets stall when they fly too slowly. Push the nose down to get speed back.",
        "Press C to switch between outside and driver view.",
        "The frigate's rear gun joins in when a target is close, and behind or beside the ship."
    };

    WorldLoader loader;
    Page page;
    int picked, tip, picture;
    float pictureSince, bar;
    readonly List<(string text, Action act)> items = new List<(string, Action)>();
    GUIStyle title, sub, heading, item, itemOn, text, small, right, line;
    Texture2D shade;
    int oldMask;

    void Awake()
    {
        Instance = this;
        useGUILayout = false;                    // no automatic layout: less work each frame
        GameSettings.Load();
        oldMask = cam.cullingMask;
        cam.cullingMask = 0;                     // nothing to see yet
        tip = UnityEngine.Random.Range(0, Tips.Length);
        picture = UnityEngine.Random.Range(0, Mathf.Max(1, pictures.Length));
        pictureSince = -2f;
        ShowMenu();
        if (playNow) { playNow = false; Play(); }
    }

    void OnDestroy()
    {
        loader?.Dispose();
        if (shade) Destroy(shade);
        Time.timeScale = 1f;
    }

    public void ShowMenu()
    {
        Now = State.Menu;
        page = Page.Main;
        picked = 0;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Play()
    {
        if (Now == State.Loading) return;
        if (WorldReady && loadedMap != Map)
        {
            // The other map: start again from the beginning
            playNow = true;
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
            return;
        }
        if (WorldReady) { UseCity(); BackToGame(); return; }
        Now = State.Loading;
        StartCoroutine(LoadWorld());
    }

    int loadedMap;
    void UseCity()
    {
        if (loadedMap == 1) VehicleSelect.Instance.StartAt(Cities[City].x, Cities[City].z);
    }

    void BackToGame()
    {
        Now = State.Playing;
        if (!VehicleSelect.Instance.IsOpen) VehicleSelect.Instance.Open("Choose your vehicle");
    }

    void Timed(Action a)
    {
        float t = Time.realtimeSinceStartup;
        string what = WorldLoader.Text + " " + WorldLoader.Progress;
        a();
        t = Time.realtimeSinceStartup - t;
        if (t > SlowestStep) { SlowestStep = t; SlowestText = what; }
    }

    IEnumerator LoadWorld()
    {
        bar = 0f;
        NewTip();
        WorldLoader.Say(0f, "Starting");
        yield return null;
        yield return null;
        loadedMap = Map;
        terrain.settings.map = Map;
        if (Map == 1) terrain.startPosition = new Vector2(Cities[City].x, Cities[City].z);
        loader = new WorldLoader(terrain.Prepare());
        for (bool more = true; more;)
        {
            Timed(() => more = loader.Step());
            WarmUp.Step(0.010f);
            yield return null;
        }
        loader.Dispose();
        loader = null;

        WorldLoader.Say(0.88f, "Planting trees and grass");
        yield return null;
        yield return null;
        Timed(() => { foreach (var g in world) g.SetActive(true); });
        cam.cullingMask = oldMask;
        var hud = FindAnyObjectByType<VehicleHud>();
        yield return Settle(0.90f, 1f, 30f, () => WarmUp.Step(0.010f) && hud.Ready);
        WorldReady = true;
        BackToGame();
    }

    // Waits until the ground and trees around the camera are there.
    IEnumerator Settle(float from, float to, float longest, Func<bool> also = null)
    {
        yield return null;
        yield return null;
        var trees = FindAnyObjectByType<TreeRenderer>();
        float until = Time.realtimeSinceStartup + longest;
        int most = 1;
        while (Time.realtimeSinceStartup < until && (terrain.Streamer.Busy || trees.Busy || also != null && !also()))
        {
            most = Mathf.Max(most, terrain.Streamer.Waiting);
            WorldLoader.Say(Mathf.Lerp(from, to, 1f - terrain.Streamer.Waiting / (float)most), null);
            yield return null;
        }
        WorldLoader.Say(to, null);
    }

    // Goes to a vehicle behind the loading screen.
    public void Travel(int vehicle)
    {
        if (Now == State.Playing) StartCoroutine(Go(vehicle));
    }

    IEnumerator Go(int vehicle)
    {
        var select = VehicleSelect.Instance;
        Now = State.Loading;
        bar = 0f;
        NewTip();
        WorldLoader.Say(0.1f, "Going to your " + select.vehicles[vehicle].title.ToLower());
        yield return null;
        yield return null;
        select.Choose(vehicle);
        if (!select.IsOpen)
        {
            Time.timeScale = 0f;
            yield return Settle(0.2f, 1f, 20f);
            Time.timeScale = 1f;
        }
        Now = State.Playing;
    }

    void NewTip() { tip = (tip + 1) % Tips.Length; NextPicture(); }
    void NextPicture() { if (pictures.Length > 0) picture = (picture + 1) % pictures.Length; pictureSince = Time.unscaledTime; }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void Update()
    {
        bar = Mathf.Max(bar, Mathf.Lerp(bar, WorldLoader.Progress, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 8f)));
        if (Now != State.Menu) return;
        if (Time.unscaledTime - pictureSince > 14f) NextPicture();

        items.Clear();
        if (page == Page.Main)
        {
            if (WorldReady && loadedMap == Map && VehicleSelect.Instance.CanResume) items.Add(("Continue", () => { Now = State.Playing; VehicleSelect.Instance.Resume(); }));
            items.Add((WorldReady && loadedMap == Map ? "Choose vehicle" : "Play", Play));
            if (TaiwanMap.Exists) items.Add((Map == 1 ? "Map:  Taiwan" : "Map:  Made-up world", () => Map = 1 - Map));
            if (Map == 1) items.Add(("Start in:  " + Cities[City].name, () => { City++; if (WorldReady && loadedMap == 1) UseCity(); }));
            items.Add(("Controls", () => Open(Page.Controls)));
            items.Add(("Settings", () => Open(Page.Settings)));
            items.Add(("Quit", Quit));
        }
        else items.Add(("Back", Back));
        picked = Mathf.Clamp(picked, 0, items.Count - 1);

        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb[Key.DownArrow].wasPressedThisFrame) picked = (picked + 1) % items.Count;
        if (kb[Key.UpArrow].wasPressedThisFrame) picked = (picked + items.Count - 1) % items.Count;
        if (kb[Key.Enter].wasPressedThisFrame || kb[Key.NumpadEnter].wasPressedThisFrame) items[picked].act();
        else if (kb[Key.Escape].wasPressedThisFrame)
        {
            if (page != Page.Main) Back();
            else if (WorldReady) BackToGame();
        }
    }

    public void OpenPage(int i) => Open((Page)i);            // for tests
    void Open(Page p) { page = p; picked = 0; }
    void Back() { GameSettings.Save(); page = Page.Main; picked = 0; }

    // --- Drawing ---

    void Styles()
    {
        if (title != null) return;
        title = new GUIStyle(GUI.skin.label) { fontSize = 68, fontStyle = FontStyle.Bold, wordWrap = false };
        sub = new GUIStyle(GUI.skin.label) { fontSize = 24, wordWrap = false };
        heading = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold };
        item = new GUIStyle(GUI.skin.label) { fontSize = 30, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(26, 0, 0, 0) };
        itemOn = new GUIStyle(item) { fontStyle = FontStyle.Bold };
        text = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true, richText = true };
        small = new GUIStyle(GUI.skin.label) { fontSize = 18 };
        right = new GUIStyle(small) { alignment = TextAnchor.MiddleRight, fontSize = 21 };
        line = new GUIStyle(GUI.skin.label) { fontSize = 21, alignment = TextAnchor.MiddleLeft };
        shade = new Texture2D(512, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int i = 0; i < 512; i++) shade.SetPixel(i, 0, new Color(0.02f, 0.03f, 0.05f, Mathf.Lerp(0.88f, 0f, Mathf.SmoothStep(0f, 1f, i / 511f))));
        shade.Apply();
    }

    static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white; }

    void OnGUI()
    {
        if (Now == State.Playing) return;
        GUI.depth = -100;
        Styles();
        float scale = Screen.height / 900f;
        GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
        float w = Screen.width / scale;
        Background(w);
        if (Now == State.Loading) Loading(w); else Menu(w);
    }

    // A slowly moving picture that fills the screen. In a paused game, the game itself.
    void Background(float w)
    {
        if (Now == State.Menu && WorldReady) { Fill(new Rect(0, 0, w, 900), new Color(0, 0, 0, 0.35f)); return; }
        Fill(new Rect(0, 0, w, 900), new Color(0.06f, 0.09f, 0.13f));
        if (pictures.Length == 0) return;
        float age = Time.unscaledTime - pictureSince;
        if (age < 1.2f && Now == State.Menu) Picture(pictures[(picture + pictures.Length - 1) % pictures.Length], w, 14f, 1f);
        Picture(pictures[picture], w, age, Now == State.Menu ? Mathf.Clamp01(age / 1.2f) : 1f);
    }

    static void Picture(Texture2D t, float w, float age, float alpha)
    {
        if (!t) return;
        float grow = 1.03f + Mathf.Min(age, 30f) * 0.004f, aspect = t.width / (float)t.height;
        float h = Mathf.Max(900f, w / aspect) * grow, pw = h * aspect;
        GUI.color = new Color(1, 1, 1, alpha);
        GUI.DrawTexture(new Rect((w - pw) / 2f, (900f - h) / 2f, pw, h), t);
        GUI.color = Color.white;
    }

    void Loading(float w)
    {
        Fill(new Rect(0, 690, w, 210), new Color(0.02f, 0.03f, 0.05f, 0.78f));
        GUI.Label(new Rect(70, 705, w - 140, 50), "Loading", heading);
        GUI.Label(new Rect(70, 757, w - 300, 30), WorldLoader.Text + new string('.', (int)(Time.unscaledTime * 2.5f) % 4), line);
        GUI.Label(new Rect(w - 270, 757, 200, 30), $"{Mathf.RoundToInt(bar * 100f)}%", right);
        Fill(new Rect(70, 796, w - 140, 10), new Color(1, 1, 1, 0.18f));
        Fill(new Rect(70, 796, (w - 140) * Mathf.Clamp01(bar), 10), new Color(1f, 0.68f, 0.22f));
        GUI.color = new Color(1, 1, 1, 0.85f);
        GUI.Label(new Rect(70, 822, w - 140, 40), "Tip: " + Tips[tip], small);
        GUI.color = Color.white;
    }

    void Menu(float w)
    {
        GUI.DrawTexture(new Rect(0, 0, 900, 900), shade);
        GUI.Label(new Rect(90, 110, 900, 90), "TAC-IV", title);
        GUI.color = new Color(1f, 0.72f, 0.3f);
        GUI.Label(new Rect(94, 195, 600, 40), "Combat simulator", sub);
        GUI.color = Color.white;

        float y = 300f;
        if (page == Page.Controls) y = ControlsPage(y);
        if (page == Page.Settings) y = SettingsPage(y);
        Action click = null;                     // run after drawing, because it can change the list
        bool moved = Mouse.current != null && Mouse.current.delta.ReadValue() != Vector2.zero;
        for (int i = 0; i < items.Count; i++, y += 66f)
        {
            var r = new Rect(90, y, 480, 56);
            if (moved && r.Contains(Event.current.mousePosition)) picked = i;
            bool on = i == picked;
            if (on) { Fill(r, new Color(1f, 0.68f, 0.22f, 0.22f)); Fill(new Rect(90, y, 5, 56), new Color(1f, 0.68f, 0.22f)); }
            if (GUI.Button(r, items[i].text, on ? itemOn : item)) click = items[i].act;
        }
        GUI.color = new Color(1, 1, 1, 0.7f);
        GUI.Label(new Rect(94, 855, 1200, 30), "Mouse, or arrow keys and Enter" + (Map == 1 ? "        Taiwan map: © OpenStreetMap contributors, Copernicus DEM © DLR/Airbus, ESA WorldCover 2021" : ""), small);
        GUI.color = Color.white;
        click?.Invoke();
    }

    float ControlsPage(float y)
    {
        y -= 55f;
        Fill(new Rect(90, y, 900, 450), new Color(0, 0, 0, 0.6f));
        GUI.Label(new Rect(115, y + 10, 860, 530),
            "<b>Jet</b>\nUp/Down: nose    Left/Right: roll    A/D: turn nose    W/S: engine    Left mouse: fire    Space: drop bomb    Hold right mouse: look\n\n" +
            "<b>Cars</b>\nWASD or arrows: drive    Space: handbrake    F: flip upright\n\n" +
            "<b>Tank</b>\nW/S: drive    A/D: turn, also when standing still    1: cannon    2: machine gun    Space: brake\n\n" +
            "<b>Ships</b>\nW/S: engine    A/D: steer    X: stop engines\n\n" +
            "<b>Guns on the truck, tank and ships</b>\nMouse: aim, and the turret follows    Left mouse: fire    Right mouse: zoom in\n\n" +
            "<b>Soldier</b>\nWASD: move    Shift: run    Ctrl: crouch    Space: jump    Left mouse: fire    Right mouse: aim    1-4: weapon    R: reload\n\n" +
            "<b>Everywhere</b>\nC: change view    Tab: statistics    M: map    N: weather    Scroll: camera distance    Esc: menu (or R, except on foot)", text);
        return y + 470f;
    }

    float SettingsPage(float y)
    {
        Fill(new Rect(90, y - 35, 620, 310), new Color(0, 0, 0, 0.6f));
        GameSettings.Volume = Slider(ref y, "Sound", GameSettings.Volume, 0f, 1f, $"{GameSettings.Volume * 100f:0}%");
        GameSettings.MouseSpeed = Slider(ref y, "Mouse speed", GameSettings.MouseSpeed, 0.2f, 3f, $"{GameSettings.MouseSpeed * 100f:0}%");
        GameSettings.Invert = Switch(ref y, "Swap mouse up and down", GameSettings.Invert);
        GameSettings.VSync = Switch(ref y, "Match screen refresh (smoother)", GameSettings.VSync);
        GameSettings.Bounce = Switch(ref y, "Realtime bounced light (global illumination)", GameSettings.Bounce);
        bool full = Screen.fullScreen, now = Switch(ref y, "Full screen (not in the Unity editor)", full);
        if (now != full) Screen.fullScreen = now;
        GameSettings.Apply();
        return y + 25f;
    }

    float Slider(ref float y, string name, float v, float lo, float hi, string value)
    {
        GUI.Label(new Rect(115, y - 18, 220, 36), name, line);
        v = GUI.HorizontalSlider(new Rect(340, y - 4, 270, 20), v, lo, hi);
        GUI.Label(new Rect(625, y - 14, 80, 36), value, small);
        y += 58f;
        return v;
    }

    bool Switch(ref float y, string name, bool on)
    {
        GUI.Label(new Rect(115, y - 18, 460, 36), name, line);
        GUI.backgroundColor = on ? new Color(0.45f, 0.9f, 0.5f) : Color.white;
        if (GUI.Button(new Rect(590, y - 16, 90, 34), on ? "On" : "Off")) on = !on;
        GUI.backgroundColor = Color.white;
        y += 58f;
        return on;
    }
}
