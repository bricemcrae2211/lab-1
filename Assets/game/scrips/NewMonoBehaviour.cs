//using UnityEngine;
//using System.Collections.Generic;

//namespace Assets.game.scrips
//{
//    // Multiple global peaks generator — creates natural mountain clusters.
//    // - Keeps original ridge/jitter/peak shaping math untouched.
//    // - Places multiple peak centers >= clusterSeparation apart.
//    // - Each peak provides radial falloff: tallest at center, smoothly down to bandMin at edge.
//    // - Gizmos draw peak centers (or all local peaks when drawAllPeaks=true).
//    [ExecuteAlways]
//    public class hightgen : MonoBehaviour
//    {
//        [Header("Base noise (world-space, seamless)")]
//        public int seed = 12345;
//        public float frequency = 0.003f;
//        [Range(1, 8)] public int octaves = 4;
//        public float lacunarity = 2f;
//        [Range(0.1f, 1f)] public float persistence = 0.5f;
//        [Header("Simplified mountain shaping")]
//        [Tooltip("Higher = steeper/sharper peaks")]
//        public float mountainSteepness = 2.4f;
//        [Tooltip("World-space scale for mountain clustering (mask used to seed centers)")]
//        public float mountainMaskScale = 0.0005f;
//        [Range(0f, 1f)] public float mountainThreshold = 0.55f;
//        [Range(0.001f, 0.5f)] public float mountainBlend = 0.14f;

//        [Header("Typical peak center (meters) - not used to limit band")]
//        public float typicalCenterMeters = 1000f;

//        // Gizmo options for peak inspection
//        public bool drawGizmos = true;
//        [Range(4, 64)] public int gizmoGrid = 16; // coarser -> less work, finer -> more peaks shown
//        [Tooltip("When true draws a gizmo for every detected local peak (more expensive)")]
//        public bool drawAllPeaks = true;

//        [Header("Cluster spacing / spread tuning")]
//        [Tooltip("Enforce cluster centers at least this far apart (meters)")]
//        public float clusterSeparation = 500f;
//        [Tooltip("Cluster radius (meters) around a center where 'inside cluster' spacing applies")]
//        public float clusterRadiusMeters = 250f;
//        [Tooltip("Min spacing (meters) between peaks inside clusters")]
//        public float minPeakSpacingInside = 20f;
//        [Tooltip("Max spacing (meters) between peaks inside clusters")]
//        public float maxPeakSpacingInside = 50f;
//        [Tooltip("Min spacing (meters) between peaks outside clusters")]
//        public float minPeakSpacingOutside = 100f;
//        [Tooltip("Max spacing (meters) between peaks outside clusters")]
//        public float maxPeakSpacingOutside = 150f;
//        [Tooltip("Randomize spacing each run (true) or use deterministic values from seed (false)")]
//        public bool randomizePerRun = true;

//        [Header("Global spacing enforcement (non-destructive)")]
//        [Tooltip("When non-zero the spacing decision will require kept peaks to be at least this far apart (meters).")]
//        public float globalMinPeakSpacing = 500f;

//        [Tooltip("How strongly removed peaks are suppressed (0=keep,1=remove to bandMin)")]
//        [Range(0f, 1f)] public float suppressStrength = 0.85f;
//        [Tooltip("Radius (in heightmap samples) to apply suppression smoothing")]
//        public int suppressRadiusSamples = 4;

//        // Global band (meters) used everywhere
//        private const float bandMin = 100f;
//        private const float bandMax = 500f;

//        // --- MULTI-PEAK STATE (global across spawned tiles) ---
//        private struct PeakCenter
//        {
//            public Vector2 pos;          // world XZ
//            public float heightMeters;   // center peak meters (bandMin..bandMax)
//            public float radiusMeters;   // influence radius in world meters
//        }

//        private static bool globalPeaksInitialized = false;
//        private static List<PeakCenter> globalPeaks = new List<PeakCenter>();

//        void OnEnable()
//        {
//            TerrainSpawnWatcher.TerrainSpawned += OnTerrainSpawned;
//        }

//        void OnDisable()
//        {
//            TerrainSpawnWatcher.TerrainSpawned -= OnTerrainSpawned;
//        }

//        // Replace full generation with mountain-only generator using many peak centers.
//        private void OnTerrainSpawned(Terrain terrain)
//        {
//            if (terrain == null || terrain.terrainData == null) return;

//            // initialize global peaks once (first spawned terrain)
//            if (!globalPeaksInitialized)
//                InitializeGlobalPeaks(terrain);

//            var td = terrain.terrainData;
//            int res = td.heightmapResolution;
//            var heights = new float[res, res];

//            Vector3 pos = terrain.transform.position;
//            Vector3 size = td.size;

//            // Ensure terrain vertical capacity equals bandMax so normalized heights match world meters
//            Vector3 newSize = td.size;
//            if (Mathf.Abs(newSize.y - bandMax) > 1e-4f)
//            {
//                newSize.y = bandMax;
//                td.size = newSize;
//                size = newSize;
//            }

//            // fill with flat lowland (bandMin)
//            float flatNorm = Mathf.Clamp01(bandMin / bandMax);
//            for (int z = 0; z < res; z++)
//                for (int x = 0; x < res; x++)
//                    heights[z, x] = flatNorm;

//            // For each sample, compute contribution from all peak centers (take max so peaks dominate)
//            for (int z = 0; z < res; z++)
//            {
//                float vz = z / (float)(res - 1);
//                float wz = pos.z + vz * size.z;
//                for (int x = 0; x < res; x++)
//                {
//                    float vx = x / (float)(res - 1);
//                    float wx = pos.x + vx * size.x;

//                    float sampleMeters = bandMin;

//                    for (int i = 0; i < globalPeaks.Count; i++)
//                    {
//                        var pc = globalPeaks[i];
//                        // world-space distance from this sample to peak center
//                        float dx = wx - pc.pos.x;
//                        float dz = wz - pc.pos.y;
//                        float dist = Mathf.Sqrt(dx * dx + dz * dz);

//                        if (dist <= pc.radiusMeters)
//                        {
//                            // normalized radial t: 1 at center -> 0 at radius
//                            float t = 1f - Mathf.Clamp01(dist / pc.radiusMeters);
//                            // sharpen by mountainSteepness to produce steeper cones
//                            float fall = Mathf.Pow(t, Mathf.Max(1f, mountainSteepness));
//                            // peak contribution interpolated between bandMin and center height
//                            float contribMeters = Mathf.Lerp(bandMin, pc.heightMeters, fall);

//                            // choose the dominating (highest) contribution so peaks don't sum unnaturally
//                            if (contribMeters > sampleMeters) sampleMeters = contribMeters;
//                        }
//                    }

//                    // small jitter (keeps original shaping untouched beyond peaks)
//                    float peakJ = (Mathf.PerlinNoise((wx + seed * 0.157f) * 0.01f, (wz + seed * 0.353f) * 0.01f) - 0.5f) * 2f;
//                    sampleMeters += peakJ * 2f;

//                    sampleMeters = Mathf.Clamp(sampleMeters, bandMin, bandMax);
//                    heights[z, x] = Mathf.Clamp01(sampleMeters / bandMax);
//                }
//            }

//            td.SetHeights(0, 0, heights);
//            terrain.Flush();

//            Debug.Log($"[hightgen] Applied {globalPeaks.Count} peaks (minSep={clusterSeparation}m) to terrain '{terrain.name}'.");
//        }

//        // Initialize a set of global peak centers (non-destructive placement).
//        // Picks candidate cells across the first spawned terrain using low-frequency mask and enforces clusterSeparation.
//        private void InitializeGlobalPeaks(Terrain firstTerrain)
//        {
//            globalPeaks.Clear();

//            // RNG: deterministic if randomizePerRun==false
//            int rngSeed = seed;
//            if (!randomizePerRun) rngSeed ^= Mathf.RoundToInt(firstTerrain.transform.position.x) ^ Mathf.RoundToInt(firstTerrain.transform.position.z);
//            System.Random rng = randomizePerRun ? new System.Random(System.Environment.TickCount) : new System.Random(rngSeed);

//            Vector3 pos = firstTerrain.transform.position;
//            Vector3 size = firstTerrain.terrainData.size;

//            // sample grid spacing (coarse) to find candidate centers across first terrain
//            float sampleStep = Mathf.Max(50f, clusterSeparation * 0.5f);
//            var candidates = new List<Vector2>();

//            for (float cz = pos.z; cz <= pos.z + size.z; cz += sampleStep)
//            {
//                for (float cx = pos.x; cx <= pos.x + size.x; cx += sampleStep)
//                {
//                    float m = FBM((cx + seed * 0.1234f) * mountainMaskScale, (cz + seed * 0.5678f) * mountainMaskScale, 2, lacunarity, persistence);
//                    float mSoft = Smoothstep01(mountainThreshold - mountainBlend, mountainThreshold + mountainBlend, m);
//                    // prefer spots with stronger mask, but add some randomness
//                    if (mSoft < 0.4f) continue;
//                    // jitter candidate slightly to avoid strict grid alignment
//                    float jitterX = ((float)rng.NextDouble() - 0.5f) * sampleStep * 0.5f;
//                    float jitterZ = ((float)rng.NextDouble() - 0.5f) * sampleStep * 0.5f;
//                    candidates.Add(new Vector2(cx + jitterX, cz + jitterZ));
//                }
//            }

//            // Shuffle candidates (deterministic-ish)
//            for (int i = 0; i < candidates.Count; i++)
//            {
//                int j = rng.Next(i, candidates.Count);
//                var tmp = candidates[i];
//                candidates[i] = candidates[j];
//                candidates[j] = tmp;
//            }

//            // Select centers enforcing clusterSeparation minimum
//            foreach (var c in candidates)
//            {
//                bool ok = true;
//                foreach (var existing in globalPeaks)
//                {
//                    if ((existing.pos - c).sqrMagnitude < (clusterSeparation * clusterSeparation * 0.99f)) { ok = false; break; }
//                }
//                if (!ok) continue;

//                // compute center height using existing ComputeLocalPeak so shaping math remains unchanged
//                float centerH = ComputeLocalPeak(c.x, c.y);

//                // radius proportional to center height (taller peaks -> larger footprint)
//                float r = Mathf.Lerp(80f, 800f, (centerH - bandMin) / (bandMax - bandMin));
//                r = Mathf.Clamp(r, 40f, 800f);

//                globalPeaks.Add(new PeakCenter { pos = c, heightMeters = centerH, radiusMeters = r });

//                // Optional: stop once we have a reasonable number for a tile area
//                if (globalPeaks.Count >= Mathf.Max(3, Mathf.RoundToInt((size.x * size.z) / (clusterSeparation * clusterSeparation)))) break;
//            }

//            // fallback guarantee: ensure at least one peak
//            if (globalPeaks.Count == 0)
//            {
//                Vector3 fpos = firstTerrain.transform.position;
//                Vector3 fsize = firstTerrain.terrainData.size;
//                float wx = fpos.x + (float)rng.NextDouble() * fsize.x;
//                float wz = fpos.z + (float)rng.NextDouble() * fsize.z;
//                float h = ComputeLocalPeak(wx, wz);
//                float r = Mathf.Lerp(80f, 600f, (h - bandMin) / (bandMax - bandMin));
//                globalPeaks.Add(new PeakCenter { pos = new Vector2(wx, wz), heightMeters = h, radiusMeters = r });
//            }

//            globalPeaksInitialized = true;
//            Debug.Log($"[hightgen] Initialized {globalPeaks.Count} global peak centers (seed={seed}, randomizePerRun={randomizePerRun}).");
//        }

//        // Public API: return a simple biome name for a world-space position.
//        public string GetBiomeAt(Vector3 worldPos)
//        {
//            float sx = seed * 0.1234f;
//            float sz = seed * 0.5678f;

//            float ridge = RidgedfBM((worldPos.x + sx) * frequency, (worldPos.z + sz) * frequency, octaves, lacunarity, persistence);
//            float mountDetail = Mathf.Pow(Mathf.Clamp01(ridge), Mathf.Max(1f, mountainSteepness)); // 0..1

//            if (mountDetail >= mountainThreshold + mountainBlend) return "Mountain";
//            if (mountDetail <= mountainThreshold - mountainBlend) return "Plain";
//            return "Hills";
//        }

//        // Draw gizmos: show either all detected local peaks (original) or the chosen global peak centers (spread)
//        void OnDrawGizmos()
//        {
//            if (!drawGizmos) return;
//            var active = Terrain.activeTerrains;
//            if (active == null) return;

//            for (int ti = 0; ti < active.Length; ti++)
//            {
//                var t = active[ti];
//                if (t == null || t.terrainData == null) continue;

//                Vector3 pos = t.transform.position;
//                Vector3 size = t.terrainData.size;
//                int res = t.terrainData.heightmapResolution;
//                int step = drawAllPeaks ? 1 : Mathf.Max(1, res / gizmoGrid);

//                if (drawAllPeaks)
//                {
//                    Gizmos.color = Color.red;
//                    float[,] h = t.terrainData.GetHeights(0, 0, res, res);
//                    for (int gz = 0; gz < res; gz += step)
//                    {
//                        for (int gx = 0; gx < res; gx += step)
//                        {
//                            float center = h[gz, gx];
//                            if (center <= (bandMin / bandMax) + 1e-6f) continue;
//                            bool isPeak = true;
//                            for (int dz = -1; dz <= 1 && isPeak; dz++)
//                                for (int dx = -1; dx <= 1; dx++)
//                                {
//                                    if (dz == 0 && dx == 0) continue;
//                                    int nx = gx + dx * step;
//                                    int nz = gz + dz * step;
//                                    if (nx < 0 || nx >= res || nz < 0 || nz >= res) continue;
//                                    if (h[nz, nx] > center + 1e-6f) { isPeak = false; break; }
//                                }
//                            if (isPeak)
//                            {
//                                float vx = gx / (float)(res - 1);
//                                float vz = gz / (float)(res - 1);
//                                float wx = pos.x + vx * size.x;
//                                float wz = pos.z + vz * size.z;
//                                float worldY = pos.y + center * bandMax;
//                                Vector3 worldPos = new Vector3(wx, worldY + 2f, wz);
//                                float radius = Mathf.Clamp((center * bandMax - bandMin) / (bandMax - bandMin) * 2f, 0.5f, 6f);
//                                Gizmos.DrawSphere(worldPos, radius);
//                            }
//                        }
//                    }
//                }
//                else
//                {
//                    // draw global chosen peak centers (up to 5 per terrain for clarity)
//                    Gizmos.color = Color.yellow;
//                    int drawn = 0;
//                    for (int i = 0; i < globalPeaks.Count && drawn < 5; i++)
//                    {
//                        var pc = globalPeaks[i];
//                        // only draw centers relevant to this terrain (within a few radii)
//                        float dx = pc.pos.x - pos.x;
//                        float dz = pc.pos.y - pos.z;
//                        if (dx < -pc.radiusMeters || dx > size.x + pc.radiusMeters || dz < -pc.radiusMeters || dz > size.z + pc.radiusMeters) continue;
//                        Vector3 worldPos = new Vector3(pc.pos.x, pos.y + pc.heightMeters + 2f, pc.pos.y);
//                        float radius = Mathf.Clamp(pc.radiusMeters * 0.05f, 1.5f, 20f);
//                        Gizmos.DrawSphere(worldPos, radius);
//                        drawn++;
//                    }
//                }
//            }
//        }

//        // Helper: compute the same localPeak value used during generation for a given world XZ
//        private float ComputeLocalPeak(float wx, float wz)
//        {
//            float sx = seed * 0.1234f;
//            float sz = seed * 0.5678f;
//            float jx = seed * 0.157f;
//            float jz = seed * 0.353f;

//            float ridge = RidgedfBM((wx + sx) * frequency, (wz + sz) * frequency, octaves, lacunarity, persistence);
//            float mountDetail = Mathf.Pow(Mathf.Clamp01(ridge), Mathf.Max(1f, mountainSteepness));
//            float localPeak = Mathf.Lerp(bandMin, bandMax, mountDetail);
//            float peakJ = (Mathf.PerlinNoise((wx + jx) * 0.01f, (wz + jz) * 0.01f) - 0.5f) * 2f;
//            localPeak += peakJ * 6f;
//            return Mathf.Clamp(localPeak, bandMin, bandMax);
//        }

//        // FBM 0..1
//        float FBM(float x, float z, int oct, float lac, float gain)
//        {
//            float sum = 0f, amp = 1f, freq = 1f, norm = 0f;
//            for (int i = 0; i < oct; i++)
//            {
//                float p = Mathf.PerlinNoise(x * freq, z * freq);
//                sum += p * amp;
//                norm += amp;
//                amp *= gain;
//                freq *= lac;
//            }
//            return norm > 0f ? sum / norm : 0f;
//        }

//        // Ridged FBM 0..1 (peaky)
//        float RidgedfBM(float x, float z, int oct, float lac, float gain)
//        {
//            float sum = 0f, amp = 1f, freq = 1f, norm = 0f;
//            for (int i = 0; i < oct; i++)
//            {
//                float p = Mathf.PerlinNoise(x * freq, z * freq);
//                float ridge = 1f - Mathf.Abs(2f * p - 1f);
//                ridge *= ridge; // sharpen
//                sum += ridge * amp;
//                norm += amp;
//                amp *= gain;
//                freq *= lac;
//            }
//            return norm > 0f ? sum / norm : 0f;
//        }

//        static float Smoothstep01(float edge0, float edge1, float x)
//        {
//            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-6f, (edge1 - edge0)));
//            return t * t * (3f - 2f * t);
//        }

//        static float Band01(float x, float center, float halfWidth)
//        {
//            float d = Mathf.Abs(x - center);
//            float t = Mathf.Clamp01(1f - d / Mathf.Max(1e-6f, halfWidth));
//            return t;
//        }
//    }
//}