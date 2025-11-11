using UnityEngine;

/// <summary>
/// Simple health component for trees. Call ApplyDamage(amount) to damage the tree.
/// When health reaches zero it triggers MAKETRECUTSCRIPT.TriggerFallAndReward() on the same GameObject.
/// </summary>
[DisallowMultipleComponent]
public class TreeHealth : MonoBehaviour
{
    [Tooltip("Maximum health for this tree.")]
    public int maxHealth = 100;

    int _curHealth;
    bool _dead = false;

    void Start()
    {
        _curHealth = Mathf.Max(0, maxHealth);
    }

    public void ApplyDamage(int amount)
    {
        if (_dead) return;
        _curHealth -= Mathf.Max(0, amount);
        if (_curHealth <= 0)
        {
            _dead = true;
            Die();
        }
    }

    void Die()
    {
        // Trigger existing tree cutter behaviour if present
        var cutter = GetComponent<MAKETRECUTSCRIPT>();
        if (cutter != null)
        {
            cutter.TriggerFallAndReward();
            return;
        }

        // Fallback: emulate basic fall if MAKETRECUTSCRIPT missing
        var rb = GetComponent<Rigidbody>() ?? gameObject.AddComponent<Rigidbody>();
        rb.mass = 50f;
        rb.useGravity = true;
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        Destroy(gameObject, 5f);
    }

    // Optional: expose current health
    public int CurrentHealth => _curHealth;
}