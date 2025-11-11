using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Assets.game.scrips; // for TerrainSpawnWatcher

[DisallowMultipleComponent]
public class treeplanter : MonoBehaviour
{
    [Header("Tree Prefab (used as Terrain Tree Prototype)")]
    [Tooltip("Assign a tree prefab (mesh).")]
    public GameObject treePrefab;

    [Header("Placement Count")]
    [Tooltip("If enabled, a random count in [minCount, maxCount] is used per chunk. Otherwise 'count' is used.")]
    public bool randomizeCount = true;
    [Min(0)] public int minCount = 0;
    [Min(0)] public int maxCount = 250;
    [Min(0)] public int count = 200;

    [Header("Random / Filters")]
    [Tooltip("Base seed. Per-chunk seed is derived from this + terrain id/position. Set -1 for non-deterministic.")]
    public int seed = 12345;
    [Tooltip("Skip spots steeper than this (degrees).")]
    [Range(0f, 90f)] public float maxSlope = 40f;

    [Header("Planting Policy")]
    [Tooltip("If true and trees already exist on the terrain, skip planting.")]
    public bool doNotReplantIfTreesExist = true;
    [Tooltip("Clear existing tree instances before planting on each terrain.")]
    public bool clearExistingFirst = true;

    [Header("Fixed final height (meters) — ALL TREES")]
    [Tooltip("All planted trees will use this height (meters).")]
    public float fixedTreeHeightMeters = 8f; // user requested all same minimal height
    [Tooltip("Assumed prefab height (meters) used to convert meters -> terrain scale.")]
    public float prototypeHeightMeters = 10f;
    public bool autoDetectPrototypeHeight = true;

    [Header("Start height (meters)")]
    [Tooltip("Trees will be planted at a random start height in this range (meters).")]
    public float startHeightMinMeters = 1f;
    public float startHeightMaxMeters = 15f;

    [Header("Width/height")]
    [Tooltip("Width/height ratio used for planted trees (single fixed value computed from this range).")]
    public Vector2 widthToHeightRatioRange = new Vector2(0.9f, 0.9f);

    [Header("Conversion")]
    [Tooltip("Convert planted terrain instances to independent GameObjects under the Terrain GameObject after planting.")]
    public bool convertOnPlant = true;
    [Tooltip("Delay after planting before converting (seconds).")]
    public float convertDelaySeconds = 0.5f;

    [Header("Timing")]
    [Tooltip("Delay before planting trees (seconds).")]
    public float plantDelaySeconds = 0.5f;

    [Header("Placement Deduplication")]
    [Tooltip("Quantize X/Z positions to this grid when remembering placed trees.")]
    [Min(0.01f)] public float placementSnap = 0.5f;

    // Per-instance (when attached on a Terrain)
    Terrain terrain;
    TerrainData data;

    // In-memory cache of already-placed tree positions (quantized)
    readonly HashSet<long> _placedPositionKeys = new HashSet<long>();

    // Static blocked positions (when a tree was cut) — prevents replanting at those quantized keys
    static readonly HashSet<long> s_blockedPositionKeys = new HashSet<long>();

    // cached Type for the grower class (found via reflection). Null if not found.
    static Type s_growerType;

    void Awake()
    {
        terrain = GetComponent<Terrain>();
        data = terrain != null ? terrain.terrainData : null;
        if (autoDetectPrototypeHeight) TryDetectPrototypeHeight();
        PopulatePlacedFromExisting();
    }

    void OnEnable()
    {
        TerrainSpawnWatcher.TerrainSpawned += OnTerrainSpawned;

        // If attached to a terrain, start planting immediately (respect ShouldSkipPlanting)
        if (terrain != null && data != null)
            StartPlantingSequence();
    }

    void OnDisable()
    {
        TerrainSpawnWatcher.TerrainSpawned -= OnTerrainSpawned;
        StopAllCoroutines();
    }

    void Update() { }

    void OnTerrainSpawned(Terrain t)
    {
        if (t == null) return;

        var existing = t.GetComponent<treeplanter>();
        if (existing == null)
        {
            var clone = t.gameObject.AddComponent<treeplanter>();
            CopySettingsTo(clone);
            clone.StartPlantingSequence();
        }
        else
        {
            CopySettingsTo(existing);
            existing.StartPlantingSequence();
        }
    }

    // Context menu: copy this instance settings to all terrains and trigger planting there.
    [ContextMenu("Propagate settings to all Terrains and Plant")]
    void PropagateToAllTerrains()
    {
        var terrains = Terrain.activeTerrains;
        foreach (var tt in terrains)
        {
            if (tt == null) continue;
            var tp = tt.GetComponent<treeplanter>();
            if (tp == null)
            {
                tp = tt.gameObject.AddComponent<treeplanter>();
                // copy settings from this
                CopySettingsTo(tp);
#if UNITY_EDITOR
                UnityEditor.EditorUtility.SetDirty(tp);
#endif
            }
            else
            {
                CopySettingsTo(tp);
            }

            tp.StartPlantingSequence();
        }
    }

    public void StartPlantingSequence()
    {
        if (terrain == null || data == null) return;
        StartCoroutine(PlantOnlyCoroutine(terrain));
    }

    IEnumerator PlantOnlyCoroutine(Terrain t)
    {
        if (t == null || t.terrainData == null) yield break;

        yield return new WaitForSeconds(Mathf.Max(0f, plantDelaySeconds));

        if (ShouldSkipPlanting()) yield break;

        var td = t.terrainData;
        System.Random rng = CreatePerChunkRng(t);
        Vector3 size = td.size;
        Vector3 tPos = t.transform.position;

        int perChunkCount = randomizeCount
            ? Mathf.Clamp(RandomFromSeedRange(t, minCount, Mathf.Max(minCount, maxCount) + 1), minCount, Mathf.Max(minCount, maxCount))
            : count;

        int protoIndex = EnsurePrototype(treePrefab);

        List<TreeInstance> instances = new List<TreeInstance>();
        if (!clearExistingFirst)
            instances.AddRange(td.treeInstances);

        int placed = 0;
        int safety = 0;
        int target = perChunkCount;

        // target final meters for ALL trees (user requested)
        float finalMeters = Mathf.Max(0.01f, fixedTreeHeightMeters);
        float finalHeightScale = Mathf.Clamp(finalMeters / Mathf.Max(0.001f, prototypeHeightMeters), 0.01f, 10f);
        float ratio = (widthToHeightRatioRange.x + widthToHeightRatioRange.y) * 0.5f;
        float finalWidthScale = Mathf.Clamp(finalHeightScale * ratio, 0.01f, 10f);

        while (placed < target && safety < Mathf.Max(1, target) * 100)
        {
            safety++;

            float lx = (float)rng.NextDouble() * size.x;
            float lz = (float)rng.NextDouble() * size.z;

            float normX = lx / size.x;
            float normZ = lz / size.z;

            Vector3 normal = td.GetInterpolatedNormal(normX, normZ);
            float slopeDeg = Vector3.Angle(normal, Vector3.up);
            if (slopeDeg > maxSlope) continue;

            Vector3 worldPos = new Vector3(tPos.x + lx, 0f, tPos.z + lz);
            float worldY = t.SampleHeight(worldPos) + tPos.y;
            float normY = Mathf.InverseLerp(tPos.y, tPos.y + size.y, worldY);

            long key = QuantizePosition(worldPos, placementSnap);
            // Skip if already placed or explicitly blocked because a tree at that key was cut
            if (_placedPositionKeys.Contains(key) || s_blockedPositionKeys.Contains(key)) continue;

            // start height chosen randomly in configured range (meters)
            float startMeters = Mathf.Lerp(startHeightMinMeters, startHeightMaxMeters, (float)rng.NextDouble());
            float startHeightScale = Mathf.Clamp(startMeters / Mathf.Max(0.001f, prototypeHeightMeters), 0.01f, 10f);
            float startWidthScale = Mathf.Clamp(startHeightScale * ratio, 0.01f, 10f);

            TreeInstance ti = new TreeInstance
            {
                position = new Vector3(normX, normY, normZ),
                widthScale = startWidthScale,
                heightScale = startHeightScale,
                rotation = (float)rng.NextDouble() * Mathf.PI * 2f,
                color = Color.white,
                lightmapColor = Color.white,
                prototypeIndex = protoIndex
            };

            instances.Add(ti);
            _placedPositionKeys.Add(key);
            placed++;
        }

        td.treeInstances = instances.ToArray();
        t.Flush();
        Debug.Log($"treeplanter: Planted {placed} trees on '{t.name}' (terrain instances).");

        if (convertOnPlant && td.treeInstances != null && td.treeInstances.Length > 0)
        {
            yield return new WaitForSeconds(Mathf.Max(0f, convertDelaySeconds));

            var toConvert = new List<TreeInstance>(td.treeInstances);
            ConvertInstancesToGameObjects(t, toConvert);

            td.treeInstances = new TreeInstance[0];
            t.Flush();
            Debug.Log($"treeplanter: Converted planted trees on '{t.name}' to GameObjects and cleared terrain instances.");
        }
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

        target.clearExistingFirst = clearExistingFirst;

        target.fixedTreeHeightMeters = fixedTreeHeightMeters;

        target.prototypeHeightMeters = prototypeHeightMeters;
        target.autoDetectPrototypeHeight = autoDetectPrototypeHeight;
        target.widthToHeightRatioRange = widthToHeightRatioRange;

        target.convertOnPlant = convertOnPlant;
        target.convertDelaySeconds = convertDelaySeconds;

        target.placementSnap = placementSnap;
        target.plantDelaySeconds = plantDelaySeconds;

        target.startHeightMinMeters = startHeightMinMeters;
        target.startHeightMaxMeters = startHeightMaxMeters;
    }

    void PopulatePlacedFromExisting()
    {
        _placedPositionKeys.Clear();

        // look for per-terrain "Trees" child and record existing placed trees
        var terrains = Terrain.activeTerrains;
        foreach (var t in terrains)
        {
            if (t == null) continue;
            var treesParent = t.transform.Find("Trees");
            if (treesParent == null) continue;
            var allTransforms = treesParent.GetComponentsInChildren<Transform>(true);
            foreach (var tr in allTransforms)
            {
                if (tr == null) continue;
                var n = tr.gameObject.name;
                if (n.StartsWith("Tree_") || n.StartsWith("ConvertedTree_"))
                {
                    _placedPositionKeys.Add(QuantizePosition(tr.position, placementSnap));
                }
            }
        }
    }

    // Public static API used by other scripts (e.g. cut/fall handler) to block a quantized world position
    public static void BlockKey(long key)
    {
        if (key == 0) return;
        s_blockedPositionKeys.Add(key);
    }

    // Helper: quantize a world position using a snap (same algorithm used internally)
    public static long QuantizePosition(Vector3 worldPos, float snap)
    {
        int xi = Mathf.RoundToInt(worldPos.x / Mathf.Max(snap, 0.0001f));
        int zi = Mathf.RoundToInt(worldPos.z / Mathf.Max(snap, 0.0001f));
        return ((long)xi << 32) ^ (uint)zi;
    }

    long QuantizedKey(Vector3 worldPos)
    {
        return QuantizePosition(worldPos, placementSnap);
    }

    int EnsurePrototype(GameObject prefab)
    {
        if (data == null) return 0;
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

    void ConvertInstancesToGameObjects(Terrain t, List<TreeInstance> instances)
    {
        if (t == null || t.terrainData == null || instances == null || instances.Count == 0) return;
        var td = t.terrainData;

        // Create/find a "Trees" child under the terrain GameObject and parent converted trees there.
        Transform terrainTreesParent = t.transform.Find("Trees");
        if (terrainTreesParent == null)
        {
            var treesGO = new GameObject("Trees");
            treesGO.transform.SetParent(t.transform, worldPositionStays: false);
            treesGO.transform.localPosition = Vector3.zero;
            terrainTreesParent = treesGO.transform;
        }

        int created = 0;
        for (int i = 0; i < instances.Count; i++)
        {
            var ti = instances[i];

            GameObject protoPrefab = null;
            var protos = td.treePrototypes;
            if (protos != null && ti.prototypeIndex >= 0 && ti.prototypeIndex < protos.Length)
                protoPrefab = protos[ti.prototypeIndex].prefab;
            if (protoPrefab == null) protoPrefab = treePrefab;
            if (protoPrefab == null) continue;

            Vector3 worldPos = new Vector3(
                t.transform.position.x + ti.position.x * td.size.x,
                t.transform.position.y + ti.position.y * td.size.y,
                t.transform.position.z + ti.position.z * td.size.z
            );

            var go = Instantiate(protoPrefab, worldPos, Quaternion.Euler(0f, ti.rotation * Mathf.Rad2Deg, 0f), terrainTreesParent);
            go.name = $"Tree_{t.GetInstanceID()}_{created}";

            // set placed (start) scale based on instance width/heightScale (these were set to start scales above)
            Vector3 baseScale = protoPrefab.transform.localScale;
            Vector3 instanceScale = new Vector3(ti.widthScale, ti.heightScale, ti.widthScale);
            go.transform.localScale = new Vector3(baseScale.x * instanceScale.x, baseScale.y * instanceScale.y, baseScale.z * instanceScale.z);

            // Find or add grower type via reflection (case-insensitive), configure with planner target if method exists.
            Type growerType = FindGrowerType();
            Component growerComp = null;
            if (growerType != null)
            {
                growerComp = go.GetComponent(growerType) ?? go.AddComponent(growerType);
                MethodInfo mi = growerType.GetMethod("SetPlannerTargetLocalScale", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (mi != null)
                {
                    float finalMeters = Mathf.Max(0.01f, fixedTreeHeightMeters);
                    float finalHeightScale = Mathf.Clamp(finalMeters / Mathf.Max(0.001f, prototypeHeightMeters), 0.01f, 10f);
                    float ratioFinal = (widthToHeightRatioRange.x + widthToHeightRatioRange.y) * 0.5f;
                    float finalWidthScale = Mathf.Clamp(finalHeightScale * ratioFinal, 0.01f, 10f);

                    mi.Invoke(growerComp, new object[] { baseScale, finalHeightScale, finalWidthScale });
                }
            }
            else
            {
#if UNITY_EDITOR
                Debug.LogWarning("[treeplanter] grower type not found; tree will be created without grower component: " + go.name);
#endif
            }

            _placedPositionKeys.Add(QuantizePosition(go.transform.position, placementSnap));
            created++;
        }

        Debug.Log($"treeplanter: Converted {created} trees from terrain '{t.name}' to GameObjects under '{t.name}/Trees'.");
    }

    // Finds and caches a type named "treegrower" or "TreeGrower" (case-insensitive). Returns null if none found.
    static Type FindGrowerType()
    {
        if (s_growerType != null) return s_growerType;

        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try { types = asm.GetTypes(); }
            catch { continue; }
            foreach (var t in types)
            {
                if (string.Equals(t.Name, "treegrower", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(t.Name, "TreeGrower", StringComparison.OrdinalIgnoreCase))
                {
                    s_growerType = t;
                    return s_growerType;
                }
            }
        }
        return null;
    }

    // deterministic RNG per-terrain (used by planting code)
    System.Random CreatePerChunkRng(Terrain t)
    {
        if (t == null) return new System.Random();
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

    // small helper wrapper used by PlantOnlyCoroutine
    int RandomFromSeedRange(Terrain t, int minInclusive, int maxExclusive)
    {
        var rng = CreatePerChunkRng(t);
        return rng.Next(minInclusive, maxExclusive);
    }

    // attempts to detect prefab height (meters) from prefab renderers
    void TryDetectPrototypeHeight()
    {
        if (treePrefab == null) return;
        var rends = treePrefab.GetComponentsInChildren<Renderer>(true);
        if (rends == null || rends.Length == 0) return;
        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        prototypeHeightMeters = Mathf.Max(0.1f, b.size.y);
    }
}