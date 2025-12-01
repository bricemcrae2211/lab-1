using System;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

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
    public float contentMaxCenterDistance = 100000f;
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
    public int minContentCount = 19;
    [Tooltip("Minimum number of islands to keep (persistent)")]
    public int minIslandCount = 50;

    [Header("Strict non-overlap & exclusion ring")]
    [Tooltip("Minimum edge-to-edge exclusion ring (meters). New clusters cannot be placed closer than this to another cluster's edge.")]
    public float exclusionRingMeters = 1000f;

    [Tooltip("Clusters will be removed when farther than this distance (meters) from generation center)")]
    public float clusterExpireDistance = 150000f;

    [Header("Infinite island rings")]
    [Tooltip("When true spawn islands on concentric rings every islandSpawnInterval meters (up to contentMaxCenterDistance)")]
    public bool spawnIslandsOnInterval = true;
    [Tooltip("Spacing in meters between island rings")]
    public float islandSpawnInterval = 10000f;
    [Tooltip("Num samples (islands) per ring")]
    public int islandsPerRing = 12;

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
        public string label;
        public bool isIsland;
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
                center = new Vector3(savedOrigin.x, 0f, savedOrigin.y);
            }
        }
        else
        {
            savedOrigin = new Vector2(center.x, center.z);
            savedSeed = (contentSeed == 0) ? UnityEngine.Random.Range(1, int.MaxValue) : contentSeed;
            contentClusters.Clear();
        }

        if (regenerateClustersBeforeBindingH && !loaded)
            RegenerateContentClusters(center, !regenerateEveryStart);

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

        if (!loaded)
            RegenerateContentClusters(center, !regenerateEveryStart);

        // initial build sweep
        UpdateGridAndPendingCreates();
    }

    void OnDisable()
    {
        if (H != null && H.IsAvailable) H.SetSelectedBySpawner(false);
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        ProcessPendingCreates();
    }

    void UpdateGridAndPendingCreates()
    {
        // ensure current cell set so Update/ProcessPendingCreates will operate
        if (savedOrigin == Vector2.zero && contentClusters.Count > 0)
        {
            savedOrigin = contentClusters[0].center;
        }
        // call Update to schedule creates
        TryRecenterAndSchedule();
    }

    void TryRecenterAndSchedule()
    {
        Transform player = Camera.main != null ? Camera.main.transform : null;
        if (player == null)
        {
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

    void ProcessPendingCreates()
    {
        if (pendingCreate.Count == 0)
        {
            // still check recenter scheduling
            TryRecenterAndSchedule();
            return;
        }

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

    bool IsAreaMostlyBelowSea(Vector2 center, float radius)
    {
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

    void RegenerateContentClusters(Vector3 worldCenter, bool saveAfter = true)
    {
        if (savedOrigin == Vector2.zero)
        {
            savedOrigin = new Vector2(worldCenter.x, worldCenter.z);
            savedSeed = (contentSeed == 0) ? UnityEngine.Random.Range(1, int.MaxValue) : contentSeed;
        }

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

        int currentContentCount = 0;
        int currentIslandCount = 0;
        foreach (var c in contentClusters)
        {
            if (c.isIsland) currentIslandCount++; else currentContentCount++;
        }

        System.Random rng = new System.Random(savedSeed ^ unchecked((int)0x9E3779B9));

        int attemptsPerNew = contentPlacementAttempts;
        int generated = 0;

        while (currentContentCount < minContentCount && attemptsPerNew > 0)
        {
            attemptsPerNew--;
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
            float dist = Mathf.Lerp(contentMinCenterDistance, contentMaxCenterDistance, (float)rng.NextDouble());
            Vector2 pos = new Vector2(savedOrigin.x + Mathf.Cos(ang) * dist, savedOrigin.y + Mathf.Sin(ang) * dist);

            if (clusterExpireDistance > 0f && Vector2.Distance(pos, savedOrigin) > clusterExpireDistance) continue;

            float radius = Mathf.Lerp(contentMinRadiusMeters, contentMaxRadiusMeters, (float)rng.NextDouble());

            if (!IsAreaMostlyBelowSea(pos, Mathf.Min(radius, 200f))) continue;

            bool ok = true;
            for (int i = 0; i < contentClusters.Count; i++)
            {
                var other = contentClusters[i];
                float centerD = Vector2.Distance(pos, other.center);
                float edgeDist = centerD - (radius + other.radius);
                if (edgeDist < 0f) { ok = false; break; }
                if (edgeDist < exclusionRingMeters) { ok = false; break; }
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

        attemptsPerNew = contentPlacementAttempts * 2;
        generated = 0;

        while (currentIslandCount < minIslandCount && attemptsPerNew > 0)
        {
            attemptsPerNew--;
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

        if (saveAfter) SaveClusters();
    }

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
            float jagged = Mathf.Lerp(0.65f, 1.1f, (noise + 1f) * 0.5f);
            float contrib = baseFall * jagged;
            contrib *= Mathf.SmoothStep(0f, 1f, 1f - nd);
            sum += contrib;
            if (sum >= 1f) return 1f;
        }
        return Mathf.Clamp01(sum);
    }

    public static float GetContentMaskAtWorldStatic(float wx, float wz) => Instance == null ? 0f : Instance.GetContentMaskAtWorld(wx, wz);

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

    // Optional reflection-based H wrapper (safe if HIGHTSCRIPT missing)
    class OptionalH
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

    static int IntFromTicks()
    {
        long ticks = DateTime.UtcNow.Ticks;
        return (int)(ticks & 0x7FFFFFFF);
    }
}