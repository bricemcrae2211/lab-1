
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class EnemyDamageOnTouch : MonoBehaviour
{
    [Header("Damage")]
    [Tooltip("Minimum damage applied per tick.")]
    public int minDamage = 10;
    [Tooltip("Maximum damage applied per tick.")]
    public int maxDamage = 15;
    [Tooltip("Seconds between damage ticks while touching the player.")]
    public float damageInterval = 3f;

    [Header("Detection")]
    [Tooltip("Optional tag to identify player GameObject. PlayerHealth will be used when present regardless of tag.")]
    public string playerTag = "Player";

    // Track active damage coroutines per PlayerHealth so multiple colliders don't start duplicates
    readonly Dictionary<PlayerHealth, Coroutine> _activeDamages = new Dictionary<PlayerHealth, Coroutine>();

    void OnTriggerEnter(Collider other) => TryStartDamage(other);
    void OnTriggerExit(Collider other) => TryStopDamage(other);

    void OnCollisionEnter(Collision collision) => TryStartDamage(collision.collider);
    void OnCollisionExit(Collision collision) => TryStopDamage(collision.collider);

    void OnDisable()
    {
        // stop all running coroutines
        foreach (var kv in _activeDamages)
            if (kv.Value != null) StopCoroutine(kv.Value);
        _activeDamages.Clear();
    }

    void TryStartDamage(Collider col)
    {
        if (col == null) return;

        // Prefer explicit PlayerHealth component
        var ph = col.GetComponentInParent<PlayerHealth>();
        if (ph == null && !string.IsNullOrEmpty(playerTag) && col.CompareTag(playerTag))
        {
            // try to find PlayerHealth on the tagged object
            var go = col.gameObject;
            ph = go.GetComponent<PlayerHealth>() ?? go.GetComponentInChildren<PlayerHealth>() ?? go.GetComponentInParent<PlayerHealth>();
        }

        if (ph == null) return;

        if (_activeDamages.ContainsKey(ph)) return; // already damaging this player

        var c = StartCoroutine(DamageOverTime(ph));
        _activeDamages.Add(ph, c);
    }

    void TryStopDamage(Collider col)
    {
        if (col == null) return;

        var ph = col.GetComponentInParent<PlayerHealth>();
        if (ph == null && !string.IsNullOrEmpty(playerTag) && col.CompareTag(playerTag))
        {
            var go = col.gameObject;
            ph = go.GetComponent<PlayerHealth>() ?? go.GetComponentInChildren<PlayerHealth>() ?? go.GetComponentInParent<PlayerHealth>();
        }

        if (ph == null) return;

        if (_activeDamages.TryGetValue(ph, out var c))
        {
            if (c != null) StopCoroutine(c);
            _activeDamages.Remove(ph);
        }
    }

    IEnumerator DamageOverTime(PlayerHealth ph)
    {
        // Apply one tick immediately on contact, then wait interval for subsequent ticks.
        while (ph != null && ph.gameObject.activeInHierarchy)
        {
            int dmg = Random.Range(minDamage, maxDamage + 1);
            ph.ApplyDamage(dmg);

            // wait for interval, but break early if player destroyed
            float elapsed = 0f;
            while (elapsed < damageInterval)
            {
                if (ph == null || !ph.gameObject.activeInHierarchy) yield break;
                elapsed += Time.deltaTime;
                yield return null;
            }
        }
    }
}