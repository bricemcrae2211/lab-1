// (Modified: spawn chunks at configurable Y offset and show gizmos in Edit mode)
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[AddComponentMenu("Environment/Infinite Terrain Generator (Minimal)")]
public class worldgenaratorescript : MonoBehaviour
{
    [Serializable]
    public struct PeakCenter
    {
        public Vector2 pos;        // world X,Z
        public float heightMeters; // positive = mountain, negative = valley
        public float baseRadius;   // influence radius (meters)
        public float coreRadius;   // inner flat/top radius (meters)
        public float shapeSeed;    // extra seed for per-peak variation
        public float axisX;        // anisotropy axis
        public float axisY;
        public float rotation;     // rotation used for elongated peaks
        public int terrainId;      // optional id linking to created terrain
        public int clusterId;      // group id for gizmo drawing
    }

    [Header("Grid")]
    [Range(1, 8)] public int gridRadius = 5;
    public float chunkSize = 200f;
    public float maxHeight = 60f;
    [Tooltip("Must be 2^n + 1 (e.g., 129, 257).")]
    public int heightmapResolution = 129;

    [Header("Peaks / Clusters")]
    public int seed = 12345;

    [Header("Randomization Modes")]
    [Tooltip("If true the generator will use a new random seed per run.")]
    public bool randomizeSeedEachRun = true;
    [Tooltip("If true generate chunk peaks nondeterministically (true random each chunk). If false generation is deterministic per seed+chunk.")]
    public bool fullyRandomizeChunks = false;
    [Tooltip("Allow negative-height valleys as well as positive peaks.")]
    public bool allowValleys = true;
    [Range(0f, 1f)] public float valleyChance = 0.15f;
    [Range(0f, 2f)] public float valleyDepthMultiplier = 0.5f;

    [Header("Mountain Ranges (large clusters)")]
    [Range(0, 8)] public int mountainRangeCount = 2;
    [Range(1, 32)] public int mountainRangeRadiusChunks = 10;
    [Range(1, 300)] public int mountainRangePeakMin = 20;
    [Range(1, 300)] public int mountainRangePeakMax = 30;

    [Header("Range tuning")]
    [Range(1f, 4f)] public float rangeCompactness = 1.8f;
    [Range(1f, 4f)] public float rangePeakMultiplier = 2.0f;
    [Range(1f, 4f)] public float baseRadiusMultiplier = 1.5f;
    [Range(1f, 4f)] public float rangeSpreadMultiplier = 2f;

    [Header("Mountain top / base sizing")]
    [Range(0.05f, 1f)] public float peakTopSizeFactor = 0.25f;

    [Header("Cluster (legacy small clusters)")]
    [Range(0f, 1f)] public float clusterChance = 0.05f;
    [Range(1, 30)] public int clusterMinSize = 3;
    [Range(1, 100)] public int clusterMaxSize = 10;
    public float clusterRadiusMeters = 200f;

    public float peakHeightMin = 8f;
    public float peakHeightMax = 40f;

    [Header("Shape / Naturalness")]
    [Range(0.6f, 2.5f)] public float peakSharpness = 1.25f;
    [Range(0f, 1f)] public float bumpFactor = 0.18f;
    public float bumpNoiseScale = 0.03f;

    [Header("Spawn / Waves")]
    public int spawnChunkRadius = 5;
    public float spawnWaveAmplitude = 2.5f;
    public float spawnWaveFrequency = 0.02f;

    [Header("Global wave")]
    public float globalWaveAmplitude = 0.6f;
    public float globalWaveFrequency = 0.008f;

    [Header("Performance")]
    public int maxCreatesPerFrame = 4;

    [Header("Editor / Debug")]
    public bool drawMountainGizmos = true;
    public Color gizmoPeakColor = Color.red;
    public Color gizmoClusterColor = Color.yellow;
    public float gizmoPeakVisibleRadius = 10f;
    public float gizmoClusterVisibleRadius = 10f;

    [Header("Runtime behavior")]
    public bool neverUnloadChunks = false;

    [Header("Unload tuning")]
    public float unloadPaddingMeters = 50f;
    public float unloadCheckInterval = 0.5f;
    [Range(1f, 5f)] public float unloadDistanceMultiplier = 2.0f;

    [Header("Persistence")]
    public bool persistRangesToDisk = false;
    public string rangesFileName = "mountainRanges.json";

    [Header("Peak sizing")]
    public float peakBaseRadiusMin = 8f;
    public float peakBaseRadiusMax = 20f;
    [Range(0.005f, 1f)] public float peakCoreToBaseRatio = 0.0333f;

    [Header("Regional variation")]
    public float regionNoiseScale = 0.001f;
    public float regionThreshold1 = 0.33f;
    public float regionThreshold2 = 0.66f;

    [Header("Spawn / Delete distances (meters)")]
    public float spawnDistanceMeters = 500f;
    public float deleteDistanceMeters = 700f;

    [Header("Region Gizmos")]
    public bool drawRegionGizmos = true;
    [Range(1, 128)] public int regionDrawRadiusChunks = 24;
    public Color plainsRegionColor = new Color(0.40f, 0.80f, 0.40f, 0.15f);
    public Color alpineRegionColor = new Color(0.60f, 0.80f, 1.00f, 0.15f);
    public Color desertRegionColor = new Color(0.95f, 0.85f, 0.40f, 0.15f);
    public Color volcanicRegionColor = new Color(0.90f, 0.40f, 0.30f, 0.15f);

    [Header("Region Names & Random Colors")]
    public bool randomizeRegionNamesAndColors = true;

    // New: spawn chunk GameObjects at this Y offset so world terrain lives at +offset
    [Header("World vertical offset")]
    [Tooltip("Set this to 200 so terrain GameObjects are placed at Y=200. This keeps terrain above Y=0 while valleys remain as depressions.")]
    public float chunkWorldYOffset = 200f;

    readonly Dictionary<Vector2Int, Terrain> chunks = new Dictionary<Vector2Int, Terrain>();
    readonly Queue<Vector2Int> createQueue = new Queue<Vector2Int>();

    // per-chunk cached peaks (kept for backward compatibility but not used when peaksPerChunk==0)
    readonly Dictionary<Vector2Int, List<PeakCenter>> perChunkPeaks = new Dictionary<Vector2Int, List<PeakCenter>>();

    [Header("References")]
    public Transform player;

    Vector2Int lastPlayerChunk = new Vector2Int(int.MinValue, int.MinValue);
    double lastUnloadCheckTime = 0.0;

    enum MountainRegion { Plains = 0, Alpine = 1, Desert = 2, Volcanic = 3 }
    struct RegionModifiers { public float heightMultiplier; public float baseRadiusMultiplier; public float coreToBaseRatio; public float bumpFactor; public float sharpness; }

    // region runtime mappings
    Dictionary<MountainRegion, string> regionDisplayNames = new Dictionary<MountainRegion, string>();
    Dictionary<MountainRegion, Color> regionRandomColors = new Dictionary<MountainRegion, Color>();
    bool regionDataInitialized = false;

    // Per-chunk region mapping (ensures every chunk has a defined region)
    readonly Dictionary<Vector2Int, MountainRegion> chunkRegions = new Dictionary<Vector2Int, MountainRegion>();

    // Global cached peaks (used to create seamless world; cached per center+radius+seed)
    List<PeakCenter> cachedPeaks = null;
    Vector2Int cachedPeaksCenter = new Vector2Int(int.MinValue, int.MinValue);
    int cachedPeaksRadius = -1;
    int cachedPeaksSeed = int.MinValue;

    void Start()
    {
        if (player == null && Camera.main != null) player = Camera.main.transform;

        if (randomizeSeedEachRun)
        {
            seed = UnityEngine.Random.Range(1, int.MaxValue);
        }

        InitializeRegionData();

        // ensure regionNoiseScale stays sensible
        regionNoiseScale = Mathf.Clamp(regionNoiseScale, 0.00005f, 0.005f);

        if (player != null) lastPlayerChunk = WorldToChunk(player.position);

        UpdateGrid(forceRebuildAll: false);

        if (Application.isPlaying)
            StartCoroutine(InitialCreateCoroutine());
        else
        {
            int immediateCreates = 0;
            while (createQueue.Count > 0 && immediateCreates < Mathf.Max(1, maxCreatesPerFrame))
            {
                var k = createQueue.Dequeue();
                if (!chunks.ContainsKey(k))
                {
                    CreateChunk(k);
                    immediateCreates++;
                }
            }
        }
    }

    IEnumerator InitialCreateCoroutine()
    {
        yield return new WaitForSeconds(0.25f);
        while (createQueue.Count > 0)
        {
            int createdThisFrame = 0;
            while (createQueue.Count > 0 && createdThisFrame < Mathf.Max(1, maxCreatesPerFrame))
            {
                var k = createQueue.Dequeue();
                if (!chunks.ContainsKey(k))
                    CreateChunk(k);
                createdThisFrame++;
            }
            yield return null;
        }
    }

    void Update()
    {
        if (player == null) return;

        var currentChunk = WorldToChunk(player.position);
        if (currentChunk != lastPlayerChunk)
        {
            lastPlayerChunk = currentChunk;
            UpdateGrid(forceRebuildAll: false);
        }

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

        SetNeighbors();

        if (!neverUnloadChunks)
        {
            if (EditorApplicationOrPlayTime() - lastUnloadCheckTime >= unloadCheckInterval)
            {
                lastUnloadCheckTime = EditorApplicationOrPlayTime();
                UnloadFarChunks();
            }
        }
    }

    double EditorApplicationOrPlayTime()
    {
#if UNITY_EDITOR
        return EditorApplication.isPlaying ? EditorApplication.timeSinceStartup : EditorApplication.timeSinceStartup;
#else
        return Time.realtimeSinceStartupAsDouble;
#endif
    }

    Vector2Int WorldToChunk(Vector3 worldPos)
    {
        int cx = Mathf.FloorToInt(worldPos.x / chunkSize);
        int cz = Mathf.FloorToInt(worldPos.z / chunkSize);
        return new Vector2Int(cx, cz);
    }

    void UpdateGrid(bool forceRebuildAll)
    {
        if (player == null) return;
        var center = WorldToChunk(player.position);

        int spawnRadiusChunks = Mathf.Max(1, Mathf.CeilToInt(spawnDistanceMeters / chunkSize));
        int effectiveRadius = Mathf.Max(gridRadius, spawnRadiusChunks);

        var desired = new HashSet<Vector2Int>();
        for (int dz = -effectiveRadius; dz <= effectiveRadius; dz++)
            for (int dx = -effectiveRadius; dx <= effectiveRadius; dx++)
            {
                var key = new Vector2Int(center.x + dx, center.y + dz);
                desired.Add(key);

                // Ensure region assigned for every desired chunk (deterministic)
                if (!chunkRegions.ContainsKey(key))
                {
                    float wx = (key.x + 0.5f) * chunkSize;
                    float wz = (key.y + 0.5f) * chunkSize;
                    chunkRegions[key] = GetRegionForPosition(new Vector2(wx, wz));
                }
            }

        foreach (var key in desired)
            if (forceRebuildAll || !chunks.ContainsKey(key))
                createQueue.Enqueue(key);

        if (neverUnloadChunks || !forceRebuildAll) return;

        var toRemove = new List<Vector2Int>();
        foreach (var kv in chunks)
            if (!desired.Contains(kv.Key))
                toRemove.Add(kv.Key);

        foreach (var key in toRemove)
        {
            if (chunks.TryGetValue(key, out var t) && t != null) DestroyImmediate(t.gameObject);
            chunks.Remove(key);
            chunkRegions.Remove(key);
            perChunkPeaks.Remove(key);
        }
    }

    void CreateChunk(Vector2Int key)
    {
        var td = new TerrainData();
        td.heightmapResolution = Mathf.Clamp(heightmapResolution, 33, 4097);
        if (!IsPow2Plus1(td.heightmapResolution)) td.heightmapResolution = ClosestPow2Plus1(td.heightmapResolution);
        td.size = new Vector3(chunkSize, maxHeight, chunkSize);

        float[,] heights = CreateFlatHeights(td.heightmapResolution, 0f);
        td.SetHeights(0, 0, heights);

        GameObject go = Terrain.CreateTerrainGameObject(td);
        go.name = $"Terrain_{key.x}_{key.y}";
        // spawn terrain at configured world Y offset so terrain surface sits above Y=0
        go.transform.position = new Vector3(key.x * chunkSize, chunkWorldYOffset, key.y * chunkSize);

        var terrain = go.GetComponent<Terrain>();
        terrain.drawInstanced = true;
        terrain.allowAutoConnect = false;

        chunks[key] = terrain;

        // assign region for newly created chunk (center sample)
        float wx = (key.x + 0.5f) * chunkSize;
        float wz = (key.y + 0.5f) * chunkSize;
        chunkRegions[key] = GetRegionForPosition(new Vector2(wx, wz));

        GenerateAndApplyHeightsForChunk(key, terrain);
    }

    void SetNeighbors()
    {
        foreach (var kvp in chunks)
        {
            var k = kvp.Key; var t = kvp.Value;
            chunks.TryGetValue(new Vector2Int(k.x - 1, k.y), out var west);
            chunks.TryGetValue(new Vector2Int(k.x, k.y + 1), out var north);
            chunks.TryGetValue(new Vector2Int(k.x + 1, k.y), out var east);
            chunks.TryGetValue(new Vector2Int(k.x, k.y - 1), out var south);
            t.SetNeighbors(west, north, east, south);
        }
    }

    void UnloadFarChunks()
    {
        if (player == null) return;
        if (neverUnloadChunks) return;

        float threshold = Mathf.Max(deleteDistanceMeters, spawnDistanceMeters) + unloadPaddingMeters;
        float thresholdSqr = threshold * threshold;

        var playerPos2 = new Vector2(player.position.x, player.position.z);
        var toRemove = new List<Vector2Int>();

        foreach (var kv in chunks)
        {
            var chunkKey = kv.Key;
            var terrain = kv.Value;
            if (terrain == null) { toRemove.Add(chunkKey); continue; }

            var chunkCenter = new Vector2((chunkKey.x + 0.5f) * chunkSize, (chunkKey.y + 0.5f) * chunkSize);
            float dsq = (chunkCenter - playerPos2).sqrMagnitude;
            if (dsq > thresholdSqr)
            {
                toRemove.Add(chunkKey);
            }
        }

        if (toRemove.Count == 0) return;

#if UNITY_EDITOR
        bool play = EditorApplication.isPlaying;
#else
        bool play = Application.isPlaying;
#endif

        foreach (var key in toRemove)
        {
            if (!chunks.TryGetValue(key, out var t) || t == null) { chunks.Remove(key); chunkRegions.Remove(key); perChunkPeaks.Remove(key); continue; }

            var td = t.terrainData;
            var go = t.gameObject;

            if (play)
            {
                Destroy(go);
                if (td != null) Destroy(td);
            }
            else
            {
#if UNITY_EDITOR
                DestroyImmediate(go);
                if (td != null) DestroyImmediate(td);
#endif
            }

            chunks.Remove(key);
            chunkRegions.Remove(key);
            perChunkPeaks.Remove(key);
        }
    }

    // Keep per-chunk generator for backward compatibility (unused when peaksPerChunk==0)
    List<PeakCenter> BuildPeaksForChunk(Vector2Int chunkKey)
    {
        if (!fullyRandomizeChunks && perChunkPeaks.TryGetValue(chunkKey, out var cached) && cached != null)
            return cached;

        System.Random rnd;
        if (fullyRandomizeChunks)
            rnd = new System.Random(); // non-deterministic
        else
            rnd = new System.Random(HashInts(chunkKey.x, chunkKey.y, seed));

        var list = new List<PeakCenter>();
        float chunkWorldX = chunkKey.x * chunkSize;
        float chunkWorldZ = chunkKey.y * chunkSize;

        // count intentionally omitted for peaksPerChunk==0 design; keep method for future use.
        int count = 0;

        for (int i = 0; i < count; i++)
        {
            float ux = (float)rnd.NextDouble();
            float uz = (float)rnd.NextDouble();
            float px = Mathf.Lerp(chunkWorldX, chunkWorldX + chunkSize, ux);
            float pz = Mathf.Lerp(chunkWorldZ, chunkWorldZ + chunkSize, uz);

            var region = GetRegionForPosition(new Vector2(px, pz));
            var mods = GetModifiersForRegion(region);

            float h = Mathf.Lerp(peakHeightMin, peakHeightMax, (float)rnd.NextDouble());
            // allow valley
            if (allowValleys && rnd.NextDouble() < valleyChance)
                h = -h * valleyDepthMultiplier;

            h *= mods.heightMultiplier;

            float baseR = Mathf.Lerp(peakBaseRadiusMin, peakBaseRadiusMax, (float)rnd.NextDouble()) * baseRadiusMultiplier * mods.baseRadiusMultiplier;
            baseR = Mathf.Max(1f, baseR);

            float coreR = Mathf.Clamp(baseR * Mathf.Clamp(mods.coreToBaseRatio, 0.005f, 1f), 0.05f, baseR);

            var pc = new PeakCenter
            {
                pos = new Vector2(px, pz),
                heightMeters = h,
                baseRadius = baseR,
                coreRadius = coreR,
                shapeSeed = (float)rnd.NextDouble(),
                axisX = (float)rnd.NextDouble(),
                axisY = (float)rnd.NextDouble(),
                rotation = (float)rnd.NextDouble() * 360f,
                terrainId = chunkKey.GetHashCode(),
                clusterId = chunkKey.x ^ chunkKey.y
            };

            list.Add(pc);
        }

        if (!fullyRandomizeChunks)
            perChunkPeaks[chunkKey] = list;

        return list;
    }

    // Build global peaks (cached) — ensures seamless world without holes
    List<PeakCenter> BuildGlobalPeaks(Vector2Int centerChunk, int radiusChunks)
    {
        // Use cache when exact same (center,radius,seed) requested
        if (cachedPeaks != null && cachedPeaksCenter == centerChunk && cachedPeaksRadius == radiusChunks && cachedPeaksSeed == seed)
            return cachedPeaks;

        var peaks = new List<PeakCenter>();
        var seen = new HashSet<long>();
        float dedupeScale = 1000f;
        int clusterIdCounter = 1;

        // Large mountain ranges (global clusters)
        for (int r = 0; r < Mathf.Max(0, mountainRangeCount); r++)
        {
            int baseHash = HashInts(seed, r, 0);
            var rnd = new System.Random(baseHash);

            float rangeRadiusMeters = mountainRangeRadiusChunks * chunkSize;
            float worldRange = Mathf.Max(1f, radiusChunks * chunkSize * rangeSpreadMultiplier);
            double ang = rnd.NextDouble() * Math.PI * 2.0;
            float rx = (float)(Mathf.Cos((float)ang) * (float)rnd.NextDouble());
            float rz = (float)(Mathf.Sin((float)ang) * (float)rnd.NextDouble());
            float rangeCenterX = centerChunk.x * chunkSize + rx * worldRange;
            float rangeCenterZ = centerChunk.y * chunkSize + rz * worldRange;

            int raw = rnd.Next(mountainRangePeakMin, mountainRangePeakMax + 1);
            int target = Mathf.Max(mountainRangePeakMin, Mathf.RoundToInt(raw * rangePeakMultiplier));

            int added = 0;
            int attempts = 0;
            int maxAttempts = Mathf.Max(target * 6, 200);
            while (added < target && attempts < maxAttempts)
            {
                attempts++;
                double a = rnd.NextDouble() * Math.PI * 2.0;
                float u = (float)rnd.NextDouble();
                float dist = rangeRadiusMeters * Mathf.Pow(u, rangeCompactness);
                float px = rangeCenterX + Mathf.Cos((float)a) * dist;
                float pz = rangeCenterZ + Mathf.Sin((float)a) * dist;

                long kx = (long)Mathf.Round(px * dedupeScale);
                long kz = (long)Mathf.Round(pz * dedupeScale);
                long comb = (kx << 32) | (kz & 0xffffffffL);
                if (seen.Contains(comb)) continue;
                seen.Add(comb);

                var region = GetRegionForPosition(new Vector2(px, pz));
                var mods = GetModifiersForRegion(region);

                float baseHeight = Mathf.Lerp(peakHeightMin, peakHeightMax, (float)rnd.NextDouble()) * (1.0f + (float)rnd.NextDouble() * 0.5f);
                float height = baseHeight * mods.heightMultiplier;

                float baseR = Mathf.Lerp(peakBaseRadiusMin, peakBaseRadiusMax, (float)rnd.NextDouble()) * baseRadiusMultiplier * mods.baseRadiusMultiplier;
                baseR = Mathf.Max(1f, baseR);

                float coreR = Mathf.Clamp(baseR * Mathf.Clamp(mods.coreToBaseRatio, 0.005f, 1f), 0.05f, baseR);

                peaks.Add(new PeakCenter { pos = new Vector2(px, pz), heightMeters = height, baseRadius = baseR, coreRadius = coreR, clusterId = clusterIdCounter });
                added++;
            }

            if (added < target)
                Debug.LogWarning($"worldgenaratorescript: range {r} added {added}/{target} peaks (duplicates limited).");

            clusterIdCounter++;
        }

        // Legacy small clusters — deterministic per seed+chunk to ensure coverage and seamlessness
        for (int dz = -radiusChunks; dz <= radiusChunks; dz++)
        {
            for (int dx = -radiusChunks; dx <= radiusChunks; dx++)
            {
                var ck = new Vector2Int(centerChunk.x + dx, centerChunk.y + dz);
                int h = HashInts(ck.x, ck.y, seed + 12345);
                var rnd = new System.Random(h);

                if (rnd.NextDouble() < clusterChance)
                {
                    int thisSize = Mathf.Clamp(rnd.Next(clusterMinSize, clusterMaxSize + 1), clusterMinSize, clusterMaxSize);
                    float chunkWorldX = ck.x * chunkSize;
                    float chunkWorldZ = ck.y * chunkSize;
                    for (int i = 0; i < thisSize; i++)
                    {
                        float ux = (float)rnd.NextDouble();
                        float uz = (float)rnd.NextDouble();
                        float px = Mathf.Lerp(chunkWorldX, chunkWorldX + chunkSize, ux);
                        float pz = Mathf.Lerp(chunkWorldZ, chunkWorldZ + chunkSize, uz);

                        long kx = (long)Mathf.Round(px * dedupeScale);
                        long kz = (long)Mathf.Round(pz * dedupeScale);
                        long comb = (kx << 32) | (kz & 0xffffffffL);
                        if (seen.Contains(comb)) continue;
                        seen.Add(comb);

                        var region = GetRegionForPosition(new Vector2(px, pz));
                        var mods = GetModifiersForRegion(region);

                        float height = Mathf.Lerp(peakHeightMin * 0.6f, peakHeightMax * 0.8f, (float)rnd.NextDouble()) * mods.heightMultiplier;
                        // Replace this line (inside BuildGlobalPeaks, legacy small clusters loop):
                        // float baseR = Mathf.Lerp(peakBaseRadiusMin * 0.6f, peakBaseRadiusMax, (float)rnd.NextDouble()) * baseRadiusMultiplier *.mods.baseRadiusMultiplier;

                        // With this corrected line:
                        float baseR = Mathf.Lerp(peakBaseRadiusMin * 0.6f, peakBaseRadiusMax, (float)rnd.NextDouble()) * baseRadiusMultiplier * mods.baseRadiusMultiplier;
                        baseR = Mathf.Max(1f, baseR);

                        float coreR = Mathf.Clamp(baseR * Mathf.Clamp(mods.coreToBaseRatio, 0.005f, 1f), 0.05f, baseR);
                        peaks.Add(new PeakCenter { pos = new Vector2(px, pz), heightMeters = height, baseRadius = baseR, coreRadius = coreR, clusterId = clusterIdCounter });
                    }
                    clusterIdCounter++;
                }
            }
        }

        cachedPeaks = peaks;
        cachedPeaksCenter = centerChunk;
        cachedPeaksRadius = radiusChunks;
        cachedPeaksSeed = seed;
        return cachedPeaks;
    }

    void GenerateAndApplyHeightsForChunk(Vector2Int chunkKey, Terrain t)
    {
        var td = t.terrainData;
        int res = td.heightmapResolution;
        float vertical = Mathf.Max(1f, td.size.y);
        var finalNorm = new float[res, res];

        // Build global peaks centered around the chunkKey to ensure deterministic, seamless coverage.
        int peakRadiusChunks = Mathf.Max(gridRadius, mountainRangeRadiusChunks + 2);
        var peaks = BuildGlobalPeaks(chunkKey, peakRadiusChunks);

        Vector3 pos = t.transform.position;
        float inv = 1f / (res - 1);

        for (int z = 0; z < res; z++)
        {
            float wz = pos.z + z * inv * td.size.z;
            for (int x = 0; x < res; x++)
            {
                float wx = pos.x + x * inv * td.size.x;

                float baseMeters = (Mathf.PerlinNoise(wx * globalWaveFrequency, wz * globalWaveFrequency) - 0.5f) * 2f * globalWaveAmplitude;

                if (player != null)
                {
                    float spawnDist = Vector2.Distance(new Vector2(wx, wz), new Vector2(player.position.x, player.position.z));
                    if (spawnDist <= spawnDistanceMeters)
                    {
                        float p = Mathf.PerlinNoise(wx * spawnWaveFrequency, wz * spawnWaveFrequency) - 0.5f;
                        float fall = 1f - Mathf.Clamp01(spawnDist / spawnDistanceMeters);
                        baseMeters += p * 2f * spawnWaveAmplitude * fall;
                    }
                }

                float meters = baseMeters;
                for (int i = 0; i < peaks.Count; i++)
                {
                    var pc = peaks[i];
                    float dx = wx - pc.pos.x, dz = wz - pc.pos.y;
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d > pc.baseRadius) continue;

                    float tnorm;
                    if (d <= pc.coreRadius)
                        tnorm = 1f;
                    else
                    {
                        float denom = Mathf.Max(1e-5f, pc.baseRadius - pc.coreRadius);
                        tnorm = Mathf.Clamp01(1f - ((d - pc.coreRadius) / denom));
                    }

                    float shape = Mathf.Pow(tnorm, peakSharpness);
                    float bump = (Mathf.PerlinNoise((wx + pc.pos.x) * bumpNoiseScale, (wz + pc.pos.y) * bumpNoiseScale) - 0.5f) * 2f;
                    shape += bump * bumpFactor * 0.5f * tnorm;
                    shape = Mathf.Clamp01(shape);
                    meters += pc.heightMeters * shape;
                }

                // map meters [0,vertical] into [0,1]
                finalNorm[z, x] = Mathf.Clamp01(Mathf.Clamp(meters, 0f, vertical) / vertical);
            }
        }

        try
        {
            td.SetHeights(0, 0, finalNorm);
#if UNITY_EDITOR
            EditorUtility.SetDirty(td);
#endif
            t.Flush();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"GenerateAndApplyHeightsForChunk failed on {t.name}: {e.Message}");
        }
    }

#if UNITY_EDITOR
    // Draw merged region components and place one label at each component's center-most chunk.
    void OnDrawGizmos()
    {
        // Show gizmos in Edit mode as well (removed Application.isPlaying guard)
        if (!drawMountainGizmos && !drawRegionGizmos) return;

        Vector2Int centerChunk = (player != null) ? WorldToChunk(player.position) : Vector2Int.zero;
        int r = Mathf.Max(1, regionDrawRadiusChunks);

        // Build region map for the square area [centerChunk - r .. centerChunk + r]
        int size = r * 2 + 1;
        MountainRegion[,] map = new MountainRegion[size, size];
        for (int dz = -r; dz <= r; dz++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                var ck = new Vector2Int(centerChunk.x + dx, centerChunk.y + dz);
                if (chunkRegions.TryGetValue(ck, out var assigned))
                    map[dz + r, dx + r] = assigned;
                else
                {
                    float wx = (ck.x + 0.5f) * chunkSize;
                    float wz = (ck.y + 0.5f) * chunkSize;
                    map[dz + r, dx + r] = GetRegionForPosition(new Vector2(wx, wz));
                }
            }
        }

        bool[,] visited = new bool[size, size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                if (visited[y, x]) continue;

                MountainRegion compRegion = map[y, x];

                var stack = new Stack<(int sx, int sy)>();
                var cells = new List<Vector2Int>();
                stack.Push((x, y));
                visited[y, x] = true;

                while (stack.Count > 0)
                {
                    var (sx, sy) = stack.Pop();
                    int cx = sx - r;
                    int cz = sy - r;
                    cells.Add(new Vector2Int(centerChunk.x + cx, centerChunk.y + cz));

                    var nbrs = new (int nx, int ny)[] { (sx + 1, sy), (sx - 1, sy), (sx, sy + 1), (sx, sy - 1) };
                    foreach (var (nx, ny) in nbrs)
                    {
                        if (nx < 0 || nx >= size || ny < 0 || ny >= size) continue;
                        if (visited[ny, nx]) continue;
                        if (map[ny, nx] != compRegion) continue;
                        visited[ny, nx] = true;
                        stack.Push((nx, ny));
                    }
                }

                if (cells.Count == 0) continue;

                int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
                Vector2 avg = Vector2.zero;
                foreach (var c in cells)
                {
                    minX = Mathf.Min(minX, c.x);
                    maxX = Mathf.Max(maxX, c.x);
                    minZ = Mathf.Min(minZ, c.y);
                    maxZ = Mathf.Max(maxZ, c.y);
                    avg += new Vector2(c.x + 0.5f, c.y + 0.5f);
                }
                avg /= cells.Count;

                float left = minX * chunkSize;
                float right = (maxX + 1) * chunkSize;
                float bottom = minZ * chunkSize;
                float top = (maxZ + 1) * chunkSize;

                Vector3 rectCenter = new Vector3((left + right) * 0.5f, 0.02f, (bottom + top) * 0.5f);
                Vector3 rectSize = new Vector3((right - left), 0.02f, (top - bottom));

                Color col = GetColorForRegion(compRegion);
                Gizmos.color = new Color(col.r, col.g, col.b, Mathf.Clamp01(col.a * 0.25f));
                Gizmos.DrawCube(rectCenter, rectSize);

                Gizmos.color = new Color(col.r, col.g, col.b, Mathf.Clamp01(col.a * 1.0f));
                Gizmos.DrawWireCube(rectCenter, rectSize);

                Vector2 centroidChunk = new Vector2(Mathf.Floor(avg.x), Mathf.Floor(avg.y));
                Vector3 labelPos = new Vector3((centroidChunk.x + 0.5f) * chunkSize, 0.5f, (centroidChunk.y + 0.5f) * chunkSize);
                Handles.color = Color.white;
                Handles.Label(labelPos, GetNameForRegion(compRegion));
            }
        }

        int peakRadiusChunks = Mathf.Max(1, Mathf.Max(regionDrawRadiusChunks, gridRadius));
        if (cachedPeaks == null) cachedPeaks = BuildGlobalPeaks(centerChunk, peakRadiusChunks);

        if (drawMountainGizmos && cachedPeaks != null && cachedPeaks.Count > 0)
        {
            var groups = new Dictionary<int, List<PeakCenter>>();
            foreach (var p in cachedPeaks)
            {
                if (!groups.TryGetValue(p.clusterId, out var list)) { list = new List<PeakCenter>(); groups[p.clusterId] = list; }
                list.Add(p);
            }

            foreach (var kv in groups)
            {
                int id = kv.Key;
                var list = kv.Value;
                if (id == 0) continue;

                Vector2 centroid = Vector2.zero;
                foreach (var p in list) centroid += p.pos;
                centroid /= list.Count;

                Vector3 center3 = new Vector3(centroid.x, 0.2f, centroid.y);

                float drawRadius = Mathf.Max(1f, gizmoClusterVisibleRadius);
                Handles.color = new Color(gizmoClusterColor.r, gizmoClusterColor.g, gizmoClusterColor.b, 0.25f);
                Handles.DrawSolidDisc(center3, Vector3.up, drawRadius);

                Handles.color = Color.white;
                Handles.Label(center3 + Vector3.up * 2.0f, $"{GetNameForRegion(GetRegionForPosition(centroid))} ({list.Count} peaks)");

                Gizmos.color = gizmoPeakColor;
                foreach (var p in list)
                {
                    Vector3 wp = new Vector3(p.pos.x, 0.2f, p.pos.y);
                    Gizmos.color = new Color(gizmoPeakColor.r, gizmoPeakColor.g, gizmoPeakColor.b, 0.5f);
                    Gizmos.DrawWireSphere(wp, Mathf.Max(0.1f, p.baseRadius));
                    Gizmos.color = gizmoPeakColor;
                    Gizmos.DrawWireSphere(wp, Mathf.Max(0.1f, p.coreRadius));
                }
            }
        }
    }
#endif

    // region color/name helpers
    void InitializeRegionData()
    {
        var rnd = new System.Random(seed);
        string[] prefixes = { "North", "High", "Stone", "Silent", "Wind", "Storm", "Sun", "Iron", "Crystal", "Shadow", "Elder", "Wild" };
        string[] suffixes = { "Vale", "Range", "Heights", "Plains", "Wastes", "Thicket", "Hollow", "Ridge", "Basin", "Fields", "Terrace", "Fells" };

        foreach (MountainRegion r in Enum.GetValues(typeof(MountainRegion)))
        {
            string name = randomizeRegionNamesAndColors ? $"{prefixes[rnd.Next(prefixes.Length)]} {suffixes[rnd.Next(suffixes.Length)]}" : r.ToString();
            regionDisplayNames[r] = name;

            float h = (float)rnd.NextDouble();
            float sCol = 0.6f;
            float vCol = 0.9f;
            Color baseCol = Color.HSVToRGB(h, sCol, vCol);
            baseCol.a = 0.18f;
            regionRandomColors[r] = baseCol;
        }

        regionRandomColors[MountainRegion.Plains] = plainsRegionColor;
        regionRandomColors[MountainRegion.Alpine] = alpineRegionColor;
        regionRandomColors[MountainRegion.Desert] = desertRegionColor;
        regionRandomColors[MountainRegion.Volcanic] = volcanicRegionColor;

        regionDataInitialized = true;
    }

    private Color GetColorForRegion(MountainRegion region)
    {
        if (!regionDataInitialized) InitializeRegionData();
        if (regionRandomColors.TryGetValue(region, out var c)) return c;
        return plainsRegionColor;
    }

    private string GetNameForRegion(MountainRegion region)
    {
        if (!regionDataInitialized) InitializeRegionData();
        if (regionDisplayNames.TryGetValue(region, out var n)) return n;
        return region.ToString();
    }

    MountainRegion GetRegionForPosition(Vector2 pos)
    {
        float ox = (seed & 0xFFFF) * 0.0001f;
        float oy = ((seed >> 16) & 0xFFFF) * 0.0001f;
        float n = Mathf.PerlinNoise((pos.x + ox) * regionNoiseScale, (pos.y + oy) * regionNoiseScale);
        if (n < regionThreshold1) return MountainRegion.Plains;
        if (n < regionThreshold2) return MountainRegion.Alpine;
        return (n < (regionThreshold2 + (1 - regionThreshold2) * 0.5f)) ? MountainRegion.Desert : MountainRegion.Volcanic;
    }

    RegionModifiers GetModifiersForRegion(MountainRegion region)
    {
        switch (region)
        {
            case MountainRegion.Alpine:
                return new RegionModifiers { heightMultiplier = 1.2f, baseRadiusMultiplier = 0.9f, coreToBaseRatio = Mathf.Clamp(peakCoreToBaseRatio * 0.6f, 0.005f, 1f), bumpFactor = bumpFactor * 1.0f, sharpness = Mathf.Clamp(peakSharpness * 1.1f, 0.6f, 3f) };
            case MountainRegion.Desert:
                return new RegionModifiers { heightMultiplier = 0.7f, baseRadiusMultiplier = 1.2f, coreToBaseRatio = Mathf.Clamp(peakCoreToBaseRatio * 1.2f, 0.005f, 1f), bumpFactor = bumpFactor * 0.4f, sharpness = Mathf.Clamp(peakSharpness * 0.9f, 0.6f, 3f) };
            case MountainRegion.Volcanic:
                return new RegionModifiers { heightMultiplier = 1.4f, baseRadiusMultiplier = 1.0f, coreToBaseRatio = Mathf.Clamp(peakCoreToBaseRatio * 0.4f, 0.005f, 1f), bumpFactor = bumpFactor * 1.2f, sharpness = Mathf.Clamp(peakSharpness * 1.3f, 0.6f, 3f) };
            case MountainRegion.Plains:
            default:
                return new RegionModifiers { heightMultiplier = 0.8f, baseRadiusMultiplier = 0.9f, coreToBaseRatio = Mathf.Clamp(peakCoreToBaseRatio * 1.0f, 0.005f, 1f), bumpFactor = bumpFactor * 0.6f, sharpness = peakSharpness };
        }
    }

    // helpers
    static float[,] CreateFlatHeights(int res, float height01)
    {
        var h = new float[res, res];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                h[z, x] = Mathf.Clamp01(height01);
        return h;
    }

    static bool IsPow2Plus1(int v) { int n = v - 1; return n > 0 && (n & (n - 1)) == 0; }

    static int ClosestPow2Plus1(int v)
    {
        int n = Mathf.Clamp(v, 33, 4097) - 1;
        int p = 1;
        while (p < n) p <<= 1;
        int prev = p >> 1;
        int best = (Mathf.Abs(p - n) < Mathf.Abs(prev - n)) ? p : prev;
        return best + 1;
    }

    static int HashInts(int a, int b, int c)
    {
        unchecked { int h = 17; h = h * 31 + a; h = h * 31 + b; h = h * 31 + c; return h; }
    }

    public void RegenerateAll()
    {
#if UNITY_EDITOR
        var allTerrains = Terrain.activeTerrains;
        var toDestroy = new List<GameObject>();
        foreach (var tr in allTerrains)
        {
            if (tr == null) continue;
            if (tr.gameObject.name.StartsWith("Terrain_")) toDestroy.Add(tr.gameObject);
        }
        foreach (var go in toDestroy) DestroyImmediate(go);
#endif
        perChunkPeaks.Clear();

        chunks.Clear();
        createQueue.Clear();
        chunkRegions.Clear();

        // invalidate global cache
        cachedPeaks = null;
        cachedPeaksSeed = int.MinValue;
        cachedPeaksCenter = new Vector2Int(int.MinValue, int.MinValue);
        cachedPeaksRadius = -1;

        if (persistRangesToDisk)
        {
            var path = Path.Combine(Application.persistentDataPath, rangesFileName);
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        seed = UnityEngine.Random.Range(1, int.MaxValue);
        InitializeRegionData();
        Debug.Log($"worldgenaratorescript: new random seed -> {seed}");

        lastPlayerChunk = new Vector2Int(int.MinValue, int.MinValue);
        UpdateGrid(forceRebuildAll: true);
    }
}