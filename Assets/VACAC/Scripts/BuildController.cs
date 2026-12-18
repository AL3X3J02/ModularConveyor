using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public class BuildController : MonoBehaviour
{
    [Tooltip("Conveyor prefabs. Keys 1-9 pick them in this order. The prefab's name is shown on screen.")]
    public GameObject[] conveyorPrefabs;

    public Camera cam;

    [Tooltip("See-through material for the preview.")]
    public Material ghostMaterial;

    [Tooltip("See-through material for the preview when it can't be placed (red).")]
    public Material blockedMaterial;

    [Tooltip("Material shown on a conveyor you're about to delete.")]
    public Material deleteHighlightMaterial;

    [Tooltip("Material for the flow arrow on the preview. Empty = ghost material.")]
    public Material arrowMaterial;

    [Tooltip("Placement grid in metres. 0 = no grid.")]
    public float gridSize = 0.25f;

    [Tooltip("How close (metres) a conveyor end must be to an open end to snap onto it.")]
    public float snapRadius = 1.5f;

    [Tooltip("Gap (metres) between the end of one belt and the side of the belt it turns onto. Tweak it live in Play mode.")]
    public float turnGap = 0.01f;

    [Tooltip("How much (metres) to shrink the overlap test on each side, so parts that only touch are allowed.")]
    public float overlapTolerance = 0.05f;

    [Tooltip("On-screen text that says what you're doing.")]
    public TMP_Text statusText;

    static readonly Key[] NumberKeys =
        { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };

    static readonly string[] CompassNames = { "North", "East", "South", "West" };


    enum Mode { Idle, Build, Delete }
    Mode mode = Mode.Idle;

    GameObject ghost;        // the see-through preview that follows the mouse
    int selected = -1;       // which prefab we're placing (-1 = none)
    float yaw;               // the way products should flow, chosen with R, in degrees
    Vector2 rightClickStart; // where the right button went down, to tell a click from a drag

    // The ghost's In/Out markers measured from its root, and its belt width.
    Vector3 ghostIn, ghostOut;
    float ghostWidth;
    bool ghostHasEnds;
    bool ghostIsBin;    // bins have no In/Out; they snap just past the open end of a line

    // How far below its root the ghost reaches (its feet), so free placement can stand it on the floor.
    float ghostFloorOffset;

    // Feeders hang over the start of a line. We need to know where the ghost's spawn point is.
    Feeder ghostFeeder;
    Vector3 ghostSpawnLocal;

    [Header("Feeders")]
    [Tooltip("How far along the belt from its start the feeder drops products, in metres.")]
    public float feederDropDistance = 0.4f;
    [Tooltip("How high above the belt the feeder's spawn point sits, in metres.")]
    public float feederDropHeight = 0.35f;

    // The ghost's trigger box (its whole volume), measured from its root, for the overlap test.
    Vector3 ghostBoxCenter, ghostBoxSize;
    bool ghostHasBox;

    // The ghost's own renderers (not the arrow), and whether they're currently painted red.
    Renderer[] ghostRenderers;
    bool ghostShowsBlocked;

    // Turns "products flow North" into the rotation this prefab's root needs for that,
    // so it works whichever way the model faces inside the prefab.
    Quaternion ghostFix = Quaternion.identity;

    // Result of the last snap search, used when placing.
    Conveyor snapPartner;      // the conveyor we're joining (null = not snapped)
    float snapEndHeight;       // height of the belt end we're joining (for the bin height check)
    bool snapIsTurn;           // joined at 90° rather than end to end
    bool snapPartnerReceives;  // true = products flow from the new piece into the partner

    // What the status text currently shows, so we only rewrite it when something changes.
    string shownSnapLabel = "";
    string shownProblem = "";
    float shownYaw = -1f;

    // The object currently painted red, and its real materials so we can put them back.
    Buildable hovered;
    Renderer[] hoveredRenderers;
    Material[][] hoveredOriginals;

    /// For the UI: which conveyor is being placed (-1 = none), and whether delete mode is on.
    public int SelectedIndex => selected;
    public bool IsDeleting => mode == Mode.Delete;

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

        // Right mouse: dragging orbits the camera, a quick click (no drag) stops building.
        if (mouse.rightButton.wasPressedThisFrame) rightClickStart = mouse.position.ReadValue();
        bool rightClick = mouse.rightButton.wasReleasedThisFrame &&
                          (mouse.position.ReadValue() - rightClickStart).sqrMagnitude < 25f; // moved under 5 px
        if (kb.escapeKey.wasPressedThisFrame || rightClick) Stop();

        // Clicks on buttons and sliders belong to the UI, not to the world behind them.
        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
        if (mode == Mode.Build) UpdateBuild(kb, mouse, ray, overUI);
        else if (mode == Mode.Delete) UpdateDelete(mouse, ray, overUI);
    }

    // ------------------------------------------------------------ build mode

    void UpdateBuild(Keyboard kb, Mouse mouse, Ray ray, bool overUI)
    {
        if (kb.rKey.wasPressedThisFrame) Rotate();

        if (!GroundPoint(ray, out Vector3 point)) return;

        // Where the piece would go on its own: on the grid, with products flowing the way you chose with R.
        Vector3 position = SnapToGrid(point);
        Quaternion facing = Quaternion.Euler(0f, yaw, 0f);

        // If one of its ends is near an open end, join that instead.
        bool snapped = TrySnap(ray, position, facing, out Vector3 snapPosition, out Quaternion snapFacing);
        if (snapped)
        {
            position = snapPosition;
            facing = snapFacing;
        }
        else
        {
            position.y = ghostFloorOffset; // stand its lowest point (the feet) on the floor
        }

        // The rotation the root needs so that products flow along 'facing'.
        Quaternion rotation = facing * ghostFix;
        ghost.transform.SetPositionAndRotation(position, rotation);

        // Can it go here? The conveyor we're snapping to is allowed to touch us.
        string problem = FindProblem(position, rotation, snapped ? snapPartner : null);
        SetGhostBlocked(problem != "");

        // Refresh the text only when something it shows has changed.
        string snapLabel = !snapped ? "" : snapIsTurn ? "Snapped: turn" : "Snapped";
        float facingYaw = facing.eulerAngles.y;
        if (snapLabel != shownSnapLabel || problem != shownProblem || !Mathf.Approximately(facingYaw, shownYaw))
        {
            shownSnapLabel = snapLabel;
            shownProblem = problem;
            shownYaw = facingYaw;
            UpdateStatus();
        }

        if (mouse.leftButton.wasPressedThisFrame && problem == "" && !overUI)
        {
            GameObject placed = Instantiate(conveyorPrefabs[selected], position, rotation);
            placed.name = conveyorPrefabs[selected].name; // "Flat Long" rather than "Flat Long(Clone)"
            Physics.SyncTransforms(); // make its colliders visible to raycasts right away

            // At a turn, open the side rail that faces the incoming belt.
            if (snapped && snapIsTurn)
            {
                Conveyor placedConveyor = placed.GetComponent<Conveyor>();
                if (snapPartnerReceives) OpenSideTowards(snapPartner, placedConveyor);
                else OpenSideTowards(placedConveyor, snapPartner);
            }
        }
    }

    /// Returns why the ghost can't go here, or "" if it can.
    string FindProblem(Vector3 position, Quaternion rotation, Conveyor allowedToTouch)
    {
        // A feeder only makes sense hanging over the start of a line.
        if (ghostFeeder != null && allowedToTouch == null)
            return "Move it over the start of a line (a free In)";

        if (!ghostHasBox) return "";

        // A bin has to sit lower than the belt it catches from, or products would hit its wall.
        if (ghostIsBin && allowedToTouch != null)
        {
            float binTop = ghostBoxCenter.y + ghostBoxSize.y * 0.5f;
            if (binTop > snapEndHeight - 0.02f)
                return "The bin is taller than the end of that belt";
        }

        // The ghost's box, moved to where the ghost would go, shrunk a little so touching is fine.
        Vector3 center = position + rotation * ghostBoxCenter;
        Vector3 halfSize = ghostBoxSize * 0.5f - Vector3.one * overlapTolerance;
        halfSize = Vector3.Max(halfSize, Vector3.one * 0.01f);

        foreach (Collider hit in Physics.OverlapBox(center, halfSize, rotation))
        {
            // Only things the player built count: not the floor, not products, not the piece we're joining.
            Buildable other = hit.GetComponentInParent<Buildable>();
            if (other == null) continue;
            if (allowedToTouch != null && other.gameObject == allowedToTouch.gameObject) continue;
            return "Overlaps " + other.name;
        }
        return "";
    }

    /// Paints the ghost red when it can't be placed and back to green when it can.
    void SetGhostBlocked(bool blocked)
    {
        if (blocked == ghostShowsBlocked || ghostRenderers == null) return;
        ghostShowsBlocked = blocked;

        Material material = blocked && blockedMaterial != null ? blockedMaterial : ghostMaterial;
        foreach (Renderer r in ghostRenderers)
            r.sharedMaterials = FilledWith(material, r.sharedMaterials.Length);
    }

    /// Looks for the nearest open end that one of the ghost's ends could join.
    /// 'facing' is the way products flow, not the root's rotation.
    bool TrySnap(Ray ray, Vector3 freePosition, Quaternion freeFacing, out Vector3 position, out Quaternion facing)
    {
        position = freePosition;
        facing = freeFacing;
        snapPartner = null;
        if (ghostIsBin) return TrySnapBin(freePosition, out position, out facing);
        if (ghostFeeder != null) return TrySnapFeeder(ray, out position, out facing);
        if (!ghostHasEnds) return false;

        Vector3 chosen = freeFacing * Vector3.forward; // the flow direction you picked with R

        Quaternion freeRotation = freeFacing * ghostFix;
        float bestDistance = snapRadius;

        foreach (Conveyor other in Conveyor.All)
        {
            // Our start onto one of their open exits (the end of the line, or a sorter's side exit).
            foreach (Exit exit in OpenExits(other))
            {
                // Where our start would be if the mouse were pointing at the height of their exit.
                Vector3 freeIn = HeldAtHeight(ray, freeRotation, ghostIn, exit.point.y);
                float d = Conveyor.FlatDistance(freeIn, exit.point);
                if (d < bestDistance && JoinAfter(exit, chosen, out Vector3 p, out Quaternion f, out bool turn))
                {
                    bestDistance = d;
                    position = p;
                    facing = f;
                    snapPartner = other;
                    snapEndHeight = exit.point.y;
                    snapIsTurn = turn;
                    snapPartnerReceives = false;
                }
            }

            // Our end onto the start of their line.
            if (other.IsInOpen())
            {
                Vector3 freeOut = HeldAtHeight(ray, freeRotation, ghostOut, other.inPoint.position.y);
                float d = Conveyor.FlatDistance(freeOut, other.inPoint.position);
                if (d < bestDistance && JoinBefore(other, chosen, out Vector3 p, out Quaternion f, out bool turn))
                {
                    bestDistance = d;
                    position = p;
                    facing = f;
                    snapPartner = other;
                    snapEndHeight = other.inPoint.position.y;
                    snapIsTurn = turn;
                    snapPartnerReceives = true;
                }
            }
        }

        if (snapPartner == null) return false;

        // The snap formula already puts the new belt level with the one it joins,
        // whether that's higher or lower than the floor.
        return true;
    }

    /// Feeders: hang the ghost over the nearest free start of a line, so its spawn point
    /// is a little way along the belt and a little above it.
    bool TrySnapFeeder(Ray ray, out Vector3 position, out Quaternion facing)
    {
        position = Vector3.zero;
        facing = Quaternion.identity;
        float bestDistance = snapRadius;

        foreach (Conveyor other in Conveyor.All)
        {
            if (!other.IsInOpen()) continue;

            // Where products should drop: along the belt from its start, following its slope on inclines.
            Vector3 start = other.inPoint.position;
            float run = Conveyor.FlatDistance(start, other.outPoint.position);
            float slope = run > 0.01f ? (other.outPoint.position.y - start.y) / run : 0f;
            Vector3 drop = start + other.Flow * feederDropDistance
                         + Vector3.up * (slope * feederDropDistance + feederDropHeight);

            if (FeederNear(drop)) continue; // this line already has one

            // Compare with where the mouse points at that height.
            Plane plane = new Plane(Vector3.up, drop);
            if (!plane.Raycast(ray, out float distanceAlongRay)) continue;
            float d = Conveyor.FlatDistance(ray.GetPoint(distanceAlongRay), drop);
            if (d >= bestDistance) continue;

            bestDistance = d;
            snapPartner = other;
            snapEndHeight = start.y;
            snapIsTurn = false;
            snapPartnerReceives = true;

            // Face along the belt, and put the root wherever it must be for the spawn point to land on 'drop'.
            facing = Quaternion.LookRotation(other.Flow);
            position = drop - facing * ghostSpawnLocal;
        }
        return snapPartner != null;
    }

    /// True if a placed feeder already drops products near this point.
    bool FeederNear(Vector3 point)
    {
        foreach (Feeder feeder in FindObjectsByType<Feeder>(FindObjectsSortMode.None))
        {
            if (!feeder.enabled || feeder == ghostFeeder || feeder.spawnPoint == null) continue; // skip the ghost
            if (Conveyor.FlatDistance(feeder.spawnPoint.position, point) < 0.3f) return true;
        }
        return false;
    }

    /// A place where products leave a conveyor: where it is, which way they go, and how wide the stream is.
    struct Exit
    {
        public Vector3 point;
        public Vector3 along;
        public float width;
    }

    /// Every open exit of a conveyor: the end of its belt, plus its side exit if it has one (the sorter).
    static IEnumerable<Exit> OpenExits(Conveyor c)
    {
        if (c.IsOutOpen())
            yield return new Exit { point = c.outPoint.position, along = c.Flow, width = c.beltWidth };
        if (c.IsSideOutOpen())
            yield return new Exit { point = c.sideOutPoint.position, along = c.SideFlow, width = c.beltWidth };
    }

    /// Bins: find the nearest open exit and sit the bin on the floor just past it.
    bool TrySnapBin(Vector3 mousePoint, out Vector3 position, out Quaternion facing)
    {
        position = mousePoint;
        facing = Quaternion.identity;
        float bestDistance = snapRadius;

        foreach (Conveyor other in Conveyor.All)
            foreach (Exit exit in OpenExits(other))
            {
                float d = Conveyor.FlatDistance(mousePoint, exit.point);
                if (d >= bestDistance) continue;

                bestDistance = d;
                snapPartner = other;
                snapEndHeight = exit.point.y;
                snapIsTurn = false;
                snapPartnerReceives = false;

                // Face the way products leave, with the bin's near wall just past the exit.
                facing = Quaternion.LookRotation(exit.along);
                Vector3 spot = exit.point + exit.along * (ghostBoxSize.z * 0.5f + 0.05f);
                Vector3 boxOffset = facing * new Vector3(ghostBoxCenter.x, 0f, ghostBoxCenter.z);
                position = new Vector3(spot.x - boxOffset.x, 0f, spot.z - boxOffset.z);
            }
        return snapPartner != null;
    }

    /// Where one of the ghost's ends would be if you held the ghost under the mouse
    /// with that end raised to 'endHeight'. Raised ends are aimed at directly, not at the floor below them.
    static Vector3 HeldAtHeight(Ray ray, Quaternion rotation, Vector3 localEnd, float endHeight)
    {
        Vector3 end = rotation * localEnd;
        float rootHeight = endHeight - end.y;
        Plane plane = new Plane(Vector3.up, new Vector3(0f, rootHeight, 0f));
        if (!plane.Raycast(ray, out float distance)) return new Vector3(float.MaxValue, 0f, float.MaxValue);
        return ray.GetPoint(distance) + end;
    }

    /// Places the ghost after an exit (products leaving it flow into us). False if we'd face back into the line.
    bool JoinAfter(Exit exit, Vector3 chosen, out Vector3 position, out Quaternion facing, out bool turn)
    {
        Vector3 end = exit.point;
        Vector3 along = exit.along;             // the way their products travel
        float dot = Vector3.Dot(chosen, along); // 1 = same way, 0 = sideways, -1 = opposite

        position = Vector3.zero;
        facing = Quaternion.identity;
        turn = false;
        if (dot < -0.5f) return false;

        turn = dot < 0.5f;
        Vector3 dir = turn ? Conveyor.Flat(chosen) : along;
        facing = Quaternion.LookRotation(dir);

        // Straight: our start sits on their end.
        // Turn: we run across the end of their belt, starting behind its far edge,
        // so everything coming off their belt lands on ours.
        Vector3 start = turn
            ? end + along * (ghostWidth * 0.5f + turnGap) - dir * (exit.width * 0.5f + turnGap)
            : end;

        position = start - (facing * ghostFix) * ghostIn;
        return true;
    }

    /// Places the ghost before 'downstream' (our products flow into it). False if we'd face back into the line.
    bool JoinBefore(Conveyor downstream, Vector3 chosen, out Vector3 position, out Quaternion facing, out bool turn)
    {
        Vector3 start = downstream.inPoint.position;
        Vector3 along = downstream.Flow;
        float dot = Vector3.Dot(chosen, along);

        position = Vector3.zero;
        facing = Quaternion.identity;
        turn = false;
        if (dot < -0.5f) return false;

        turn = dot < 0.5f;
        Vector3 dir = turn ? Conveyor.Flat(chosen) : along;
        facing = Quaternion.LookRotation(dir);

        // The same layout as JoinAfter, worked out from the other belt's point of view.
        Vector3 end = turn
            ? start - dir * (downstream.beltWidth * 0.5f + turnGap) + along * (ghostWidth * 0.5f + turnGap)
            : start;

        position = end - (facing * ghostFix) * ghostOut;
        return true;
    }

    /// Switches off the receiving belt's side rail that faces the belt feeding it.
    static void OpenSideTowards(Conveyor receiver, Conveyor feeder)
    {
        if (receiver == null || feeder == null || receiver.sideRails == null) return;

        GameObject nearest = null;
        float nearestDistance = float.MaxValue;
        foreach (GameObject rail in receiver.sideRails)
        {
            if (rail == null) continue;
            float d = Vector3.Distance(rail.transform.position, feeder.outPoint.position);
            if (d < nearestDistance)
            {
                nearest = rail;
                nearestDistance = d;
            }
        }
        if (nearest != null) nearest.SetActive(false);
    }

    public void Select(int index)
    {
        Stop();
        selected = index;
        mode = Mode.Build;
        ghost = MakeGhost(conveyorPrefabs[index]);

        // Remember where its ends are relative to its root (worked out once, used every frame).
        Conveyor c = ghost.GetComponent<Conveyor>();
        ghostHasEnds = c != null && c.inPoint != null && c.outPoint != null;
        ghostIsBin = ghost.GetComponentInChildren<CollectionBin>(true) != null;

        // Measure how far the model reaches below its root. Prefabs whose root sits at belt height
        // would otherwise be placed with their legs underground.
        float lowest = float.MaxValue;
        foreach (Renderer r in ghost.GetComponentsInChildren<Renderer>())
            if (!(r is LineRenderer)) lowest = Mathf.Min(lowest, r.bounds.min.y); // skip the flow arrow
        ghostFloorOffset = lowest < float.MaxValue ? ghost.transform.position.y - lowest : 0f;
        ghostFeeder = ghost.GetComponentInChildren<Feeder>(true);
        if (ghostFeeder != null && ghostFeeder.spawnPoint != null)
            ghostSpawnLocal = ghost.transform.InverseTransformPoint(ghostFeeder.spawnPoint.position);
        else
            ghostFeeder = null;
        ghostFix = Quaternion.identity;
        if (ghostHasEnds)
        {
            ghostIn = ghost.transform.InverseTransformPoint(c.inPoint.position);
            ghostOut = ghost.transform.InverseTransformPoint(c.outPoint.position);
            ghostWidth = c.beltWidth;

            // Which way products flow inside the prefab, and the turn that undoes it.
            Vector3 localFlow = Conveyor.Flat(ghostOut - ghostIn);
            ghostFix = Quaternion.Inverse(Quaternion.LookRotation(localFlow));
        }

        // The trigger box on the root covers the whole conveyor: that's what we test for overlaps.
        BoxCollider box = ghost.GetComponent<BoxCollider>();
        ghostHasBox = box != null;
        if (ghostHasBox)
        {
            ghostBoxCenter = box.center;
            ghostBoxSize = box.size;
        }

        shownYaw = -1f; // force a status refresh
        shownProblem = "";
        UpdateStatus();
    }

    // ------------------------------------------------------------ delete mode

    void UpdateDelete(Mouse mouse, Ray ray, bool overUI)
    {
        Buildable target = overUI ? null : BuildableUnderMouse(ray);
        SetHovered(target);

        if (target != null && mouse.leftButton.wasPressedThisFrame)
        {
            SetHovered(null);
            Destroy(target.gameObject);
        }
    }

    public void StartDeleting()
    {
        Stop();
        mode = Mode.Delete;
        UpdateStatus();
    }

    /// Turns the next conveyor 90° clockwise. Used by the R key and the toolbar button.
    public void Rotate() => yaw = (yaw + 90f) % 360f;

    Buildable BuildableUnderMouse(Ray ray)
    {
        // The ray may pass through products first, so check everything it hits and keep the nearest buildable.
        Buildable closest = null;
        float closestDistance = float.MaxValue;
        foreach (RaycastHit hit in Physics.RaycastAll(ray, 500f))
        {
            Buildable buildable = hit.collider.GetComponentInParent<Buildable>();
            if (buildable != null && hit.distance < closestDistance)
            {
                closest = buildable;
                closestDistance = hit.distance;
            }
        }
        return closest;
    }

    // Paints one object red and restores the previous one.
    void SetHovered(Buildable target)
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

    public void Stop()
    {
        SetHovered(null); // never leave something red
        if (ghost != null) Destroy(ghost);
        ghost = null;
        ghostRenderers = null;
        selected = -1;
        snapPartner = null;
        mode = Mode.Idle;
        UpdateStatus();
    }

    void UpdateStatus()
    {
        if (statusText == null) return;
        switch (mode)
        {
            case Mode.Build:
                string snap = shownProblem != ""
                    ? $"   <color=#FF5544><b>Can't place: {shownProblem}</b></color>"
                    : shownSnapLabel == "" ? "" : $"   <color=#55FF77><b>{shownSnapLabel}</b></color>";
                statusText.text =
                    $"Placing: <b>{conveyorPrefabs[selected].name}</b>   Facing: <b>{Compass(shownYaw)} ({Mathf.Max(0f, shownYaw):0}°)</b>{snap}\n" +
                    "Click to place   R rotate (sideways next to an end = turn)   Esc stop";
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
    static string Compass(float degrees) => CompassNames[Mathf.RoundToInt(Mathf.Max(0f, degrees) / 90f) % 4];

    GameObject MakeGhost(GameObject prefab)
    {
        GameObject g = Instantiate(prefab);
        g.name = "Ghost";

        // A preview must not take part in physics or run any logic.
        foreach (Collider c in g.GetComponentsInChildren<Collider>()) c.enabled = false;
        foreach (MonoBehaviour b in g.GetComponentsInChildren<MonoBehaviour>()) b.enabled = false;

        // Paint every part with the see-through material, and remember them for turning red later.
        ghostRenderers = g.GetComponentsInChildren<Renderer>();
        ghostShowsBlocked = false;
        foreach (Renderer r in ghostRenderers)
        {
            r.sharedMaterials = FilledWith(ghostMaterial, r.sharedMaterials.Length);
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        AddFlowArrow(g); // after collecting the renderers, so the arrow keeps its own colour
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