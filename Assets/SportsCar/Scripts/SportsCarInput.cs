using UnityEngine;
#if !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace SportsCars
{
    // Keyboard and mouse. Works with Unity's old and new input.
    static class SportsCarInput
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        static float Axis(KeyCode a, KeyCode a2, KeyCode b, KeyCode b2) => (Input.GetKey(a) || Input.GetKey(a2) ? 1f : 0f) - (Input.GetKey(b) || Input.GetKey(b2) ? 1f : 0f);
        public static float Go => Axis(KeyCode.W, KeyCode.UpArrow, KeyCode.S, KeyCode.DownArrow);
        public static float Turn => Axis(KeyCode.D, KeyCode.RightArrow, KeyCode.A, KeyCode.LeftArrow);
        public static bool Handbrake => Input.GetKey(KeyCode.Space);
        public static bool Up => Input.GetKeyDown(KeyCode.E);
        public static bool Down => Input.GetKeyDown(KeyCode.Q);
        public static bool Mode => Input.GetKeyDown(KeyCode.G);
        public static bool Flip => Input.GetKeyDown(KeyCode.F);
        public static bool View => Input.GetKeyDown(KeyCode.C);
        static bool Pressed(int n) => Input.GetKeyDown(KeyCode.Alpha0 + n);
        static bool ReverseKey => Input.GetKeyDown(KeyCode.R);
        public static Vector2 Look => Input.GetMouseButton(1) ? new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 3f : Vector2.zero;
        public static bool Looking => Input.GetMouseButton(1);
#else
        static bool Held(Key k) => Keyboard.current != null && Keyboard.current[k].isPressed;
        static bool Hit(Key k) => Keyboard.current != null && Keyboard.current[k].wasPressedThisFrame;
        static float Axis(Key a, Key a2, Key b, Key b2) => (Held(a) || Held(a2) ? 1f : 0f) - (Held(b) || Held(b2) ? 1f : 0f);
        public static float Go => Axis(Key.W, Key.UpArrow, Key.S, Key.DownArrow);
        public static float Turn => Axis(Key.D, Key.RightArrow, Key.A, Key.LeftArrow);
        public static bool Handbrake => Held(Key.Space);
        public static bool Up => Hit(Key.E);
        public static bool Down => Hit(Key.Q);
        public static bool Mode => Hit(Key.G);
        public static bool Flip => Hit(Key.F);
        public static bool View => Hit(Key.C);
        static bool Pressed(int n) => Hit(n == 0 ? Key.Digit0 : Key.Digit1 + (n - 1));
        static bool ReverseKey => Hit(Key.R);
        public static bool Looking => Mouse.current != null && Mouse.current.rightButton.isPressed;
        public static Vector2 Look => Looking ? Mouse.current.delta.ReadValue() * 0.15f : Vector2.zero;
#endif
        // Gear key pressed this frame: R, 0 (neutral), 1 to 6
        public static bool Gear(out int gear)
        {
            for (gear = 0; gear <= 6; gear++) if (Pressed(gear)) return true;
            gear = -1;
            return ReverseKey;
        }
    }
}
