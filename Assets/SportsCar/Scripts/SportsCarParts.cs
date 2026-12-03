using UnityEngine;

namespace SportsCars
{
    // Moves the steering wheel, gear stick, pedals, needles and brake lights.
    public class SportsCarParts : MonoBehaviour
    {
        public Transform[] wheels = new Transform[4];       // front left, front right, rear left, rear right
        public Transform[] brakes = new Transform[4];       // calipers: turn with the wheel but do not spin
        public Transform steeringWheel, gearStick, handbrake, rpmNeedle, speedNeedle;
        public Transform[] pedals = new Transform[3];       // clutch, brake, gas
        public GameObject[] gearDigits = new GameObject[8]; // R, N, 1 to 6
        public Renderer rearLamps;
        public Vector3 driverEye = new Vector3(-0.36f, 0.40f, -0.28f);
        public float wheelRatio = 8f;                       // steering wheel degrees per degree of the front wheels

        // Where each gear is in the gate, in metres from the middle
        const float Column = 0.028f, Throw = 0.032f, StickHeight = 0.10f;
        Quaternion steerRest;
        Vector2 stick;
        bool ready;
        int shownGear = 99;
        MaterialPropertyBlock lamps;
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        static Vector2 Gate(int gear)
        {
            if (gear == 0) return Vector2.zero;
            if (gear < 0) return new Vector2(-2f * Column, Throw);
            return new Vector2(((gear - 1) / 2 - 1) * Column, gear % 2 == 1 ? Throw : -Throw);
        }

        public void Pose(float dt, float steer, int gear, float rpm, float speed, float gas, float brake, float clutch, bool hand)
        {
            if (!ready)
            {
                if (steeringWheel) steerRest = steeringWheel.localRotation;
                lamps = new MaterialPropertyBlock();
                stick = Gate(gear);
                ready = true;
            }
            if (steeringWheel) steeringWheel.localRotation = steerRest * Quaternion.Euler(0, 0, -steer * wheelRatio);

            // The stick follows the slots: back to the middle, sideways, then into the gear
            Vector2 to = Gate(gear);
            float step = dt * 0.45f;
            if (Mathf.Abs(stick.x - to.x) > 1e-4f)
            {
                if (Mathf.Abs(stick.y) > 1e-4f) stick.y = Mathf.MoveTowards(stick.y, 0f, step);
                else stick.x = Mathf.MoveTowards(stick.x, to.x, step);
            }
            else stick.y = Mathf.MoveTowards(stick.y, to.y, step);
            if (gearStick) gearStick.localRotation = Quaternion.Euler(Mathf.Atan(stick.y / StickHeight) * Mathf.Rad2Deg, 0, -Mathf.Atan(stick.x / StickHeight) * Mathf.Rad2Deg);

            if (pedals[0]) pedals[0].localRotation = Quaternion.Euler(-16f * clutch, 0, 0);
            if (pedals[1]) pedals[1].localRotation = Quaternion.Euler(-12f * brake, 0, 0);
            if (pedals[2]) pedals[2].localRotation = Quaternion.Euler(-16f * gas, 0, 0);
            if (handbrake) handbrake.localRotation = Quaternion.Euler(hand ? -28f : 0f, 0, 0);
            if (rpmNeedle) rpmNeedle.localRotation = Needle(rpm / 9000f);
            if (speedNeedle) speedNeedle.localRotation = Needle(Mathf.Abs(speed) * 3.6f / 320f);
            if (shownGear != gear)
            {
                shownGear = gear;
                for (int i = 0; i < gearDigits.Length; i++) if (gearDigits[i]) gearDigits[i].SetActive(i == gear + 1);
            }
            if (rearLamps)
            {
                lamps.SetColor(Emission, new Color(0.85f, 0.02f, 0.02f) * (brake > 0f ? 5f : 1.2f));
                rearLamps.SetPropertyBlock(lamps);
            }
        }

        static Quaternion Needle(float t) => Quaternion.Euler(0, 0, 135f - 270f * Mathf.Clamp01(t));

        // Puts a wheel and its brake in place
        public void SetWheel(int i, Vector3 at, float steer, float roll)
        {
            if (wheels[i]) { wheels[i].localPosition = at; wheels[i].localRotation = Quaternion.Euler(0, steer, 0) * Quaternion.Euler(roll, 0, 0); }
            if (brakes[i]) { brakes[i].localPosition = at; brakes[i].localRotation = Quaternion.Euler(0, steer, 0); }
        }
    }
}
