
using UnityEngine;

[DisallowMultipleComponent]
public class PlayerHealth : MonoBehaviour
{
    [Header("Health")]
    [Tooltip("Player starting health.")]
    public int maxHealth = 1000;

    [Tooltip("Current player health (runtime).")]
    public int health;

    void Awake()
    {
        health = maxHealth;
    }

    /// <summary>
    /// Apply damage to the player.
    /// </summary>
    public void ApplyDamage(int amount)
    {
        if (amount <= 0) return;
        health -= amount;
        Debug.Log($"{name} took {amount} damage. Health now {health}.");

        if (health <= 0)
            Die();
    }

    public void Heal(int amount)
    {
        if (amount <= 0) return;
        health = Mathf.Clamp(health + amount, 0, maxHealth);
    }

    void Die()
    {
        Debug.Log($"{name} died.");
        // TODO: replace with proper death/respawn logic
        gameObject.SetActive(false);
    }
}