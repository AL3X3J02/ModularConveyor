using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class ConveyorBelt : MonoBehaviour
{
    public float speed = 0.8f; // metres per second

    Rigidbody body;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
    }

    void FixedUpdate()
    {
        Vector3 home = body.position;
        body.position = home - transform.forward * speed * Time.fixedDeltaTime;
        body.MovePosition(home);
    }
}