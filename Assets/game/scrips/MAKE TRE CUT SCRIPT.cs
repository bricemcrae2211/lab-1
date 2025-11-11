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

    [Header("Reward")]
    public int woodAmount = 100;

    private bool _activated = false;

    void OnMouseDown()
    {
        // Keep existing editor/legacy behavior but route through public API so TreeHealth can trigger same result.
        TriggerFallAndReward();
    }

    // Public API so other scripts (TreeHealth) can inflict damage and cause the tree to fall.
    // This will only activate the fall/reward when a TreeHealth component is present and indicates the tree is dead.
    public void TriggerFallAndReward()
    {
        if (_activated) return;

        // Require TreeHealth and only proceed when health is zero (dead).
        var th = GetComponent<TreeHealth>();
        if (th == null)
        {
            // No health component -> do nothing (explicitly do NOT add Rigidbody)
            Debug.LogWarning($"{name}: TriggerFallAndReward called but no TreeHealth attached � ignoring.");
            return;
        }

        if (th.CurrentHealth > 0)
        {
            // Tree still alive -> do nothing
            Debug.Log($"{name}: TriggerFallAndReward called but tree still has health ({th.CurrentHealth}) � ignoring.");
            return;
        }

        // At this point tree is dead -> run once
        _activated = true;

        // Add wood to inventory when cut / finished
        if (Application.isPlaying)
        {
            InventoryToggle inv = FindObjectOfType<InventoryToggle>();
            if (inv != null)
            {
                inv.AddWood(woodAmount);
                Debug.Log($"Added {woodAmount} wood to inventory!");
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