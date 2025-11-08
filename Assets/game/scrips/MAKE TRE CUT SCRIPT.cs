using System.Collections;
using UnityEngine;

[AddComponentMenu("World/Tree Cutter")]
public class MAKETRECUTSCRIPT : MonoBehaviour
{
    [Header("Fall / Cleanup Settings")]
    public float rigidbodyMass = 50f;
    public Vector3 initialVelocity = Vector3.zero;
    public float removeCollidersAfterSeconds = 2f;
    public float destroyAfterSeconds = 4f;

    private bool _activated = false;

    void OnMouseDown()
    {
        if (_activated) return;
        _activated = true;

        // Add wood to inventory when clicked
        if (Application.isPlaying)
        {
            InventoryToggle inv = FindObjectOfType<InventoryToggle>();
            if (inv != null)
            {
                inv.AddWood(100);
                Debug.Log("Added 100 wood to inventory!");
            }
            else
            {
                Debug.LogWarning("No InventoryToggle found in scene!");
            }
        }

        StartCoroutine(ActivateFallSequence());
    }

    private IEnumerator ActivateFallSequence()
    {
        // Add a Rigidbody so the tree can fall
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb == null)
            rb = gameObject.AddComponent<Rigidbody>();

        rb.mass = Mathf.Max(0.0001f, rigidbodyMass);
        rb.useGravity = true;
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // optional: add push direction when cut
        if (initialVelocity != Vector3.zero)
            rb.linearVelocity = initialVelocity;

        // remove colliders after delay
        if (removeCollidersAfterSeconds > 0f)
            StartCoroutine(RemoveCollidersAfterDelay(removeCollidersAfterSeconds));

        // destroy tree object after delay
        if (destroyAfterSeconds > 0f)
            Destroy(gameObject, destroyAfterSeconds);

        yield break;
    }

    private IEnumerator RemoveCollidersAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        Collider[] cols = GetComponentsInChildren<Collider>(true);
        foreach (var c in cols)
        {
            if (c != null)
                Destroy(c);
        }
    }
}
