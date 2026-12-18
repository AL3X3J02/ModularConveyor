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

    /// What kind of product this is. The sorter reads it.
    public enum Kind { Box, Can }

    [Tooltip("What this product is. The sorter uses it to decide where it goes.")]
    public Kind kind;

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

        // Not on a belt and not moving: on the floor, or stuck on top of other products.
        // (Products queuing on a belt are touching it, so they never count.)
        bool still = body.linearVelocity.sqrMagnitude < 0.01f;
        restTime = !touchingBelt && still ? restTime + Time.deltaTime : 0f;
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