using System.Collections.Generic;
using UnityEngine;

/// A product on the line. Keeps count for the stats panel, and removes products that end up
/// somewhere they'll never move from again (on the floor, or piled on each other), so they don't pile up forever.
[RequireComponent(typeof(Rigidbody))]
public class Product : MonoBehaviour
{
    /// Every product in the scene right now.
    public static readonly List<Product> All = new List<Product>();

    /// Running totals since Play was pressed.
    public static int Spawned;
    public static int Delivered;
    public static int Dropped;

    [Tooltip("Seconds a product may sit still off the belts before it counts as dropped and disappears.")]
    public float restTimeout = 2f;

    [Tooltip("Seconds a delivered product stays in the bin before it disappears.")]
    public float deliveredLifetime = 1.5f;

    public bool IsFinished { get; private set; }

    Rigidbody body;
    bool touchingBelt;
    float restTime;

    // Static values survive between Play sessions when domain reload is turned off,
    // so reset them every time Play starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCounts()
    {
        All.Clear();
        Spawned = 0;
        Delivered = 0;
        Dropped = 0;
    }

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        Spawned++;
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    // Runs before each physics step. The collision messages after the step switch it back on.
    void FixedUpdate() => touchingBelt = false;

    void OnCollisionStay(Collision collision)
    {
        if (collision.collider.GetComponent<ConveyorBelt>() != null) touchingBelt = true;
    }

    void Update()
    {
        if (IsFinished) return;

        // Fell off the edge of the world.
        if (transform.position.y < -20f)
        {
            Drop();
            return;
        }

        // The clock runs whenever the product is off the belts:
        // at full speed when it's lying still, at half speed while it's still rolling or sliding.
        // So a resting product goes after 2 s, and a rolling can after 4 s.
        // Products queuing on a belt are touching it, so their clock stays at zero.
        bool still = body.linearVelocity.sqrMagnitude < 0.01f;
        if (touchingBelt) restTime = 0f;
        else restTime += Time.deltaTime * (still ? 1f : 0.5f);

        if (restTime > restTimeout) Drop();
    }

    /// Called by a bin when the product lands in it.
    public void Deliver()
    {
        if (IsFinished) return;
        IsFinished = true;
        Delivered++;
        Destroy(gameObject, deliveredLifetime); // let it land in the bin first
    }

    void Drop()
    {
        if (IsFinished) return;
        IsFinished = true;
        Dropped++;
        Destroy(gameObject);
    }
}