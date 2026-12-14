using UnityEngine;

namespace OceanKit
{
    // A simple boat: rides the waves, leaves a wake, throws spray off its bow at speed, and sails by itself (set throttle
    // and rudder) or from your own code.
    // Put it on your boat model; its pivot should be at the waterline, in the middle.
    public class Boat : MonoBehaviour, IWakeMaker
    {
        [Tooltip("Metres from bow to stern.")] public float length = 20f;
        [Tooltip("Metres across.")] public float width = 5f;
        [Tooltip("Top speed in metres a second (10 m/s is about 20 knots).")] public float topSpeed = 12f;
        [Tooltip("Degrees a second at full rudder and speed.")] public float turnRate = 6f;
        [Range(-1f, 1f)] public float throttle = 0.7f;
        [Range(-1f, 1f)] public float rudder = 0f;
        [Tooltip("Spray thrown off the bow at speed (through SplashEffect).")] public bool bowSpray = true;

        float speed, pitch, roll, heave, spray;

        public float Length => length;
        public float Width => width;
        public float SpeedNow => speed;
        public bool Aground => false;

        void OnEnable() { if (!SeaFoam.Boats.Contains(this)) SeaFoam.Boats.Add(this); }
        void OnDisable() => SeaFoam.Boats.Remove(this);

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            speed = Mathf.MoveTowards(speed, throttle * topSpeed, dt * topSpeed / 12f);
            float yaw = transform.eulerAngles.y + rudder * turnRate * dt * Mathf.Clamp(speed / 4f, -1f, 1f);
            Vector3 ahead = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, right = Vector3.Cross(Vector3.up, ahead);
            Vector3 p = transform.position + ahead * (speed * dt);
            var ocean = Ocean.Instance;
            if (ocean)
            {
                // Four points of the hull find the water; the boat follows them slowly, as a heavy hull does
                float bow = ocean.WaveHeight(p + ahead * (length * 0.4f)), stern = ocean.WaveHeight(p - ahead * (length * 0.4f));
                float side = ocean.WaveHeight(p + right * (width * 0.5f)), other = ocean.WaveHeight(p - right * (width * 0.5f));
                float k = 1f - Mathf.Exp(-dt * Mathf.Lerp(4f, 1.2f, Mathf.Clamp01(length / 120f)));
                heave = Mathf.Lerp(heave, (bow + stern + side + other) * 0.25f, k);
                pitch = Mathf.Lerp(pitch, -Mathf.Atan2(bow - stern, length * 0.8f) * Mathf.Rad2Deg - speed * 0.12f, k);   // the bow rises at speed
                roll = Mathf.Lerp(roll, Mathf.Atan2(side - other, width) * Mathf.Rad2Deg + rudder * Mathf.Clamp01(speed / topSpeed) * 4f, k);
                p.y = heave;
            }
            transform.SetPositionAndRotation(p, Quaternion.Euler(pitch, yaw, roll));
            if (bowSpray && ocean && speed > 2f) BowSpray(p, ahead, right, dt);
        }

        // Spray at the bow: two sheets of water peel off where the bow meets the water and fall back beside it. More and
        // higher when fast, very little below 8 knots. Small boats throw smaller sheets. p: the boat, on the water.
        void BowSpray(Vector3 p, Vector3 ahead, Vector3 right, float dt)
        {
            float knots = speed * 1.944f, strong = Mathf.Clamp01((knots - 4f) / 20f), size = width / 14f, sc = Mathf.Sqrt(size);
            spray += dt * strong * strong * 45f * sc;
            while (spray >= 1f)
            {
                spray -= 1f;
                float side = Random.value < 0.5f ? -1f : 1f, along = Random.Range(0.36f, 0.49f);
                float outward = width * 0.5f * Mathf.Sqrt(Mathf.Clamp01((0.5f - along) / 0.3f));      // the bow gets narrower to the front
                Vector3 at = p + ahead * (length * along) + right * (side * outward);
                at.y = p.y + 0.3f;
                float up = (1.5f + 5f * strong) * sc * Random.Range(0.7f, 1.2f);
                Vector3 thrown = right * (side * (2f + 5f * strong) * sc) + Vector3.up * up;
                SplashEffect.BowSpray(at, thrown, ahead * (speed * 0.6f), Mathf.Lerp(1.2f, 3.2f, strong) * size, p.y);
            }
        }

        // A plain hull with a cabin, for the demo or until you have a model. Sizes in metres; the waterline is at 0.
        public static Mesh MakeModel(float length, float width)
        {
            float l = length * 0.5f, w = width * 0.5f, deck = width * 0.28f, keel = -width * 0.18f;
            var v = new System.Collections.Generic.List<Vector3>();
            var t = new System.Collections.Generic.List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { int i = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d); t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 }); }
            void Tri(Vector3 a, Vector3 b, Vector3 c) { int i = v.Count; v.Add(a); v.Add(b); v.Add(c); t.AddRange(new[] { i, i + 1, i + 2 }); }
            // Hull: a box in the back, a point in the front
            Vector3 bowTop = new Vector3(0, deck + 0.3f, l), bowLow = new Vector3(0, keel * 0.3f, l - 0.3f);
            Vector3 aTopL = new Vector3(-w, deck, l * 0.3f), aTopR = new Vector3(w, deck, l * 0.3f), aLowL = new Vector3(-w * 0.85f, keel, l * 0.3f), aLowR = new Vector3(w * 0.85f, keel, l * 0.3f);
            Vector3 sTopL = new Vector3(-w, deck, -l), sTopR = new Vector3(w, deck, -l), sLowL = new Vector3(-w * 0.85f, keel, -l), sLowR = new Vector3(w * 0.85f, keel, -l);
            Quad(sLowL, sTopL, aTopL, aLowL); Quad(aLowR, aTopR, sTopR, sLowR);              // sides
            Quad(sLowR, sLowL, aLowL, aLowR);                                                  // bottom
            Quad(sTopL, sLowL, sLowR, sTopR);                                                  // stern
            Quad(sTopR, aTopR, aTopL, sTopL);                                                  // deck
            Tri(aLowL, aTopL, bowTop); Tri(aLowL, bowTop, bowLow);                             // bow
            Tri(aTopR, aLowR, bowTop); Tri(bowTop, aLowR, bowLow);
            Tri(aTopL, aTopR, bowTop); Tri(aLowR, aLowL, bowLow);
            // Cabin
            float cw = w * 0.6f, ch = deck + width * 0.45f, c0 = -l * 0.35f, c1 = l * 0.15f;
            Vector3 p0 = new Vector3(-cw, deck, c0), p1 = new Vector3(cw, deck, c0), p2 = new Vector3(cw, deck, c1), p3 = new Vector3(-cw, deck, c1);
            Vector3 q0 = new Vector3(-cw, ch, c0), q1 = new Vector3(cw, ch, c0), q2 = new Vector3(cw, ch, c1 - 0.6f), q3 = new Vector3(-cw, ch, c1 - 0.6f);
            Quad(p0, q0, q3, p3); Quad(p2, q2, q1, p1); Quad(p1, q1, q0, p0); Quad(p3, q3, q2, p2); Quad(q0, q1, q2, q3);
            var m = new Mesh { name = "Boat" };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
