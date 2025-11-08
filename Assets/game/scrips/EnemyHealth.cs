
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class EnemyHealth : MonoBehaviour
{
    [Header("Health")]
    [Tooltip("Initial health for this enemy. Set per-enemy in the Inspector.")]
    public int health = 100;

    // Optional: called when enemy dies
    public System.Action<EnemyHealth> OnDeath;

    /// <summary>
    /// Apply damage to this enemy. If health <= 0 the enemy is destroyed.
    /// </summary>
    public void ApplyDamage(int damage)
    {
        if (damage <= 0) return;

        health -= damage;
        Debug.Log($"{name} took {damage} damage. Health now {health}.");

        if (health <= 0)
            Die();
    }

    /// <summary>
    /// Apply a random damage amount in [minDamage, maxDamage].
    /// </summary>
    public void ApplyRandomDamage(int minDamage, int maxDamage)
    {
        int dmg = Random.Range(minDamage, maxDamage + 1);
        ApplyDamage(dmg);
    }

    void Die()
    {
        Debug.Log($"{name} died.");
        OnDeath?.Invoke(this);
        // Replace with death VFX/animation if needed
        Destroy(gameObject);
    }
}