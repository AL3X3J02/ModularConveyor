using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public class BuildController : MonoBehaviour
{
    [Tooltip("Conveyor prefabs. Keys 1-9 pick them in this order. The prefab's name is shown on screen.")]
    public GameObject[] conveyorPrefabs;

    public Camera cam;

    [Tooltip("See-through material for the preview.")]
    public Material ghostMaterial;

    [Tooltip("Material shown on a conveyor you're about to delete.")]
    public Material deleteHighlightMaterial;

    [Tooltip("Material for the flow arrow on the preview. Empty = ghost material.")]
    public Material arrowMaterial;

    [Tooltip("Placement grid in metres. 0 = no grid.")]
    public float gridSize = 0.25f;

    [Tooltip("On-screen text that says what you're doing.")]
    public TMP_Text statusText;

    static readonly Key[] NumberKeys =
        { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };

    static readonly string[] CompassNames = { "North", "East", "South", "West" };

    enum Mode { Idle, Build, Delete }
    Mode mode = Mode.Idle;

    GameObject ghost;   // the see-through preview that follows the mouse
    int selected = -1;  // which prefab we're placing (-1 = none)
    float yaw;          // rotation around the vertical axis, in degrees

    // The conveyor currently painted red, and its real materials so we can put them back.
    Conveyor hovered;
    Renderer[] hoveredRenderers;
    Material[][] hoveredOriginals;

    void Start() => UpdateStatus();

    void Update()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        // Switch modes
        for (int i = 0; i < conveyorPrefabs.Length && i < NumberKeys.Length; i++)
            if (kb[NumberKeys[i]].wasPressedThisFrame) Select(i);
        if (kb.xKey.wasPressedThisFrame) StartDeleting();
        if (kb.escapeKey.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame) Stop();

        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        if (mode == Mode.Build) UpdateBuild(kb, mouse, ray);
        else if (mode == Mode.Delete) UpdateDelete(mouse, ray);
    }

    // ------------------------------------------------------------ build mode

    void UpdateBuild(Keyboard kb, Mouse mouse, Ray ray)
    {
        if (kb.rKey.wasPressedThisFrame)
        {
            yaw = (yaw + 90f) % 360f;
            UpdateStatus(); // show the new direction
        }

        if (!GroundPoint(ray, out Vector3 point)) return;
        Vector3 position = SnapToGrid(point);
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        ghost.transform.SetPositionAndRotation(position, rotation);

        if (mouse.leftButton.wasPressedThisFrame)
            Instantiate(conveyorPrefabs[selected], position, rotation);
    }

    void Select(int index)
    {
        Stop();
        selected = index;
        mode = Mode.Build;
        ghost = MakeGhost(conveyorPrefabs[index]);
        UpdateStatus();
    }

    // ------------------------------------------------------------ delete mode

    void UpdateDelete(Mouse mouse, Ray ray)
    {
        Conveyor target = ConveyorUnderMouse(ray);
        SetHovered(target);

        if (target != null && mouse.leftButton.wasPressedThisFrame)
        {
            SetHovered(null);
            Destroy(target.gameObject);
        }
    }

    void StartDeleting()
    {
        Stop();
        mode = Mode.Delete;
        UpdateStatus();
    }

    Conveyor ConveyorUnderMouse(Ray ray)
    {
        // The ray may pass through products first, so check everything it hits and keep the nearest conveyor.
        Conveyor closest = null;
        float closestDistance = float.MaxValue;
        foreach (RaycastHit hit in Physics.RaycastAll(ray, 500f))
        {
            Conveyor conveyor = hit.collider.GetComponentInParent<Conveyor>();
            if (conveyor != null && hit.distance < closestDistance)
            {
                closest = conveyor;
                closestDistance = hit.distance;
            }
        }
        return closest;
    }

    // Paints one conveyor red and restores the previous one.
    void SetHovered(Conveyor target)
    {
        if (target == hovered) return;

        // Give the previously highlighted conveyor its own materials back.
        if (hovered != null)
            for (int i = 0; i < hoveredRenderers.Length; i++)
                if (hoveredRenderers[i] != null) hoveredRenderers[i].sharedMaterials = hoveredOriginals[i];

        hovered = target;
        if (hovered == null) return;

        // Remember this conveyor's materials, then paint it red.
        hoveredRenderers = hovered.GetComponentsInChildren<Renderer>();
        hoveredOriginals = new Material[hoveredRenderers.Length][];
        for (int i = 0; i < hoveredRenderers.Length; i++)
        {
            hoveredOriginals[i] = hoveredRenderers[i].sharedMaterials;
            hoveredRenderers[i].sharedMaterials = FilledWith(deleteHighlightMaterial, hoveredOriginals[i].Length);
        }
    }

    // ------------------------------------------------------------ shared

    void Stop()
    {
        SetHovered(null); // never leave something red
        if (ghost != null) Destroy(ghost);
        ghost = null;
        selected = -1;
        mode = Mode.Idle;
        UpdateStatus();
    }

    void UpdateStatus()
    {
        if (statusText == null) return;
        switch (mode)
        {
            case Mode.Build:
                statusText.text =
                    $"Placing: <b>{conveyorPrefabs[selected].name}</b>   Facing: <b>{Compass(yaw)} ({yaw:0}°)</b>\n" +
                    "Click to place   R rotate   Esc stop";
                break;
            case Mode.Delete:
                statusText.text = "<b><color=#FF5544>Delete mode</color></b>\nClick a conveyor to remove it   Esc stop";
                break;
            default:
                statusText.text = $"Press 1-{conveyorPrefabs.Length} to pick a conveyor   X to delete";
                break;
        }
    }

    // 0° = North (+Z), 90° = East (+X), and so on.
    static string Compass(float degrees) => CompassNames[Mathf.RoundToInt(degrees / 90f) % 4];

    GameObject MakeGhost(GameObject prefab)
    {
        GameObject g = Instantiate(prefab);
        g.name = "Ghost";

        // A preview must not take part in physics or run any logic.
        foreach (Collider c in g.GetComponentsInChildren<Collider>()) c.enabled = false;
        foreach (MonoBehaviour b in g.GetComponentsInChildren<MonoBehaviour>()) b.enabled = false;

        // Paint every part with the see-through material.
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>())
        {
            r.sharedMaterials = FilledWith(ghostMaterial, r.sharedMaterials.Length);
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        AddFlowArrow(g); // after painting, so the arrow keeps its own material
        return g;
    }

    // Draws an arrow from In to Out, showing which way products will travel.
    void AddFlowArrow(GameObject target)
    {
        Conveyor conveyor = target.GetComponent<Conveyor>();
        if (conveyor == null || conveyor.inPoint == null || conveyor.outPoint == null) return;

        // Points in the ghost's own space, so the arrow moves and turns with it.
        Transform t = target.transform;
        Vector3 lift = Vector3.up * 0.08f;
        Vector3 start = t.InverseTransformPoint(conveyor.inPoint.position) + lift;
        Vector3 end = t.InverseTransformPoint(conveyor.outPoint.position) + lift;
        Vector3 dir = (end - start).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
        const float head = 0.3f;

        LineRenderer line = new GameObject("Flow Arrow").AddComponent<LineRenderer>();
        line.transform.SetParent(t, false);
        line.useWorldSpace = false;
        line.positionCount = 5;
        line.SetPositions(new[]
        {
            start, end,                                   // shaft
            end - dir * head + side * head * 0.6f, end,   // left wing, back to the tip
            end - dir * head - side * head * 0.6f,        // right wing
        });
        line.startWidth = line.endWidth = 0.05f;
        line.numCornerVertices = 2;
        line.sharedMaterial = arrowMaterial != null ? arrowMaterial : ghostMaterial;
        line.shadowCastingMode = ShadowCastingMode.Off;
    }

    static Material[] FilledWith(Material material, int count)
    {
        Material[] result = new Material[count];
        for (int i = 0; i < count; i++) result[i] = material;
        return result;
    }

    static bool GroundPoint(Ray ray, out Vector3 point)
    {
        Plane ground = new Plane(Vector3.up, Vector3.zero);
        if (ground.Raycast(ray, out float distance))
        {
            point = ray.GetPoint(distance);
            return true;
        }
        point = Vector3.zero;
        return false;
    }

    Vector3 SnapToGrid(Vector3 p)
    {
        if (gridSize <= 0f) return p;
        p.x = Mathf.Round(p.x / gridSize) * gridSize;
        p.z = Mathf.Round(p.z / gridSize) * gridSize;
        return p;
    }
}
