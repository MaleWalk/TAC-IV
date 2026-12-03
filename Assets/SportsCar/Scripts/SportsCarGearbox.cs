using System;
using UnityEngine;

namespace SportsCars
{
    // Engine and six-speed manual gearbox. Gear: -1 = reverse, 0 = neutral, 1 to 6.
    [Serializable]
    public class SportsCarGearbox
    {
        public float[] ratios = { 3.6f, 2.4f, 1.8f, 1.4f, 1.14f, 0.95f };
        public float reverseRatio = 3.4f, finalRatio = 4.1f;
        public float torque = 560f;                     // newton metres
        public float idleRpm = 900f, redRpm = 7600f;
        public float shiftTime = 0.28f;                 // seconds without power during a change
        [Tooltip("Changes gear by itself.")]
        public bool automatic;

        public int Gear { get; private set; } = 1;
        public float Rpm { get; private set; } = 900f;
        public float Clutch { get; private set; }       // 1 = pedal down
        public string Notice => Time.time < noticeUntil ? notice : null;
        public string GearName => Gear < 0 ? "R" : Gear == 0 ? "N" : Gear.ToString();

        float shifting, calm, noticeUntil;
        string notice;

        public void Reset() { Gear = 1; Rpm = idleRpm; Clutch = shifting = calm = noticeUntil = 0f; }

        float Ratio(int gear) => (gear < 0 ? reverseRatio : gear == 0 ? 0f : ratios[gear - 1]) * finalRatio;
        static float ToRpm(float speed, float ratio, float radius) => speed * ratio / radius * 9.549f;

        // False if the change would break the engine or the gears.
        public bool Shift(int gear, float speed, float radius)
        {
            gear = Mathf.Clamp(gear, -1, ratios.Length);
            if (gear == Gear) return true;
            if (gear < 0 && speed > 2f) return Say("Stop before choosing reverse");
            if (gear > 0 && speed < -2f) return Say("Stop before going forward");
            if (gear > 0 && ToRpm(speed, Ratio(gear), radius) > redRpm * 1.06f) return Say("Too fast for gear " + gear);
            Gear = gear;
            shifting = shiftTime;
            calm = 0.8f;
            return true;
        }

        bool Say(string s) { notice = s; noticeUntil = Time.time + 1.5f; return false; }

        // Turns one go/brake number (-1 to 1) into two pedals. Automatic also picks forward or reverse.
        public void Pedals(float go, float speed, float radius, out float gas, out float brake)
        {
            if (automatic)
            {
                if (go < 0f && speed < 0.5f) Shift(-1, speed, radius);
                else if (go > 0f && speed > -0.5f && Gear <= 0) Shift(1, speed, radius);
                if (Gear < 0) go = -go;
            }
            gas = Mathf.Max(go, 0f);
            brake = Mathf.Max(-go, 0f);
        }

        // Once per frame. Gives the push on the wheels in newtons, forward = positive.
        public float Drive(float dt, float gas, float speed, float radius)
        {
            shifting = Mathf.Max(0f, shifting - dt);
            calm = Mathf.Max(0f, calm - dt);
            float dir = Gear < 0 ? -1f : 1f, ratio = Ratio(Gear);
            float wheels = Gear == 0 ? 0f : Mathf.Max(0f, ToRpm(speed * dir, ratio, radius));
            bool open = shifting > 0f || Gear == 0;
            // At low speed the clutch slips, so the engine never stalls
            float launch = Mathf.Lerp(idleRpm, 3200f, gas);
            bool slips = !open && wheels < launch;
            float want = open ? (Gear == 0 ? Mathf.Lerp(idleRpm, redRpm, gas) : Mathf.Max(wheels, idleRpm)) : Mathf.Max(wheels, launch);
            Rpm = Mathf.Lerp(Rpm, want, 1f - Mathf.Exp(-dt * (open ? 7f : 16f)));
            Clutch = Mathf.MoveTowards(Clutch, shifting > 0f ? 1f : slips ? 0.4f * (1f - wheels / launch) : 0f, dt * 9f);
            if (automatic && Gear > 0 && calm <= 0f)
            {
                if (wheels > redRpm * Mathf.Lerp(0.5f, 0.93f, gas) && Gear < ratios.Length) Shift(Gear + 1, speed, radius);
                else if (Gear > 1 && wheels < redRpm * Mathf.Lerp(0.22f, 0.45f, gas) && ToRpm(speed, Ratio(Gear - 1), radius) < redRpm * 0.85f) Shift(Gear - 1, speed, radius);
            }
            if (open) return 0f;
            float push = wheels > redRpm ? 0f : gas * torque * Strength(Rpm / redRpm);
            float drag = wheels > idleRpm ? torque * 0.13f * (wheels / redRpm) * (1f - gas) + (wheels > redRpm ? torque * 0.3f : 0f) : 0f;
            return dir * (push - drag) * ratio / radius;
        }

        static float Strength(float r) => r < 0.4f ? Mathf.Lerp(0.5f, 0.9f, Mathf.InverseLerp(0.1f, 0.4f, r)) : r < 0.68f ? Mathf.Lerp(0.9f, 1f, Mathf.InverseLerp(0.4f, 0.68f, r)) : Mathf.Lerp(1f, 0.9f, Mathf.InverseLerp(0.68f, 1f, r));
    }
}
