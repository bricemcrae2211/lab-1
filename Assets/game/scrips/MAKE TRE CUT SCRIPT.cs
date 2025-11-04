using System.Collections;
using UnityEngine;

public class MAKETRECUTSCRIPT : MonoBehaviour
{
    [Header("Fall / cleanup settings")]
    [Tooltip("Mass assigned to the created Rigidbody.")]
    public float rigidbodyMass = 50f;

    [Tooltip("Initial linear velocity applied when the rigidbody is added.")]
    public Vector3 initialVelocity = Vector3.zero;

    [Tooltip("Seconds after click to remove all colliders on this object (and children).")]
    public float removeCollidersAfterSeconds = 5f;

    [Tooltip("Seconds after click to destroy the GameObject.")]
    public float destroyAfterSeconds = 20f;

    bool _activated;

    void OnMouseDown()
    {
        if (_activated) return;
        _activated = true;

        // Add wood to inventory immediately when tree is cut (only at runtime)
        if (Application.isPlaying)
        {
            var inv = FindObjectOfType<invintroy>();
            if (inv != null)
            {
                inv.AddWood(100); // add 100 wood
            }
        }

        StartCoroutine(ActivateFallSequence());
    }

    IEnumerator ActivateFallSequence()
    {
        // Add or reuse Rigidbody
        var rb = GetComponent<Rigidbody>();
        if (rb == null)
            rb = gameObject.AddComponent<Rigidbody>();

        rb.mass = Mathf.Max(0.0001f, rigidbodyMass);
        rb.useGravity = true;
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        // Ensure physics uses the mesh top as the effective center of mass so gravity looks correct.
        // We compute renderer bounds then put the center of mass near the top of the rendered mesh in local space.
        var rends = GetComponentsInChildren<Renderer>(true);
        if (rends != null && rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);

            // world-space top point of the mesh bounds
            Vector3 worldTop = new Vector3(b.center.x, b.max.y, b.center.z);

            // convert to Rigidbody local space (transform local)
            Vector3 localTop = transform.InverseTransformPoint(worldTop);

            // Move center slightly down from exact top so it's physically stable (90% toward top)
            float height = b.size.y;
            Vector3 localCenter = transform.InverseTransformPoint(b.center);
            Vector3 com = localCenter + Vector3.up * (height * 0.45f); // near top (0.5 would be exact top relative to center)
            rb.centerOfMass = com;
        }
        else
        {
            // fallback: try collider bounds
            var col = GetComponentInChildren<Collider>();
            if (col != null)
            {
                Bounds b = col.bounds;
                Vector3 worldTop = new Vector3(b.center.x, b.max.y, b.center.z);
                Vector3 localTop = transform.InverseTransformPoint(worldTop);
                Vector3 localCenter = transform.InverseTransformPoint(b.center);
                rb.centerOfMass = localCenter + Vector3.up * (b.size.y * 0.45f);
            }
            else
            {
                // no renderers/colliders: leave default center of mass
            }
        }

        // Allow rotation (no constraints) so tree falls/rotates naturally under gravity.
        rb.constraints = RigidbodyConstraints.None;

        // Apply optional initial velocity (world space)
        if (initialVelocity != Vector3.zero)
            rb.linearVelocity = initialVelocity;

        // Wake up physics immediately
        rb.WakeUp();

        // Schedule collider removal after configured delay
        if (removeCollidersAfterSeconds > 0f)
            StartCoroutine(RemoveCollidersAfterDelay(removeCollidersAfterSeconds));

        // Schedule destruction of the whole GameObject after configured delay
        if (destroyAfterSeconds > 0f)
            Destroy(gameObject, destroyAfterSeconds);

        // Prevent treeplanter from replanting at this quantized position:
        var planter = FindObjectOfType<treeplanter>();
        float snap = planter != null ? planter.placementSnap : 0.5f;
        long key = treeplanter.QuantizePosition(transform.position, snap);
        treeplanter.BlockKey(key);

        yield break;
    }

    IEnumerator RemoveCollidersAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);

        // Destroy all Colliders on the root and children (safe if any are already removed)
        var cols = GetComponentsInChildren<Collider>(true);
        foreach (var c in cols)
        {
            if (c != null)
                Destroy(c);
        }
    }
}