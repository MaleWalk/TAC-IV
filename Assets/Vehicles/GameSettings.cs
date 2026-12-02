using UnityEngine;

// Player settings, kept between sessions.
public static class GameSettings
{
    public static float Volume = 0.8f, MouseSpeed = 1f;
    public static bool Invert, VSync = true, Bounce = true;
    public static float UpDown => Invert ? -1f : 1f;

    public static void Load()
    {
        Volume = PlayerPrefs.GetFloat("Volume", 0.8f);
        MouseSpeed = PlayerPrefs.GetFloat("MouseSpeed", 1f);
        Invert = PlayerPrefs.GetInt("Invert", 0) == 1;
        VSync = PlayerPrefs.GetInt("VSync", 1) == 1;
        Bounce = PlayerPrefs.GetInt("Bounce", 1) == 1;
        Apply();
    }

    public static void Apply()
    {
        AudioListener.volume = Volume;
        RealtimeGI.On = Bounce;
        QualitySettings.vSyncCount = VSync ? 1 : 0;
    }

    public static void Save()
    {
        PlayerPrefs.SetFloat("Volume", Volume);
        PlayerPrefs.SetFloat("MouseSpeed", MouseSpeed);
        PlayerPrefs.SetInt("Invert", Invert ? 1 : 0);
        PlayerPrefs.SetInt("VSync", VSync ? 1 : 0);
        PlayerPrefs.SetInt("Bounce", Bounce ? 1 : 0);
        PlayerPrefs.Save();
        Apply();
    }
}
