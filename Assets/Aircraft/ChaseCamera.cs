using UnityEngine;
using UnityEngine.InputSystem;

// Follows the current vehicle. Scroll to zoom, C for driver view.
// Vehicles with a gun turret: the mouse aims, right mouse zooms in. Others: hold right mouse to look around.
[DefaultExecutionOrder(50)]
public class ChaseCamera : MonoBehaviour
{
    public bool driverView;
    Vehicle target;
    Camera cam;
    float lookYaw, lookPitch, zoom = 1f;
    Quaternion smooth = Quaternion.identity;
    bool mouseAim;
    float aimYaw, aimPitch, sight = 60f, stillFor, waterLine;

    // For tests: look in a direction (degrees).
    public void LookAt(float yaw, float pitch) { aimYaw = yaw; aimPitch = pitch; stillFor = 0f; }

    public void SetTarget(Vehicle v)
    {
        target = v;
        lookYaw = lookPitch = 0f;
        zoom = 1f;
        driverView = false;
        var gun = v.GetComponent<VehicleGun>();
        mouseAim = gun && gun.turret;
        aimYaw = v.transform.eulerAngles.y;
        aimPitch = 5f;
        sight = 60f;
        stillFor = 0f;
        waterLine = v.transform.position.y;
        smooth = Follow();
        LateUpdate();
    }

    Quaternion Follow()
    {
        if (target.CameraRolls) return target.transform.rotation;
        Vector3 f = target.transform.forward;
        f.y *= 0.5f;
        return Quaternion.LookRotation(f.sqrMagnitude > 0.01f ? f : Vector3.forward);
    }

    void MouseAim(Mouse mouse)
    {
        float dt = Time.deltaTime;
        sight = Mathf.MoveTowards(sight, mouse.rightButton.isPressed ? 18f : 60f, dt * 220f);
        Vector2 d = mouse.delta.ReadValue() * (0.08f * GameSettings.MouseSpeed * sight / 60f);
        aimYaw += d.x;
        aimPitch = Mathf.Clamp(aimPitch - d.y * GameSettings.UpDown, -60f, 60f);
        // Cars: when you stop aiming and drive on, look ahead again
        stillFor = d.sqrMagnitude > 0f || mouse.leftButton.isPressed || mouse.rightButton.isPressed ? 0f : stillFor + dt;
        if (!(target is Car c) || c.tracked || stillFor < 3f || target.Speed < 5f) return;
        float back = 1f - Mathf.Exp(-dt * 2.5f);
        Vector3 f = target.transform.forward;
        aimYaw += Mathf.DeltaAngle(aimYaw, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg) * back;
        aimPitch = Mathf.Lerp(aimPitch, 5f, back);
    }

    void LateUpdate()
    {
        if (!target) return;
        var mouse = Mouse.current;
        bool playing = Time.timeScale > 0f && !GameFlow.Covering;
        if (!(target is Soldier))
        {
            bool hold = mouseAim && playing && !VehicleSelect.Instance.IsOpen && !WeatherMenu.IsOpen;
            Cursor.lockState = hold ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !hold;
        }
        if (playing && Keyboard.current != null && Keyboard.current[Key.C].wasPressedThisFrame) driverView = !driverView;
        if (playing && mouse != null && !(mouseAim && WeatherMenu.IsOpen))
        {
            if (mouseAim) MouseAim(mouse);
            else if (mouse.rightButton.isPressed)
            {
                Vector2 d = mouse.delta.ReadValue() * (0.15f * GameSettings.MouseSpeed);
                lookYaw += d.x; lookPitch = Mathf.Clamp(lookPitch - d.y * GameSettings.UpDown, -80f, 80f);
            }
            else
            {
                float back = Mathf.Exp(-Time.deltaTime * 4f);
                lookYaw = Mathf.DeltaAngle(0, lookYaw) * back; lookPitch *= back;
            }
            float scroll = MapView.HasMouse ? 0f : mouse.scroll.ReadValue().y;
            if (scroll != 0) zoom = Mathf.Clamp(zoom * (scroll > 0 ? 0.87f : 1.15f), 0.5f, 10f);
        }

        if (!cam) cam = GetComponent<Camera>();
        if (target.DriveCamera(cam, driverView)) return;
        Transform t = target.transform;
        cam.nearClipPlane = driverView && target is Car inside && inside.parts ? 0.06f : 0.3f;       // close enough to see the cabin
        cam.fieldOfView = mouseAim ? sight : 60f;
        if (mouseAim)
        {
            // The view keeps its own direction while the vehicle turns under it
            Quaternion aim = Quaternion.Euler(aimPitch, aimYaw, 0);
            Vector3 at = t.position;
            if (target is Ship)
            {
                // Waves must not shake the aim
                waterLine = Mathf.Lerp(waterLine, CDLODTerrain.Instance.WaterLevel(t.position), 1f - Mathf.Exp(-Time.deltaTime));
                at.y = waterLine;
            }
            at = driverView ? t.TransformPoint(target.cockpit) : at + Vector3.up * (target.cameraHeight * Mathf.Max(zoom, 0.8f)) - aim * Vector3.forward * (target.cameraDistance * zoom);
            if (!driverView) at.y = Mathf.Max(at.y, CDLODTerrain.Instance.SurfaceHeight(at) + Mathf.Min(2.5f, target.cameraHeight));
            transform.SetPositionAndRotation(at, aim);
            return;
        }
        smooth = Quaternion.Slerp(smooth, Follow(), 1f - Mathf.Exp(-Time.deltaTime * 5f));
        Quaternion look = Quaternion.Euler(lookPitch, lookYaw, 0);
        if (driverView)
        {
            transform.SetPositionAndRotation(t.TransformPoint(target.cockpit), t.rotation * look);
            return;
        }
        Quaternion r = smooth * look;
        float d2 = target.cameraDistance * zoom, up = target.cameraHeight * zoom;
        Vector3 p = t.position + r * new Vector3(0, up, -d2);
        p.y = Mathf.Max(p.y, CDLODTerrain.Instance.SurfaceHeight(p) + Mathf.Min(2.5f, target.cameraHeight));
        transform.SetPositionAndRotation(p, Quaternion.LookRotation(t.position + r * new Vector3(0, target.cameraHeight * 0.5f, target.cameraDistance) - p, r * Vector3.up));
    }
}
