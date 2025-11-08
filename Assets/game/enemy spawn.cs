
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class enemyspawn : MonoBehaviour
{
    [Header("Prefabs")]
    [Tooltip("One or more enemy prefabs. Picked randomly when spawning.")]
    public GameObject[] enemyPrefabs;

    [Header("Player / search")]
    [Tooltip("Player transform. If null the script will try to find GameObject tagged 'Player' or Camera.main.")]
    public Transform player;
    [Tooltip("Maximum horizontal distance (meters) from player where enemies may spawn.")]
    public float MaxSpawnDistance = 100f;
    [Tooltip("Minimum horizontal distance (meters) from player where enemies may spawn.")]
    public float minSpawnDistance = 10f;

    [Header("Global spawn rules")]
    [Tooltip("Total maximum enemies allowed in the world at once.")]
    public int maxTotalSpawn = 30;
    [Tooltip("Vertical offset above sampled terrain height")]
    public float spawnYOffset = 0.5f;
    [Tooltip("If true, only spawn when TimeOfDay reports night (requires TimeOfDay present).")]
    public bool spawnOnlyAtNight = false;

    // runtime
    TimeOfDay timeOfDay;
    bool wasNight = false;

    // tracked spawned enemies (enemies are independent top-level GameObjects)
    readonly List<GameObject> _spawnedEnemies = new List<GameObject>();

    void Start()
    {
        if (player == null)
        {
            var pgo = GameObject.FindWithTag("Player");
            if (pgo != null) player = pgo.transform;
            else if (Camera.main != null) player = Camera.main.transform;
        }

        timeOfDay = FindObjectOfType<TimeOfDay>();
    }

    void Update()
    {
        // cleanup destroyed entries
        for (int i = _spawnedEnemies.Count - 1; i >= 0; i--)
            if (_spawnedEnemies[i] == null) _spawnedEnemies.RemoveAt(i);

        if (spawnOnlyAtNight)
        {
            if (timeOfDay == null) timeOfDay = FindObjectOfType<TimeOfDay>();
            if (timeOfDay == null) return;

            bool isNight = IsNight(timeOfDay.MinutesOfDay);
            if (isNight && !wasNight)
            {
                SpawnToCap();
                wasNight = true;
            }
            else if (!isNight)
            {
                wasNight = false;
            }
        }
        else
        {
            // If not restricted to night, ensure cap at start (or call SpawnToCap manually)
            if (_spawnedEnemies.Count == 0)
                SpawnToCap();
        }
    }

    bool IsNight(int minutesOfDay)
    {
        return (minutesOfDay >= 21 * 60) || (minutesOfDay < 9 * 60);
    }

    void SpawnToCap()
    {
        if (enemyPrefabs == null || enemyPrefabs.Length == 0) return;

        int current = CountTracked();
        int toSpawn = Mathf.Max(0, maxTotalSpawn - current);
        if (toSpawn == 0) return;

        var terrains = Terrain.activeTerrains;
        Vector3 playerPos = player != null ? player.position : Vector3.zero;

        int spawned = 0;
        int attempts = 0;
        int maxAttempts = toSpawn * 12;

        while (spawned < toSpawn && attempts < maxAttempts)
        {
            attempts++;

            GameObject go = null;

            if (terrains != null && terrains.Length > 0)
            {
                // pick a random terrain and try to place on its surface
                var t = terrains[Random.Range(0, terrains.Length)];
                go = SpawnOnTerrain(t, playerPos);
            }
            else
            {
                // fallback: random XZ around player and raycast down from high altitude
                Vector2 rnd = Random.insideUnitCircle * MaxSpawnDistance;
                if (player != null && rnd.magnitude < minSpawnDistance) continue;
                Vector3 start = (player != null ? playerPos : Vector3.zero) + new Vector3(rnd.x, 10000f, rnd.y);
                go = SpawnAtPositionFallback(start);
            }

            if (go != null)
            {
                _spawnedEnemies.Add(go);
                spawned++;
            }
        }

        Debug.Log($"enemyspawn: Spawned {spawned} enemies (cap {maxTotalSpawn}).");
    }

    GameObject SpawnOnTerrain(Terrain t, Vector3 playerPos)
    {
        if (t == null || t.terrainData == null) return null;

        var td = t.terrainData;
        Vector3 tPos = t.transform.position;
        Vector3 size = td.size;

        const int attemptsPerTerrain = 12;
        for (int attempt = 0; attempt < attemptsPerTerrain; attempt++)
        {
            float lx = Random.Range(0f, size.x);
            float lz = Random.Range(0f, size.z);
            float worldX = tPos.x + lx;
            float worldZ = tPos.z + lz;
            float worldY = t.SampleHeight(new Vector3(worldX, 0f, worldZ)) + tPos.y;
            Vector3 spawnPos = new Vector3(worldX, worldY + spawnYOffset, worldZ);

            // validate horizontal distance to player (XZ)
            if (player != null)
            {
                float horiz = Vector2.Distance(new Vector2(spawnPos.x, spawnPos.z), new Vector2(playerPos.x, playerPos.z));
                if (horiz < minSpawnDistance || horiz > MaxSpawnDistance) continue;
            }

            var prefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
            if (prefab == null) return null;
            var rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            // instantiate as standalone GameObject (no parent)
            var go = Instantiate(prefab, spawnPos, rot);
            go.name = $"Enemy_{t.gameObject.name}_{Random.Range(0, 10000)}";
            return go;
        }

        return null;
    }

    // robust fallback: raycast down from very high altitude to hit any world geometry
    GameObject SpawnAtPositionFallback(Vector3 highStart)
    {
        if (enemyPrefabs == null || enemyPrefabs.Length == 0) return null;

        Ray ray = new Ray(highStart, Vector3.down);
        if (Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity))
        {
            Vector3 spawnPos = hit.point + Vector3.up * spawnYOffset;

            if (player != null)
            {
                float horiz = Vector2.Distance(new Vector2(spawnPos.x, spawnPos.z), new Vector2(player.position.x, player.position.z));
                if (horiz < minSpawnDistance || horiz > MaxSpawnDistance) return null;
            }

            var prefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
            if (prefab == null) return null;
            var rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            var go = Instantiate(prefab, spawnPos, rot);
            go.name = $"Enemy_Fallback_{Random.Range(0, 10000)}";
            return go;
        }

        return null;
    }

    int CountTracked()
    {
        for (int i = _spawnedEnemies.Count - 1; i >= 0; i--)
            if (_spawnedEnemies[i] == null) _spawnedEnemies.RemoveAt(i);
        return _spawnedEnemies.Count;
    }
}