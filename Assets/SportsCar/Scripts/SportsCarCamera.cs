using UnityEngine;

namespace SportsCars
{
    // Follows the car. C changes between outside and driver view. Hold the right mouse button to look around.
    [RequireComponent(typeof(Camera))]
    public class SportsCarCamera : MonoBehaviour
    {
        public SportsCarParts car;
        public float distance = 6.5f, height = 1.9f;
        public bool driverView;
        float yaw, pitch;

        void LateUpdate()
        {
            if (!car) return;
            if (SportsCarInput.View) driverView = !driverView;
            Vector2 d = SportsCarInput.Look;
            yaw += d.x;
            pitch = Mathf.Clamp(pitch - d.y, -70f, 70f);
            if (!SportsCarInput.Looking) { float k = Mathf.Exp(-Time.deltaTime * 4f); yaw = Mathf.DeltaAngle(0, yaw) * k; pitch *= k; }
            GetComponent<Camera>().nearClipPlane = driverView ? 0.05f : 0.2f;
            Transform t = car.transform;
            if (driverView) { transform.SetPositionAndRotation(t.TransformPoint(car.driverEye), t.rotation * Quaternion.Euler(pitch, yaw, 0)); return; }
            Quaternion r = Quaternion.Euler(pitch, t.eulerAngles.y + yaw, 0);
            transform.SetPositionAndRotation(t.position + r * new Vector3(0, height, -distance), r * Quaternion.Euler(8, 0, 0));
        }
    }
}
