//using System;
//using System.Collections;
//using System.Collections.Generic;
//using UnityEngine;

//#if UNITY_EDITOR
//using UnityEditor;
//#endif

//[AddComponentMenu("Environment/Terrain Master Minimal (Clustered Peaks)")]
//[ExecuteAlways]
//public class TerrainMasterMinimal : MonoBehaviour
//{
//    [Serializable]
//    public struct PeakCenter
//    {
//        public Vector2 pos;
//        public float heightMeters;
//        public float baseRadius;
//        public float coreRadius;
//        public int terrainId;
//        public float shapeSeed; // per-peak seed for noise / shape jitter

//        // Added for oval (elliptical) brush
//        public float axisX;      // ellipse axis scale X (world units multiplier)
//        public float axisY;      // ellipse axis scale Y
//        public float rotation;   // rotation in radians for ellipse
//    }

//    [Header("Cluster Settings")]
//    public int clusterCount = 6;
//    public int peaksPerCluster = 6;
//    public float clusterRadius = 50f;
//    public float clusterBoundsPad = 64f;

//    [Header("Peak Settings")]
//    public float peakHeightMin = 30f; // user insisted peaks never below 30
//    public float peakHeightMax = 50f;
//    public float peakBaseRadiusMin = 8f;
//    public float peakBaseRadiusMax = 20f;
//    public float peakCoreRadiusMin = 1f;
//    public float peakCoreRadiusMax = 6f;

//    [Header("Slope / Smoothing")]
//    [Range(1f, 85f)] public float maxSlopeDegrees = 45f;
//    [Range(0, 8)] public int smoothIterations = 2;

//    [Header("Roughness")]
//    [Range(0f, 1f)] public float terrainRoughness = 0.18f;
//    [Range(0.5f, 4f)] public float cliffSharpness = 1.4f;
//    public float ridgeFrequency = 0.03f;

//    [Header("Control")]
//    public int seed = 12345;
//    [Range(0f, 1f)] public float applyStrength = 1f;
//    [Tooltip("If true the script will modify Terrain.heightmaps when generating clusters")]
//    public bool applyToTerrain = true;

//    [Header("Naturalization Settings")]
//    [Tooltip("How strong linear ridge features are (0 = none)")]
//    [Range(0f, 2f)] public float ridgeStrength = 0.6f;
//    [Tooltip("Number of octaves used for fractal noise shaping peaks")]
//    [Range(1, 6)] public int ridgeOctaves = 3;
//    [Tooltip("Random per-peak base radius jitter (fraction)")]
//    [Range(0f, 1f)] public float brushJitter = 0.35f;
//    [Tooltip("Noise scale used for per-peak shape/detail")]
//    public float peakNoiseScale = 0.02f;
//    [Tooltip("Small random variation applied everywhere (meters) to avoid perfectly flat patches")]
//    public float minVariationMeters = 0.4f;
//    [Tooltip("Per-peak height jitter (meters) applied around chosen height")]
//    public float heightJitter = 5f;

//    [Header("Global Influence")]
//    [Tooltip("If true every peak can influence every terrain (with falloff)")]
//    public bool globalInfluence = true;
//    [Tooltip("When globalInfluence is enabled a peak affects up to baseRadius * this multiplier")]
//    public float influenceRadiusMultiplier = 4f;
//    [Tooltip("Higher -> faster distance attenuation of a peak's amplitude")]
//    [Range(0.5f, 4f)] public float distanceFalloff = 1.8f;

//    [Header("Processing / Performance")]
//    [Tooltip("If true the component re-processes active terrains automatically on an interval")]
//    public bool autoProcessTerrains = true;
//    [Tooltip("Seconds between auto processing passes")]
//    public float processIntervalSeconds = 1f;
//    [Tooltip("Maximum terrains processed per auto pass (nearest to player prioritized)")]
//    public int maxTerrainsPerPass = 2;
//    [Tooltip("If true try to find GameObject tagged 'Player' to prioritize")]
//    public bool autoFindPlayer = true;
//    [Tooltip("Player transform used to prioritize terrain processing")]
//    public Transform player;
//    [Tooltip("Radius (meters) within which newly spawned terrain is processed immediately")]
//    public float immediateProcessRadius = 200f;
//    [Tooltip("Extra smoothing passes after peak propagation to avoid blocky hills")]
//    [Range(0, 6)] public int extraSmoothPasses = 3;
//    [Tooltip("If true, always generate terrain heights immediately on terrain spawn (no distance checks)")]
//    public bool forceImmediateOnSpawn = true;

//    [Header("Debug")]
//    [Tooltip("Enable verbose debug logging to the Console")]
//    public bool verboseLogs = true;

//    private System.Random rnd;
//    private List<PeakCenter> clusterPeaks = new List<PeakCenter>();
//    private Dictionary<int, List<PeakCenter>> peaksByTerrain = new Dictionary<int, List<PeakCenter>>();

//    // time tracking for editor+play update
//    private float lastProcessTime = 0f;

//    void OnEnable()
//    {
//        rnd = seed == 0 ? new System.Random(Environment.TickCount) : new System.Random(seed);
//        if (verboseLogs) Debug.Log($"TerrainMasterMinimal: OnEnable (seed={seed})");

//        // subscribe to terrain spawn events so newly created chunks are processed immediately
//        try
//        {
//            Assets.game.scrips.TerrainSpawnWatcher.TerrainSpawned += OnTerrainSpawned;
//        }
//        catch
//        {
//            // silence if watcher not present in project; subscription is optional
//        }

//        // auto-find player if requested
//        if (player == null && autoFindPlayer)
//        {
//            var go = GameObject.FindGameObjectWithTag("Player");
//            if (go != null) player = go.transform;
//        }

//        // initialize time so the first auto pass happens after the configured interval
//        lastProcessTime = Time.realtimeSinceStartup;

//        // keep existing immediate attempt (may run too early); final generation happens in Start coroutine
//        RebuildClustersAndProcessAll();
//    }

//    // Start runs after OnEnable and after Unity has had a chance to instantiate terrain objects.
//    IEnumerator Start()
//    {
//        // wait until Terrain.activeTerrains is populated or up to 5 seconds
//        float start = Time.realtimeSinceStartup;
//        while ((Terrain.activeTerrains == null || Terrain.activeTerrains.Length == 0) && Time.realtimeSinceStartup - start < 5f)
//            yield return null;

//        // extra frame to ensure transforms are ready
//        yield return null;

//        if (verboseLogs) Debug.Log("TerrainMasterMinimal: Start coroutine - finalizing cluster generation and processing terrains");
//        RebuildClustersAndProcessAll();
//    }

//    void OnDisable()
//    {
//        // unsubscribe to avoid leaks / duplicate handling
//        try
//        {
//            Assets.game.scrips.TerrainSpawnWatcher.TerrainSpawned -= OnTerrainSpawned;
//        }
//        catch { }
//    }

//    void Update()
//    {
//        if (!autoProcessTerrains) return;

//        float now = Time.realtimeSinceStartup;
//        if (now - lastProcessTime >= Mathf.Max(0.01f, processIntervalSeconds))
//        {
//            lastProcessTime = now;
//            EnsureClustersAssignedIfNeeded();

//            var terrains = Terrain.activeTerrains;
//            if (terrains == null || terrains.Length == 0) return;

//            // Build processing list prioritized by distance to player if available
//            var list = new List<Terrain>();
//            for (int i = 0; i < terrains.Length; i++)
//                if (terrains[i] != null && terrains[i].terrainData != null) list.Add(terrains[i]);

//            if (player != null && list.Count > 1)
//            {
//                list.Sort((a, b) =>
//                {
//                    float da = Vector3.SqrMagnitude(CenterOfTerrain(a) - player.position);
//                    float db = Vector3.SqrMagnitude(CenterOfTerrain(b) - player.position);
//                    return da.CompareTo(db);
//                });
//            }

//            int toProcess = Mathf.Max(1, Mathf.Min(maxTerrainsPerPass, list.Count));
//            for (int i = 0; i < toProcess; i++)
//            {
//                var t = list[i];
//                int id = t.GetInstanceID();
//                if (!peaksByTerrain.ContainsKey(id)) peaksByTerrain[id] = new List<PeakCenter>();
//                // Do not reassign peaks every interval; assignment happens when clusters are generated or terrain spawns
//                ProcessTerrain(t);
//            }

//            if (verboseLogs) Debug.Log($"TerrainMasterMinimal: Auto-processed {toProcess} terrains at {now:F1}s");
//        }
//    }

//    void OnValidate()
//    {
//        // Regenerate clusters in editor when values change so inspector feedback is faster.
//        if (!Application.isPlaying)
//        {
//            if (verboseLogs) Debug.Log("TerrainMasterMinimal: OnValidate - regenerating clusters (editor)");
//            GenerateClusters();
//        }
//    }

//    [ContextMenu("Rebuild Clusters & Process All Terrains")]
//    public void RebuildClustersAndProcessAll()
//    {
//        if (verboseLogs) Debug.Log("TerrainMasterMinimal: RebuildClustersAndProcessAll called");
//        clusterPeaks.Clear();
//        peaksByTerrain.Clear();
//        GenerateClusters();
//        if (!applyToTerrain)
//        {
//            if (verboseLogs) Debug.Log("TerrainMasterMinimal: applyToTerrain is false - skipping terrain writes");
//            return;
//        }
//        foreach (var t in Terrain.activeTerrains)
//            if (t != null && t.terrainData != null)
//                ProcessTerrain(t);
//    }

//    void GenerateClusters()
//    {
//        var terrains = Terrain.activeTerrains;
//        if (terrains == null || terrains.Length == 0) return;

//        // compute world bounds over terrains
//        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
//        foreach (var t in terrains)
//        {
//            if (t == null || t.terrainData == null) continue;
//            var p = t.transform.position;
//            var s = t.terrainData.size;
//            minX = Mathf.Min(minX, p.x);
//            minZ = Mathf.Min(minZ, p.z);
//            maxX = Mathf.Max(maxX, p.x + s.x);
//            maxZ = Mathf.Max(maxZ, p.z + s.z);
//        }

//        minX -= clusterBoundsPad; minZ -= clusterBoundsPad; maxX += clusterBoundsPad; maxZ += clusterBoundsPad;

//        // generate cluster centers deterministically
//        var clusterCenters = new List<Vector2>();
//        var crnd = seed == 0 ? new System.Random(Environment.TickCount) : new System.Random((int)(seed ^ 0x9E3779B1));
//        for (int i = 0; i < Math.Max(1, clusterCount); i++)
//        {
//            float u = (float)crnd.NextDouble();
//            float v = (float)crnd.NextDouble();
//            float cx = Mathf.Lerp(minX, maxX, u);
//            float cz = Mathf.Lerp(minZ, maxZ, v);
//            clusterCenters.Add(new Vector2(cx, cz));
//        }

//        // spawn peaks per cluster (stable per-cluster RNG)
//        clusterPeaks.Clear();
//        foreach (var c in clusterCenters)
//        {
//            int hash = HashInts(Mathf.RoundToInt(c.x * 1000f), Mathf.RoundToInt(c.y * 1000f), seed);
//            var prnd = new System.Random(hash);
//            for (int p = 0; p < Math.Max(1, peaksPerCluster); p++)
//            {
//                double ang = prnd.NextDouble() * Math.PI * 2.0;
//                double rr = Math.Sqrt(prnd.NextDouble()) * clusterRadius;
//                float px = c.x + (float)(Math.Cos(ang) * rr);
//                float pz = c.y + (float)(Math.Sin(ang) * rr);

//                float h = Mathf.Lerp(peakHeightMin, peakHeightMax, (float)prnd.NextDouble());
//                // apply per-peak height jitter
//                h += ((float)prnd.NextDouble() - 0.5f) * heightJitter;
//                h = Mathf.Max(peakHeightMin, h);

//                float baseR = Mathf.Lerp(peakBaseRadiusMin, peakBaseRadiusMax, (float)prnd.NextDouble());
//                baseR *= 1f + ((float)prnd.NextDouble() - 0.5f) * brushJitter * 2f;
//                float coreR = Mathf.Lerp(peakCoreRadiusMin, peakCoreRadiusMax, (float)prnd.NextDouble());
//                coreR = Mathf.Min(coreR, baseR * 0.9f);

//                // generate oval brush axes and rotation for rounded, non-square peaks
//                float axisScaleX = Mathf.Lerp(0.7f, 1.4f, (float)prnd.NextDouble());
//                float axisScaleY = Mathf.Lerp(0.7f, 1.4f, (float)prnd.NextDouble());
//                float rot = (float)prnd.NextDouble() * Mathf.PI * 2f;

//                var pc = new PeakCenter
//                {
//                    pos = new Vector2(px, pz),
//                    heightMeters = h,
//                    baseRadius = Mathf.Max(0.001f, baseR),
//                    coreRadius = Mathf.Max(0.001f, coreR),
//                    terrainId = -1,
//                    shapeSeed = (float)prnd.NextDouble() * 10000f,
//                    axisX = axisScaleX,
//                    axisY = axisScaleY,
//                    rotation = rot
//                };
//                clusterPeaks.Add(pc);
//            }
//        }

//        // assign peaks to terrains once (buckets used when globalInfluence==false)
//        peaksByTerrain.Clear();
//        foreach (var t in terrains)
//        {
//            if (t == null || t.terrainData == null) continue;
//            peaksByTerrain[t.GetInstanceID()] = new List<PeakCenter>();
//        }

//        for (int i = 0; i < clusterPeaks.Count; i++)
//        {
//            var cp = clusterPeaks[i];
//            Terrain owner = FindTerrainContainingPoint(cp.pos.x, cp.pos.y) ?? FindNearestTerrain(cp.pos.x, cp.pos.y);
//            if (owner != null)
//            {
//                int id = owner.GetInstanceID();
//                if (peaksByTerrain.TryGetValue(id, out var list))
//                {
//                    var newPc = cp;
//                    newPc.terrainId = id;
//                    list.Add(newPc);
//                    clusterPeaks[i] = newPc;
//                }
//            }
//        }

//        if (verboseLogs) Debug.Log($"TerrainMasterMinimal: Generated {clusterCenters.Count} clusters and {clusterPeaks.Count} peaks total");
//    }

//    // Event handler called by TerrainSpawnWatcher when a new terrain appears.
//    private void OnTerrainSpawned(Terrain t)
//    {
//        if (t == null) return;
//        if (verboseLogs) Debug.Log($"TerrainMasterMinimal: OnTerrainSpawned -> '{t.name}'");
//        EnsureClustersAssignedIfNeeded();

//        // ensure bucket exists for the new terrain
//        int id = t.GetInstanceID();
//        if (!peaksByTerrain.ContainsKey(id)) peaksByTerrain[id] = new List<PeakCenter>();

//        // assign peaks for the new terrain (cheap incremental)
//        AssignPeaksToTerrain(t);

//        // always process immediately if forced, otherwise respect distance
//        if (forceImmediateOnSpawn || player == null || Vector3.Distance(CenterOfTerrain(t), player.position) <= immediateProcessRadius)
//            ProcessTerrain(t);
//        else if (verboseLogs) Debug.Log($"TerrainMasterMinimal: Spawned terrain '{t.name}' is far from player; will be processed later.");
//    }

//    // Assign relevant peaks from clusterPeaks to the newly spawned terrain.
//    void AssignPeaksToTerrain(Terrain t)
//    {
//        if (t == null || t.terrainData == null) return;
//        int tid = t.GetInstanceID();
//        var bucket = peaksByTerrain.ContainsKey(tid) ? peaksByTerrain[tid] : (peaksByTerrain[tid] = new List<PeakCenter>());

//        for (int i = 0; i < clusterPeaks.Count; i++)
//        {
//            var pc = clusterPeaks[i];
//            Terrain owner = FindTerrainContainingPoint(pc.pos.x, pc.pos.y) ?? FindNearestTerrain(pc.pos.x, pc.pos.y);
//            if (owner == null) continue;
//            int ownerId = owner.GetInstanceID();
//            if (ownerId == tid)
//            {
//                bool exists = false;
//                foreach (var q in bucket)
//                    if (q.pos == pc.pos && Mathf.Approximately(q.heightMeters, pc.heightMeters)) { exists = true; break; }
//                if (!exists)
//                {
//                    var newPc = pc;
//                    newPc.terrainId = tid;
//                    bucket.Add(newPc);
//                    clusterPeaks[i] = newPc;
//                }
//            }
//        }

//        if (verboseLogs) Debug.Log($"TerrainMasterMinimal: AssignPeaksToTerrain('{t.name}') -> assigned {bucket.Count} peaks");
//    }

//    Vector3 CenterOfTerrain(Terrain t)
//    {
//        return t.transform.position + new Vector3(t.terrainData.size.x * 0.5f, 0f, t.terrainData.size.z * 0.5f);
//    }

//    Terrain FindTerrainContainingPoint(float wx, float wz)
//    {
//        foreach (var t in Terrain.activeTerrains)
//        {
//            if (t == null || t.terrainData == null) continue;
//            Vector3 p = t.transform.position;
//            Vector3 s = t.terrainData.size;
//            if (wx >= p.x && wx <= p.x + s.x && wz >= p.z && wz <= p.z + s.z)
//                return t;
//        }
//        return null;
//    }

//    Terrain FindNearestTerrain(float wx, float wz)
//    {
//        Terrain best = null;
//        float bestDist = float.MaxValue;
//        foreach (var t in Terrain.activeTerrains)
//        {
//            if (t == null || t.terrainData == null) continue;
//            var ctr = t.transform.position + new Vector3(t.terrainData.size.x * 0.5f, 0f, t.terrainData.size.z * 0.5f);
//            float dx = ctr.x - wx; float dz = ctr.z - wz;
//            float d = dx * dx + dz * dz;
//            if (d < bestDist) { bestDist = d; best = t; }
//        }
//        return best;
//    }

//    void ProcessTerrain(Terrain t)
//    {
//        if (t == null || t.terrainData == null) return;
//        ProcessTerrainImmediate(t);
//    }

//    void ProcessTerrainImmediate(Terrain t)
//    {
//        if (t == null || t.terrainData == null) return;
//        EnsureClustersAssignedIfNeeded();

//        var td = t.terrainData;
//        int res = td.heightmapResolution;
//        if (res <= 0) return;

//        float[,] original = td.GetHeights(0, 0, res, res); // normalized 0..1
//        float[,] meters = new float[res, res];

//        Vector3 pos = t.transform.position;
//        Vector3 size = td.size;
//        float vertical = Mathf.Max(1f, size.y);
//        float inv = 1f / (res - 1);

//        var influencing = CollectInfluencingPeaksForTerrain(t);

//        // build meters array = base meters + peak contribution (in meters)
//        for (int z = 0; z < res; z++)
//        {
//            float wz = pos.z + z * inv * size.z;
//            for (int x = 0; x < res; x++)
//            {
//                float wx = pos.x + x * inv * size.x;
//                float baseMeters = Mathf.Clamp01(original[z, x]) * vertical;
//                float add = GetPeaksContribution(wx, wz, influencing);
//                float variation = FBM(wx * peakNoiseScale * 1.5f, wz * peakNoiseScale * 1.5f, ridgeOctaves) - 0.5f;
//                variation *= minVariationMeters;
//                meters[z, x] = Mathf.Clamp(baseMeters + add + variation, 0f, vertical);
//            }
//        }

//        // smoothing & slope constraints
//        float spacingX = size.x * inv;
//        float spacingZ = size.z * inv;
//        float spacingMeters = (spacingX + spacingZ) * 0.5f;
//        float maxSlopeRad = Mathf.Deg2Rad * Mathf.Clamp(maxSlopeDegrees, 1f, 85f);
//        float maxDeltaMeters = Mathf.Tan(maxSlopeRad) * spacingMeters;

//        SmoothCircular(meters, res, res, maxDeltaMeters, Math.Max(1, smoothIterations));
//        EnforceMaxSlopeConstraintMeters(meters, res, res, maxDeltaMeters, 200);

//        // raise centers to desired heights (raise-only propagation)
//        EnforcePeakHeightsRaiseMeters(meters, original, res, t, influencing, vertical, maxDeltaMeters, 400);

//        // extra smoothing passes to remove blocky artifacts and make hills rounder
//        for (int i = 0; i < extraSmoothPasses; i++)
//            SmoothCircular(meters, res, res, maxDeltaMeters, Math.Max(1, smoothIterations));

//        // convert to normalized and blend based on applyStrength
//        var outNorm = new float[res, res];
//        for (int z = 0; z < res; z++)
//            for (int x = 0; x < res; x++)
//            {
//                outNorm[z, x] = Mathf.Clamp01(meters[z, x] / vertical);
//                if (applyStrength < 1f - 1e-6f)
//                    outNorm[z, x] = Mathf.Clamp01(Mathf.Lerp(original[z, x], outNorm[z, x], applyStrength));
//            }

//        try
//        {
//            if (applyToTerrain)
//            {
//                td.SetHeights(0, 0, outNorm);
//#if UNITY_EDITOR
//                EditorUtility.SetDirty(td);
//#endif
//                t.Flush();
//            }
//        }
//        catch (Exception e)
//        {
//            Debug.LogWarning($"TerrainMasterMinimal: SetHeights failed on {t.name}: {e.Message}");
//        }

//        // enforce seams into neighbors so no holes appear (blend instead of overwriting to avoid tearing)
//        EnforceSeamEquality(t, meters);
//    }

//    void EnsureClustersAssignedIfNeeded()
//    {
//        if (clusterPeaks == null || clusterPeaks.Count == 0) GenerateClusters();
//    }

//    // Fractal Brownian Motion using PerlinNoise (returns 0..1)
//    float FBM(float x, float y, int octaves)
//    {
//        float sum = 0f;
//        float amp = 1f;
//        float freq = 1f;
//        float max = 0f;
//        for (int i = 0; i < Math.Max(1, octaves); i++)
//        {
//            sum += Mathf.PerlinNoise(x * freq, y * freq) * amp;
//            max += amp;
//            amp *= 0.5f;
//            freq *= 2f;
//        }
//        return sum / Mathf.Max(1e-6f, max);
//    }

//    // Rounder contribution: elliptical/ovular gaussian falloff + ridge/fine noise
//    float GetPeaksContribution(float wx, float wz, List<PeakCenter> peaks)
//    {
//        if (peaks == null || peaks.Count == 0) return 0f;
//        float meters = 0f;
//        for (int i = 0; i < peaks.Count; i++)
//        {
//            var pc = peaks[i];

//            // transform point into peak-local rotated ellipse space
//            float cosR = Mathf.Cos(pc.rotation);
//            float sinR = Mathf.Sin(pc.rotation);
//            float rx = wx - pc.pos.x;
//            float rz = wz - pc.pos.y;
//            // rotate into ellipse axes
//            float ex = cosR * rx + sinR * rz;
//            float ey = -sinR * rx + cosR * rz;

//            // scale by axis to create oval brush
//            float sx = ex / Mathf.Max(0.0001f, pc.axisX);
//            float sy = ey / Mathf.Max(0.0001f, pc.axisY);

//            // elliptical distance
//            float d = Mathf.Sqrt(sx * sx + sy * sy);

//            // scale influence radius by ellipse average to keep consistent feel
//            float avgAxis = (pc.axisX + pc.axisY) * 0.5f;
//            float influenceRadius = pc.baseRadius * (globalInfluence ? Mathf.Max(1f, influenceRadiusMultiplier) : 1f) * avgAxis;
//            if (d * avgAxis > influenceRadius) continue;

//            // gaussian-style base falloff using unscaled distance (makes center round)
//            float realD = Mathf.Sqrt(rx * rx + rz * rz);
//            float sigma = Mathf.Max(0.001f, pc.baseRadius * 0.45f * avgAxis);
//            float baseFall = Mathf.Exp(-(realD * realD) / (2f * sigma * sigma));

//            // core fall (strong center)
//            float coreFall = 0f;
//            if (realD <= pc.coreRadius)
//            {
//                float tCore = Mathf.Clamp01(realD / pc.coreRadius);
//                coreFall = 1f - (tCore * tCore * (3f - 2f * tCore));
//            }

//            float comp = baseFall + 0.7f * coreFall;
//            comp = Mathf.Clamp01(comp);

//            // ridge-like linear features
//            if (ridgeStrength > 0f)
//            {
//                float ridgeNoise = FBM(wx * ridgeFrequency, wz * ridgeFrequency, ridgeOctaves);
//                comp += (ridgeNoise - 0.5f) * ridgeStrength * 0.6f;
//            }

//            // fine-scale roughness
//            if (terrainRoughness > 0f)
//            {
//                float fine = FBM(wx * peakNoiseScale * 4f, wz * peakNoiseScale * 4f, Math.Max(1, ridgeOctaves - 1));
//                float noiseFactor = (fine - 0.5f) * 2f * terrainRoughness;
//                comp = Mathf.Clamp01(comp + noiseFactor * 0.25f);
//            }

//            float shapeNoise = FBM((wx + pc.shapeSeed) * peakNoiseScale, (wz + pc.shapeSeed) * peakNoiseScale, ridgeOctaves);
//            comp = Mathf.Clamp01(comp + (shapeNoise - 0.5f) * terrainRoughness * 0.18f);

//            // attenuation by elliptical normalized distance (smooth)
//            float nd = Mathf.Clamp01((d * avgAxis) / Mathf.Max(0.0001f, influenceRadius));
//            float attenuation = Mathf.Pow(1f - nd, distanceFalloff);

//            meters += pc.heightMeters * comp * attenuation;
//        }
//        return meters;
//    }

//    List<PeakCenter> CollectInfluencingPeaksForTerrain(Terrain t)
//    {
//        if (globalInfluence)
//        {
//            return new List<PeakCenter>(clusterPeaks);
//        }

//        var result = new List<PeakCenter>();
//        if (t == null || t.terrainData == null) return result;
//        Vector3 tp = t.transform.position;
//        Vector3 ts = t.terrainData.size;
//        float minX = tp.x, minZ = tp.z, maxX = tp.x + ts.x, maxZ = tp.z + ts.z;
//        foreach (var kv in peaksByTerrain)
//        {
//            var list = kv.Value;
//            for (int i = 0; i < list.Count; i++)
//            {
//                var pc = list[i];
//                if (pc.pos.x + pc.baseRadius < minX) continue;
//                if (pc.pos.x - pc.baseRadius > maxX) continue;
//                if (pc.pos.y + pc.baseRadius < minZ) continue;
//                if (pc.pos.y - pc.baseRadius > maxZ) continue;
//                result.Add(pc);
//            }
//        }
//        return result;
//    }

//    // Raise-only propagation: ensure peak centers reach desired heights and propagate with slope limit outward
//    void EnforcePeakHeightsRaiseMeters(float[,] arr, float[,] original, int res, Terrain t, List<PeakCenter> peaks, float verticalSize, float maxDeltaMeters, int maxIters = 200)
//    {
//        if (arr == null || peaks == null || peaks.Count == 0) return;
//        Vector3 tp = t.transform.position;
//        Vector3 ts = t.terrainData.size;

//        var peakCells = new List<(int cx, int cz, float desired)>();
//        for (int i = 0; i < peaks.Count; i++)
//        {
//            var pc = peaks[i];
//            if (pc.pos.x < tp.x || pc.pos.x > tp.x + ts.x || pc.pos.y < tp.z || pc.pos.y > tp.z + ts.z) continue;
//            int ix = Mathf.Clamp(Mathf.RoundToInt((pc.pos.x - tp.x) * (res - 1) / ts.x), 0, res - 1);
//            int iz = Mathf.Clamp(Mathf.RoundToInt((pc.pos.y - tp.z) * (res - 1) / ts.z), 0, res - 1);
//            float baseMeters = Mathf.Clamp01(original[iz, ix]) * verticalSize;
//            float desired = baseMeters + pc.heightMeters;
//            peakCells.Add((ix, iz, desired));
//        }

//        if (peakCells.Count == 0) return;

//        // ensure peaks are set at desired height
//        foreach (var p in peakCells)
//            if (arr[p.cz, p.cx] < p.desired) arr[p.cz, p.cx] = p.desired;

//        bool changed = true;
//        int iter = 0;
//        while (changed && iter < maxIters)
//        {
//            iter++; changed = false;
//            for (int z = 0; z < res; z++)
//            {
//                for (int x = 0; x < res; x++)
//                {
//                    float center = arr[z, x];
//                    // push raises outward: neighbors must be at least center - maxDeltaMeters
//                    if (x > 0)
//                    {
//                        float nVal = arr[z, x - 1];
//                        float minAllowed = center - maxDeltaMeters;
//                        if (nVal < minAllowed - 1e-6f) { arr[z, x - 1] = minAllowed; changed = true; }
//                    }
//                    if (x < res - 1)
//                    {
//                        float nVal = arr[z, x + 1];
//                        float minAllowed = center - maxDeltaMeters;
//                        if (nVal < minAllowed - 1e-6f) { arr[z, x + 1] = minAllowed; changed = true; }
//                    }
//                    if (z > 0)
//                    {
//                        float nVal = arr[z - 1, x];
//                        float minAllowed = center - maxDeltaMeters;
//                        if (nVal < minAllowed - 1e-6f) { arr[z - 1, x] = minAllowed; changed = true; }
//                    }
//                    if (z < res - 1)
//                    {
//                        float nVal = arr[z + 1, x];
//                        float minAllowed = center - maxDeltaMeters;
//                        if (nVal < minAllowed - 1e-6f) { arr[z + 1, x] = minAllowed; changed = true; }
//                    }
//                }
//            }
//        }
//    }

//    void EnforceMaxSlopeConstraintMeters(float[,] arr, int w, int h, float maxDeltaMeters, int maxIters = 100)
//    {
//        if (arr == null || w <= 0 || h <= 0 || maxDeltaMeters <= 0f) return;
//        bool changed = true; int it = 0;
//        while (changed && it < maxIters)
//        {
//            changed = false; it++;
//            for (int z = 0; z < h; z++)
//            {
//                for (int x = 0; x < w; x++)
//                {
//                    float center = arr[z, x];
//                    if (x > 0)
//                    {
//                        float neighbor = arr[z, x - 1];
//                        float limit = neighbor + maxDeltaMeters;
//                        if (center > limit + 1e-6f) { arr[z, x] = limit; changed = true; center = limit; }
//                    }
//                    if (x < w - 1)
//                    {
//                        float neighbor = arr[z, x + 1];
//                        float limit = neighbor + maxDeltaMeters;
//                        if (center > limit + 1e-6f) { arr[z, x] = limit; changed = true; center = limit; }
//                    }
//                    if (z > 0)
//                    {
//                        float neighbor = arr[z - 1, x];
//                        float limit = neighbor + maxDeltaMeters;
//                        if (center > limit + 1e-6f) { arr[z, x] = limit; changed = true; center = limit; }
//                    }
//                    if (z < h - 1)
//                    {
//                        float neighbor = arr[z + 1, x];
//                        float limit = neighbor + maxDeltaMeters;
//                        if (center > limit + 1e-6f) { arr[z, x] = limit; changed = true; center = limit; }
//                    }
//                    if (arr[z, x] < 0f) { arr[z, x] = 0f; changed = true; }
//                }
//            }
//        }
//    }

//    void SmoothCircular(float[,] arr, int w, int h, float maxDeltaMeters, int iterations)
//    {
//        if (arr == null || w <= 0 || h <= 0 || iterations <= 0) return;
//        var tmp = new float[h, w];
//        int radius = 1; // local circular kernel radius
//        for (int it = 0; it < iterations; it++)
//        {
//            for (int z = 0; z < h; z++)
//            {
//                for (int x = 0; x < w; x++)
//                {
//                    float sum = 0f; int count = 0;
//                    for (int dz = -radius; dz <= radius; dz++)
//                        for (int dx = -radius; dx <= radius; dx++)
//                        {
//                            int nx = x + dx; int nz = z + dz;
//                            if (nx < 0 || nx >= w || nz < 0 || nz >= h) continue;
//                            if (dx * dx + dz * dz > radius * radius) continue;
//                            sum += arr[nz, nx]; count++;
//                        }
//                    float neighborAvg = count > 0 ? sum / count : arr[z, x];
//                    float delta = neighborAvg - arr[z, x];
//                    float clamped = Mathf.Clamp(delta, -maxDeltaMeters, maxDeltaMeters);
//                    tmp[z, x] = arr[z, x] + clamped * 0.5f;
//                }
//            }
//            // copy back
//            for (int z = 0; z < h; z++)
//                for (int x = 0; x < w; x++)
//                    arr[z, x] = tmp[z, x];
//        }
//    }

//    void EnforceSeamEquality(Terrain t, float[,] metersArr)
//    {
//        var terrains = Terrain.activeTerrains;
//        if (terrains == null) return;

//        Vector3 tp = t.transform.position;
//        Vector3 ts = t.terrainData.size;
//        int res = t.terrainData.heightmapResolution;
//        float inv = 1f / (res - 1);

//        foreach (var n in terrains)
//        {
//            if (n == null || n == t || n.terrainData == null) continue;
//            Vector3 np = n.transform.position;
//            Vector3 ns = n.terrainData.size;

//            const float eps = 0.001f;
//            bool touchLeft = Mathf.Abs(tp.x - (np.x + ns.x)) < eps;
//            bool touchRight = Mathf.Abs((tp.x + ts.x) - np.x) < eps;
//            bool touchBottom = Mathf.Abs(tp.z - (np.z + ns.z)) < eps;
//            bool touchTop = Mathf.Abs((tp.z + ts.z) - np.z) < eps;

//            if (!touchLeft && !touchRight && !touchTop && !touchBottom) continue;

//            int nres = n.terrainData.heightmapResolution;
//            float[,] nHeights = n.terrainData.GetHeights(0, 0, nres, nres);
//            float nVert = Mathf.Max(1f, n.terrainData.size.y);

//            if (touchLeft || touchRight)
//            {
//                int tX = touchLeft ? 0 : res - 1;
//                for (int z = 0; z < res; z++)
//                {
//                    float wz = tp.z + z * inv * ts.z;
//                    float meterValue = metersArr[z, tX];
//                    float wx = tp.x + tX * inv * ts.x;
//                    int nx = Mathf.Clamp(Mathf.RoundToInt((wx - np.x) * (nres - 1) / ns.x), 0, nres - 1);
//                    int nz = Mathf.Clamp(Mathf.RoundToInt((wz - np.z) * (nres - 1) / ns.z), 0, nres - 1);
//                    float newVal = Mathf.Clamp01(meterValue / nVert);
//                    nHeights[nz, nx] = Mathf.Clamp01(Mathf.Lerp(nHeights[nz, nx], newVal, 0.92f));
//                }
//            }

//            if (touchTop || touchBottom)
//            {
//                int tZ = touchBottom ? 0 : res - 1;
//                for (int x = 0; x < res; x++)
//                {
//                    float wx = tp.x + x * inv * ts.x;
//                    float meterValue = metersArr[tZ, x];
//                    float wz = tp.z + tZ * inv * ts.z;
//                    int nx = Mathf.Clamp(Mathf.RoundToInt((wx - np.x) * (nres - 1) / ns.x), 0, nres - 1);
//                    int nz = Mathf.Clamp(Mathf.RoundToInt((wz - np.z) * (nres - 1) / ns.z), 0, nres - 1);
//                    float newVal = Mathf.Clamp01(meterValue / nVert);
//                    nHeights[nz, nx] = Mathf.Clamp01(Mathf.Lerp(nHeights[nz, nx], newVal, 0.92f));
//                }
//            }

//            try
//            {
//                n.terrainData.SetHeights(0, 0, nHeights);
//#if UNITY_EDITOR
//                EditorUtility.SetDirty(n.terrainData);
//#endif
//                n.Flush();
//            }
//            catch (Exception e)
//            {
//                Debug.LogWarning($"TerrainMasterMinimal: seam write failed on {n.name}: {e.Message}\n{e.StackTrace}");
//            }
//        }
//    }

//    static int HashInts(int a, int b, int c)
//    {
//        unchecked { int h = 17; h = h * 31 + a; h = h * 31 + b; h = h * 31 + c; return h; }
//    }
//}