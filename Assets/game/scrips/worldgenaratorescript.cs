using System;
using System.Collections.Generic;
using UnityEngine;

[AddComponentMenu("Environment/Spawn Terrain Grid (Run In Play Only)")]
public class worldgenaratorescript : MonoBehaviour
{
    // Public controls
    public int gridRadius = 5;                // radius in cells -> ~20x20 diameter when circular
    public bool circularGrid = true;           // true -> circular region, false -> square region

    [Header("Performance / build throttling")]
    [Tooltip("Tiles within this many rings are generated first. Farther tiles are queued and built over multiple frames.")]
    [Range(0, 10)]
    public int immediateBuildRadius = 3;
    [Tooltip("Max milliseconds per frame spent creating new tiles (approx). Lower -> smoother frame, slower world spawn")]
    [Range(1, 50)]
    public int buildBudgetMs = 6;
    [Tooltip("Maximum tiles to create per frame even if time budget remains (safety)")]
    [Range(1, 8)]
    public int maxTilesPerFrame = 2;

    [Header("World feature tuning")]
    [Tooltip("Increase to make continents broader and flatter")]
    public float continentAmplifier = 1.0f;
    [Tooltip("Controls how much of the continent area becomes flat plains (0..1)")]
    [Range(0f, 1f)]
    public float plainsCoverage = 0.55f;
    [Tooltip("Strength of plains flattening (meters)")]
    public float plainsFlatten = 140f;
    [Tooltip("Scale for broad plains noise (larger => broader plains)")]
    public float PLAINS_SCALE = 0.00008f;
    [Tooltip("Amplitude for plains baseline")]
    public float PLAINS_AMPL = 180f;

    [Tooltip("Valley carving scale (low frequency long valleys)")]
    public float VALLEY_SCALE = 0.00035f;
    [Tooltip("Max valley depth (meters) applied when valley mask high")]
    public float VALLEY_DEPTH = 220f;

    [Tooltip("Canyon detail scale (creates narrow deep cuts)")]
    public float CANYON_SCALE = 0.01f;
    [Tooltip("Max canyon depth (meters)")]
    public float CANYON_DEPTH = 320f;

    [Header("Hard plateau (no-slope) tuning")]
    [Tooltip("Enable generation of hard (absolutely flat) plateaus. They are applied only to land >= hardPlateauMinMeters.")]
    public bool enableHardPlateaus = true;
    [Tooltip("Mask threshold (plains-like) required before a hard plateau can appear (0..1)")]
    [Range(0f, 1f)]
    public float hardPlateauMaskThreshold = 0.90f;
    [Tooltip("Minimum connected samples required to form a hard plateau (in heightmap samples)")]
    public int hardPlateauMinSamples = 200;
    [Tooltip("Number of edge samples to copy from already-existing neighbors to remove seams")]
    [Range(1, 4)]
    public int stitchEdgeSamples = 1;

    [Header("Gizmos (Inspector)")]
    [Tooltip("Enable/disable plains gizmos")]
    public bool showPlainsGizmos = true;
    [Tooltip("Color used to draw plains gizmo markers")]
    public Color plainsGizmoColor = new Color(0.9f, 0.85f, 0.5f, 1f);

    [Tooltip("Enable/disable valley gizmos (above water)")]
    public bool showValleyGizmos = true;
    [Tooltip("Color used to draw valley gizmo markers (above water)")]
    public Color valleyGizmoColor = new Color(0.4f, 0.8f, 0.4f, 1f);

    [Tooltip("Enable/disable canyon gizmos (above water)")]
    public bool showCanyonGizmos = true;
    [Tooltip("Color used to draw canyon gizmo markers (above water)")]
    public Color canyonGizmoColor = new Color(0.15f, 0.5f, 0.9f, 1f);

    [Tooltip("Enable/disable plateau gizmos (high flat areas)")]
    public bool showPlateauGizmos = true;
    [Tooltip("Color used to draw plateau gizmo markers")]
    public Color plateauGizmoColor = new Color(1f, 0.6f, 0.2f, 1f);

    [Tooltip("Enable/disable hard-plateau gizmos (completely flat above 200m)")]
    public bool showHardPlateauGizmos = true;
    [Tooltip("Color for hard-plateau gizmo markers")]
    public Color hardPlateauGizmoColor = new Color(1f, 0.9f, 0.2f, 1f);

    // Underwater-specific gizmos
    [Tooltip("Enable/disable underwater valley gizmos")]
    public bool showUnderwaterValleyGizmos = true;
    [Tooltip("Color for underwater valley gizmos")]
    public Color underwaterValleyGizmoColor = new Color(0.08f, 0.45f, 0.6f, 0.9f);

    [Tooltip("Enable/disable underwater canyon gizmos")]
    public bool showUnderwaterCanyonGizmos = true;
    [Tooltip("Color for underwater canyon gizmos")]
    public Color underwaterCanyonGizmoColor = new Color(0f, 0.2f, 0.6f, 0.9f);

    [Tooltip("Enable/disable underwater mountain/seamount gizmos")]
    public bool showUnderwaterMountainGizmos = true;
    [Tooltip("Color for underwater mountain/seamount gizmos")]
    public Color underwaterMountainGizmoColor = new Color(0.7f, 0.3f, 0.1f, 0.9f);

    [Tooltip("Enable/disable beach gizmos (between sea thresholds)")]
    public bool showBeachGizmos = true;
    [Tooltip("Color used to draw beach gizmo markers (between sea thresholds)")]
    public Color beachGizmoColor = new Color(1f, 0.85f, 0.5f, 0.95f);

    // Additional toggles/colors for all previously hard-coded gizmos
    [Tooltip("Enable/disable land/continent gizmos (above water)")]
    public bool showLandGizmos = true;
    [Tooltip("Color used to draw land/continent gizmo markers")]
    public Color landGizmoColor = new Color(1f, 0.92f, 0f, 0.6f);

    [Tooltip("Enable/disable sea-level sample gizmos")]
    public bool showSeaGizmos = true;
    [Tooltip("Color used to draw sea-level gizmo markers")]
    public Color seaGizmoColor = new Color(0f, 0.9f, 1f, 0.9f);

    [Tooltip("Enable/disable ocean floor gizmos (deep)")]
    public bool showOceanFloorGizmos = true;
    [Tooltip("Color used to draw ocean-floor gizmo markers")]
    public Color oceanFloorGizmoColor = new Color(0f, 0.4f, 1f, 0.7f);

    [Tooltip("Enable/disable mountain peak gizmos (above water)")]
    public bool showMountainPeakGizmos = true;
    [Tooltip("Color used to draw mountain-peak gizmo markers")]
    public Color mountainPeakGizmoColor = Color.red;

    [Tooltip("Enable/disable ridge/mountain-area gizmos (above water)")]
    public bool showRidgeGizmos = true;
    [Tooltip("Color used to draw ridge/mountain-area gizmo markers")]
    public Color ridgeGizmoColor = new Color(0.8f, 0.2f, 0.8f, 1f);

    [Tooltip("Color used for the sea-level wireframe per tile")]
    public Color seaWireColor = new Color(0f, 0.6f, 1f, 0.8f);

    [Tooltip("Coarse gizmo sampling divisor (higher => fewer gizmos, better editor perf). Typical: 16")]
    [Range(4, 128)]
    public int gizmoSampleDivisor = 16;

    // Fixed system parameters
    const float CELL_SIZE = 200f;
    const int HEIGHTMAP_RESOLUTION = 257;
    const float VERTICAL_SPAN = 800f;
    const float PLAYER_CENTER_THRESHOLD = 100f;

    // Sea / beach thresholds (meters domain used by generator)
    const float SEA_LEVEL_LOW = 190f;   // underwater threshold (<=)
    const float SEA_LEVEL_HIGH = 200f;  // above-water threshold (>=)
    const float OCEAN_FLOOR_METERS = -190f;

    // Noise tuning: adjusted for larger, smoother continents and reduced small waviness
    const float CONTINENT_SCALE = 0.0002f;   // larger (less frequent) continents
    const float MOUNTAIN_SCALE = 0.0018f;
    const float HILL_SCALE = 0.008f;
    const float DETAIL_SCALE = 0.12f;        // decreased fine detail frequency -> larger spread, lower perceived waviness
    const float CONTINENT_AMPL = 500f;       // bigger, broader continents
    const float MOUNTAIN_AMPL = 500f;
    const float HILL_AMPL = 90f;
    const float DETAIL_AMPL = 8f;            // smaller fine amplitude

    // Mountain/Ridge tuning (added for varied mountain types / ranges)
    const float RANGE_SCALE = 0.0006f;
    const float RANGE_AMPL = 150f;
    const float RIDGED_PEAK_SCALE = 0.0035f;
    const float RIDGED_PEAK_AMPL = 220f;
    const float SPIKE_SCALE = 0.02f;
    const float SPIKE_AMPL = 60f;

    // Cliff/slope tuning
    const float CLIFF_MAX_ANGLE = 35f;       // reduce allowed cliffiness (degrees) -> smoother slopes
    const int SLOPE_SMOOTH_PASSES = 4;       // extra smoothing passes before slope enforcement
    const float SLOPE_SMOOTH_STRENGTH = 0.55f; // 0..1 blend to neighbors during smoothing

    // runtime
    Vector2Int currentCell = new Vector2Int(int.MinValue, int.MinValue);
    readonly Dictionary<Vector2Int, Terrain> createdTerrains = new Dictionary<Vector2Int, Terrain>();

    // pending create queue (sorted by distance each rebuild)
    readonly List<Vector2Int> pendingCreate = new List<Vector2Int>();
    readonly HashSet<Vector2Int> pendingSet = new HashSet<Vector2Int>();

    System.Random rng;
    double globalOx, globalOz;

    void Start()
    {
        // Only initialize/run in Play mode per your request (no Editor generation)
        if (!Application.isPlaying) return;

        rng = new System.Random(Environment.TickCount ^ DateTime.Now.Millisecond);
        globalOx = rng.NextDouble() * 100000.0;
        globalOz = rng.NextDouble() * 100000.0;

        GEN1T(); // initial generation in Play
    }

    void Update()
    {
        if (!Application.isPlaying) return;

        // process a time-budgeted number of pending tile creations each frame
        ProcessPendingCreates();

        GEN1T();
    }

    // Process pending create queue using a small time budget so large grids don't lock the main thread.
    void ProcessPendingCreates()
    {
        if (pendingCreate.Count == 0) return;

        float start = Time.realtimeSinceStartup;
        int processed = 0;
        float budget = buildBudgetMs * 0.001f;

        // create nearest first (list is kept sorted at enqueue time)
        while (pendingCreate.Count > 0 && processed < maxTilesPerFrame && (Time.realtimeSinceStartup - start) < budget)
        {
            var key = pendingCreate[0];
            pendingCreate.RemoveAt(0);
            pendingSet.Remove(key);

            // skip if already created by other logic
            if (createdTerrains.ContainsKey(key)) continue;

            CreateTileAt(key);
            processed++;
        }
    }

    // Main: ensure terrains exist covering the player's cell region (circle or square of radius gridRadius)
    private void GEN1T()
    {
        // find player/camera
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

        // If center changed or player moved far from center, rebuild
        Vector3 currentCenterWorld = new Vector3(currentCell.x * CELL_SIZE + CELL_SIZE * 0.5f, 0f, currentCell.y * CELL_SIZE + CELL_SIZE * 0.5f);
        bool needsRebuild = currentCell.x == int.MinValue || desiredCenter != currentCell ||
            Vector2.Distance(new Vector2(playerPos.x, playerPos.z), new Vector2(currentCenterWorld.x, currentCenterWorld.z)) >= PLAYER_CENTER_THRESHOLD;

        if (!needsRebuild) return;

        currentCell = desiredCenter;

        // Destroy existing terrains
        foreach (var kv in createdTerrains)
        {
            var t = kv.Value;
            if (t != null) Destroy(t.gameObject);
        }
        createdTerrains.Clear();

        // Build new region: enqueue tiles and sort by distance so near tiles are created first.
        pendingCreate.Clear();
        pendingSet.Clear();

        int r = Math.Max(0, gridRadius);
        List<Vector2Int> all = new List<Vector2Int>((r * 2 + 1) * (r * 2 + 1));
        for (int dz = -r; dz <= r; dz++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                if (circularGrid && (dx * dx + dz * dz > r * r)) continue;
                var key = new Vector2Int(currentCell.x + dx, currentCell.y + dz);
                if (createdTerrains.ContainsKey(key)) continue;
                all.Add(key);
            }
        }

        // sort by Chebyshev distance from center (nearest first). This makes near tiles spawn first.
        all.Sort((a, b) =>
        {
            int da = Math.Max(Math.Abs(a.x - currentCell.x), Math.Abs(a.y - currentCell.y));
            int db = Math.Max(Math.Abs(b.x - currentCell.x), Math.Abs(b.y - currentCell.y));
            if (da != db) return da.CompareTo(db);
            // tie-breaker: Euclidean
            float ea = (a.x - currentCell.x) * (a.x - currentCell.x) + (a.y - currentCell.y) * (a.y - currentCell.y);
            float eb = (b.x - currentCell.x) * (b.x - currentCell.x) + (b.y - currentCell.y) * (b.y - currentCell.y);
            return ea.CompareTo(eb);
        });

        // Enqueue immediate-radius tiles first, others follow; duplicates prevented by pendingSet.
        foreach (var key in all)
        {
            int dist = Math.Max(Math.Abs(key.x - currentCell.x), Math.Abs(key.y - currentCell.y));
            if (!pendingSet.Contains(key))
            {
                pendingCreate.Add(key);
                pendingSet.Add(key);
            }
        }

        // Ensure immediate tiles are processed this frame first (ProcessPendingCreates called in Update).
        // We still respect the time budget and maxTilesPerFrame to avoid long stalls.
    }

    void CreateTileAt(Vector2Int key)
    {
        // Avoid duplicate creation safety
        if (createdTerrains.ContainsKey(key)) return;

        var td = new TerrainData();
        td.heightmapResolution = Mathf.Clamp(HEIGHTMAP_RESOLUTION, 33, 4097);
        if (!IsPow2Plus1(td.heightmapResolution)) td.heightmapResolution = ClosestPow2Plus1(td.heightmapResolution);
        td.size = new Vector3(CELL_SIZE, Mathf.Max(1f, VERTICAL_SPAN), CELL_SIZE);
        td.alphamapResolution = Mathf.Clamp(td.heightmapResolution, 16, 2048);

        float[,] heights = GenerateHeightsForCell(key, td);

        try { td.SetHeights(0, 0, heights); } catch { /* ignore timing */ }

        GameObject go = Terrain.CreateTerrainGameObject(td);
        go.name = $"Terrain_{key.x}_{key.y}";
        go.transform.position = new Vector3(key.x * CELL_SIZE, 0f, key.y * CELL_SIZE);
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        go.hideFlags = HideFlags.None;
        go.layer = LayerMask.NameToLayer("Default");

        var terrain = go.GetComponent<Terrain>();
        terrain.drawInstanced = true;
        terrain.allowAutoConnect = false;
        terrain.enabled = true;

        createdTerrains[key] = terrain;
    }

    // Generates normalized heights 0..1 for a given cell using continuous world noise.
    // Behavior adjusted:
    // - larger, smoother continents (lower frequency, larger amplitude)
    // - more extensive plains, valley/canyon carving, multiple mountain types
    float[,] GenerateHeightsForCell(Vector2Int cell, TerrainData td)
    {
        int res = td.heightmapResolution;
        float vertical = Mathf.Max(1f, td.size.y);
        var h = new float[res, res];
        var meters = new float[res, res];

        // store plains mask so plateau detection can use it
        var plainsMaskArr = new float[res, res];

        float cellOriginX = cell.x * CELL_SIZE;
        float cellOriginZ = cell.y * CELL_SIZE;
        float inv = 1f / (res - 1);

        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                float wx = cellOriginX + x * inv * td.size.x;
                float wz = cellOriginZ + z * inv * td.size.z;

                // continent mask (broad)
                float continent = FractalPerlin((wx + (float)globalOx) * CONTINENT_SCALE, (wz + (float)globalOz) * CONTINENT_SCALE, 1f, 4, 0.6f, 17);
                float continentBias = Mathf.SmoothStep(0.28f, 0.72f, continent) * continentAmplifier;

                // plains mask (very broad low-frequency variation)
                float plainsMask = FractalPerlin((wx + (float)globalOx) * PLAINS_SCALE, (wz + (float)globalOz) * PLAINS_SCALE, 1f, 3, 0.6f, 77);
                plainsMask = Mathf.SmoothStep(1f - plainsCoverage, 1f, plainsMask); // bias to coverage
                plainsMaskArr[z, x] = plainsMask;

                // mountain range mask (long wavelength)
                float rangeMask = FractalPerlin((wx + (float)globalOx) * RANGE_SCALE, (wz + (float)globalOz) * RANGE_SCALE, 1f, 3, 0.6f, 21);
                rangeMask = Mathf.SmoothStep(0.35f, 0.85f, rangeMask);

                // ridged mountain peaks (gives pointy peaks)
                float ridged = RidgedPerlin((wx + (float)globalOx) * RIDGED_PEAK_SCALE, (wz + (float)globalOz) * RIDGED_PEAK_SCALE, 1f, 4, 0.6f, 33);
                ridged = Mathf.Pow(ridged, 1.4f);

                // small spiky details for serrated peaks
                float spikes = RidgedPerlin((wx + (float)globalOx) * SPIKE_SCALE, (wz + (float)globalOz) * SPIKE_SCALE, 1f, 2, 0.5f, 43) - 0.4f;

                // hills and finer detail
                float hillVal = FractalPerlin((wx + (float)globalOx) * HILL_SCALE, (wz + (float)globalOz) * HILL_SCALE, 1f, 3, 0.6f, 41) - 0.5f;
                float detail = FractalPerlin((wx + (float)globalOx) * DETAIL_SCALE, (wz + (float)globalOz) * DETAIL_SCALE, 1f, 2, 0.5f, 61) - 0.5f;

                // plains baseline
                float plainsBase = (plainsMask * PLAINS_AMPL) * continentBias;

                // combine mountain components: rangeMask controls where ranges occur, continentBias gates mountains to land
                float mountainMeters = (rangeMask * ridged * RIDGED_PEAK_AMPL) + (spikes * SPIKE_AMPL);
                mountainMeters *= continentBias * (1f - plainsMask); // reduce mountains where plains dominate

                // softer mountainVal (older single-value xformed kept for backwards compatibility)
                float legacyMountainVal = FractalPerlin((wx + (float)globalOx) * MOUNTAIN_SCALE, (wz + (float)globalOz) * MOUNTAIN_SCALE, 1f, 3, 0.55f, 31);
                legacyMountainVal = Mathf.Pow(legacyMountainVal, 1.9f) * MOUNTAIN_AMPL * continentBias * (1f - plainsMask);

                float baseMeters = (continentBias * CONTINENT_AMPL)
                                    + plainsBase
                                    + mountainMeters
                                    + legacyMountainVal
                                    + (hillVal * HILL_AMPL * continentBias * (1f - plainsMask))
                                    + (detail * DETAIL_AMPL * (1f - plainsMask * 0.8f));

                // ocean basins
                float oceanBlend = 1f - continentBias;
                float oceanDepth = oceanBlend * OCEAN_FLOOR_METERS; // deep ocean baseline used by generator
                float metersValue = baseMeters + oceanDepth;

                // shore smoothing
                float shoreSmooth = Mathf.SmoothStep(0f, 1f, (continent - 0.44f) / (0.12f));
                metersValue = Mathf.Lerp(metersValue, baseMeters, shoreSmooth);

                // valley carving (broad valleys)
                float valleyMask = RidgedPerlin((wx + (float)globalOx) * VALLEY_SCALE, (wz + (float)globalOz) * VALLEY_SCALE, 1f, 3, 0.6f, 91);
                valleyMask = Mathf.SmoothStep(0.45f, 0.88f, valleyMask); // where valleyMask high -> carve
                float valleyCarve = -VALLEY_DEPTH * valleyMask * continentBias * (1f - plainsMask * 0.7f);
                metersValue += valleyCarve;

                // canyon carving (narrow deep cuts using higher frequency ridged noise)
                float canyonMask = RidgedPerlin((wx + (float)globalOx) * CANYON_SCALE, (wz + (float)globalOz) * CANYON_SCALE, 1f, 2, 0.5f, 97);
                canyonMask = Mathf.Pow(canyonMask, 2f); // make narrow
                float canyonCarve = -CANYON_DEPTH * canyonMask * continentBias * (1f - plainsMask);
                metersValue += canyonCarve;

                // flatten high land (>200m): reduce small-scale waviness but avoid large rounded tops
                if (metersValue >= 200f)
                {
                    // reduce detail influence
                    metersValue = metersValue - (detail * DETAIL_AMPL * 0.45f);

                    // quantize only at very high altitudes to keep variety at mid heights
                    float step = 35f; // larger plateau steps
                    if (metersValue >= 420f)
                    {
                        // stronger plateau for highest summits
                        metersValue = Mathf.Lerp(metersValue, Mathf.Round(metersValue / step) * step, 0.75f);
                    }
                    else
                    {
                        // gentle smoothing only — preserves sloping tops instead of round flats
                        metersValue = Mathf.Lerp(metersValue, Mathf.Round(metersValue / step) * step, 0.18f);
                    }

                    // additional mild flattening for designated plains-alike high plateaus
                    if (plainsMask > 0.85f) metersValue = Mathf.Lerp(metersValue, metersValue - plainsFlatten, 0.33f);
                }
                else if (metersValue < 0f)
                {
                    // underwater: amplify small detail for canyon-like roughness
                    metersValue += detail * DETAIL_AMPL * 1.2f;
                }

                metersValue = Mathf.Clamp(metersValue, -400f, 900f);
                meters[z, x] = metersValue;
            }
        }

        // smoothing pass to reduce sharp cliff artefacts before max-slope enforcement
        SmoothMeters(meters, res, SLOPE_SMOOTH_PASSES, SLOPE_SMOOTH_STRENGTH);

        // Hard-plateau pass: detect large connected high/plain regions and make them absolutely flat
        if (enableHardPlateaus)
            ApplyHardPlateaus(meters, plainsMaskArr, res, hardPlateauMaskThreshold, hardPlateauMinSamples, 200f);

        // enforce max slope in meters to avoid cliffs (uses terrain sample spacing)
        float sampleSpacing = td.size.x * inv;
        // use a lower max angle so cliffs are less vertical and more sloped
        float maxRise = Mathf.Tan(Mathf.Clamp(CLIFF_MAX_ANGLE, 1f, 89f) * Mathf.Deg2Rad) * sampleSpacing;
        EnforceMaxSlopeOnMeters(meters, res, maxRise, 4);

        // convert meters -> normalized heights (0..1)
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float normalized = (meters[z, x] + (vertical * 0.5f)) / vertical;
                h[z, x] = Mathf.Clamp01(normalized);
            }

        // Stitch normalized edges from already-created neighbors to guarantee exact matches (removes tiny offsets).
        StitchHeights(h, res, cell);

        return h;
    }

    // Make large connected regions (mask >= maskThreshold and meters >= minMeters) perfectly flat (no slope).
    void ApplyHardPlateaus(float[,] meters, float[,] plainsMask, int res, float maskThreshold, int minSamples, float minMeters)
    {
        if (meters == null || plainsMask == null) return;
        var seen = new bool[res, res];
        var q = new Queue<(int z, int x)>();

        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                if (seen[z, x]) continue;
                if (plainsMask[z, x] < maskThreshold) { seen[z, x] = true; continue; }
                if (meters[z, x] < minMeters) { seen[z, x] = true; continue; }

                // BFS collect component
                var comp = new List<(int z, int x)>();
                seen[z, x] = true;
                q.Enqueue((z, x));
                while (q.Count > 0)
                {
                    var p = q.Dequeue();
                    comp.Add(p);
                    int cz = p.z, cx = p.x;
                    // 4-neighborhood
                    foreach (var off in new (int dz, int dx)[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                    {
                        int nz = cz + off.dz, nx = cx + off.dx;
                        if (nz < 0 || nz >= res || nx < 0 || nx >= res) continue;
                        if (seen[nz, nx]) continue;
                        if (plainsMask[nz, nx] < maskThreshold) { seen[nz, nx] = true; continue; }
                        if (meters[nz, nx] < minMeters) { seen[nz, nx] = true; continue; }
                        seen[nz, nx] = true;
                        q.Enqueue((nz, nx));
                    }
                }

                if (comp.Count >= Math.Max(1, minSamples))
                {
                    // compute mean and set all to exact same meters value -> no slope
                    double sum = 0.0;
                    foreach (var p in comp) sum += meters[p.z, p.x];
                    float mean = (float)(sum / comp.Count);
                    for (int i = 0; i < comp.Count; i++)
                    {
                        var p = comp[i];
                        meters[p.z, p.x] = mean;
                    }
                }
            }
        }
    }

    // Copy normalized seam samples from already-created neighbors into the returned height array.
    // This guarantees exact normalized equality on shared edges and removes subtle seams.
    void StitchHeights(float[,] h, int res, Vector2Int cell)
    {
        if (h == null) return;
        int s = Mathf.Clamp(stitchEdgeSamples, 1, 4);

        var neighbors = new (int dx, int dy)[]
        {
            (-1,0), (1,0), (0,1), (0,-1)
        };

        foreach (var n in neighbors)
        {
            var nk = new Vector2Int(cell.x + n.dx, cell.y + n.dy);
            if (!createdTerrains.TryGetValue(nk, out var neighborTerrain)) continue;
            if (neighborTerrain == null) continue;

            var ntd = neighborTerrain.terrainData;
            if (ntd.heightmapResolution != res) continue; // skip mismatched resolutions

            try
            {
                var nh = ntd.GetHeights(0, 0, res, res); // normalized neighbor heights

                if (n.dx == -1) // neighbor is left -> copy neighbor right edge into our left edge
                {
                    for (int zz = 0; zz < res; zz++)
                    {
                        for (int si = 0; si < s; si++)
                        {
                            int tx = si;
                            int nxcol = res - 1 - si;
                            h[zz, tx] = nh[zz, nxcol];
                        }
                    }
                }
                else if (n.dx == 1) // neighbor right -> copy neighbor left edge into our right edge
                {
                    for (int zz = 0; zz < res; zz++)
                    {
                        for (int si = 0; si < s; si++)
                        {
                            int tx = res - 1 - si;
                            int nxcol = si;
                            h[zz, tx] = nh[zz, nxcol];
                        }
                    }
                }
                else if (n.dy == 1) // neighbor top -> copy neighbor bottom edge into our top edge (y increases north)
                {
                    for (int xx = 0; xx < res; xx++)
                    {
                        for (int si = 0; si < s; si++)
                        {
                            int tz = 0 + si;
                            int nzrow = res - 1 - si;
                            h[tz, xx] = nh[nzrow, xx];
                        }
                    }
                }
                else if (n.dy == -1) // neighbor bottom -> copy neighbor top edge into our bottom edge
                {
                    for (int xx = 0; xx < res; xx++)
                    {
                        for (int si = 0; si < s; si++)
                        {
                            int tz = res - 1 - si;
                            int nzrow = si;
                            h[tz, xx] = nh[nzrow, xx];
                        }
                    }
                }
            }
            catch
            {
                // ignore timing/read issues
            }
        }
    }

    // simple iterative smoothing (neighbor blend) to reduce sharp cliff artifacts
    void SmoothMeters(float[,] meters, int res, int iterations, float strength)
    {
        if (meters == null || iterations <= 0 || strength <= 0f) return;
        var buf = new float[res, res];
        for (int it = 0; it < iterations; it++)
        {
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float sum = 0f;
                    int count = 0;
                    // 3x3 neighborhood
                    for (int oz = -1; oz <= 1; oz++)
                    {
                        int nz = z + oz;
                        if (nz < 0 || nz >= res) continue;
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int nx = x + ox;
                            if (nx < 0 || nx >= res) continue;
                            sum += meters[nz, nx];
                            count++;
                        }
                    }
                    float avg = (count > 0) ? (sum / count) : meters[z, x];
                    // lerp toward neighborhood average to smooth sharp jumps
                    buf[z, x] = Mathf.Lerp(meters[z, x], avg, strength);
                }
            }
            // copy back
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                    meters[z, x] = buf[z, x];
        }
    }

    // symmetric slope enforcement in meters
    void EnforceMaxSlopeOnMeters(float[,] meters, int res, float maxRise, int passes = 3)
    {
        if (meters == null || maxRise <= 0f) return;
        for (int pass = 0; pass < Math.Max(1, passes); pass++)
        {
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res - 1; x++)
                {
                    float a = meters[z, x], b = meters[z, x + 1];
                    float diff = a - b;
                    if (Mathf.Abs(diff) > maxRise)
                    {
                        float avg = (a + b) * 0.5f;
                        float s = Mathf.Sign(diff);
                        meters[z, x] = avg + 0.5f * maxRise * s;
                        meters[z, x + 1] = avg - 0.5f * maxRise * s;
                    }
                }

            for (int z = 0; z < res - 1; z++)
                for (int x = 0; x < res; x++)
                {
                    float a = meters[z, x], b = meters[z + 1, x];
                    float diff = a - b;
                    if (Mathf.Abs(diff) > maxRise)
                    {
                        float avg = (a + b) * 0.5f;
                        float s = Mathf.Sign(diff);
                        meters[z, x] = avg + 0.5f * maxRise * s;
                        meters[z + 1, x] = avg - 0.5f * maxRise * s;
                    }
                }
        }
    }

    // Draw gizmos showing plains, valleys, canyons, plateaus alongside existing markers.
    // Gizmo appearance and toggles are exposed in the Inspector (tooltips provided).
    void OnDrawGizmos()
    {
        if (createdTerrains == null || createdTerrains.Count == 0) return;

        foreach (var kv in createdTerrains)
        {
            var t = kv.Value;
            if (t == null) continue;
            TerrainData td = t.terrainData;
            int res = td.heightmapResolution;
            int step = Mathf.Max(4, res / Mathf.Max(1, gizmoSampleDivisor)); // use inspector divisor
            float vertical = Mathf.Max(1f, td.size.y);

            float sampleSpacingWorld = td.size.x / (res - 1);

            for (int z = 0; z < res; z += step)
            {
                for (int x = 0; x < res; x += step)
                {
                    // base world position (at terrain origin y)
                    Vector3 sampleBase = t.transform.position + new Vector3((x / (float)(res - 1)) * td.size.x, 0f, (z / (float)(res - 1)) * td.size.z);
                    // get actual terrain surface height (world Y)
                    float surfaceWorldY = t.SampleHeight(sampleBase);
                    Vector3 surfacePos = new Vector3(sampleBase.x, surfaceWorldY, sampleBase.z);

                    // convert to generator "meters" value (same domain used in GenerateHeightsForCell)
                    float metersAtSample = surfaceWorldY - (vertical * 0.5f);

                    // region classification: underwater, beach, above-water
                    bool isUnder = metersAtSample <= SEA_LEVEL_LOW;
                    bool isBeach = metersAtSample > SEA_LEVEL_LOW && metersAtSample < SEA_LEVEL_HIGH;
                    bool isAbove = metersAtSample >= SEA_LEVEL_HIGH;

                    // recompute masks used in generation to tag features for gizmos
                    float wx = sampleBase.x;
                    float wz = sampleBase.z;
                    float continent = FractalPerlin((wx + (float)globalOx) * CONTINENT_SCALE, (wz + (float)globalOz) * CONTINENT_SCALE, 1f, 4, 0.6f, 17);
                    float continentBias = Mathf.SmoothStep(0.28f, 0.72f, continent) * continentAmplifier;

                    float plainsMask = FractalPerlin((wx + (float)globalOx) * PLAINS_SCALE, (wz + (float)globalOz) * PLAINS_SCALE, 1f, 3, 0.6f, 77);
                    plainsMask = Mathf.SmoothStep(1f - plainsCoverage, 1f, plainsMask);

                    float valleyMask = RidgedPerlin((wx + (float)globalOx) * VALLEY_SCALE, (wz + (float)globalOz) * VALLEY_SCALE, 1f, 3, 0.6f, 91);
                    valleyMask = Mathf.SmoothStep(0.45f, 0.88f, valleyMask);

                    float canyonMask = RidgedPerlin((wx + (float)globalOx) * CANYON_SCALE, (wz + (float)globalOz) * CANYON_SCALE, 1f, 2, 0.5f, 97);
                    canyonMask = Mathf.Pow(canyonMask, 2f);

                    // slope estimate for better classification
                    float hpx = t.SampleHeight(sampleBase + Vector3.right * sampleSpacingWorld);
                    float hmx = t.SampleHeight(sampleBase - Vector3.right * sampleSpacingWorld);
                    float hpz = t.SampleHeight(sampleBase + Vector3.forward * sampleSpacingWorld);
                    float hmz = t.SampleHeight(sampleBase - Vector3.forward * sampleSpacingWorld);
                    float slopeX = Mathf.Abs(hpx - hmx) / (2f * sampleSpacingWorld);
                    float slopeZ = Mathf.Abs(hpz - hmz) / (2f * sampleSpacingWorld);
                    float localSlope = Mathf.Max(slopeX, slopeZ);

                    // --- Above-water gizmos (only when isAbove)
                    if (isAbove)
                    {
                        // Hard plateau gizmo: strictly above 200 and high plains-mask
                        if (showHardPlateauGizmos && metersAtSample >= 200f && plainsMask >= hardPlateauMaskThreshold && localSlope <= 0.05f)
                        {
                            Gizmos.color = hardPlateauGizmoColor;
                            Gizmos.DrawCube(surfacePos + Vector3.up * 0.9f, new Vector3(1.2f, 0.6f, 1.2f));
                        }

                        // Plains: flat-ish, high plainsMask and low local slope
                        if (showPlainsGizmos && plainsMask > 0.7f && localSlope < 1.2f && metersAtSample < 300f)
                        {
                            Gizmos.color = plainsGizmoColor;
                            Gizmos.DrawSphere(surfacePos + Vector3.up * 0.25f, 0.9f);
                        }

                        // Plateau: very flat and high
                        if (showPlateauGizmos && plainsMask > 0.88f && localSlope < 0.6f && metersAtSample >= 200f)
                        {
                            Gizmos.color = plateauGizmoColor;
                            Gizmos.DrawCube(surfacePos + Vector3.up * 0.6f, new Vector3(1.2f, 1.2f, 1.2f));
                        }

                        // Valley: lowered region with valleyMask high
                        if (showValleyGizmos && valleyMask > 0.72f && metersAtSample < 150f && localSlope < 3.5f)
                        {
                            Gizmos.color = valleyGizmoColor;
                            Gizmos.DrawSphere(surfacePos + Vector3.up * 0.2f, 1.1f);
                        }

                        // Canyon: narrow deep cuts, often with higher local slope and deep meters
                        if (showCanyonGizmos && canyonMask > 0.4f && localSlope > 1.8f && metersAtSample < 80f)
                        {
                            Gizmos.color = canyonGizmoColor;
                            Gizmos.DrawCube(surfacePos + Vector3.up * 0.2f, new Vector3(1.4f, 1.0f, 1.4f));
                        }

                        // Land / continent marker (toggle + color)
                        if (showLandGizmos)
                        {
                            Gizmos.color = landGizmoColor;
                            Gizmos.DrawSphere(surfacePos + Vector3.up * 0.5f, 0.6f);
                        }

                        // Mountain peak and ridge markers (coarse detection)
                        if (showMountainPeakGizmos && metersAtSample >= 250f && localSlope < 6.5f)
                        {
                            Gizmos.color = mountainPeakGizmoColor;
                            Gizmos.DrawSphere(surfacePos + Vector3.up * 0.8f, 1.8f);
                        }
                        else if (showRidgeGizmos && metersAtSample >= 200f && localSlope >= 3.0f && localSlope < 20f)
                        {
                            Gizmos.color = ridgeGizmoColor;
                            Gizmos.DrawCube(surfacePos + Vector3.up * 0.6f, new Vector3(1.2f, 1.2f, 1.2f));
                        }
                    }

                    // --- Beach gizmo (between SEA_LEVEL_LOW and SEA_LEVEL_HIGH)
                    if (isBeach && showBeachGizmos)
                    {
                        Gizmos.color = beachGizmoColor;
                        Gizmos.DrawCube(surfacePos + Vector3.up * 0.55f, new Vector3(1.0f, 0.4f, 1.0f));
                    }

                    // --- Underwater gizmos (only when isUnder)
                    if (isUnder)
                    {
                        // Underwater valley marker
                        if (showUnderwaterValleyGizmos && valleyMask > 0.65f)
                        {
                            Gizmos.color = underwaterValleyGizmoColor;
                            Gizmos.DrawSphere(surfacePos + Vector3.up * 0.15f, 1.1f);
                        }

                        // Underwater canyon marker (deeper, steeper)
                        if (showUnderwaterCanyonGizmos && canyonMask > 0.35f)
                        {
                            Gizmos.color = underwaterCanyonGizmoColor;
                            Gizmos.DrawCube(surfacePos + Vector3.up * 0.12f, new Vector3(1.6f, 0.9f, 1.6f));
                        }

                        // Underwater mountain / seamount detection: locally high relative to ocean floor
                        float relToFloor = metersAtSample - OCEAN_FLOOR_METERS;
                        if (showUnderwaterMountainGizmos && relToFloor > 80f && localSlope < 5.0f)
                        {
                            Gizmos.color = underwaterMountainGizmoColor;
                            Gizmos.DrawSphere(surfacePos + Vector3.up * 0.5f, 1.4f);
                        }

                        // Ocean floor marker (toggle + color)
                        if (showOceanFloorGizmos)
                        {
                            Gizmos.color = oceanFloorGizmoColor;
                            Gizmos.DrawSphere(surfacePos + Vector3.up * 0.3f, 0.9f);
                        }
                    }

                    // Sea-level marker (toggle + color) — always draw where samples are near the low sea threshold to help debugging
                    if (showSeaGizmos && Mathf.Abs(metersAtSample - SEA_LEVEL_LOW) <= 1.5f)
                    {
                        Gizmos.color = seaGizmoColor;
                        Gizmos.DrawCube(surfacePos + Vector3.up * 0.6f, Vector3.one * 0.9f);
                    }
                }
            }

            // draw a thin wireframe at the computed sea level to give an overall reference
            Gizmos.color = seaWireColor;
            Vector3 center = t.transform.position + new Vector3(td.size.x * 0.5f, SEA_LEVEL_LOW + Mathf.Max(1f, td.size.y) * 0.5f, td.size.z * 0.5f);
            Vector3 half = new Vector3(td.size.x * 0.5f, 0f, td.size.z * 0.5f);
            // rectangle outline (4 lines)
            Gizmos.DrawLine(center + new Vector3(-half.x, 0f, -half.z), center + new Vector3(half.x, 0f, -half.z));
            Gizmos.DrawLine(center + new Vector3(half.x, 0f, -half.z), center + new Vector3(half.x, 0f, half.z));
            Gizmos.DrawLine(center + new Vector3(half.x, 0f, half.z), center + new Vector3(-half.x, 0f, half.z));
            Gizmos.DrawLine(center + new Vector3(-half.x, 0f, half.z), center + new Vector3(-half.x, 0f, -half.z));
        }
    }

    // Fractal Perlin helper (0..1)
    static float FractalPerlin(float x, float z, float baseScale, int octaves, float persistence, int seedOffset)
    {
        float amplitude = 1f;
        float frequency = Math.Max(1e-6f, baseScale);
        float sum = 0f;
        float max = 0f;
        float sx = x + seedOffset * 13.371f;
        float sz = z + seedOffset * 17.719f;
        for (int i = 0; i < Math.Max(1, octaves); i++)
        {
            float v = Mathf.PerlinNoise(sx * frequency, sz * frequency) * 2f - 1f;
            sum += v * amplitude;
            max += amplitude;
            amplitude *= persistence;
            frequency *= 2f;
        }
        if (max <= 0f) return 0.5f;
        float n = sum / max;
        return Mathf.Clamp01(n * 0.5f + 0.5f);
    }

    // Ridged variant that biases valleys into ridges for pointy mountains (0..1)
    static float RidgedPerlin(float x, float z, float baseScale, int octaves, float persistence, int seedOffset)
    {
        float amplitude = 1f;
        float frequency = Math.Max(1e-6f, baseScale);
        float sum = 0f;
        float max = 0f;
        float sx = x + seedOffset * 19.179f;
        float sz = z + seedOffset * 11.821f;
        for (int i = 0; i < Math.Max(1, octaves); i++)
        {
            float v = Mathf.PerlinNoise(sx * frequency, sz * frequency) * 2f - 1f; // -1..1
            v = 1f - Mathf.Abs(v); // ridged: high where abs(noise) is low -> peaks
            sum += v * amplitude;
            max += amplitude;
            amplitude *= persistence;
            frequency *= 2f;
        }
        if (max <= 0f) return 0.5f;
        float n = sum / max;
        return Mathf.Clamp01(n);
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
}