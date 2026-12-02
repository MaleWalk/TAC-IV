using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

public enum WeatherKind { Clear, Cloudy, Overcast, Rain, Storm, Fog }

// Sky, sun, fog, clouds, wind, rain, snow and lightning. Weather changes by itself; press N to choose.
// Rain turns into snow where it is cold.
[DefaultExecutionOrder(60)]                          // after the camera, before the terrain
public class WorldWeather : MonoBehaviour
{
    public static WorldWeather Instance { get; private set; }
    public static float FogDistance { get; private set; } = 6000f;

    [Header("Weather")]
    public WeatherKind kind = WeatherKind.Cloudy;
    public bool changeByItself = true;
    public Vector2 minutesBetweenChanges = new Vector2(4, 8);
    [Tooltip("Seconds to blend from one weather to the next.")]
    public float blendSeconds = 25f;

    [Header("World")]
    [Tooltip("How far you see on the ground in good weather, in metres. Bad weather brings it closer.")]
    [Range(500, 6000)] public float fogDistance = 6000f;
    [Tooltip("How much further you see when you climb. 0 = always the same.")]
    [Range(0, 1000)] public float climbSight = 480f;
    [Tooltip("The furthest you can ever see, in metres.")]
    public float farthestSight = 60000f;
    public float windDirection = 60f;

    [Header("Set up by the scene builder")]
    public Camera cam;
    public Light sun;
    public CloudRenderer clouds;
    public Material rainMaterial, boltMaterial;

    // Time of day, 0 to 24. Kept when the scene is loaded again.
    public static float Hour = 9f;
    public static float Night { get; private set; }      // 0 day .. 1 night

    // Towards the sun, for a place as far north as Taiwan, in February.
    static Vector3 SunAt(float hour, float tilt)
    {
        const float north = 24f * Mathf.Deg2Rad;
        float t = tilt * Mathf.Deg2Rad, h = (hour - 12f) * 15f * Mathf.Deg2Rad;
        return new Vector3(-Mathf.Cos(t) * Mathf.Sin(h),
                           Mathf.Sin(north) * Mathf.Sin(t) + Mathf.Cos(north) * Mathf.Cos(t) * Mathf.Cos(h),
                           Mathf.Cos(north) * Mathf.Sin(t) - Mathf.Sin(north) * Mathf.Cos(t) * Mathf.Cos(h));
    }

    static float Rise(float from, float to, float x) { float u = Mathf.Clamp01((x - from) / (to - from)); return u * u * (3f - 2f * u); }

    struct State
    {
        public float coverage, cloudBase, cloudTop, thick, fog, fogUp, grey, dark, wind, rough, rain, storm;
    }

    // coverage: share of sky. base/top: metres above the sea. grey: dull sky. dark: dimmer light. wind: m/s.
    static State Of(WeatherKind k)
    {
        switch (k)
        {
            case WeatherKind.Clear:    return new State { coverage = 0.12f, cloudBase = 1900, cloudTop = 2900, thick = 0.010f, fog = 6000, fogUp = 0.16f, wind = 4, rough = 0.6f };
            case WeatherKind.Cloudy:   return new State { coverage = 0.45f, cloudBase = 1500, cloudTop = 3000, thick = 0.012f, fog = 6000, fogUp = 0.18f, grey = 0.1f, wind = 7, rough = 0.9f };
            case WeatherKind.Overcast: return new State { coverage = 1.0f, cloudBase = 1200, cloudTop = 2600, thick = 0.014f, fog = 5500, fogUp = 0.5f, grey = 0.75f, dark = 0.15f, wind = 9, rough = 1.1f };
            case WeatherKind.Rain:     return new State { coverage = 1.1f, cloudBase = 900, cloudTop = 2800, thick = 0.016f, fog = 3800, fogUp = 0.9f, grey = 0.95f, dark = 0.34f, wind = 11, rough = 1.3f, rain = 0.6f };
            case WeatherKind.Storm:    return new State { coverage = 1.2f, cloudBase = 750, cloudTop = 3600, thick = 0.020f, fog = 2800, fogUp = 1.2f, grey = 1f, dark = 0.48f, wind = 18, rough = 1.8f, rain = 1f, storm = 1f };
            default:                   return new State { coverage = 0.6f, cloudBase = 1300, cloudTop = 2300, thick = 0.010f, fog = 700, fogUp = 3f, grey = 0.85f, dark = 0.15f, wind = 2, rough = 0.4f };
        }
    }

    State now;
    double3 drift;
    bool quick;                  // blend fast after the player picks
    float nextChange, wet, snowCover, flash, nextBolt, boltUntil, cold, coldCheck, sunSeen = 1f;
    float3 fallen;
    LineRenderer bolt;
    Material skyMaterial;
    readonly float[] around = new float[16];     // ground heights around the camera, for judging how high up we are
    double3 aroundFrom = double.MaxValue;
    int aroundNext;
    float height = -1f;

    // Height above the land around, in metres.
    public float HeightAboveLand => height;

    public Vector3 Wind => Quaternion.Euler(0, windDirection, 0) * Vector3.forward * now.wind;
    public float RainAmount => now.rain;
    public bool Snowing => now.rain > 0.02f && cold > 0.5f;
    // Tyres slip on wet or snowy ground.
    public float Grip => 1f - 0.25f * wet - 0.35f * snowCover;
    public string Title => now.rain > 0.1f && cold > 0.5f ? (kind == WeatherKind.Storm ? "Snowstorm" : "Snow")
        : kind == WeatherKind.Cloudy ? "Some clouds" : kind == WeatherKind.Storm ? "Thunderstorm" : kind.ToString();

    void Awake()
    {
        Instance = this;
        now = Of(kind);
        FogDistance = Mathf.Min(now.fog, fogDistance);
        nextChange = NextTime();
        skyMaterial = RenderSettings.skybox;
        bolt = new GameObject("Lightning").AddComponent<LineRenderer>();
        bolt.sharedMaterial = boltMaterial;
        bolt.shadowCastingMode = ShadowCastingMode.Off;
        bolt.enabled = false;
        bolt.useWorldSpace = true;
    }

    void Start() => Ocean.Instance.windDirection = windDirection;

    float NextTime() => Time.time + UnityEngine.Random.Range(minutesBetweenChanges.x, minutesBetweenChanges.y) * 60f;

    public void SetWeather(WeatherKind k, bool atOnce = false)
    {
        kind = k;
        quick = false;
        nextChange = NextTime();
        if (!atOnce) return;
        now = Of(k);
        wet = cold > 0.5f ? 0 : now.rain; snowCover = cold > 0.5f ? now.rain : 0;
    }

    // Picked by the player: blends in quickly and stays until changed.
    public void Pick(WeatherKind k)
    {
        changeByItself = false;
        SetWeather(k);
        quick = true;
    }

    public void ChangeByItself(bool on)
    {
        changeByItself = on;
        nextChange = NextTime();
    }

    void Update()
    {
        if (changeByItself && Time.time > nextChange) SetWeather((WeatherKind)UnityEngine.Random.Range(0, 6));
    }

    void Blend(float dt)
    {
        State to = Of(kind);
        float f = 1f - Mathf.Exp(-dt * 3f / Mathf.Max(quick ? 5f : blendSeconds, 0.1f));
        now.coverage = Mathf.Lerp(now.coverage, to.coverage, f); now.cloudBase = Mathf.Lerp(now.cloudBase, to.cloudBase, f);
        now.cloudTop = Mathf.Lerp(now.cloudTop, to.cloudTop, f); now.thick = Mathf.Lerp(now.thick, to.thick, f);
        now.fog = Mathf.Lerp(now.fog, to.fog, f); now.fogUp = Mathf.Lerp(now.fogUp, to.fogUp, f);
        now.grey = Mathf.Lerp(now.grey, to.grey, f); now.dark = Mathf.Lerp(now.dark, to.dark, f);
        now.wind = Mathf.Lerp(now.wind, to.wind, f); now.rough = Mathf.Lerp(now.rough, to.rough, f);
        now.rain = Mathf.Lerp(now.rain, to.rain, f); now.storm = Mathf.Lerp(now.storm, to.storm, f);
        wet = Mathf.MoveTowards(wet, cold > 0.5f ? 0f : now.rain, dt / 30f);
        snowCover = Mathf.MoveTowards(snowCover, cold > 0.5f ? now.rain : 0f, dt / 60f);
    }

    void LateUpdate()
    {
        var terrain = CDLODTerrain.Instance;
        var origin = FloatingOrigin.Instance;
        float dt = Time.deltaTime, sea = terrain.settings.seaLevel;
        Vector3 c = cam.transform.position;
        Blend(dt);

        double3 map = origin.ToMap(c);
        if (Time.unscaledTime > coldCheck)
        {
            coldCheck = Time.unscaledTime + 1f;
            float t = TerrainGen.Temperature(TerrainGen.Climate(map.x, map.z, terrain.settings).x, c.y, sea);
            float want = Mathf.Clamp01((0.24f - t) / 0.06f);
            cold = coldCheck < 2f ? want : Mathf.MoveTowards(cold, want, 0.15f);
        }

        // Bad weather lies low: it clears up when you climb above the clouds.
        float above = Mathf.Clamp01((c.y - sea - now.cloudBase * 0.6f) / Mathf.Max(now.cloudTop - now.cloudBase * 0.6f, 100f));
        above = Mathf.SmoothStep(0, 1, above);
        MeasureHeight(c, map, terrain, dt);
        float extra = Mathf.Min(climbSight * Mathf.Sqrt(Mathf.Max(0f, height - 20f)), farthestSight - 6000f);
        float share = now.fog / 6000f;
        FogDistance = Mathf.Min(Mathf.Lerp(Mathf.Min(now.fog, fogDistance) + extra * share * share, fogDistance + extra, above), farthestSight);
        float grey = now.grey * (1f - above), dark = now.dark * (1f - above), up = Mathf.Lerp(now.fogUp, 0.16f, above);

        Lightning(dt, c, terrain);

        // The sun, and at night a full moon on the other side of the sky. There is only one light, so they take turns while both are off.
        Vector3 trueSun = SunAt(Hour, -11f), moon = SunAt(Hour + 12f, 11f);
        float high = Mathf.Asin(trueSun.y) * Mathf.Rad2Deg, moonHigh = Mathf.Asin(moon.y) * Mathf.Rad2Deg;
        bool moonlit = high < -3f;
        Vector3 disc = moonlit ? moon : trueSun, s = disc;
        s.y = Mathf.Max(s.y, 0.035f);                    // a light below the ground makes no sense
        s = s.normalized;
        sun.transform.rotation = Quaternion.LookRotation(-s);
        float day = Rise(-11f, 9f, high), sunUp = Rise(-2f, 9f, high), low = 1f - Rise(2f, 24f, high), moonUp = Rise(-6f, -13f, high) * Rise(0f, 8f, moonHigh);
        float dusk = Rise(-9f, 0f, high) * (1f - Rise(3f, 17f, high));
        Night = 1f - Rise(-7f, 3f, high);
        float light = 1f - dark;
        Color sunColor = moonlit ? new Color(0.30f, 0.37f, 0.52f) * moonUp : Color.Lerp(new Color(3.0f, 2.75f, 2.45f), new Color(2.9f, 1.30f, 0.45f), low) * sunUp;
        sunColor *= 1f - 0.55f * now.dark * (1f - above);
        Color horizon = Color.Lerp(new Color(0.60f, 0.74f, 0.90f), new Color(0.50f, 0.54f, 0.58f), grey) * light;
        Color top = Color.Lerp(new Color(0.09f, 0.23f, 0.56f), new Color(0.34f, 0.37f, 0.41f), grey) * light;
        Color glow = new Color(1.0f, 0.80f, 0.52f) * (0.75f * (1f - grey) * light);
        Color ambTop = Color.Lerp(new Color(0.42f, 0.56f, 0.80f), new Color(0.50f, 0.54f, 0.58f), grey) * Mathf.Lerp(1f, light, 0.8f);
        Color ambBottom = Color.Lerp(new Color(0.20f, 0.19f, 0.15f), new Color(0.17f, 0.17f, 0.16f), grey) * Mathf.Lerp(1f, light, 0.8f);

        // Evening colours, then night
        horizon = Color.Lerp(new Color(0.020f, 0.028f, 0.048f) * light, horizon * Mathf.Lerp(0.25f, 1f, Rise(-6f, 14f, high)), day);
        horizon += new Color(0.62f, 0.26f, 0.08f) * (dusk * 0.45f * (1f - grey * 0.9f));
        top = Color.Lerp(new Color(0.004f, 0.007f, 0.018f) * light, top * Mathf.Lerp(0.3f, 1f, Rise(-6f, 14f, high)), day);
        glow = Color.Lerp(glow, new Color(1.5f, 0.50f, 0.14f) * ((1f - grey) * light), low) * Rise(-12f, 2f, high);
        ambTop = Color.Lerp(new Color(0.095f, 0.120f, 0.185f), ambTop * Mathf.Lerp(0.35f, 1f, Rise(-4f, 18f, high)), day);
        ambBottom = Color.Lerp(new Color(0.045f, 0.050f, 0.062f), ambBottom * Mathf.Lerp(0.3f, 1f, Rise(-4f, 18f, high)), day);

        drift += (double3)(float3)(Wind * 1.5f * dt);
        clouds.Apply(drift);
        float coverNow = Cover(clouds.MapValue(CloudAbove(c, s, sea), drift));
        Shader.SetGlobalVector("_SunDirection", s);
        Shader.SetGlobalVector("_SunColor", sunColor);
        Shader.SetGlobalVector("_TrueSun", new Vector4(trueSun.x, trueSun.y, trueSun.z, Night));
        Shader.SetGlobalVector("_Disc", new Vector4(disc.x, disc.y, disc.z, moonlit ? 1f : 0f));
        Shader.SetGlobalVector("_Stars", new Vector4(Night * (1f - grey), Hour / 24f * Mathf.PI * 2f, 0, 0));
        Shader.SetGlobalVector("_SkyTop", top);
        Shader.SetGlobalVector("_SkyHorizon", horizon);
        Shader.SetGlobalVector("_SkyGlow", glow);
        Shader.SetGlobalVector("_AmbientTop", ambTop);
        Shader.SetGlobalVector("_AmbientBottom", ambBottom);
        Shader.SetGlobalVector("_FogParams", new Vector4(FogDistance, up, 0, 0));
        Shader.SetGlobalVector("_CloudLayer", new Vector4(sea + now.cloudBase, sea + now.cloudTop, now.coverage, now.thick));
        Shader.SetGlobalVector("_Wetness", new Vector4(wet, snowCover, flash, 0));
        if (skyMaterial) skyMaterial.SetVector("_SunDisc", (moonlit ? new Color(0.9f, 0.92f, 1f) * moonUp : sunColor * 25f) * (1f - grey));

        // Vehicles use Unity's own light, ambient and fog, so keep those in step. Shade them behind hills and under clouds.
        float shaded = Mathf.Lerp(1f, 0.3f, Mathf.SmoothStep(0, 1, (coverNow - 0.1f) / 0.7f) * (c.y < sea + now.cloudTop ? 1f : 0f));
        sunSeen = Mathf.Lerp(sunSeen, HillHides(c, s, terrain) ? 0.04f : 1f, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 4f));
        float strongest = Mathf.Max(sunColor.maxColorComponent, 1e-4f);
        // Never quite off: without any light Unity switches to other shader versions, which flashes
        sun.color = strongest > 0.001f ? sunColor / strongest : Color.white;
        sun.intensity = Mathf.Max(strongest * shaded * sunSeen, 0.003f);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = (ambTop * (1f + flash * 2f)).gamma;
        RenderSettings.ambientEquatorColor = ((ambTop + ambBottom) * 0.5f).gamma;
        RenderSettings.ambientGroundColor = ambBottom.gamma;
        RenderSettings.reflectionIntensity = 0.5f * light * Mathf.Lerp(0.04f, 1f, Rise(-8f, 12f, high));
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = FogDistance * 0.15f;
        RenderSettings.fogEndDistance = FogDistance;
        RenderSettings.fogColor = horizon.gamma;

        Ocean.Instance.roughness = now.rough;
        Rain(dt, c, sea);
    }

    // Compares the camera with the land up to 6 km around it, so a mountain top counts as high and a plateau does not.
    void MeasureHeight(Vector3 c, double3 map, CDLODTerrain terrain, float dt)
    {
        bool jumped = math.distance(map, aroundFrom) > 400.0;
        for (int i = jumped ? around.Length : 2; i > 0; i--)
        {
            float a = aroundNext * Mathf.PI * 0.25f, r = aroundNext < 8 ? 2500f : 6000f;
            around[aroundNext] = Mathf.Max(terrain.settings.seaLevel, TerrainGen.Height(map.x + Mathf.Sin(a) * r, map.z + Mathf.Cos(a) * r, terrain.settings, 64f));
            aroundNext = (aroundNext + 1) % around.Length;
        }
        aroundFrom = map;
        float mean = 0f;
        foreach (float h in around) mean += h / around.Length;
        float now = Mathf.Max(terrain.CamHeight, c.y - mean);
        height = jumped || height < 0f ? now : Mathf.Lerp(height, now, 1f - Mathf.Exp(-dt * 1.5f));
    }

    double2 CloudAbove(Vector3 p, Vector3 s, float sea)
    {
        float t = Mathf.Max(0f, (sea + now.cloudBase + 300f - p.y) / Mathf.Max(s.y, 0.15f));
        return FloatingOrigin.Instance.ToMap(p + s * t).xz;
    }

    float Cover(float v)
    {
        float edge = 1f - now.coverage;
        return Mathf.SmoothStep(0, 1, (v - (edge - 0.06f)) / 0.28f);
    }

    static bool HillHides(Vector3 p, Vector3 s, CDLODTerrain terrain)
    {
        float t = 60f;
        for (int i = 0; i < 9; i++, t *= 1.75f)
        {
            Vector3 q = p + s * t;
            double3 m = FloatingOrigin.Instance.ToMap(q);
            if (TerrainGen.Height(m.x, m.z, terrain.settings, 64f) > q.y) return true;
        }
        return false;
    }

    void Rain(float dt, Vector3 c, float sea)
    {
        bool snow = cold > 0.5f;
        float amount = now.rain * Mathf.Clamp01((sea + now.cloudBase + 400f - c.y) / 400f);
        Vector3 velocity = Wind * (snow ? 0.5f : 0.35f) + Vector3.down * (snow ? 1.6f : 9f);
        fallen = math.frac((fallen + (float3)velocity * dt) / 32f) * 32f;
        if (amount < 0.02f) return;
        var select = VehicleSelect.Instance;
        Vector3 mine = select && select.Current ? select.Current.Velocity : Vector3.zero;
        Vector3 streak = Vector3.ClampMagnitude((velocity - mine) * (snow ? 0.012f : 0.035f), 2.5f);
        if (streak.sqrMagnitude < 1e-4f) streak = Vector3.down * 0.02f;
        rainMaterial.SetVector("_Fallen", (Vector3)fallen);
        rainMaterial.SetVector("_Streak", new Vector4(streak.x, streak.y, streak.z, snow ? 1 : 0));
        rainMaterial.SetFloat("_Amount", amount);
        var rp = new RenderParams(rainMaterial)
        {
            worldBounds = new Bounds(c, Vector3.one * 64f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
        };
        Graphics.RenderPrimitives(rp, MeshTopology.Triangles, 6, Mathf.Max(1, (int)(amount * (snow ? 14000 : 9000))));
    }

    void Lightning(float dt, Vector3 c, CDLODTerrain terrain)
    {
        flash = Mathf.MoveTowards(flash, 0f, dt * 3.5f);
        if (Time.time > boltUntil) bolt.enabled = false;
        if (now.storm < 0.5f || dt <= 0f || Time.time < nextBolt) return;
        nextBolt = Time.time + UnityEngine.Random.Range(4f, 14f);
        flash = UnityEngine.Random.Range(0.5f, 1f);
        Strike(c, terrain);
    }

    public void Strike(Vector3 c, CDLODTerrain terrain)
    {
        float a = UnityEngine.Random.value * Mathf.PI * 2f, d = UnityEngine.Random.Range(600f, 1800f);
        Vector3 foot = c + new Vector3(Mathf.Sin(a) * d, 0, Mathf.Cos(a) * d);
        foot.y = terrain.SurfaceHeight(foot);
        Vector3 head = foot + new Vector3(UnityEngine.Random.Range(-200f, 200f), 0, UnityEngine.Random.Range(-200f, 200f));
        head.y = Mathf.Max(terrain.settings.seaLevel + now.cloudBase + 150f, foot.y + 200f);
        const int n = 28;
        bolt.positionCount = n;
        for (int i = 0; i < n; i++)
        {
            float t = i / (n - 1f), wander = 45f * Mathf.Sin(t * Mathf.PI);
            bolt.SetPosition(i, Vector3.Lerp(head, foot, t) + UnityEngine.Random.insideUnitSphere * wander);
        }
        bolt.startWidth = 5f; bolt.endWidth = 2f;
        bolt.enabled = true;
        boltUntil = Time.time + 0.25f;
    }
}
