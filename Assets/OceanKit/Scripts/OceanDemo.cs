using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace OceanKit
{
    // The demo: fly the camera, drop bombs in the sea, change the wind and the time of day.
    public class OceanDemo : MonoBehaviour
    {
        public Light sun;
        public Boat[] boats;
        float yaw, pitch;
        int sunStep = 1;
        static readonly float[] SunHeights = { 6f, 22f, 55f };

        void Start()
        {
            var e = transform.eulerAngles;
            yaw = e.y; pitch = e.x;
            // Light from the sky, made from the skybox now, so no light baking is needed
            DynamicGI.UpdateEnvironment();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            // Look around while the right mouse button is held
            if (Held(Button.RightMouse))
            {
                Vector2 m = MouseMove();
                yaw += m.x * 0.15f;
                pitch = Mathf.Clamp(pitch - m.y * 0.15f, -85f, 85f);
            }
            transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 move = new Vector3((Held(Button.D) ? 1 : 0) - (Held(Button.A) ? 1 : 0), (Held(Button.E) ? 1 : 0) - (Held(Button.Q) ? 1 : 0), (Held(Button.W) ? 1 : 0) - (Held(Button.S) ? 1 : 0));
            float speed = Held(Button.Shift) ? 120f : 20f;
            Vector3 p = transform.position + transform.TransformDirection(move) * (speed * dt);
            var ocean = Ocean.Instance;
            if (ocean) p.y = Mathf.Max(p.y, ocean.seaLevel + 1.5f);          // stay above the water
            transform.position = p;

            if (ocean)
            {
                if (Pressed(Button.One)) ocean.roughness = 0.4f;
                if (Pressed(Button.Two)) ocean.roughness = 1f;
                if (Pressed(Button.Three)) ocean.roughness = 1.8f;
                if (Held(Button.Z)) ocean.windDirection -= 30f * dt;
                if (Held(Button.X)) ocean.windDirection += 30f * dt;
            }
            if (Pressed(Button.T) && sun)
            {
                sunStep = (sunStep + 1) % SunHeights.Length;
                sun.transform.rotation = Quaternion.Euler(SunHeights[sunStep], sun.transform.eulerAngles.y, 0f);
                DynamicGI.UpdateEnvironment();
            }
            // Bombs where the mouse points
            if ((Pressed(Button.LeftMouse) || Pressed(Button.Space)) && ocean)
            {
                var cam = GetComponent<Camera>();
                Ray ray = cam.ScreenPointToRay(MousePosition());
                if (ray.direction.y < -0.001f)
                {
                    float t = (ocean.seaLevel - ray.origin.y) / ray.direction.y;
                    Vector3 at = ray.origin + ray.direction * t;
                    at.y = ocean.WaveHeight(at);
                    SplashEffect.Spawn(at, Pressed(Button.Space) ? 0.15f : 1f);
                }
            }
        }

        void OnGUI()
        {
            var o = Ocean.Instance;
            GUI.Label(new Rect(12, 10, 640, 140),
                "Right mouse: look    WASD, Q/E: fly    Shift: faster\n" +
                "Left click: bomb in the water    Space: small shell\n" +
                $"1 / 2 / 3: calm, normal, rough sea (now {(o ? o.roughness : 0):0.0})    Z / X: turn the wind\n" +
                "T: time of day");
        }

        // --- Keys, with either input system ---

        enum Button { W, A, S, D, Q, E, Z, X, T, One, Two, Three, Space, Shift, LeftMouse, RightMouse }

#if ENABLE_INPUT_SYSTEM
        static Key KeyOf(Button b) => b switch
        {
            Button.W => Key.W, Button.A => Key.A, Button.S => Key.S, Button.D => Key.D, Button.Q => Key.Q, Button.E => Key.E,
            Button.Z => Key.Z, Button.X => Key.X, Button.T => Key.T, Button.One => Key.Digit1, Button.Two => Key.Digit2,
            Button.Three => Key.Digit3, Button.Space => Key.Space, _ => Key.LeftShift
        };
        static bool Held(Button b)
        {
            if (b == Button.LeftMouse) return Mouse.current != null && Mouse.current.leftButton.isPressed;
            if (b == Button.RightMouse) return Mouse.current != null && Mouse.current.rightButton.isPressed;
            return Keyboard.current != null && Keyboard.current[KeyOf(b)].isPressed;
        }
        static bool Pressed(Button b)
        {
            if (b == Button.LeftMouse) return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            if (b == Button.RightMouse) return Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
            return Keyboard.current != null && Keyboard.current[KeyOf(b)].wasPressedThisFrame;
        }
        static Vector2 MouseMove() => Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
        static Vector2 MousePosition() => Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
        static KeyCode KeyOf(Button b) => b switch
        {
            Button.W => KeyCode.W, Button.A => KeyCode.A, Button.S => KeyCode.S, Button.D => KeyCode.D, Button.Q => KeyCode.Q, Button.E => KeyCode.E,
            Button.Z => KeyCode.Z, Button.X => KeyCode.X, Button.T => KeyCode.T, Button.One => KeyCode.Alpha1, Button.Two => KeyCode.Alpha2,
            Button.Three => KeyCode.Alpha3, Button.Space => KeyCode.Space, Button.LeftMouse => KeyCode.Mouse0, Button.RightMouse => KeyCode.Mouse1,
            _ => KeyCode.LeftShift
        };
        static bool Held(Button b) => Input.GetKey(KeyOf(b));
        static bool Pressed(Button b) => Input.GetKeyDown(KeyOf(b));
        static Vector2 MouseMove() => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
        static Vector2 MousePosition() => Input.mousePosition;
#endif
    }
}
