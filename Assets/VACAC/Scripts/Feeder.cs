using UnityEngine;

public class Feeder : MonoBehaviour
{
    [Tooltip("Product prefabs to choose from at random.")]
    public GameObject[] products;

    [Tooltip("Seconds between drops.")]
    public float interval = 2f;

    [Tooltip("Where products appear. Put it a little above the belt.")]
    public Transform spawnPoint;

    [Tooltip("Don't drop while a product is still this close to the spawn point.")]
    public float clearRadius = 0.3f;

    float timer;

    void Update()
    {
        timer += Time.deltaTime;
        if (timer < interval) return;     // not time yet
        if (!DropZoneClear()) return;     // time, but blocked: try again next frame
        timer = 0f;
        Spawn();
    }

    void Spawn()
    {
        if (products == null || products.Length == 0) return;

        GameObject prefab = products[Random.Range(0, products.Length)];
        ConveyorBelt belt = FindBeltBelow();

        Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        GameObject product = Instantiate(prefab, spawnPoint.position, rotation);

        // Match the belt's speed so the product isn't jerked when it lands.
        Rigidbody body = product.GetComponent<Rigidbody>();
        if (body != null && belt != null)
            body.linearVelocity = belt.transform.forward * belt.speed;
    }

    ConveyorBelt FindBeltBelow()
    {
        // Look straight down and return the first belt we hit, skipping anything else (like products).
        foreach (RaycastHit hit in Physics.RaycastAll(spawnPoint.position, Vector3.down, 3f))
        {
            ConveyorBelt belt = hit.collider.GetComponent<ConveyorBelt>();
            if (belt != null) return belt;
        }
        return null;
    }

    bool DropZoneClear()
    {
        foreach (Collider c in Physics.OverlapSphere(spawnPoint.position, clearRadius))
        {
            Rigidbody rb = c.attachedRigidbody;
            if (rb != null && !rb.isKinematic) return false; // a product is still here
        }
        return true;
    }
}