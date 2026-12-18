using System.Collections.Generic;
using UnityEngine;

/// Marks the root of a conveyor and remembers where products get on and off.
public class Conveyor : MonoBehaviour
{
    public Transform inPoint;
    public Transform outPoint;

    [Tooltip("Optional: a second exit on the side of the belt (the sorter's). Its blue arrow must point out of the belt.")]
    public Transform sideOutPoint;

    [Tooltip("Width of the belt in metres (the X size of the BeltSurface collider).")]
    public float beltWidth = 0.83f;

    [Tooltip("The side rails (GuideLeft and GuideRight). One gets switched off where a belt feeds in from the side.")]
    public GameObject[] sideRails;

    /// Every conveyor in the scene, so we never have to search the whole scene for them.
    public static readonly List<Conveyor> All = new List<Conveyor>();

    // How far past an end we look for another conveyor.
    const float ProbeDistance = 0.15f;

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    /// The way products travel along the floor, worked out from the In and Out markers.
    /// It doesn't depend on which way the prefab's root happens to face.
    public Vector3 Flow => Flat(outPoint.position - inPoint.position);

    /// True if nothing sits just past the end of this conveyor.
    public bool IsOutOpen() => !ConveyorBelow(outPoint.position + Flow * ProbeDistance);

    /// The way products leave through the side exit (the side marker's blue arrow, flattened).
    public Vector3 SideFlow => Flat(sideOutPoint.forward);

    /// True if this conveyor has a side exit and nothing sits just outside it.
    public bool IsSideOutOpen() =>
        sideOutPoint != null && !ConveyorBelow(sideOutPoint.position + SideFlow * ProbeDistance);

    /// True if nothing sits just before the start of this conveyor.
    public bool IsInOpen() => !ConveyorBelow(inPoint.position - Flow * ProbeDistance);

    /// Looks straight down through a point for anything else the player built (a conveyor or a bin).
    bool ConveyorBelow(Vector3 point)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(point + Vector3.up, Vector3.down, 3f))
        {
            Buildable other = hit.collider.GetComponentInParent<Buildable>();
            if (other != null && other.gameObject != gameObject) return true;
        }
        return false;
    }

    /// Editor helper: right-click the Conveyor component and pick this to slide In and Out
    /// to the very ends of the model, so neighbouring conveyors meet with no gap.
    /// Heights follow the belt's slope, so it works on inclines too.
    [ContextMenu("Fit In and Out to the ends of the model")]
    void FitEndsToModel()
    {
        Vector3 a = inPoint.position;
        Vector3 b = outPoint.position;
        Vector3 flow = Flat(b - a);
        float run = FlatDistance(a, b);
        float slope = run > 0.001f ? (b.y - a.y) / run : 0f; // metres up per metre along

        // How far the model reaches backwards and forwards along the flow, measured from In.
        float back = 0f, front = run;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is LineRenderer) continue; // skip helper lines such as the flow arrow
            Bounds box = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? box.min.x : box.max.x,
                    (i & 2) == 0 ? box.min.y : box.max.y,
                    (i & 4) == 0 ? box.min.z : box.max.z);
                Vector3 offset = corner - a;
                offset.y = 0f;
                float along = Vector3.Dot(offset, flow); // distance along the flow direction
                back = Mathf.Min(back, along);
                front = Mathf.Max(front, along);
            }
        }

#if UNITY_EDITOR
        UnityEditor.Undo.RecordObjects(new Object[] { inPoint, outPoint }, "Fit In and Out");
#endif
        inPoint.position = a + flow * back + Vector3.up * (slope * back);
        outPoint.position = a + flow * front + Vector3.up * (slope * front);
        Debug.Log($"{name}: In moved {-back:0.000} m back, Out moved {front - run:0.000} m forward.");
    }

    /// Distance ignoring height, because joined belts can be at slightly different heights.
    public static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    /// A direction with its up/down part removed.
    public static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.normalized;
    }
}