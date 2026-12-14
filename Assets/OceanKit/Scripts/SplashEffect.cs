using UnityEngine;

namespace OceanKit
{
    // Something hits the water: a white column, thin jets falling back, mist rolling out, and foam and a ring wave on the
    // sea. Call SplashEffect.Spawn(where, size) from anywhere; size 1 is a big bomb (a column about 60 m high).
    // Also the spray thrown off the bow of a fast boat: SplashEffect.BowSpray, which Boat calls by itself.
    public class SplashEffect : MonoBehaviour
    {
        [Tooltip("A material with the OceanKit/Spray shader.")]
        public Material spray;

        public static SplashEffect Instance { get; private set; }
        ParticleSystem column, jets, mist, bow;

        void Awake()
        {
            Instance = this;
            if (!spray) spray = new Material(Shader.Find("OceanKit/Spray"));
            column = Make("Column", ParticleSystemRenderMode.Billboard, 0f, 1f, 0.3f);
            jets = Make("Jets", ParticleSystemRenderMode.Stretch, 0.03f, 1f, 0.05f);
            mist = Make("Mist", ParticleSystemRenderMode.Billboard, 0f, -0.01f, 0.6f);
            bow = Make("Bow spray", ParticleSystemRenderMode.Stretch, 0f, 1f, 0.1f, 12f);        // thin streaks, 12 times as long as wide
        }

        ParticleSystem Make(string name, ParticleSystemRenderMode mode, float stretch, float gravity, float drag, float length = 1f)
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
            r.lengthScale = length;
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

        // Spray thrown off a boat's bow, once: streaks of water in a sheet, and now and then a puff of mist or white water
        // rolling over the bow wave. at: where the hull meets the water. thrown: how fast and which way the spray leaves the
        // hull. carried: the speed it keeps from the boat. size: about 3 for a frigate at speed, 0.6 for a speedboat.
        // water: height of the sea there. mist: the chance of a puff of mist. Boat calls this many times a second.
        public static void BowSpray(Vector3 at, Vector3 thrown, Vector3 carried, float size, float water, float mist = 0.1f)
        {
            if (!Instance) Instance = new GameObject("Splash Effects").AddComponent<SplashEffect>();
            Instance.Bow(at, thrown, carried, size, water, mist);
        }

        void Bow(Vector3 at, Vector3 thrown, Vector3 carried, float size, float water, float mistChance)
        {
            var cam = Ocean.Instance && Ocean.Instance.cam ? Ocean.Instance.cam : Camera.main;
            if (cam && (at - cam.transform.position).sqrMagnitude > 4e6f) return;       // more than 2 km away: too small to see
            float fast = thrown.magnitude;
            var e = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < 10; i++)
            {
                Vector3 d = carried + thrown * Random.Range(0.5f, 1.2f) + Random.insideUnitSphere * (fast * 0.25f + 0.5f);
                e.position = at + Random.insideUnitSphere * (0.4f * size);
                e.velocity = d;
                e.startSize = Random.Range(0.06f, 0.12f) * size;
                e.startLifetime = Mathf.Max(0.4f, 2f * Mathf.Max(d.y, 0.5f) / 9.81f);      // about until it falls back
                e.startColor = new Color(0.86f, 0.9f, 0.93f, 0.85f);
                bow.Emit(e, 1);
            }
            float roll = Random.value;
            if (roll < mistChance)
            {
                e.position = at;
                e.velocity = (carried + thrown) * 0.5f + Vector3.up * 0.5f;
                e.startSize = Random.Range(0.75f, 1.25f) * size;
                e.startLifetime = Random.Range(1f, 1.8f);
                e.startColor = new Color(0.9f, 0.93f, 0.95f, 0.26f);
                mist.Emit(e, 1);
            }
            else if (roll < mistChance + 0.3f)
            {
                // White water rolling along the water
                e.position = new Vector3(at.x, water + 0.15f * size, at.z);
                e.velocity = new Vector3(carried.x + thrown.x, 0f, carried.z + thrown.z) * 0.3f;
                e.startSize = Random.Range(0.55f, 0.95f) * size;
                e.startLifetime = Random.Range(1f, 1.8f);
                e.startColor = new Color(0.93f, 0.95f, 0.96f, 0.6f);
                mist.Emit(e, 1);
            }
        }
    }
}
