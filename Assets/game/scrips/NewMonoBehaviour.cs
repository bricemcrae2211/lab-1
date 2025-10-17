using UnityEngine;

namespace Assets.game.scrips
{
    // Generates a heightmap for each newly spawned Terrain once with gradual biome transitions.
    public class hightgen : MonoBehaviour
    {
        [Header("Base noise (world-space, seamless)")]
        public int seed = 12345;
        public float frequency = 0.003f;
        [Range(1, 8)] public int octaves = 4;
        public float lacunarity = 2f;
        [Range(0.1f, 1f)] public float persistence = 0.5f;

        [Header("Baseline (normalized 0..1)")]
        [Range(0f, 1f)] public float baseHeight = 0.25f;

        [Header("Plains/Hills")]
        [Range(0f, 1f)] public float plainsAmp = 0.12f;
        [Range(0f, 1f)] public float hillsAmp = 0.35f;
        [Tooltip("World meters^-1. Lower = larger continuous regions.")]
        public float plainsHillsMaskScale = 0.0015f;

        [Header("Mountains (shape)")]
        [Tooltip("Extra baseline lift for mountains (meters).")]
        public float mountainLiftMeters = 120f;
        [Tooltip("Amplitude multiplier for mountain vs hills amplitude.")]
        public float mountainAmpMultiplier = 2.0f;
        [Tooltip("Sharpen mountain shapes (1 = none, 2..4 = steeper).")]
        public float mountainSteepness = 2.4f;

        [Header("Mountain clustering (world-space)")]
        [Tooltip("World meters^-1. Lower = larger clusters.")]
        public float mountainMaskScale = 0.0005f;
        [Range(0f, 1f)] public float mountainThreshold = 0.55f;
        [Range(0.001f, 0.5f)] public float mountainBlend = 0.14f;

        [Header("Mountain elevation band (meters)")]
        [Tooltip("Minimum elevation for mountains (m).")]
        public float mountainMinMeters = 500f;
        [Tooltip("Maximum elevation for mountains (m).")]
        public float mountainMaxMeters = 2000f;
        [Tooltip("Very low frequency variation across world (world meters^-1).")]
        public float mountainBandVarScale = 0.0003f;
        [Tooltip("Meters +/- added to min/max across clusters.")]
        public float mountainBandVarMeters = 200f;
        [Tooltip("Local peak cap multiplier variation (world meters^-1).")]
        public float peakCapVarScale = 0.0012f;
        [Tooltip("Peak cap multiplier range.")]
        public Vector2 peakCapMulRange = new Vector2(0.85f, 1.15f);
        [Tooltip("Add small peak jitter (m) to avoid uniform summits.")]
        public float peakJitterMeters = 10f;
        [Tooltip("High-frequency for peak jitter (world meters^-1).")]
        public float peakJitterScale = 0.01f;

        [Header("Mountain distribution (most near ~1000m)")]
        [Tooltip("Typical center for most mountains (m).")]
        public float typicalCenterMeters = 1000f;
        [Tooltip("Half width of typical band (m). Most mountains stay within this band.")]
        public float typicalHalfWidthMeters = 200f;
        [Tooltip("World meters^-1 scale of rare peak zones where extremes (<=500 or >=2000) are allowed.")]
        public float peakZoneScale = 0.0007f;
        [Range(0f, 1f)] public float peakZoneThreshold = 0.65f;
        [Range(0.001f, 0.5f)] public float peakZoneBlend = 0.08f;

        [Header("Valleys")]
        [Tooltip("Maximum valley depth carved (meters).")]
        public float valleyDepthMeters = 80f;
        [Tooltip("Edge valley sharpness around the mountain edge (1..3).")]
        [Range(1f, 3f)] public float valleyBandPower = 1.6f;

        [Header("Valley corridors (world-spanning)")]
        [Tooltip("Low frequency corridors that cut across entire ranges (world meters^-1).")]
        public float valleyCorridorScale = 0.0008f;
        [Tooltip("Corridor half-width in noise space (0..0.2). Narrower = thinner channels.")]
        [Range(0.001f, 0.2f)] public float valleyCorridorWidth = 0.06f;
        [Range(0f, 1f)] public float valleyCorridorStrength = 0.8f;
        [Tooltip("Sharpen the corridor band (1..3).")]
        [Range(1f, 3f)] public float valleyCorridorSharpness = 2f;
        [Tooltip("How much corridors still cut across plains (0 = mountains only, 1 = equal).")]
        [Range(0f, 1f)] public float plainsCorridorFactor = 0.35f;

        void OnEnable()
        {
            TerrainSpawnWatcher.TerrainSpawned += OnTerrainSpawned;
        }

        void OnDisable()
        {
            TerrainSpawnWatcher.TerrainSpawned -= OnTerrainSpawned;
        }

        private void OnTerrainSpawned(Terrain terrain)
        {
            if (terrain == null || terrain.terrainData == null) return;

            var td = terrain.terrainData;
            int res = td.heightmapResolution;
            var heights = new float[res, res];

            Vector3 pos = terrain.transform.position;
            Vector3 size = td.size;

            // Work in meters; normalize at the end to avoid saturation/flat tops
            float topCapMeters = Mathf.Max(1f, size.y - 10f);
            float valleyDepth01 = Mathf.Clamp01(valleyDepthMeters / Mathf.Max(1f, size.y));

            // Seed offsets (decorrelated)
            float sx = seed * 0.1234f;  // detail fbm
            float sz = seed * 0.5678f;
            float msx = seed * 0.337f;   // mountain mask
            float msz = seed * 0.773f;
            float hsx = seed * 0.191f;   // plains/hills mask
            float hsz = seed * 0.419f;
            float vnx = seed * 0.445f;   // corridors
            float vnz = seed * 0.889f;
            float bvsx = seed * 0.051f;  // mountain band var
            float bvsz = seed * 0.083f;
            float pcx = seed * 0.261f;   // peak cap var
            float pcz = seed * 0.739f;
            float jx = seed * 0.157f;   // peak jitter
            float jz = seed * 0.353f;
            float ezx = seed * 0.667f;   // extreme zones
            float ezz = seed * 0.311f;

            for (int z = 0; z < res; z++)
            {
                float vz = z / (float)(res - 1);
                float wz = pos.z + vz * size.z;

                for (int x = 0; x < res; x++)
                {
                    float vx = x / (float)(res - 1);
                    float wx = pos.x + vx * size.x;

                    // Plains/Hills mask (0 = plains, 1 = hills)
                    float phMask = Mathf.PerlinNoise(
                        (wx + hsx) * plainsHillsMaskScale,
                        (wz + hsz) * plainsHillsMaskScale
                    );
                    phMask = Smoothstep01(0.2f, 0.8f, phMask);
                    float ampPH = Mathf.Lerp(plainsAmp, hillsAmp, phMask);

                    // Mountain clusters mask (0..1)
                    float mRaw = Mathf.PerlinNoise(
                        (wx + msx) * mountainMaskScale,
                        (wz + msz) * mountainMaskScale
                    );
                    float mMask = Smoothstep01(mountainThreshold - mountainBlend, mountainThreshold + mountainBlend, mRaw);

                    // Plains base (meters)
                    float baseDetail = FBM((wx + sx) * frequency, (wz + sz) * frequency, octaves, lacunarity, persistence);
                    float hPlains01 = baseHeight + ampPH * baseDetail;
                    float hPlains_m = Mathf.Clamp01(hPlains01) * size.y;

                    // Mountain detail (ridged shape, fewer flat tops)
                    float ridge = RidgedfBM((wx + sx) * frequency, (wz + sz) * frequency, octaves, lacunarity, persistence);
                    float mountDetail = Mathf.Pow(Mathf.Clamp01(ridge), Mathf.Max(1f, mountainSteepness)); // 0..1

                    // World-space variation of min/max band (prevents uniform cluster tops)
                    float bandVar = (Mathf.PerlinNoise((wx + bvsx) * mountainBandVarScale, (wz + bvsz) * mountainBandVarScale) - 0.5f) * 2f;
                    float minM = Mathf.Clamp(mountainMinMeters + bandVar * (mountainBandVarMeters * 0.5f), 0f, topCapMeters - 1f);
                    float maxM = Mathf.Clamp(mountainMaxMeters + bandVar * mountainBandVarMeters, minM + 1f, topCapMeters);

                    // Local peak cap multiplier (varies per area → different highest peaks)
                    float peakCapMask = Mathf.PerlinNoise((wx + pcx) * peakCapVarScale, (wz + pcz) * peakCapVarScale);
                    float capMul = Mathf.Lerp(peakCapMulRange.x, peakCapMulRange.y, peakCapMask);
                    float maxMLocal = Mathf.Clamp(maxM * capMul, minM + 1f, topCapMeters);

                    // Base mountain height (meters)
                    float hBase_m = Mathf.Lerp(minM, maxMLocal, mountDetail);

                    // Small high-frequency peak jitter
                    float peakJ = (Mathf.PerlinNoise((wx + jx) * peakJitterScale, (wz + jz) * peakJitterScale) - 0.5f) * 2f;
                    hBase_m += peakJ * peakJitterMeters;

                    // Most mountains near typicalCenter ± typicalHalfWidth; extremes only in rare zones
                    float typicalMin = Mathf.Clamp(typicalCenterMeters - typicalHalfWidthMeters, minM, maxMLocal);
                    float typicalMax = Mathf.Clamp(typicalCenterMeters + typicalHalfWidthMeters, minM, maxMLocal);
                    float hTypical_m = Mathf.Clamp(hBase_m, typicalMin, typicalMax);

                    // Rare "peak zones" allow full extremes (near 500 or up to 2000)
                    float extRaw = Mathf.PerlinNoise((wx + ezx) * peakZoneScale, (wz + ezz) * peakZoneScale);
                    float extremesWeight = Smoothstep01(peakZoneThreshold - peakZoneBlend, peakZoneThreshold + peakZoneBlend, extRaw);
                    extremesWeight *= mMask; // only within mountain areas

                    // Blend typical vs extremes
                    float hMountains_m = Mathf.Lerp(hTypical_m, hBase_m, extremesWeight);
                    hMountains_m = Mathf.Clamp(hMountains_m, minM, maxMLocal);

                    // Blend plains/hills with mountains by cluster mask (meters)
                    float hBlend_m = Mathf.Lerp(hPlains_m, hMountains_m, mMask);

                    // Valleys: edges + world corridors
                    float edgeBand = mMask * (1f - mMask);
                    edgeBand = Mathf.Pow(Mathf.Clamp01(edgeBand * 4f), valleyBandPower);

                    float corrNoise = Mathf.PerlinNoise((wx + vnx) * valleyCorridorScale, (wz + vnz) * valleyCorridorScale);
                    float corrBand = Band01(corrNoise, 0.5f, valleyCorridorWidth);
                    corrBand = Mathf.Pow(corrBand, valleyCorridorSharpness);
                    float corrWeight = Mathf.Lerp(plainsCorridorFactor, 1f, mMask);
                    float corridor = Mathf.Clamp01(corrBand * valleyCorridorStrength * Mathf.Max(corrWeight, 1f - mMask));

                    float valleyMask = Mathf.Max(edgeBand, corridor);

                    // Carve in meters and normalize
                    float carveMeters = valleyDepthMeters * Mathf.Pow(valleyMask, 1.25f);
                    float hFinal_m = Mathf.Clamp(hBlend_m - carveMeters, 0f, topCapMeters);
                    float hFinal01 = Mathf.Clamp01(hFinal_m / topCapMeters);

                    heights[z, x] = hFinal01;
                }
            }

            td.SetHeights(0, 0, heights);
            terrain.Flush();
        }

        // Helpers --------------------------------------------------------------
        static float Smoothstep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-6f, (edge1 - edge0)));
            return t * t * (3f - 2f * t);
        }

        // Returns a band peaked at 'center' with half-width 'halfWidth' (0..1)
        static float Band01(float x, float center, float halfWidth)
        {
            float d = Mathf.Abs(x - center);
            float t = Mathf.Clamp01(1f - d / Mathf.Max(1e-6f, halfWidth));
            return t;
        }

        // FBM 0..1
        float FBM(float x, float z, int oct, float lac, float gain)
        {
            float sum = 0f, amp = 1f, freq = 1f, norm = 0f;
            for (int i = 0; i < oct; i++)
            {
                float p = Mathf.PerlinNoise(x * freq, z * freq);
                sum += p * amp;
                norm += amp;
                amp *= gain;
                freq *= lac;
            }
            return norm > 0f ? sum / norm : 0f;
        }

        // Ridged FBM 0..1 (peaky)
        float RidgedfBM(float x, float z, int oct, float lac, float gain)
        {
            float sum = 0f, amp = 1f, freq = 1f, norm = 0f;
            for (int i = 0; i < oct; i++)
            {
                float p = Mathf.PerlinNoise(x * freq, z * freq);
                float ridge = 1f - Mathf.Abs(2f * p - 1f);
                ridge *= ridge; // sharpen
                sum += ridge * amp;
                norm += amp;
                amp *= gain;
                freq *= lac;
            }
            return norm > 0f ? sum / norm : 0f;
        }
    }
}