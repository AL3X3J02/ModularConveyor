using System.Collections.Generic;
using UnityEngine;

/// A product on the line. Keeps count of products for the stats panel and
/// removes products that fall onto the floor, so they don't pile up forever.
public class Product : MonoBehaviour
{
    /// Every product in the scene right now.
    public static readonly List<Product> All = new List<Product>();

    /// Running totals since Play was pressed.
    public static int Spawned;
    public static int Dropped;

    [Tooltip("Seconds lying on the floor before a product counts as dropped and disappears.")]
    public float floorTimeout = 2f;

    bool onFloor;
    float floorTime;
    bool dropped;

    // Static values survive between Play sessions when domain reload is turned off,
    // so reset them every time Play starts.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCounts()
    {
        All.Clear();
        Spawned = 0;
        Dropped = 0;
    }

    void Awake() => Spawned++;
    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Update()
    {
        // Fell off the edge of the world.
        if (transform.position.y < -20f)
        {
            Drop();
            return;
        }

        // Lying on the floor for too long.
        floorTime = onFloor ? floorTime + Time.deltaTime : 0f;
        if (floorTime > floorTimeout) Drop();
    }

    void OnCollisionEnter(Collision collision)
    {
        if (collision.collider.CompareTag("Floor")) onFloor = true;
    }

    void OnCollisionExit(Collision collision)
    {
        if (collision.collider.CompareTag("Floor")) onFloor = false;
    }

    void Drop()
    {
        if (dropped) return;
        dropped = true;
        Dropped++;
        Destroy(gameObject);
    }
}