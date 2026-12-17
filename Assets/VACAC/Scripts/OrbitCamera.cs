using UnityEngine;
using UnityEngine.InputSystem;

/// Right-drag orbits, middle-drag or WASD pans, Q/E lowers/raises, mouse wheel zooms.
public class OrbitCamera : MonoBehaviour
{
    [Header("Start view")]
    public Vector3 target = Vector3.zero; // the point the camera looks at and circles around
    public float distance = 15f;
    public float yaw = 45f;               // angle around the target (left/right)
    public float pitch = 45f;             // angle above the floor (up/down)

    [Header("Limits")]
    public float minDistance = 2f;
    public float maxDistance = 60f;
    public float minPitch = -85f;
    public float maxPitch = 85f;

    [Header("Speeds")]
    public float orbitSpeed = 0.25f; // degrees per pixel the mouse moves
    public float panSpeed = 1f;      // keyboard pan, scaled by zoom
    public float zoomStep = 0.1f;    // 10% closer or further per wheel notch

    void LateUpdate()
    {
        Mouse mouse = Mouse.current;
        Keyboard kb = Keyboard.current;
        if (mouse == null || kb == null) return;

        float dt = Time.unscaledDeltaTime;
        Vector2 delta = mouse.delta.ReadValue();

        // Right-drag: orbit around the target
        if (mouse.rightButton.isPressed)
        {
            yaw += delta.x * orbitSpeed;
            pitch = Mathf.Clamp(pitch - delta.y * orbitSpeed, minPitch, maxPitch);
        }

        // "Forward" and "right" along the floor, from the camera's point of view
        Quaternion flat = Quaternion.Euler(0f, yaw, 0f);
        Vector3 forward = flat * Vector3.forward;
        Vector3 right = flat * Vector3.right;

        // Middle-drag: grab the floor and drag it
        if (mouse.middleButton.isPressed)
            target -= (right * delta.x + forward * delta.y) * distance * 0.0015f;

        // WASD / arrow keys: pan along the floor
        Vector3 move = Vector3.zero;
        if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += forward;
        if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move -= forward;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += right;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move -= right;
        target += move.normalized * panSpeed * distance * dt; // further away = faster, so it feels the same

        // Q / E: lower / raise the point the camera circles around (the Y axis)
        if (kb.qKey.isPressed) target.y -= panSpeed * distance * dt;
        if (kb.eKey.isPressed) target.y += panSpeed * distance * dt;

        // Mouse wheel: zoom
        float scroll = mouse.scroll.ReadValue().y;
        if (scroll != 0f)
        {
            float notches = Mathf.Abs(scroll) > 10f ? scroll / 120f : scroll; // some mice report 120 per notch
            distance = Mathf.Clamp(distance * Mathf.Pow(1f - zoomStep, notches), minDistance, maxDistance);
        }

        // Place the camera: start at the target, step back along the view direction
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
    }
}
