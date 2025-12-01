using System.Collections.Generic;
using System.Reflection;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

<<<<<<< Updated upstream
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
=======
[AddComponentMenu("Environment/Spawn Terrain Grid (Run In Play Only)")]
public class worldTERINGEN : MonoBehaviour
{
    // Optional external height generator (assign in inspector if you have one)
    public MonoBehaviour HBehaviour;
    OptionalH H;

    // Public controls
    public int gridRadius = 5;
    public bool circularGrid = true;

    [Header("Performance / throttling")]
    [Range(0, 10)] public int immediateBuildRadius = 3;
    [Range(1, 50)] public int buildBudgetMs = 6;
    [Range(1, 8)] public int maxTilesPerFrame = 2;

    [Header("Keep / delete buffer")]
    [Range(0, 16)] public int deleteBufferRings = 5;

    [Header("Flat fallback tile")]
    [Tooltip("Heightmap resolution (will be normalized to (2^n)+1)")]
    public int flatHeightmapResolution = 129;
    public float flatVerticalSpan = 600f;
    public float flatBaseHeight = 0f;

    [Header("Sampling (when H provided)")]
    [Tooltip("Heightmap resolution used when sampling generator")]
    public int sampleResolution = 129;
    public float sampleVerticalPadding = 12f;

    [Header("Sea / Content (static clusters)")]
    public float seaLevel = 50f;
    public bool generateContentClusters = true;
    public int contentClusterCount = 10;
    public float contentSpawnRadius = 800f;

    // New: cluster sizing / placement (meters)
    [Header("Content size & placement (meters)")]
    [Tooltip("Min distance from world center to cluster center (meters)")]
    public float contentMinCenterDistance = 1000f;
    [Tooltip("Max distance from world center to cluster center (meters)")]
    public float contentMaxCenterDistance = 100000f; // changed to 100k radius
    [Tooltip("Min cluster radius in meters")]
    public float contentMinRadiusMeters = 2000f;
    [Tooltip("Max cluster radius in meters")]
    public float contentMaxRadiusMeters = 30000f;
    [Tooltip("Minimum gap between cluster edges (meters). Set negative to allow overlap.")]
    public float contentMinSeparation = 200f;
    [Tooltip("Placement attempts per cluster")]
    public int contentPlacementAttempts = 400;
    [Tooltip("If true spawn small 'islands' between clusters")]
    public bool spawnIslandsBetweenClusters = true;
    [Tooltip("Max islands to spawn between each cluster pair")]
    public int maxIslandsPerGap = 2;

    [Header("Minimum counts (persistent)")]
    [Tooltip("Minimum number of non-island content clusters to keep (persistent)")]
    public int minContentCount = 19; // changed to force up to 19 as requested
    [Tooltip("Minimum number of islands to keep (persistent)")]
    public int minIslandCount = 50;

    [Header("Strict non-overlap & exclusion ring")]
    [Tooltip("Minimum edge-to-edge exclusion ring (meters). New clusters cannot be placed closer than this to another cluster's edge.")]
    public float exclusionRingMeters = 1000f; // prevents spawning inside yellow ring

    [Tooltip("Clusters will be removed when farther than this distance (meters) from generation center)")]
    public float clusterExpireDistance = 150000f; // changed to 150k as requested

    [Header("Infinite island rings")]
    [Tooltip("When true spawn islands on concentric rings every islandSpawnInterval meters (up to contentMaxCenterDistance)")]
    public bool spawnIslandsOnInterval = true;
    [Tooltip("Spacing in meters between island rings")]
    public float islandSpawnInterval = 10000f; // user requested 10000f
    [Tooltip("Num samples (islands) per ring")]
    public int islandsPerRing = 12;

    // Ensure clusters are generated before H is bound so you can preview spawn locations
    [Header("Generation ordering")]
    [Tooltip("If true regenerate content clusters before binding HBehaviour so H uses cluster info when sampling heights")]
    public bool regenerateClustersBeforeBindingH = true;

    [Tooltip("When true always regenerate clusters every Start() and do not load saved clusters")]
    public bool regenerateEveryStart = true;

    // legacy noise fields kept for compatibility (used by mask)
    public float contentClusterMinRadius = 30f;
    public float contentClusterMaxRadius = 120f;
    public float contentNoiseScale = 0.02f;
    public int contentSeed = 1337;

    [Header("Single global content (optional)")]
    [Tooltip("When enabled the system creates one huge content cluster centered on the player at start")]
    public bool useSingleGlobalContent = true;
    [Tooltip("Radius (meters) for the single global content cluster")]
    public float singleGlobalContentRadius = 20000f;

    // system constants
    const float CELL_SIZE = 200f;
    const float PLAYER_CENTER_THRESHOLD = 100f;

    // runtime state
    Vector2Int currentCell = new Vector2Int(int.MinValue, int.MinValue);
    readonly Dictionary<Vector2Int, Terrain> createdTerrains = new Dictionary<Vector2Int, Terrain>();
    readonly List<Vector2Int> pendingCreate = new List<Vector2Int>();
    readonly HashSet<Vector2Int> pendingSet = new HashSet<Vector2Int>();

    // static clusters (generated around player on rebuild)
    [Serializable]
    public class ContentCluster
    {
        public Vector2 center;
        public float radius;
        public float noiseOffset;
        public string label;      // human-friendly name used by gizmo
        public bool isIsland;     // distinguishes island vs main cluster
    }
    [NonSerialized] public List<ContentCluster> contentClusters = new List<ContentCluster>();

    // persistent data wrapper for JSON
    [Serializable]
    class SavedData
    {
        public float originX;
        public float originZ;
        public int seed;
        public List<ContentCluster> clusters;
    }

    // file paths
    string SaveFilePath => Path.Combine(Application.persistentDataPath, "world_clusters.json");
    string DeleteLogPath => Path.Combine(Application.persistentDataPath, "world_clusters_deleted.log");

    // saved origin (set when loading or first generation)
    Vector2 savedOrigin = Vector2.zero;
    int savedSeed = 0;

    static worldTERINGEN instance;
    public static worldTERINGEN Instance => instance;

    void Awake() => instance = this;

    void Start()
    {
        if (!Application.isPlaying) return;

        // determine generation center (player preferred)
        Vector3 center = Vector3.zero;
        Transform player = Camera.main != null ? Camera.main.transform : null;
        if (player == null)
        {
            var pgo = GameObject.FindWithTag("Player");
            if (pgo != null) player = pgo.transform;
        }
        center = (player != null) ? player.position : Vector3.zero;

        // Decide whether to load saved clusters or force a fresh deterministic random generation each Start
        bool loaded = false;
        if (!regenerateEveryStart)
        {
            loaded = LoadSavedClusters();
            if (loaded)
            {
                // use saved origin for sampling and H binding ordering
                center = new Vector3(savedOrigin.x, 0f, savedOrigin.y);
            }
        }
        else
        {
            // If regenerating every start, initialize origin/seed fresh and clear existing clusters so locations differ each run
            savedOrigin = new Vector2(center.x, center.z);
            savedSeed = (contentSeed == 0) ? UnityEngine.Random.Range(1, int.MaxValue) : contentSeed;
            contentClusters.Clear();
        }

        // Optionally generate clusters before binding H so you can preview spawn positions
        if (regenerateClustersBeforeBindingH && !loaded)
            RegenerateContentClusters(center, !regenerateEveryStart);

        // bind optional H wrapper safely
        H = new OptionalH();
        if (HBehaviour != null) H.Bind(HBehaviour);
        else
        {
            foreach (var mb in FindObjectsOfType<MonoBehaviour>())
            {
                if (mb == null) continue;
                if (mb.GetType().Name == "HIGHTSCRIPT") { H.Bind(mb); break; }
            }
        }
        if (H.IsAvailable) H.SetSelectedBySpawner(true);

        // If clusters weren't loaded, generate now (save only when not regenerating every start)
        if (!loaded)
            RegenerateContentClusters(center, !regenerateEveryStart);

        GEN1T();
    }

    void OnDisable()
    {
        if (H != null && H.IsAvailable) H.SetSelectedBySpawner(false);
>>>>>>> Stashed changes
    }

    void Update()
    {
<<<<<<< Updated upstream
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
=======
        if (!Application.isPlaying) return;
        ProcessPendingCreates();
        GEN1T();
    }

    void ProcessPendingCreates()
    {
        if (pendingCreate.Count == 0) return;
        float start = Time.realtimeSinceStartup;
        int processed = 0;
        float budget = buildBudgetMs * 0.001f;
        while (pendingCreate.Count > 0 && processed < maxTilesPerFrame && ((Time.realtimeSinceStartup - start) < budget || processed == 0))
        {
            var key = pendingCreate[0];
            pendingCreate.RemoveAt(0);
            pendingSet.Remove(key);
            if (createdTerrains.ContainsKey(key)) continue;
            CreateTileAt(key);
            processed++;
        }
    }

    void GEN1T()
>>>>>>> Stashed changes
    {
        // TerrainData
        var td = new TerrainData
        {
<<<<<<< Updated upstream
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
=======
            var pgo = GameObject.FindWithTag("Player");
            if (pgo != null) player = pgo.transform;
        }
        Vector3 playerPos = (player != null) ? player.position : Vector3.zero;

        int cx = Mathf.FloorToInt(playerPos.x / CELL_SIZE);
        int cz = Mathf.FloorToInt(playerPos.z / CELL_SIZE);
        var desiredCenter = new Vector2Int(cx, cz);

        Vector3 currentCenterWorld = new Vector3(currentCell.x * CELL_SIZE + CELL_SIZE * 0.5f, 0f, currentCell.y * CELL_SIZE + CELL_SIZE * 0.5f);
        bool needsRebuild = currentCell.x == int.MinValue || desiredCenter != currentCell ||
            Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(currentCenterWorld.x, currentCenterWorld.z)) >= PLAYER_CENTER_THRESHOLD;
        if (!needsRebuild) return;

        // regenerate content clusters centered on saved origin (persistent) so clusters never move from spawn.
        Vector3 regenCenter = new Vector3(savedOrigin.x, 0f, savedOrigin.y);
        RegenerateContentClusters(regenCenter);

        currentCell = desiredCenter;

        int r = Math.Max(0, gridRadius);
        var desired = new HashSet<Vector2Int>();
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (circularGrid && (dx * dx + dz * dz > r * r)) continue;
                desired.Add(new Vector2Int(currentCell.x + dx, currentCell.y + dz));
            }

        int keepRadius = r + Math.Max(0, deleteBufferRings);
        var toDestroy = new List<Vector2Int>();
        foreach (var kv in createdTerrains)
        {
            var key = kv.Key;
            int dist = Math.Max(Math.Abs(key.x - currentCell.x), Math.Abs(key.y - currentCell.y));
            if (dist > keepRadius) toDestroy.Add(key);
        }
        foreach (var k in toDestroy)
        {
            var t = createdTerrains[k];
            if (t != null) Destroy(t.gameObject);
            createdTerrains.Remove(k);
        }

        // Immediate create center ring(s)
        foreach (var key in desired)
        {
            int dist = Math.Max(Math.Abs(key.x - currentCell.x), Math.Abs(key.y - currentCell.y));
            if (dist <= immediateBuildRadius)
            {
                if (!createdTerrains.ContainsKey(key)) CreateTileAt(key);
            }
            else
            {
                if (!createdTerrains.ContainsKey(key) && !pendingSet.Contains(key))
                {
                    pendingCreate.Add(key);
                    pendingSet.Add(key);
                }
            }
        }
    }

    void CreateTileAt(Vector2Int key)
    {
        if (createdTerrains.ContainsKey(key)) return;

        // try generator-driven tile
        if (H != null && H.IsAvailable && H.GetSelectedBySpawner())
        {
            int res = NormalizeHeightmapResolution(sampleResolution);
            float[,] samples = new float[res, res];

            float tileX = key.x * CELL_SIZE;
            float tileZ = key.y * CELL_SIZE;
            float step = CELL_SIZE / (res - 1);

            float minH = float.MaxValue, maxH = float.MinValue;
            for (int z = 0; z < res; z++)
            {
                float wz = tileZ + z * step;
                for (int x = 0; x < res; x++)
                {
                    float wx = tileX + x * step;
                    float m = H.ComputeMetersAtWorldSafe(wx, wz);
                    samples[x, z] = m;
                    if (m < minH) minH = m;
                    if (m > maxH) maxH = m;
                }
            }
            if (minH == float.MaxValue) { minH = 0f; maxH = 0f; }

            float verticalSpan = Mathf.Max(1f, (maxH - minH) + sampleVerticalPadding);
            var td = new TerrainData();
            td.heightmapResolution = res;
            td.size = new Vector3(CELL_SIZE, verticalSpan, CELL_SIZE);

            float[,] heights = new float[res, res];
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                    heights[z, x] = Mathf.Clamp01((samples[x, z] - minH) / verticalSpan);

            try { td.SetHeights(0, 0, heights); } catch { }

            GameObject go = Terrain.CreateTerrainGameObject(td);
            go.name = $"Terrain_{key.x}_{key.y}";
            go.transform.position = new Vector3(tileX, minH, tileZ);
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.hideFlags = HideFlags.None;
            go.layer = LayerMask.NameToLayer("Default");

            var terrain = go.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.allowAutoConnect = false;
            terrain.enabled = true;

            createdTerrains[key] = terrain;
            return;
        }

        // fallback flat tile
        int resFlat = NormalizeHeightmapResolution(flatHeightmapResolution);
        float[,] heightsFlat = new float[resFlat, resFlat];
        for (int z = 0; z < resFlat; z++)
            for (int x = 0; x < resFlat; x++)
                heightsFlat[z, x] = 0f;

        var tdFlat = new TerrainData();
        tdFlat.heightmapResolution = resFlat;
        tdFlat.size = new Vector3(CELL_SIZE, flatVerticalSpan, CELL_SIZE);

        try { tdFlat.SetHeights(0, 0, heightsFlat); } catch { }

        GameObject goFlat = Terrain.CreateTerrainGameObject(tdFlat);
        goFlat.name = $"Terrain_{key.x}_{key.y}";
        goFlat.transform.position = new Vector3(key.x * CELL_SIZE, flatBaseHeight, key.y * CELL_SIZE);
        goFlat.transform.rotation = Quaternion.identity;
        goFlat.transform.localScale = Vector3.one;
        goFlat.hideFlags = HideFlags.None;
        goFlat.layer = LayerMask.NameToLayer("Default");

        var terrainFlat = goFlat.GetComponent<Terrain>();
        terrainFlat.drawInstanced = true;
        terrainFlat.allowAutoConnect = false;
        terrainFlat.enabled = true;

        createdTerrains[key] = terrainFlat;
    }

    int NormalizeHeightmapResolution(int r)
    {
        r = Mathf.Clamp(r, 33, 4097);
        for (int n = 5; n <= 12; n++)
        {
            int cand = (1 << n) + 1;
            if (cand >= r) return cand;
        }
        return 4097;
    }

    // helper - quick sample to ensure proposed cluster area is mostly under water
    bool IsAreaMostlyBelowSea(Vector2 center, float radius)
    {
        // sample center + 8 points on radius and 4 halfway points
        int checks = 13;
        Vector2[] pts = new Vector2[checks];
        pts[0] = center;
        int idx = 1;
        for (int i = 0; i < 8 && idx < checks; i++, idx++)
        {
            float a = (i / 8f) * Mathf.PI * 2f;
            pts[idx] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
        }
        for (int i = 0; i < 4 && idx < checks; i++, idx++)
        {
            float a = (i / 4f) * Mathf.PI * 2f;
            pts[idx] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius * 0.5f);
        }

        foreach (var p in pts)
        {
            float h = SampleHeightWorld(p.x, p.y);
            if (h > seaLevel) return false;
        }
        return true;
    }

    // persistent load/save -----------------------------------------------------------
    bool LoadSavedClusters()
    {
        try
        {
            if (!File.Exists(SaveFilePath)) return false;
            string json = File.ReadAllText(SaveFilePath);
            if (string.IsNullOrEmpty(json)) return false;
            var data = JsonUtility.FromJson<SavedData>(json);
            if (data == null || data.clusters == null) return false;
            contentClusters = data.clusters;
            savedOrigin = new Vector2(data.originX, data.originZ);
            savedSeed = data.seed;
            // if seed missing, fall back to current
            if (savedSeed == 0) savedSeed = contentSeed == 0 ? Environment.TickCount : contentSeed;
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"worldTERINGEN: failed to load saved clusters: {ex.Message}");
            return false;
        }
    }

    void SaveClusters()
    {
        try
        {
            var data = new SavedData()
            {
                originX = savedOrigin.x,
                originZ = savedOrigin.y,
                seed = savedSeed,
                clusters = contentClusters
            };
            string json = JsonUtility.ToJson(data, true);
            File.WriteAllText(SaveFilePath, json);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"worldTERINGEN: failed to save clusters: {ex.Message}");
        }
    }

    void LogDeletion(ContentCluster c)
    {
        try
        {
            string line = $"{DateTime.UtcNow:o}\tDeleted\tlabel={c.label}\tcenter={c.center.x:F2},{c.center.y:F2}\tradius={c.radius:F2}\n";
            File.AppendAllText(DeleteLogPath, line);
        }
        catch { }
    }

    // content cluster generation (deterministic per world spawn seed)
    // saveAfter: when false do not call SaveClusters() (useful when regenerating every Start)
    void RegenerateContentClusters(Vector3 worldCenter, bool saveAfter = true)
    {
        // If savedOrigin not set (first run), initialize saved origin and seed
        if (savedOrigin == Vector2.zero)
        {
            savedOrigin = new Vector2(worldCenter.x, worldCenter.z);
            savedSeed = (contentSeed == 0) ? UnityEngine.Random.Range(1, int.MaxValue) : contentSeed;
        }

        // prune clusters too far away from savedOrigin (> clusterExpireDistance)
        if (clusterExpireDistance > 0f && contentClusters.Count > 0)
        {
            for (int i = contentClusters.Count - 1; i >= 0; i--)
            {
                var c = contentClusters[i];
                float d = Vector2.Distance(c.center, savedOrigin);
                if (d > clusterExpireDistance)
                {
                    LogDeletion(c);
                    contentClusters.RemoveAt(i);
                }
            }
        }

        // Ensure at least minContentCount and minIslandCount exist.
        // We'll attempt to reuse existing clusters and only generate new ones when needed.
        int currentContentCount = 0;
        int currentIslandCount = 0;
        foreach (var c in contentClusters)
        {
            if (c.isIsland) currentIslandCount++; else currentContentCount++;
        }

        // deterministic RNG (use int scramble constant to avoid long promotion)
        // previous: System.Random rng = new System.Random(savedSeed ^ 0x9E3779B9);
        System.Random rng = new System.Random(savedSeed ^ unchecked((int)0x9E3779B9));

        // Helper generator that enforces strict non-overlap and exclusion ring relative to savedOrigin
        int attemptsPerNew = contentPlacementAttempts;
        int generated = 0;

        // Generate content clusters until minContentCount reached
        while (currentContentCount < minContentCount && attemptsPerNew > 0)
        {
            attemptsPerNew--;
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
            float dist = Mathf.Lerp(contentMinCenterDistance, contentMaxCenterDistance, (float)rng.NextDouble());
            Vector2 pos = new Vector2(savedOrigin.x + Mathf.Cos(ang) * dist, savedOrigin.y + Mathf.Sin(ang) * dist);

            // enforce expire distance
            if (clusterExpireDistance > 0f && Vector2.Distance(pos, savedOrigin) > clusterExpireDistance) continue;

            float radius = Mathf.Lerp(contentMinRadiusMeters, contentMaxRadiusMeters, (float)rng.NextDouble());

            // ensure area under water
            if (!IsAreaMostlyBelowSea(pos, Mathf.Min(radius, 200f))) continue;

            // strict non-overlap & exclusion ring
            bool ok = true;
            for (int i = 0; i < contentClusters.Count; i++)
            {
                var other = contentClusters[i];
                float centerD = Vector2.Distance(pos, other.center);
                float edgeDist = centerD - (radius + other.radius);
                if (edgeDist < 0f) { ok = false; break; } // overlap
                if (edgeDist < exclusionRingMeters) { ok = false; break; } // inside ring
            }
            if (!ok) continue;

            var cc = new ContentCluster()
            {
                center = pos,
                radius = radius,
                noiseOffset = (float)rng.NextDouble() * 10000f,
                label = $"Cluster_{DateTime.UtcNow.Ticks.ToString()}_{generated}",
                isIsland = false
            };
            contentClusters.Add(cc);
            currentContentCount++;
            generated++;
        }

        // Reset attempts for islands
        attemptsPerNew = contentPlacementAttempts * 2;
        generated = 0;

        // Generate islands (standalone) until minIslandCount reached
        while (currentIslandCount < minIslandCount && attemptsPerNew > 0)
        {
            attemptsPerNew--;
            // place randomly on rings between min and max center distance
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
            float dist = Mathf.Lerp(contentMinCenterDistance, contentMaxCenterDistance, (float)rng.NextDouble());
            Vector2 pos = new Vector2(savedOrigin.x + Mathf.Cos(ang) * dist, savedOrigin.y + Mathf.Sin(ang) * dist);

            if (clusterExpireDistance > 0f && Vector2.Distance(pos, savedOrigin) > clusterExpireDistance) continue;

            float radius = Mathf.Lerp(contentMinRadiusMeters * 0.05f, contentMinRadiusMeters * 0.25f, (float)rng.NextDouble());

            if (!IsAreaMostlyBelowSea(pos, Mathf.Min(radius, 200f))) continue;

            bool ok = true;
            for (int i = 0; i < contentClusters.Count; i++)
            {
                var other = contentClusters[i];
                float centerD = Vector2.Distance(pos, other.center);
                float edgeDist = centerD - (radius + other.radius);
                if (edgeDist < 0f || edgeDist < exclusionRingMeters) { ok = false; break; }
            }
            if (!ok) continue;

            var cc = new ContentCluster()
            {
                center = pos,
                radius = radius,
                noiseOffset = (float)rng.NextDouble() * 10000f,
                label = $"Island_{DateTime.UtcNow.Ticks.ToString()}_{generated}",
                isIsland = true
            };
            contentClusters.Add(cc);
            currentIslandCount++;
            generated++;
        }

        // Additionally generate ring islands deterministically (helps ensure wide spread)
        if (spawnIslandsOnInterval && islandSpawnInterval > 0f)
        {
            int ringIndex = 0;
            float maxR = Mathf.Min(contentMaxCenterDistance, clusterExpireDistance > 0f ? clusterExpireDistance : contentMaxCenterDistance);
            for (float r = islandSpawnInterval; r <= maxR; r += islandSpawnInterval)
            {
                for (int s = 0; s < islandsPerRing; s++)
                {
                    if (currentIslandCount >= minIslandCount) break;
                    float angle = (s / (float)islandsPerRing) * Mathf.PI * 2f + (float)rng.NextDouble() * 0.2f;
                    Vector2 pos = new Vector2(savedOrigin.x + Mathf.Cos(angle) * r, savedOrigin.y + Mathf.Sin(angle) * r);
                    float radius = Mathf.Lerp(contentMinRadiusMeters * 0.05f, contentMinRadiusMeters * 0.2f, (float)rng.NextDouble());

                    bool okIsland = true;
                    for (int i = 0; i < contentClusters.Count; i++)
                    {
                        var other = contentClusters[i];
                        float centerD = Vector2.Distance(pos, other.center);
                        float edgeDist = centerD - (radius + other.radius);
                        if (edgeDist < 0f || edgeDist < exclusionRingMeters) { okIsland = false; break; }
                    }
                    if (!okIsland) continue;
                    if (!IsAreaMostlyBelowSea(pos, Mathf.Min(radius, 200f))) continue;

                    contentClusters.Add(new ContentCluster()
                    {
                        center = pos,
                        radius = radius,
                        noiseOffset = (float)rng.NextDouble() * 10000f,
                        label = $"RingIsle_{ringIndex}_{s}",
                        isIsland = true
                    });
                    currentIslandCount++;
                }
                ringIndex++;
                if (currentIslandCount >= minIslandCount) break;
            }
        }

        // Force-fill to guarantee minimum counts (ignores water/exclusion when necessary)
        if (currentContentCount < minContentCount)
        {
            int need = minContentCount - currentContentCount;
            for (int i = 0; i < need; i++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Lerp(contentMinCenterDistance, contentMaxCenterDistance, (float)rng.NextDouble());
                Vector2 pos = new Vector2(savedOrigin.x + Mathf.Cos(ang) * dist, savedOrigin.y + Mathf.Sin(ang) * dist);
                float radius = Mathf.Lerp(contentMinRadiusMeters, contentMaxRadiusMeters, (float)rng.NextDouble());
                contentClusters.Add(new ContentCluster()
                {
                    center = pos,
                    radius = radius,
                    noiseOffset = (float)rng.NextDouble() * 10000f,
                    label = $"Cluster_{IntFromTicks()}_force{i}",
                    isIsland = false
                });
                currentContentCount++;
            }
        }

        if (currentIslandCount < minIslandCount)
        {
            int need = minIslandCount - currentIslandCount;
            for (int i = 0; i < need; i++)
            {
                float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
                float dist = Mathf.Lerp(contentMinCenterDistance, contentMaxCenterDistance, (float)rng.NextDouble());
                Vector2 pos = new Vector2(savedOrigin.x + Mathf.Cos(ang) * dist, savedOrigin.y + Mathf.Sin(ang) * dist);
                float radius = Mathf.Lerp(contentMinRadiusMeters * 0.05f, contentMinRadiusMeters * 0.25f, (float)rng.NextDouble());
                contentClusters.Add(new ContentCluster()
                {
                    center = pos,
                    radius = radius,
                    noiseOffset = (float)rng.NextDouble() * 10000f,
                    label = $"Island_{IntFromTicks()}_force{i}",
                    isIsland = true
                });
                currentIslandCount++;
            }
        }

        // final save (only when requested)
        if (saveAfter) SaveClusters();
    }

    // mask API (0..1)
    public float GetContentMaskAtWorld(float wx, float wz)
    {
        if (!generateContentClusters || contentClusters == null || contentClusters.Count == 0) return 0f;

        float terrainH = SampleHeightWorld(wx, wz);
        if (terrainH >= seaLevel) return 0f;

        float sum = 0f;
        for (int i = 0; i < contentClusters.Count; i++)
        {
            var c = contentClusters[i];
            float dx = wx - c.center.x, dz = wz - c.center.y;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d > c.radius * 1.2f) continue;
            float nd = Mathf.Clamp01(d / c.radius);
            float baseFall = 1f - nd;
            float px = (wx + c.noiseOffset) * contentNoiseScale;
            float pz = (wz + c.noiseOffset) * contentNoiseScale;
            float noise = Mathf.PerlinNoise(px, pz) * 2f - 1f;
            float jagged = Mathf.Lerp(0.6f, 1.1f, (noise + 1f) * 0.5f);
            float contrib = baseFall * jagged;
            contrib *= Mathf.SmoothStep(0f, 1f, 1f - nd);
            sum += contrib;
            if (sum >= 1f) return 1f;
        }
        return Mathf.Clamp01(sum);
    }

    public static float GetContentMaskAtWorldStatic(float wx, float wz) => Instance == null ? 0f : Instance.GetContentMaskAtWorld(wx, wz);

    // sample height using H (if available) or Terrain objects
    public float SampleHeightWorld(float wx, float wz)
    {
        if (H != null && H.IsAvailable) return H.ComputeMetersAtWorldSafe(wx, wz);

        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            var pos = t.transform.position;
            var size = t.terrainData.size;
            if (wx >= pos.x && wx <= pos.x + size.x && wz >= pos.z && wz <= pos.z + size.z)
                return t.SampleHeight(new Vector3(wx, 0f, wz)) + pos.y;
        }

        var any = Terrain.activeTerrain;
        if (any != null) return any.SampleHeight(new Vector3(wx, 0f, wz)) + any.transform.position.y;
        return 0f;
    }

    // -------------------------
    // Optional reflection-based H wrapper (safe if HIGHTSCRIPT missing)
    // -------------------------
    class OptionalH
>>>>>>> Stashed changes
    {
        public object Instance { get; private set; }
        public Type InstanceType { get; private set; }

        MethodInfo mi_ComputeMetersAtWorld;
        MethodInfo mi_SampleArea;
        MethodInfo mi_SetSelectedBySpawner;
        FieldInfo fi_selectedBySpawner;
        FieldInfo fi_gizmoSamplePx;
        FieldInfo fi_gizmoSampleMeters;
        FieldInfo fi_showGizmos;

        public bool IsAvailable => Instance != null;

        public void Bind(MonoBehaviour mb)
        {
            if (mb == null) return;
            Instance = mb;
            InstanceType = mb.GetType();

            mi_ComputeMetersAtWorld = InstanceType.GetMethod("ComputeMetersAtWorld", new Type[] { typeof(float), typeof(float) });
            mi_SampleArea = InstanceType.GetMethod("SampleArea", new Type[] { typeof(Vector2), typeof(int), typeof(float) });
            mi_SetSelectedBySpawner = InstanceType.GetMethod("SetSelectedBySpawner", new Type[] { typeof(bool) });

            fi_selectedBySpawner = InstanceType.GetField("selectedBySpawner", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            fi_gizmoSamplePx = InstanceType.GetField("gizmoSamplePx", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            fi_gizmoSampleMeters = InstanceType.GetField("gizmoSampleMeters", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            fi_showGizmos = InstanceType.GetField("showGizmos", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }

        public void SetSelectedBySpawner(bool on)
        {
            if (mi_SetSelectedBySpawner != null) { try { mi_SetSelectedBySpawner.Invoke(Instance, new object[] { on }); } catch { } }
            else if (fi_selectedBySpawner != null) { try { fi_selectedBySpawner.SetValue(Instance, on); } catch { } }
        }

        public bool GetSelectedBySpawner()
        {
            if (fi_selectedBySpawner != null) { try { return (bool)fi_selectedBySpawner.GetValue(Instance); } catch { } }
            return false;
        }

        public float ComputeMetersAtWorldSafe(float wx, float wz)
        {
            if (mi_ComputeMetersAtWorld != null)
            {
                try
                {
                    object o = mi_ComputeMetersAtWorld.Invoke(Instance, new object[] { wx, wz });
                    if (o is float f) return f;
                    if (o is double d) return (float)d;
                    if (o is int i) return (float)i;
                }
                catch { }
            }
            return 0f;
        }

        public void SampleAreaSafe(Vector2 center, int px, float meters)
        {
            if (mi_SampleArea != null) { try { mi_SampleArea.Invoke(Instance, new object[] { center, px, meters }); } catch { } }
        }

        public int GetGizmoSamplePxSafe(int fallback) { if (fi_gizmoSamplePx != null) { try { return (int)fi_gizmoSamplePx.GetValue(Instance); } catch { } } return fallback; }
        public float GetGizmoSampleMetersSafe(float fallback) { if (fi_gizmoSampleMeters != null) { try { return (float)fi_gizmoSampleMeters.GetValue(Instance); } catch { } } return fallback; }
        public bool GetShowGizmosSafe(bool fallback) { if (fi_showGizmos != null) { try { return (bool)fi_showGizmos.GetValue(Instance); } catch { } } return fallback; }
    }

    // Add this helper inside the worldTERINGEN class (e.g. near other helpers)
    static int IntFromTicks()
    {
        // return a non-negative 31-bit int derived from current ticks
        long ticks = DateTime.UtcNow.Ticks;
        return (int)(ticks & 0x7FFFFFFF);
    }
}