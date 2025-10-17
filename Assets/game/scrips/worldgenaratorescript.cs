using System.Collections.Generic;
using UnityEngine;

public class worldgenaratorescript : MonoBehaviour
{
    [Header("References")]
    public Transform player; // If null, will use Camera.main

    [Header("Grid (9x9 = radius 4)")]
    [Range(1, 8)] public int gridRadius = 4;   // 4 => 9x9
    public float chunkSize = 200f;
    public float maxHeight = 60f;              // Terrain height scale (vertical range in meters)
    [Tooltip("Must be 2^n + 1 (e.g., 129, 257).")]
    public int heightmapResolution = 129;

    [Header("Spawn Throttling")]
    public int maxCreatesPerFrame = 4;

    // Internal
    readonly Dictionary<Vector2Int, Terrain> chunks = new Dictionary<Vector2Int, Terrain>();
    readonly Queue<Vector2Int> createQueue = new Queue<Vector2Int>();

    void Start()
    {
        if (player == null && Camera.main != null)
            player = Camera.main.transform;

        UpdateGrid(forceRebuildAll: true);
    }

    void Update()
    {
        if (player == null) return;

        // Maintain the 9x9 grid around the player
        UpdateGrid(forceRebuildAll: false);

        // Create a limited number of chunks per frame
        int creates = 0;
        while (createQueue.Count > 0 && creates < maxCreatesPerFrame)
        {
            var key = createQueue.Dequeue();
            if (!chunks.ContainsKey(key))
            {
                CreateChunk(key);
                creates++;
            }
        }

        // Keep neighbors linked to reduce seams
        SetNeighbors();
    }

    Vector2Int WorldToChunk(Vector3 worldPos)
    {
        int cx = Mathf.FloorToInt(worldPos.x / chunkSize);
        int cz = Mathf.FloorToInt(worldPos.z / chunkSize);
        return new Vector2Int(cx, cz);
    }

    void UpdateGrid(bool forceRebuildAll)
    {
        var center = WorldToChunk(player.position);

        // Desired set
        var desired = new HashSet<Vector2Int>();
        for (int dz = -gridRadius; dz <= gridRadius; dz++)
            for (int dx = -gridRadius; dx <= gridRadius; dx++)
                desired.Add(new Vector2Int(center.x + dx, center.y + dz));

        // Enqueue any missing chunks
        foreach (var key in desired)
            if (forceRebuildAll || !chunks.ContainsKey(key))
                createQueue.Enqueue(key);

        // Destroy chunks outside the desired set
        var toRemove = new List<Vector2Int>();
        foreach (var kv in chunks)
            if (!desired.Contains(kv.Key))
                toRemove.Add(kv.Key);

        foreach (var key in toRemove)
        {
            if (chunks.TryGetValue(key, out var t) && t != null)
                Destroy(t.gameObject);
            chunks.Remove(key);
        }
    }

    void CreateChunk(Vector2Int key)
    {
        // TerrainData
        var td = new TerrainData
        {
            heightmapResolution = Mathf.Clamp(heightmapResolution, 33, 4097)
        };
        if (!IsPow2Plus1(td.heightmapResolution))
            td.heightmapResolution = ClosestPow2Plus1(td.heightmapResolution);

        td.size = new Vector3(chunkSize, maxHeight, chunkSize);

        // Flat heightmap (all zeros). hightgen will fill heights on spawn.
        float[,] heights = CreateFlatHeights(td.heightmapResolution, 0f);
        td.SetHeights(0, 0, heights);

        // Create Terrain GameObject at Y = 200
        GameObject go = Terrain.CreateTerrainGameObject(td);
        go.name = $"Terrain_{key.x}_{key.y}";
        go.transform.position = new Vector3(key.x * chunkSize, 200f, key.y * chunkSize);

        var terrain = go.GetComponent<Terrain>();
        terrain.drawInstanced = true;
        terrain.allowAutoConnect = false;   // we set neighbors manually

        chunks[key] = terrain;
    }

    void SetNeighbors()
    {
        foreach (var kvp in chunks)
        {
            var k = kvp.Key;
            var t = kvp.Value;
            chunks.TryGetValue(new Vector2Int(k.x - 1, k.y), out var west);
            chunks.TryGetValue(new Vector2Int(k.x, k.y + 1), out var north);
            chunks.TryGetValue(new Vector2Int(k.x + 1, k.y), out var east);
            chunks.TryGetValue(new Vector2Int(k.x, k.y - 1), out var south);
            t.SetNeighbors(west, north, east, south);
        }
    }

    static float[,] CreateFlatHeights(int res, float height01)
    {
        var h = new float[res, res];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                h[z, x] = Mathf.Clamp01(height01);
        return h;
    }

    static bool IsPow2Plus1(int v)
    {
        int n = v - 1;
        return n > 0 && (n & (n - 1)) == 0;
    }

    static int ClosestPow2Plus1(int v)
    {
        int n = Mathf.Clamp(v, 33, 4097) - 1;
        int p = 1;
        while (p < n) p <<= 1;
        int prev = p >> 1;
        int best = (Mathf.Abs(p - n) < Mathf.Abs(prev - n)) ? p : prev;
        return best + 1;
    }
}