using UnityEngine;

/// Goes on the bin's "Catcher": a trigger box inside the bin.
/// Any product that falls in counts as delivered.
public class CollectionBin : MonoBehaviour
{
    [Tooltip("How many products this bin has caught.")]
    public int caught;

    void OnTriggerEnter(Collider other)
    {
        // The collider that entered may be a child of the product, so look on its rigidbody.
        if (other.attachedRigidbody == null) return;
        Product product = other.attachedRigidbody.GetComponent<Product>();
        if (product == null || product.IsFinished) return;

        caught++;
        product.Deliver();
    }
}
