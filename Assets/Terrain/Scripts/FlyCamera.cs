using UnityEngine;
using UnityEngine.InputSystem;

// WASD move, Q/E down/up, hold right mouse to look, scroll to change speed, Shift for 5x.
public class FlyCamera : MonoBehaviour
{
    public CDLODTerrain terrain;
    public float speed = 200f;
    public float minClearance = 3f;
    public float startClearance = 350f;
    float yaw, pitch;

    void Start()
    {
        Vector3 e = transform.eulerAngles;
        yaw = e.y; pitch = Mathf.DeltaAngle(0, e.x);
        Vector3 p = transform.position;
        p.y = terrain.GroundHeight(p) + startClearance;
        transform.position = p;
    }

    void Update()
    {
        var kb = Keyboard.current; var mouse = Mouse.current;
        if (kb != null)
        {
            var move = new Vector3(
                kb.dKey.ReadValue() - kb.aKey.ReadValue(),
                kb.eKey.ReadValue() - kb.qKey.ReadValue(),
                kb.wKey.ReadValue() - kb.sKey.ReadValue());
            float s = speed * (kb.leftShiftKey.isPressed ? 5f : 1f);
            transform.position += transform.rotation * move * (s * Time.deltaTime);
        }
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0) speed = Mathf.Clamp(speed * (scroll > 0 ? 1.25f : 0.8f), 5f, 20000f);
            if (mouse.rightButton.isPressed)
            {
                Vector2 d = mouse.delta.ReadValue() * 0.12f;
                yaw += d.x; pitch = Mathf.Clamp(pitch - d.y, -89f, 89f);
                transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            }
        }
        Vector3 p = transform.position;
        p.y = Mathf.Max(p.y, terrain.GroundHeight(p) + minClearance);
        transform.position = p;
    }
}
