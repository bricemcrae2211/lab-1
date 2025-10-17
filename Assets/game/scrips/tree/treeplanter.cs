using System.Collections.Generic;
using UnityEngine;
using Assets.game.scrips; // for TerrainSpawnWatcher

[DisallowMultipleComponent]
public class treeplanter : MonoBehaviour
{
    [Header("Tree Prefab (used as Terrain Tree Prototype)")]
    [Tooltip("Assign a tree prefab (SpeedTree or mesh). For collisions: prefab should have a collider or SpeedTree 'Has Collider'.")]
    public GameObject treePrefab;

    [Header("Placement Count")]
    [Tooltip("If enabled, a random count in [minCount, maxCount] is used per chunk. Otherwise 'count' is used.")]
    public bool randomizeCount = true;
    [Min(0)] public int minCount = 0;
    [Min(0)] public int maxCount = 250;
    [Min(0)] public int count = 200; // used when randomizeCount = false

    [Header("Random / Filters")]
    [Tooltip("Base seed. Per-chunk seed is derived from this + terrain id/position. Set -1 for non-deterministic.")]
    public int seed = 12345;
    [Tooltip("Skip spots steeper than this (degrees).")]
    [Range(0f, 90f)] public float maxSlope = 40f;

    [Header("Planting Policy")]
    [Tooltip("If true and trees already exist on the terrain, skip planting and only grow them (unless Clear Existing First is true).")]
    public bool doNotReplantIfTreesExist = true;

    [Header("Legacy Static Scale (ignored by growth)")]
    [Range(0.05f, 1.0f)] public float minScale = 0.15f;
    [Range(0.05f, 1.0f)] public float maxScale = 0.22f;

    [Header("Growth (all trees, one controller)")]
    [Tooltip("Enable runtime growth for terrain trees.")]
    public bool enableGrowth = true;

    [Tooltip("Base time to reach full size at Time Scale = 1 (seconds).")]
    public float baseDurationSeconds = 5f;

    [Tooltip("Duration multiplier: 1 = 5s, 60 = ~5 minutes, etc.")]
    [Min(1f)] public float timeScale = 1f;

    [Tooltip("Starting size as a fraction of per-tree final size (fallback when not using spawn mix).")]
    [Range(0f, 1f)] public float startSize = 0.2f;

    [Tooltip("Easing from start to final.")]
    public AnimationCurve growthCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Ticking (fixed number of updates)")]
    [Tooltip("Exactly this many updates will be applied over the whole growth, regardless of duration/timeScale.")]
    [Min(1)] public int updatesPerGrowth = 8;

    [Header("Initial spawn mix")]
    [Tooltip("Chance that a planted tree starts fully grown (0..1).")]
    [Range(0f, 1f)] public float spawnFullGrownChance = 0.5f;
    [Tooltip("Chance that a planted tree starts half grown (0..1).")]
    [Range(0f, 1f)] public float spawnHalfGrownChance = 0.4f;
    [Tooltip("Freeze fully grown trees on spawn so they stay at full size forever.")]
    public bool freezeFullyGrownOnSpawn = true;

    [Header("Final size (in meters, converted to scale)")]
    [Tooltip("Estimated prefab height used to convert meters -> scale. Auto-detected from renderers if possible.")]
    public float prototypeHeightMeters = 10f;
    public bool autoDetectPrototypeHeight = true;

    [Tooltip("Minimum/Maximum final tree height in meters. Will be clamped >= player height.")]
    public float minTreeHeightMeters = 8f;
    public float maxTreeHeightMeters = 20f;

    [Tooltip("Assumed player height in meters. Trees will end taller than this.")]
    public float playerHeightMeters = 1.8f;

    [Tooltip("Width/height ratio range. 1 = same width and height scale.")]
    public Vector2 widthToHeightRatioRange = new Vector2(0.7f, 1.1f);

    [Header("Attach/run policy")]
    [Tooltip("If true, do NOT touch existing terrains on enable; only process newly spawned terrains.")]
    public bool onlyGrowNewTerrains = true;

    [Tooltip("When growth finishes, mark and keep trees frozen forever.")]
    public bool freezeWhenComplete = true;

    [Tooltip("Clear existing tree instances before planting on each terrain.")]
    public bool clearExistingFirst = true;

    // Per-instance (when attached on a Terrain)
    Terrain terrain;
    TerrainData data;

    // Growth runtime (fixed-tick schedule)
    float _growthStartTime;
    int _lastTickIndex = -1;
    bool _growing;

    // Encoding of per-tree final sizes into lightmapColor channels
    // We encode finalHeightScale in .r, finalWidthScale in .g, tag in .b (>= tagThreshold), stagger in .a (0..1).
    const float encodeMaxScale = 10f; // supports up to 10x prototype size
    const float tagValue = 0.8f;
    const float tagThreshold = 0.7f;

    // Frozen flag encoding (persist across reload)
    const float freezeTag = 0.98f; // lightmapColor.b >= freezeTag => frozen terrain
    const float freezeThreshold = 0.95f;

    void Awake()
    {
        terrain = GetComponent<Terrain>();
        data = terrain != null ? terrain.terrainData : null;
        if (autoDetectPrototypeHeight) TryDetectPrototypeHeight();
    }

    void OnEnable()
    {
        // React to newly spawned terrains only
        TerrainSpawnWatcher.TerrainSpawned += OnTerrainSpawned;

        // Optionally process existing terrains on enable (disabled by default)
        if (!onlyGrowNewTerrains && terrain != null && data != null)
            GrowExistingOrPlant();
    }

    void OnDisable()
    {
        TerrainSpawnWatcher.TerrainSpawned -= OnTerrainSpawned;
    }

    void Update()
    {
        if (!enableGrowth || terrain == null || data == null) return;
        if (!_growing) return;

        // Compute progress from elapsed time; tick index derived from progress.
        float effectiveDuration = Mathf.Max(0.01f, baseDurationSeconds * Mathf.Max(1f, timeScale));
        float elapsed = Time.time - _growthStartTime;
        float t = Mathf.Clamp01(elapsed / effectiveDuration);
        float k = Mathf.Clamp01(growthCurve.Evaluate(t));

        // Determine which tick we should be at: 0..updatesPerGrowth-1.
        int totalTicks = Mathf.Max(1, updatesPerGrowth);
        int tickIndex = Mathf.Clamp(Mathf.FloorToInt(t * totalTicks), 0, totalTicks - 1);

        // Only act when the next tick boundary is crossed
        if (tickIndex <= _lastTickIndex && t < 1f) return;
        _lastTickIndex = tickIndex;

        var instances = data.treeInstances;
        bool anyChange = false;

        for (int i = 0; i < instances.Length; i++)
        {
            var ti = instances[i];

            // Skip frozen
            Color lmRead = ti.lightmapColor;
            if (lmRead.b >= freezeThreshold)
                continue;

            float finalH, finalW, stagger;
            bool hadEncoding = DecodeFinalScales(lmRead, out finalH, out finalW, out stagger);
            if (!hadEncoding)
            {
                // Not encoded (pre-existing trees). Generate deterministic target from position.
                float stableRand = StableRand01(ti.position);
                float targetHeightMeters = Mathf.Lerp(minTreeHeightMeters, maxTreeHeightMeters, stableRand);
                targetHeightMeters = Mathf.Max(targetHeightMeters, playerHeightMeters + 0.5f);
                float finalHeightScale = Mathf.Clamp(targetHeightMeters / Mathf.Max(0.001f, prototypeHeightMeters), 0.01f, encodeMaxScale);
                float ratio = Mathf.Lerp(widthToHeightRatioRange.x, widthToHeightRatioRange.y, 1f - stableRand);
                float finalWidthScale = Mathf.Clamp(finalHeightScale * ratio, 0.01f, encodeMaxScale);

                ti.lightmapColor = EncodeFinalScales(finalHeightScale, finalWidthScale, stableRand);
                instances[i] = ti;
                finalH = finalHeightScale;
                finalW = finalWidthScale;
                lmRead = ti.lightmapColor;
            }

            // Use current size as the starting factor to avoid shrink/pop
            float startFactorH = Mathf.Clamp01(ti.heightScale / Mathf.Max(0.001f, finalH));
            float startFactorW = Mathf.Clamp01(ti.widthScale / Mathf.Max(0.001f, finalW));

            // Small per-tree time offset for variety
            float kStaggered = Mathf.Clamp01(k * (0.85f + 0.3f * (stagger - 0.5f)));

            float currentH = Mathf.Lerp(finalH * startFactorH, finalH, kStaggered);
            float currentW = Mathf.Lerp(finalW * startFactorW, finalW, kStaggered);

            if (Mathf.Abs(ti.heightScale - currentH) > 0.0001f || Mathf.Abs(ti.widthScale - currentW) > 0.0001f)
            {
                ti.heightScale = currentH;
                ti.widthScale = currentW;
                instances[i] = ti;
                anyChange = true;
            }

            // Freeze at completion
            if (freezeWhenComplete && t >= 1f && lmRead.b < freezeThreshold)
            {
                Color lm = ti.lightmapColor;
                lm.b = freezeTag;
                ti.lightmapColor = lm;
                instances[i] = ti;
                anyChange = true;
            }
        }

        if (anyChange)
        {
            data.treeInstances = instances;
            terrain.Flush();
        }

        if (t >= 1f)
        {
            _growing = false;
        }
    }

    void OnTerrainSpawned(Terrain t)
    {
        if (t == null) return;

        var existing = t.GetComponent<treeplanter>();
        if (existing == null)
        {
            var clone = t.gameObject.AddComponent<treeplanter>();
            CopySettingsTo(clone);
            clone.GrowExistingOrPlant();
        }
        else
        {
            CopySettingsTo(existing);
            existing.GrowExistingOrPlant();
        }
    }

    void GrowExistingOrPlant()
    {
        if (terrain == null || data == null) return;

        if (IsTerrainFrozen())
        {
            _growing = false;
            return;
        }

        if (ShouldSkipPlanting())
        {
            BeginGrowth();
            return;
        }

        PlantTrees();
        BeginGrowth();
    }

    bool ShouldSkipPlanting()
    {
        if (clearExistingFirst) return false;
        int existingCount = data != null ? data.treeInstanceCount : 0;
        return doNotReplantIfTreesExist && existingCount > 0;
    }

    void CopySettingsTo(treeplanter target)
    {
        target.treePrefab = treePrefab;

        target.randomizeCount = randomizeCount;
        target.minCount = minCount;
        target.maxCount = maxCount;
        target.count = count;

        target.seed = seed;
        target.maxSlope = maxSlope;

        target.doNotReplantIfTreesExist = doNotReplantIfTreesExist;

        target.minScale = minScale;
        target.maxScale = maxScale;

        target.enableGrowth = enableGrowth;
        target.baseDurationSeconds = baseDurationSeconds;
        target.timeScale = timeScale;
        target.startSize = startSize;
        target.growthCurve = growthCurve;

        target.updatesPerGrowth = updatesPerGrowth;

        target.spawnFullGrownChance = spawnFullGrownChance;
        target.spawnHalfGrownChance = spawnHalfGrownChance;
        target.freezeFullyGrownOnSpawn = freezeFullyGrownOnSpawn;

        target.prototypeHeightMeters = prototypeHeightMeters;
        target.autoDetectPrototypeHeight = autoDetectPrototypeHeight;
        target.minTreeHeightMeters = minTreeHeightMeters;
        target.maxTreeHeightMeters = maxTreeHeightMeters;
        target.playerHeightMeters = playerHeightMeters;
        target.widthToHeightRatioRange = widthToHeightRatioRange;

        target.onlyGrowNewTerrains = onlyGrowNewTerrains;
        target.freezeWhenComplete = freezeWhenComplete;

        target.clearExistingFirst = clearExistingFirst;
    }

    [ContextMenu("Plant Trees Now (this terrain)")]
    public void PlantTrees()
    {
        if (terrain == null || data == null)
        {
            return;
        }

        if (!clearExistingFirst && doNotReplantIfTreesExist && data.treeInstanceCount > 0)
        {
            Debug.Log($"treeplanter: Skipping planting on '{terrain.name}' (existing trees detected).", terrain);
            return;
        }

        if (treePrefab == null)
        {
            Debug.LogWarning("treeplanter: Assign a treePrefab in the Inspector or set prototypeHeightMeters manually.", this);
            return;
        }

        if (autoDetectPrototypeHeight) TryDetectPrototypeHeight();

        int perChunkCount = randomizeCount
            ? Mathf.Clamp(RandomFromSeedRange(terrain, minCount, Mathf.Max(minCount, maxCount) + 1), minCount, Mathf.Max(minCount, maxCount))
            : count;

        int protoIndex = EnsurePrototype(treePrefab);

        List<TreeInstance> instances = new List<TreeInstance>();
        if (!clearExistingFirst)
            instances.AddRange(data.treeInstances);

        System.Random rng = CreatePerChunkRng(terrain);

        Vector3 size = data.size;
        Vector3 tPos = terrain.transform.position;

        int placed = 0;
        int safety = 0;
        int target = perChunkCount;

        float minMeters = Mathf.Max(minTreeHeightMeters, playerHeightMeters + 0.5f);
        float maxMeters = Mathf.Max(minMeters + 0.1f, maxTreeHeightMeters);

        bool frozenTerrain = IsTerrainFrozen();

        while (placed < target && safety < Mathf.Max(1, target) * 50)
        {
            safety++;

            float lx = (float)rng.NextDouble() * size.x;
            float lz = (float)rng.NextDouble() * size.z;

            float normX = lx / size.x;
            float normZ = lz / size.z;

            Vector3 normal = data.GetInterpolatedNormal(normX, normZ);
            float slopeDeg = Vector3.Angle(normal, Vector3.up);
            if (slopeDeg > maxSlope)
                continue;

            Vector3 worldPos = new Vector3(tPos.x + lx, 0f, tPos.z + lz);
            float worldY = terrain.SampleHeight(worldPos) + tPos.y;

            float normY = Mathf.InverseLerp(tPos.y, tPos.y + size.y, worldY);

            float finalMeters = Mathf.Lerp(minMeters, maxMeters, (float)rng.NextDouble());
            float finalHeightScale = Mathf.Clamp(finalMeters / Mathf.Max(0.001f, prototypeHeightMeters), 0.01f, encodeMaxScale);
            float ratio = Mathf.Lerp(widthToHeightRatioRange.x, widthToHeightRatioRange.y, (float)rng.NextDouble());
            float finalWidthScale = Mathf.Clamp(finalHeightScale * ratio, 0.01f, encodeMaxScale);

            // Choose start factor: mostly full or half grown
            float startFactor;
            if (frozenTerrain)
            {
                startFactor = 1f; // frozen terrains always spawn at full size
            }
            else
            {
                float pFull = Mathf.Clamp01(spawnFullGrownChance);
                float pHalf = Mathf.Clamp01(spawnHalfGrownChance);
                float r = (float)rng.NextDouble();
                if (r < pFull)
                    startFactor = 1f;
                else if (r < pFull + pHalf)
                    startFactor = 0.5f;
                else
                    startFactor = Mathf.Clamp01(startSize); // fallback small start
            }

            float startH = finalHeightScale * startFactor;
            float startW = finalWidthScale * startFactor;

            float stagger = (float)rng.NextDouble();

            Color lm = EncodeFinalScales(finalHeightScale, finalWidthScale, stagger);
            if (frozenTerrain || (freezeFullyGrownOnSpawn && startFactor >= 0.999f))
                lm.b = freezeTag; // mark frozen if spawned full-grown

            TreeInstance ti = new TreeInstance
            {
                position = new Vector3(normX, normY, normZ),
                widthScale = startW,
                heightScale = startH,
                rotation = (float)rng.NextDouble() * Mathf.PI * 2f, // radians
                color = Color.white,
                lightmapColor = lm,
                prototypeIndex = protoIndex
            };

            instances.Add(ti);
            placed++;
        }

        data.treeInstances = instances.ToArray();
        terrain.Flush();

        Debug.Log($"treeplanter: Planted {placed} trees on '{terrain.name}' (target {target}). Prototypes: {data.treePrototypes.Length}", terrain);
    }

    [ContextMenu("Begin Growth")]
    public void BeginGrowth()
    {
        if (!enableGrowth || terrain == null || data == null) { _growing = false; return; }
        if (IsTerrainFrozen()) { _growing = false; return; }
        _growthStartTime = Time.time;
        _lastTickIndex = -1;
        _growing = true;
    }

    int EnsurePrototype(GameObject prefab)
    {
        var protos = new List<TreePrototype>(data.treePrototypes);
        for (int i = 0; i < protos.Count; i++)
        {
            if (protos[i] != null && protos[i].prefab == prefab)
                return i;
        }
        var tp = new TreePrototype { prefab = prefab, bendFactor = 0f };
        protos.Add(tp);
        data.treePrototypes = protos.ToArray();
        return protos.Count - 1;
    }

    System.Random CreatePerChunkRng(Terrain t)
    {
        if (seed < 0) return new System.Random();

        unchecked
        {
            int h = 17;
            h = h * 31 + seed;
            h = h * 31 + t.GetInstanceID();
            var p = t.transform.position;
            h = h * 31 + Mathf.RoundToInt(p.x);
            h = h * 31 + Mathf.RoundToInt(p.z);
            return new System.Random(h);
        }
    }

    int RandomFromSeedRange(Terrain t, int minInclusive, int maxExclusive)
    {
        var rng = CreatePerChunkRng(t);
        return rng.Next(minInclusive, maxExclusive);
    }

    void TryDetectPrototypeHeight()
    {
        if (treePrefab == null) return;
        var rends = treePrefab.GetComponentsInChildren<Renderer>(true);
        if (rends != null && rends.Length > 0)
        {
            var b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            prototypeHeightMeters = Mathf.Max(0.1f, b.size.y);
        }
    }

    static Color EncodeFinalScales(float finalHeightScale, float finalWidthScale, float stagger01)
    {
        float r = Mathf.Clamp01(finalHeightScale / encodeMaxScale);
        float g = Mathf.Clamp01(finalWidthScale / encodeMaxScale);
        float b = tagValue; // tag
        float a = Mathf.Clamp01(stagger01);
        return new Color(r, g, b, a);
    }

    static bool DecodeFinalScales(Color lm, out float finalHeightScale, out float finalWidthScale, out float stagger01)
    {
        if (lm.b < tagThreshold)
        {
            finalHeightScale = 0f; finalWidthScale = 0f; stagger01 = 0f;
            return false;
        }
        finalHeightScale = Mathf.Clamp(lm.r * encodeMaxScale, 0.01f, encodeMaxScale);
        finalWidthScale = Mathf.Clamp(lm.g * encodeMaxScale, 0.01f, encodeMaxScale);
        stagger01 = Mathf.Clamp01(lm.a);
        return true;
    }

    static float StableRand01(Vector3 normalizedTreePos)
    {
        int xi = Mathf.RoundToInt(normalizedTreePos.x * 100000f);
        int yi = Mathf.RoundToInt(normalizedTreePos.y * 100000f);
        int zi = Mathf.RoundToInt(normalizedTreePos.z * 100000f);
        unchecked
        {
            int h = 17;
            h = h * 31 + xi;
            h = h * 31 + yi;
            h = h * 31 + zi;
            h ^= (h << 13);
            h ^= (h >> 17);
            h ^= (h << 5);
            uint uh = (uint)h;
            return (uh % 100000u) / 100000f;
        }
    }

    bool IsTerrainFrozen()
    {
        if (data == null || data.treeInstanceCount == 0) return false;
        var instances = data.treeInstances;

        // Terrain is frozen only if ALL trees are frozen.
        for (int i = 0; i < instances.Length; i++)
        {
            Color lm = instances[i].lightmapColor;
            if (lm.b < freezeThreshold)
                return false; // found at least one unfrozen tree => not fully frozen
        }
        return true;
    }
}
        