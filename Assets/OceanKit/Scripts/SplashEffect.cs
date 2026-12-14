using UnityEngine;

namespace OceanKit
{
    // Something hits the water: a white column, thin jets falling back, mist rolling out, and foam and a ring wave on the
    // sea. Call SplashEffect.Spawn(where, size) from anywhere; size 1 is a big bomb (a column about 60 m high).
    public class SplashEffect : MonoBehaviour
    {
        [Tooltip("A material with the OceanKit/Spray shader.")]
        public Material spray;

        public static SplashEffect Instance { get; private set; }
        ParticleSystem column, jets, mist;

        void Awake()
        {
            Instance = this;
            if (!spray) spray = new Material(Shader.Find("OceanKit/Spray"));
            column = Make("Column", ParticleSystemRenderMode.Billboard, 0f, 1f, 0.3f);
            jets = Make("Jets", ParticleSystemRenderMode.Stretch, 0.03f, 1f, 0.05f);
            mist = Make("Mist", ParticleSystemRenderMode.Billboard, 0f, -0.01f, 0.6f);
        }

        ParticleSystem Make(string name, ParticleSystemRenderMode mode, float stretch, float gravity, float drag)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 4000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            var slow = ps.limitVelocityOverLifetime;
            slow.enabled = true;
            slow.drag = drag;
            slow.multiplyDragByParticleSize = false;
            slow.limit = 1000f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = spray;
            r.renderMode = mode;
            r.velocityScale = stretch;
            r.lengthScale = 1f;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.4f), new Keyframe(0.3f, 1f), new Keyframe(1, 1.6f)));
            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(0.9f, 0), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1) });
            colorOverLife.color = g;
            return ps;
        }

        // A splash at 'at' (on the water). size 1 = a big bomb, 0.1 = a shell.
        public static void Spawn(Vector3 at, float size = 1f)
        {
            if (!Instance) Instance = new GameObject("Splash Effects").AddComponent<SplashEffect>();
            Instance.Burst(at, size);
        }

        void Burst(Vector3 at, float size)
        {
            float k = Mathf.Clamp(size, 0.05f, 2f), top = 60f * k;
            var color = new Color(0.9f, 0.93f, 0.95f, 0.85f);
            var e = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            // The column: puffs thrown straight up, slowing and spreading
            for (int i = 0; i < Mathf.RoundToInt(40 + 80 * k); i++)
            {
                float f = Random.value;
                e.position = at + Random.insideUnitSphere * (2f * k);
                e.velocity = Vector3.up * Mathf.Sqrt(2f * 9.81f * top) * Mathf.Lerp(0.3f, 1f, f) + Random.insideUnitSphere * (5f * k);
                e.startSize = Mathf.Lerp(6f, 14f, Random.value) * Mathf.Sqrt(k);
                e.startLifetime = Mathf.Lerp(2.5f, 5f, f);
                e.startColor = color;
                column.Emit(e, 1);
            }
            // Thin jets thrown out at an angle
            for (int i = 0; i < Mathf.RoundToInt(30 + 150 * k); i++)
            {
                Vector2 d = Random.insideUnitCircle.normalized;
                float up = Random.Range(0.7f, 1.6f);
                e.position = at + new Vector3(d.x, 0, d.y) * (2f * k);
                e.velocity = new Vector3(d.x, up, d.y).normalized * Random.Range(15f, 40f) * Mathf.Sqrt(k);
                e.startSize = Random.Range(0.6f, 1.6f) * Mathf.Sqrt(k);
                e.startLifetime = Random.Range(2f, 4f);
                e.startColor = new Color(0.9f, 0.93f, 0.95f, 0.7f);
                jets.Emit(e, 1);
            }
            // Mist rolling out along the water
            for (int i = 0; i < Mathf.RoundToInt(20 + 40 * k); i++)
            {
                Vector2 d = Random.insideUnitCircle.normalized;
                e.position = at + new Vector3(d.x, 0.3f, d.y) * (3f * k) + Vector3.up * (2f * k);
                e.velocity = new Vector3(d.x, 0.05f, d.y) * Random.Range(4f, 12f) * Mathf.Sqrt(k);
                e.startSize = Random.Range(10f, 18f) * Mathf.Sqrt(k);
                e.startLifetime = Random.Range(5f, 9f);
                e.startColor = new Color(0.92f, 0.94f, 0.96f, 0.45f);
                mist.Emit(e, 1);
            }
            // Foam and the ring wave on the water
            if (SeaFoam.Instance) SeaFoam.Instance.Splash(at, 9f * k, 42f * k, 70f * Mathf.Sqrt(k));
        }
    }
}
