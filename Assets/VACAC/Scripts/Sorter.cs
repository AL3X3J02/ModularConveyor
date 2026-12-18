using System.Collections;
using UnityEngine;

/// Goes on the sorter's Scanner: a trigger box across the belt, in front of the pusher.
/// When a product of the chosen kind passes, the pusher arm shoves it off the side of the belt.
/// Everything else carries straight on.
public class Sorter : MonoBehaviour
{
    [Tooltip("Which products get pushed off the side.")]
    public Product.Kind pushKind = Product.Kind.Can;

    [Tooltip("The pusher arm: a cube with a kinematic Rigidbody beside the belt. Its red arrow (X) points across the belt.")]
    public Rigidbody pusher;

    [Tooltip("How far the pusher travels across the belt, in metres.")]
    public float pushDistance = 0.9f;

    [Tooltip("Seconds between the scan and the push, so the product has reached the pusher. About: distance from scanner to pusher ÷ belt speed.")]
    public float pushDelay = 0.5f;

    [Tooltip("Seconds to push out, and to pull back.")]
    public float pushTime = 0.2f;
    public float returnTime = 0.4f;

    [Header("Status light (optional)")]
    public Renderer statusLight;
    public Color idleColor = new Color(0.3f, 0.3f, 0.3f);
    public Color pushColor = new Color(1f, 0.55f, 0.1f);
    public Color passColor = new Color(0.2f, 0.9f, 0.3f);

    public int Pushed { get; private set; }
    public int Passed { get; private set; }

    Vector3 restLocal;  // where the pusher waits, relative to its parent
    Vector3 pushLocal;  // where it reaches when fully out
    int waiting;        // products scanned but not yet pushed
    bool pushing;
    Product lastScanned;

    void Start()
    {
        pusher.isKinematic = true;
        pusher.useGravity = false;

        // Work in the parent's space, so it works wherever and however the sorter is placed.
        restLocal = pusher.transform.localPosition;
        pushLocal = restLocal + pusher.transform.localRotation * Vector3.right * pushDistance;
        SetLight(idleColor);
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.attachedRigidbody == null) return;
        Product product = other.attachedRigidbody.GetComponent<Product>();

        // A product can have several colliders: only react to it once.
        if (product == null || product == lastScanned) return;
        lastScanned = product;

        if (product.kind == pushKind)
        {
            Pushed++;
            waiting++;
            if (!pushing) StartCoroutine(PushLoop());
        }
        else
        {
            Passed++;
            if (!pushing) StartCoroutine(Flash(passColor));
        }
    }

    IEnumerator PushLoop()
    {
        pushing = true;
        SetLight(pushColor);
        while (waiting > 0)
        {
            waiting--;
            yield return new WaitForSeconds(pushDelay);
            yield return MovePusher(restLocal, pushLocal, pushTime);
            yield return MovePusher(pushLocal, restLocal, returnTime);
        }
        SetLight(idleColor);
        pushing = false;
    }

    /// Slides the pusher between two positions. MovePosition on a kinematic Rigidbody
    /// lets physics push the product out of the way, instead of teleporting through it.
    IEnumerator MovePusher(Vector3 fromLocal, Vector3 toLocal, float duration)
    {
        Transform parent = pusher.transform.parent;
        for (float t = 0f; t < duration; t += Time.fixedDeltaTime)
        {
            float eased = Mathf.SmoothStep(0f, 1f, t / duration); // gentle start and stop
            pusher.MovePosition(parent.TransformPoint(Vector3.Lerp(fromLocal, toLocal, eased)));
            yield return new WaitForFixedUpdate();
        }
        pusher.MovePosition(parent.TransformPoint(toLocal));
        yield return new WaitForFixedUpdate();
    }

    IEnumerator Flash(Color color)
    {
        SetLight(color);
        yield return new WaitForSeconds(0.3f);
        if (!pushing) SetLight(idleColor);
    }

    void SetLight(Color color)
    {
        if (statusLight != null) statusLight.material.color = color;
    }
}