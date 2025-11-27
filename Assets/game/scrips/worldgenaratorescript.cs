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
    [Tooltip("Controls how much of the continent area becomes flat hills (0..1)")]
    [Range(0f, 1f)]
    public float hillsCoverage = 0.65f;
    [Tooltip("Strength of hills flattening (meters)")]
    public float hillsFlatten = 140f;
    [Tooltip("Scale for broad hills noise (larger => broader hills)")]
    public float HILLS_SCALE = 0.00004f;
    [Tooltip("Amplitude for hills baseline")]
    public float HILLS_AMPL = 240f;

    [Tooltip("Valley carving scale (low frequency long valleys)")]
    public float VALLEY_SCALE = 0.00035f;
    [Tooltip("Max valley depth (meters) applied when valley mask high")]
    public float VALLEY_DEPTH = 220f;

    [Tooltip("Canyon detail scale (creates narrow deep cuts)")]
    public float CANYON_SCALE = 0.01f;
    [Tooltip("Max canyon depth (meters)")]
    public float CANYON_DEPTH = 320f;

    [Header("Gizmos (Inspector)")]
    [Tooltip("Enable/disable hills gizmos")]
    public bool showHillsGizmos = true;
    [Tooltip("Color used to draw hills gizmo markers")]
    public Color hillsGizmoColor = new Color(0.9f, 0.85f, 0.5f, 1f);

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
    const float CONTINENT_SCALE = 0.00012f;   // reduced -> larger continents
    const float MOUNTAIN_SCALE = 0.0018f;
    // HILL constants removed per request (naming only: plains -> hills; hill-specific math removed)
    const float DETAIL_SCALE = 0.12f;        // decreased fine detail frequency -> larger spread, lower perceived waviness
    const float CONTINENT_AMPL = 650f;       // raise continent baseline so hills sit in 200-300m
    const float MOUNTAIN_AMPL = 650f;        // increase mountain amplitude
    // hill constants removed
    const float DETAIL_AMPL = 6f;            // reduce fine detail baseline (hills smoother)

    // Mountain/Ridge tuning (added for varied mountain types / ranges)
    const float RANGE_SCALE = 0.0006f;
    const float RANGE_AMPL = 300f;
    const float RIDGED_PEAK_SCALE = 0.0035f;
    const float RIDGED_PEAK_AMPL = 350f;     // stronger ridged peaks
    const float SPIKE_SCALE = 0.02f;
    const float SPIKE_AMPL = 90f;            // stronger spikes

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
        // Guarantee at least one tile is created per frame to avoid starvation
        while (pendingCreate.Count > 0 && processed < maxTilesPerFrame && ((Time.realtimeSinceStartup - start) < budget || processed == 0))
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

        // Enqueue tiles
        foreach (var key in all)
        {
            if (!pendingSet.Contains(key))
            {
                pendingCreate.Add(key);
                pendingSet.Add(key);
            }
        }

        // --- Guarantee synchronous creation for the player's cell and immediateBuildRadius rings around it.
        // This forces the center cell + immediateBuildRadius (Chebyshev) to be generated right away,
        // while the rest remain in pendingCreate and will be processed over frames by ProcessPendingCreates.
        if (immediateBuildRadius > 0)
        {
            // collect immediate keys from pendingCreate (iterate backwards to safely remove)
            List<Vector2Int> immediateKeys = new List<Vector2Int>();
            for (int i = pendingCreate.Count - 1; i >= 0; i--)
            {
                var k = pendingCreate[i];
                int dist = Math.Max(Math.Abs(k.x - currentCell.x), Math.Abs(k.y - currentCell.y));
                if (dist <= immediateBuildRadius)
                {
                    immediateKeys.Add(k);
                    pendingCreate.RemoveAt(i);
                    pendingSet.Remove(k);
                }
            }

            // sort immediateKeys nearest-first (just in case)
            immediateKeys.Sort((a, b) =>
            {
                int da = Math.Max(Math.Abs(a.x - currentCell.x), Math.Abs(a.y - currentCell.y));
                int db = Math.Max(Math.Abs(b.x - currentCell.x), Math.Abs(b.y - currentCell.y));
                if (da != db) return da.CompareTo(db);
                float ea = (a.x - currentCell.x) * (a.x - currentCell.x) + (a.y - currentCell.y) * (a.y - currentCell.y);
                float eb = (b.x - currentCell.x) * (b.x - currentCell.x) + (b.y - currentCell.y) * (b.y - currentCell.y);
                return ea.CompareTo(eb);
            });

            // create them synchronously — ensure center and up to 3 cells in every direction exist immediately
            foreach (var k in immediateKeys)
            {
                if (!createdTerrains.ContainsKey(k))
                {
                    CreateTileAt(k);
                }
            }
        }

        // remaining tiles are left in pendingCreate to be processed over time by ProcessPendingCreates.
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

    // Single-point continuous world-space meters calculation.
    // Extracted so every tile and every neighbor sample uses identical procedural math.
    float ComputeMetersAtWorld(float wx, float wz)
    {
        // continent mask (broad)
        float continent = FractalPerlin((wx + (float)globalOx) * CONTINENT_SCALE, (wz + (float)globalOz) * CONTINENT_SCALE, 1f, 4, 0.6f, 17);
        float continentBias = Mathf.SmoothStep(0.28f, 0.72f, continent) * continentAmplifier;

        // hills mask (very broad low-frequency variation) - renamed from plains
        float hillsMask = FractalPerlin((wx + (float)globalOx) * HILLS_SCALE, (wz + (float)globalOz) * HILLS_SCALE, 1f, 3, 0.6f, 77);
        hillsMask = Mathf.SmoothStep(1f - hillsCoverage, 1f, hillsMask); // bias to coverage

        // mountain range mask (long wavelength)
        float rangeMask = FractalPerlin((wx + (float)globalOx) * RANGE_SCALE, (wz + (float)globalOz) * RANGE_SCALE, 1f, 3, 0.6f, 21);
        rangeMask = Mathf.SmoothStep(0.35f, 0.85f, rangeMask);

        // ridged mountain peaks (gives pointy peaks)
        float ridged = RidgedPerlin((wx + (float)globalOx) * RIDGED_PEAK_SCALE, (wz + (float)globalOz) * RIDGED_PEAK_SCALE, 1f, 4, 0.6f, 33);
        ridged = Mathf.Pow(ridged, 1.4f);

        // small spiky details for serrated peaks
        float spikes = RidgedPerlin((wx + (float)globalOx) * SPIKE_SCALE, (wz + (float)globalOz) * SPIKE_SCALE, 1f, 2, 0.5f, 43) - 0.4f;

        // finer detail (hills logic removed — naming-only change)
        float detail = FractalPerlin((wx + (float)globalOx) * DETAIL_SCALE, (wz + (float)globalOz) * DETAIL_SCALE, 1f, 2, 0.5f, 61) - 0.5f;

        // hills baseline (renamed)
        float hillsBase = (hillsMask * HILLS_AMPL) * continentBias;

        // combine mountain components: rangeMask controls where ranges occur, continentBias gates mountains to land
        float mountainMeters = (rangeMask * ridged * RIDGED_PEAK_AMPL) + (spikes * SPIKE_AMPL);
        mountainMeters *= continentBias * (1f - hillsMask); // reduce mountains where hills dominate

        // softer mountainVal (older single-value xformed kept for backwards compatibility)
        float legacyMountainVal = FractalPerlin((wx + (float)globalOx) * MOUNTAIN_SCALE, (wz + (float)globalOz) * MOUNTAIN_SCALE, 1f, 3, 0.55f, 31);
        legacyMountainVal = Mathf.Pow(legacyMountainVal, 1.9f) * MOUNTAIN_AMPL * continentBias * (1f - hillsMask);

        // build base WITHOUT the fine 'detail' term — hill-specific contribution removed (naming-only change)
        float baseNoDetail = (continentBias * CONTINENT_AMPL)
                         + hillsBase
                         + mountainMeters
                         + legacyMountainVal;
        // ocean basins
        float oceanBlend = 1f - continentBias;
        float oceanDepth = oceanBlend * OCEAN_FLOOR_METERS; // deep ocean baseline used by generator

        // start meters value before detail
        float metersPreDetail = baseNoDetail + oceanDepth;

        // shore smoothing
        float shoreSmooth = Mathf.SmoothStep(0f, 1f, (continent - 0.44f) / (0.12f));
        metersPreDetail = Mathf.Lerp(metersPreDetail, baseNoDetail, shoreSmooth);

        // valley carving (broad valleys)
        float valleyMask = RidgedPerlin((wx + (float)globalOx) * VALLEY_SCALE, (wz + (float)globalOz) * VALLEY_SCALE, 1f, 3, 0.6f, 91);
        valleyMask = Mathf.SmoothStep(0.45f, 0.88f, valleyMask); // where valleyMask high -> carve
        float valleyCarve = -VALLEY_DEPTH * valleyMask * continentBias * (1f - hillsMask * 0.7f);
        metersPreDetail += valleyCarve;

        // canyon carving (narrow deep cuts using higher frequency ridged noise)
        float canyonMask = RidgedPerlin((wx + (float)globalOx) * CANYON_SCALE, (wz + (float)globalOz) * CANYON_SCALE, 1f, 2, 0.5f, 97);
        canyonMask = Mathf.Pow(canyonMask, 2f); // make narrow
        float canyonCarve = -CANYON_DEPTH * canyonMask * continentBias * (1f - hillsMask);
        metersPreDetail += canyonCarve;

        // Mountain boost (unchanged) — applied to pre-detail value so mountains remain wavy
        if (rangeMask > 0.5f && continentBias > 0.35f && hillsMask < 0.5f)
        {
            float mountainBoost = Mathf.Lerp(120f, 260f, rangeMask) * continentBias * (1f - hillsMask);
            metersPreDetail += mountainBoost;
            metersPreDetail += ridged * RIDGED_PEAK_AMPL * 0.25f;
            metersPreDetail += spikes * SPIKE_AMPL * 0.8f;
        }

        // ---------- Wave factor policy (unchanged) ----------
        float lowStart = -400f;
        float lowEnd = 200f;
        float midStart = 200f;
        float midEnd = 300f;
        float highEnd = 900f;

        float waveMult;
        if (metersPreDetail <= lowEnd)
        {
            float t = Mathf.Clamp01((metersPreDetail - lowStart) / (lowEnd - lowStart));
            waveMult = Mathf.Lerp(300f, 1f, t);
        }
        else if (metersPreDetail <= midEnd)
        {
            float t = Mathf.Clamp01((metersPreDetail - midStart) / (midEnd - midStart));
            float s = Mathf.SmoothStep(0f, 1f, t);
            waveMult = Mathf.Lerp(1f, 0.01f, s);
        }
        else
        {
            float t = Mathf.Clamp01((metersPreDetail - midEnd) / (highEnd - midEnd));
            float s = Mathf.SmoothStep(0f, 1f, t);
            waveMult = Mathf.Lerp(0.01f, 300f, s);
        }

        // apply detail contribution using the computed wave multiplier (hills use same detail math)
        float detailContribution = detail * DETAIL_AMPL * (1f - hillsMask * 0.95f) * waveMult;
        float metersValue = metersPreDetail + detailContribution;

        // final summit shaping / underwater tweaks (preserve original behavior)
        if (metersValue >= 500f)
        {
            float step = 40f;
            metersValue = Mathf.Lerp(metersValue, Mathf.Round(metersValue / step) * step, 0.75f);
        }
        else if (metersValue >= 320f)
        {
            float step = 20f;
            metersValue = Mathf.Lerp(metersValue, Mathf.Round(metersValue / step) * step, 0.18f);
        }
        else if (metersValue < 0f)
        {
            // underwater: amplify small detail for canyon-like roughness
            metersValue += detail * DETAIL_AMPL * 1.2f;
        }

        return Mathf.Clamp(metersValue, -400f, 900f);
    }

    // Generates normalized heights 0..1 for a given cell using continuous world noise.
    // Important: this version uses only continuous world-space math per-sample (ComputeMetersAtWorld)
    // and does not perform per-tile neighborhood smoothing passes that can introduce seam differences.
    float[,] GenerateHeightsForCell(Vector2Int cell, TerrainData td)
    {
        int res = td.heightmapResolution;
        float vertical = Mathf.Max(1f, td.size.y);
        var h = new float[res, res];

        float cellOriginX = cell.x * CELL_SIZE;
        float cellOriginZ = cell.y * CELL_SIZE;
        float inv = 1f / (res - 1);

        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                float wx = cellOriginX + x * inv * td.size.x;
                float wz = cellOriginZ + z * inv * td.size.z;

                // compute meters deterministically from world coordinates only
                float metersValue = ComputeMetersAtWorld(wx, wz);

                // convert meters -> normalized heights (0..1)
                float normalized = (metersValue + (vertical * 0.5f)) / vertical;
                h[z, x] = Mathf.Clamp01(normalized);
            }
        }

        return h;
    }

    // simple iterative smoothing (neighbor blend) to reduce sharp cliff artifacts
    // Left in for reference, but NOT used for generation to avoid seams between independent tiles.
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

    // Draw gizmos showing hills, valleys, canyons, plateaus alongside existing markers.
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

                    float hillsMask = FractalPerlin((wx + (float)globalOx) * HILLS_SCALE, (wz + (float)globalOz) * HILLS_SCALE, 1f, 3, 0.6f, 77);
                    hillsMask = Mathf.SmoothStep(1f - hillsCoverage, 1f, hillsMask);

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
                        // Hills: flat-ish, high hillsMask and low local slope
                        if (showHillsGizmos && hillsMask > 0.7f && localSlope < 1.2f && metersAtSample < 300f)
                        {
                            Gizmos.color = hillsGizmoColor;
                            Gizmos.DrawSphere(surfacePos + Vector3.up * 0.25f, 0.9f);
                        }

                        // Plateau: very flat and high
                        if (showPlateauGizmos && hillsMask > 0.88f && localSlope < 0.6f && metersAtSample >= 200f)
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
                        if (showMountainPeakGizmos && metersAtSample >= 300f && localSlope < 6.5f)
                        {
                            Gizmos.color = mountainPeakGizmoColor;
                            Gizmos.DrawSphere(surfacePos + Vector3.up * 0.8f, 1.8f);
                        }
                        else if (showRidgeGizmos && metersAtSample >= 300f && localSlope >= 3.0f && localSlope < 20f)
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