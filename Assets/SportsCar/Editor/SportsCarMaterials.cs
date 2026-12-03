using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SportsCars
{
    // Makes the car's materials fit the project: URP, built-in or HDRP. Runs by itself after import.
    [InitializeOnLoad]
    public static class SportsCarMaterials
    {
        public struct Info { public string name, map; public Color color, glow; public float metal, smooth, bump, tile; public bool glass; }
        static Info I(string n, float r, float g, float b, float metal, float smooth, string map = null, float tile = 1, float bump = 1) => new Info { name = n, color = new Color(r, g, b), metal = metal, smooth = smooth, map = map, tile = tile, bump = bump };
        static Info Glow(string n, float r, float g, float b, float k) { var i = I(n, r, g, b, 0, 0.8f); i.glow = new Color(r, g, b) * k; return i; }
        static Info See(string n, float r, float g, float b, float a) { var i = I(n, r, g, b, 0, 0.97f); i.color.a = a; i.glass = true; return i; }

        // Same order as the parts in the car builder
        public static readonly Info[] All =
        {
            I("Paint", 0.80f, 0.05f, 0.04f, 0.1f, 0.88f), I("Satin Black", 0.035f, 0.035f, 0.038f, 0.2f, 0.45f), I("Rubber", 0.028f, 0.028f, 0.03f, 0, 0.22f),
            I("Gloss Black", 0.012f, 0.012f, 0.014f, 0.1f, 0.92f), I("Aluminium", 0.62f, 0.62f, 0.64f, 0.95f, 0.62f), I("Dark Metal", 0.16f, 0.165f, 0.175f, 0.9f, 0.6f),
            See("Glass", 0.05f, 0.06f, 0.065f, 0.22f), See("Lamp Glass", 0.6f, 0.65f, 0.7f, 0.10f), Glow("Front Lamp", 0.9f, 0.92f, 1f, 1.8f), Glow("Rear Lamp", 0.85f, 0.02f, 0.02f, 1.2f),
            I("Black Leather", 0.058f, 0.056f, 0.057f, 0, 0.38f, "Leather", 9f, 0.7f), I("Tan Leather", 0.36f, 0.155f, 0.065f, 0, 0.36f, "Leather", 9f, 0.7f), I("Red Stitching", 0.62f, 0.03f, 0.025f, 0, 0.3f),
            I("Suede", 0.100f, 0.100f, 0.105f, 0, 0.08f, "Fabric", 14f, 0.6f), I("Plastic", 0.060f, 0.060f, 0.063f, 0, 0.30f, "Leather", 16f, 0.3f), I("Carpet", 0.055f, 0.055f, 0.058f, 0, 0.03f, "Fabric", 7f, 1.2f),
            I("Mirror", 0.92f, 0.93f, 0.95f, 1f, 0.98f), I("Gauge Face", 0.012f, 0.012f, 0.014f, 0, 0.3f), Glow("Gauge White", 0.92f, 0.94f, 1f, 0.9f), Glow("Gauge Red", 0.95f, 0.04f, 0.02f, 1.2f),
            Glow("Screen", 0.02f, 0.10f, 0.16f, 0.8f), I("Brake Caliper", 0.75f, 0.05f, 0.03f, 0.1f, 0.75f), I("Brake Disc", 0.40f, 0.40f, 0.41f, 0.95f, 0.5f), I("Carbon", 0.055f, 0.055f, 0.06f, 0.3f, 0.82f, "Carbon", 22f, 0.5f),
            I("Seat Belt", 0.42f, 0.025f, 0.02f, 0, 0.15f, "Fabric", 24f, 0.8f), Glow("Screen Light", 0.25f, 0.75f, 0.95f, 1.1f),
            I("Demo Ground", 0.22f, 0.23f, 0.24f, 0, 0.3f), I("Demo Marker", 0.85f, 0.45f, 0.1f, 0, 0.3f)
        };

        static SportsCarMaterials() { Check(); }
        static void Check() { EditorApplication.delayCall += () => { if (Wrong()) Make(); }; }

        // Also when the package is imported a second time
        class AfterImport : AssetPostprocessor
        {
            static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
            {
                foreach (var p in imported) if (p.EndsWith("/Materials/Paint.mat")) { Check(); return; }
            }
        }

        static string Root
        {
            get
            {
                foreach (var g in AssetDatabase.FindAssets("SportsCarMaterials t:Script"))
                {
                    string p = AssetDatabase.GUIDToAssetPath(g);
                    if (p.EndsWith("/Editor/SportsCarMaterials.cs")) return p.Substring(0, p.Length - "/Editor/SportsCarMaterials.cs".Length);
                }
                return "Assets/SportsCar";
            }
        }

        public static string PathOf(int i) => $"{Root}/Materials/{All[i].name}.mat";

        static string ShaderName
        {
            get
            {
                var rp = GraphicsSettings.currentRenderPipeline;
                return !rp ? "Standard" : rp.GetType().Name.Contains("HD") ? "HDRP/Lit" : "Universal Render Pipeline/Lit";
            }
        }

        static bool Wrong()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(PathOf(0));
            return m && (!m.shader || m.shader.name != ShaderName);
        }

        [MenuItem("Tools/Sports Car/Fix Materials")]
        public static void Make()
        {
            var shader = Shader.Find(ShaderName);
            if (!shader) { Debug.LogWarning("Sports car: shader not found: " + ShaderName); return; }
            Directory.CreateDirectory($"{Root}/Materials");
            for (int i = 0; i < All.Length; i++)
            {
                var d = All[i];
                var m = AssetDatabase.LoadAssetAtPath<Material>(PathOf(i));
                if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, PathOf(i)); }
                m.shader = shader;
                m.color = d.color;
                Set(m, "_BaseColor", d.color); Set(m, "_Color", d.color);
                Set(m, "_Metallic", d.metal); Set(m, "_Smoothness", d.smooth); Set(m, "_Glossiness", d.smooth);
                var map = d.map == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{d.map} Normal.png");
                foreach (var n in new[] { "_BumpMap", "_NormalMap" }) if (m.HasProperty(n)) m.SetTexture(n, map);
                foreach (var n in new[] { "_BumpScale", "_NormalScale" }) Set(m, n, d.bump);
                foreach (var n in new[] { "_BaseMap", "_MainTex", "_BaseColorMap" }) if (m.HasProperty(n)) m.SetTextureScale(n, Vector2.one * d.tile);
                Key(m, "_NORMALMAP", map);
                bool glow = d.glow.maxColorComponent > 0f;
                Key(m, "_EMISSION", glow);
                if (glow) m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                Set(m, "_EmissionColor", d.glow); Set(m, "_EmissiveColor", d.glow * 400f);
                if (d.glass)
                {
                    Set(m, "_Surface", 1); Set(m, "_SurfaceType", 1); Set(m, "_Mode", 3); Set(m, "_Blend", 0); Set(m, "_BlendMode", 0);
                    Set(m, "_SrcBlend", 1); Set(m, "_DstBlend", 10); Set(m, "_SrcBlendAlpha", 1); Set(m, "_DstBlendAlpha", 10); Set(m, "_AlphaDstBlend", 10);
                    Set(m, "_ZWrite", 0); Set(m, "_BlendModePreserveSpecular", 1);
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.renderQueue = 3000;
                    Key(m, "_ALPHAPREMULTIPLY_ON", true); Key(m, "_SURFACE_TYPE_TRANSPARENT", true); Key(m, "_BLENDMODE_PRESERVE_SPECULAR_LIGHTING", true);
                    m.SetShaderPassEnabled("DepthOnly", false);
                    m.SetShaderPassEnabled("SHADOWCASTER", false);
                }
                EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
        }

        static void Set(Material m, string n, float v) { if (m.HasProperty(n)) m.SetFloat(n, v); }
        static void Set(Material m, string n, Color v) { if (m.HasProperty(n)) m.SetColor(n, v); }
        static void Key(Material m, string k, bool on) { if (on) m.EnableKeyword(k); else m.DisableKeyword(k); }
    }
}
