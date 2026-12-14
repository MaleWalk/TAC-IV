using System.Collections;
using UnityEngine;

// Makes the world behind a simple loading screen, then switches on everything in 'world'. For scenes without a game
// menu; the demo scene uses it. Takes about 10 to 30 seconds.
public class WorldStarter : MonoBehaviour
{
    public CDLODTerrain terrain;
    public Camera cam;
    [Tooltip("Switched on when the world is ready (they start switched off). The terrain first.")]
    public GameObject[] world;
    [Tooltip("Switched on when the world is ready, for example the fly camera.")]
    public Behaviour[] enableAfter;

    public bool Ready { get; private set; }

    IEnumerator Start()
    {
        int mask = cam.cullingMask;
        cam.cullingMask = 0;                     // nothing to see yet
        yield return null;
        var loader = new WorldLoader(terrain.Prepare());
        try
        {
            while (loader.Step()) yield return null;
        }
        finally { loader.Dispose(); }
        foreach (var g in world) if (g) g.SetActive(true);
        foreach (var b in enableAfter) if (b) b.enabled = true;
        cam.cullingMask = mask;
        Ready = true;
    }

    void OnGUI()
    {
        if (Ready) return;
        var r = new Rect(Screen.width * 0.5f - 200f, Screen.height * 0.5f - 20f, 400f, 40f);
        GUI.Box(r, "");
        GUI.Label(new Rect(r.x + 12f, r.y + 10f, r.width - 24f, 24f), $"Making the world...  {WorldLoader.Progress * 100f:0}%   {WorldLoader.Text}");
    }
}
