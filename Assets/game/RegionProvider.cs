using System;
using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[AddComponentMenu("Environment/Region Provider")]
public class RegionProvider : MonoBehaviour
{
    public enum MountainRegion { Plains = 0, Alpine = 1, Desert = 2, Volcanic = 3 }

    [Serializable]
    public struct RegionModifiers { public float heightMultiplier; public float baseRadiusMultiplier; public float coreToBaseRatio; public float bumpFactor; public float sharpness; }

    [Header("Regional variation / placement")]
    public int seed = 12345;

    [Tooltip("Approximate spacing between region centers measured in chunks (use >=4 for >3x3 regions).")]
    [Min(1)] public int regionSpacingChunks = 8;
    [Tooltip("Random jitter of center inside its spacing cell (chunks). Limited so center stays inside the cell.")]
    [Range(0, 6)] public int regionJitterChunks = 2;

    [Tooltip("World chunk size in meters. Must match worldgen's chunkSize (default 200).")]
    public float chunkSize = 200f;

    [Header("Perlin fallback (unused when chunk assignment is present)")]
    [Range(0.00005f, 0.005f)] public float regionNoiseScale = 0.001f;
    public float regionThreshold1 = 0.33f;
    public float regionThreshold2 = 0.66f;

    [Header("Gizmo / color")]
    public bool randomizeRegionNamesAndColors = true;
    public Color plainsRegionColor = new Color(0.40f, 0.80f, 0.40f, 0.15f);
    public Color alpineRegionColor = new Color(0.60f, 0.80f, 1.00f, 0.15f);
    public Color desertRegionColor = new Color(0.95f, 0.85f, 0.40f, 0.15f);
    public Color volcanicRegionColor = new Color(0.90f, 0.40f, 0.30f, 0.15f);

    // runtime caches
    Dictionary<MountainRegion, string> regionDisplayNames = new Dictionary<MountainRegion, string>();
    Dictionary<MountainRegion, Color> regionRandomColors = new Dictionary<MountainRegion, Color>();
    bool regionDataInitialized = false;

    // Per-chunk region mapping (ensures each chunk maps to exactly one region)
    readonly Dictionary<Vector2Int, MountainRegion> chunkRegions = new Dictionary<Vector2Int, MountainRegion>();

    // Per-center caches (center is stored in chunk coordinates)
    readonly Dictionary<Vector2Int, MountainRegion> centerRegionTypes = new Dictionary<Vector2Int, MountainRegion>();
    readonly Dictionary<Vector2Int, Color> centerColors = new Dictionary<Vector2Int, Color>();

    // Initialize names/colors — deterministic from seed
    public void InitializeRegionData(int providedSeed)
    {
        seed = providedSeed;
        var rnd = new System.Random(seed);
        string[] prefixes = { "North", "High", "Stone", "Silent", "Wind", "Storm", "Sun", "Iron", "Crystal", "Shadow", "Elder", "Wild" };
        string[] suffixes = { "Vale", "Range", "Heights", "Plains", "Wastes", "Thicket", "Hollow", "Ridge", "Basin", "Fields", "Terrace", "Fells" };

        // generate deterministic names
        foreach (MountainRegion r in Enum.GetValues(typeof(MountainRegion)))
        {
            string name = randomizeRegionNamesAndColors ? $"{prefixes[rnd.Next(prefixes.Length)]} {suffixes[rnd.Next(suffixes.Length)]}" : r.ToString();
            regionDisplayNames[r] = name;
        }

        // distribute hues across the color wheel for enum-level colors (deterministic by seed)
        var vals = (MountainRegion[])Enum.GetValues(typeof(MountainRegion));
        int count = vals.Length;
        float sCol = 0.6f;
        float vCol = 0.9f;
        for (int i = 0; i < count; i++)
        {
            // spaced hue with small random offset so colors are distinct and cover wheel
            double hue = ((double)i / count + rnd.NextDouble() / count) % 1.0;
            Color baseCol = Color.HSVToRGB((float)hue, sCol, vCol);
            baseCol.a = 0.18f;
            regionRandomColors[vals[i]] = baseCol;
        }

        // keep regionDataInitialized
        regionDataInitialized = true;
    }

    // --- Center generation (grid-of-centers constrained to their spacing cell) ---
    // Center is in chunk coordinates and guaranteed to stay inside the [gx*spacing .. (gx+1)*spacing-1] cell.
    Vector2Int GetCenterForCell(int gx, int gy)
    {
        // base corner of cell (in chunk coordinates)
        int baseX = gx * regionSpacingChunks;
        int baseY = gy * regionSpacingChunks;

        // deterministic RNG per cell
        int h = HashInts(seed, gx, gy);
        var rnd = new System.Random(h);

        // preferred center is middle of cell
        int half = regionSpacingChunks / 2;

        // jitter limited so center stays inside cell bounds
        int maxJitter = Mathf.Min(regionJitterChunks, half);
        int jitterX = (maxJitter > 0) ? rnd.Next(-maxJitter, maxJitter + 1) : 0;
        int jitterY = (maxJitter > 0) ? rnd.Next(-maxJitter, maxJitter + 1) : 0;

        int cx = baseX + half + jitterX;
        int cy = baseY + half + jitterY;

        return new Vector2Int(cx, cy);
    }

    MountainRegion GetOrCreateRegionForCenter(Vector2Int center)
    {
        if (centerRegionTypes.TryGetValue(center, out var rt)) return rt;
        int h = HashInts(seed ^ 0x9E3779B9, center.x, center.y);
        var rnd = new System.Random(h);
        var vals = (MountainRegion[])Enum.GetValues(typeof(MountainRegion));
        var region = vals[rnd.Next(vals.Length)];
        centerRegionTypes[center] = region;

        // color per-center (deterministic across full wheel)
        int ch = HashInts(seed ^ 0x9E3779B9, center.x + 17, center.y + 31);
        var crnd = new System.Random(ch);
        float hue = (float)crnd.NextDouble();
        Color c = Color.HSVToRGB(hue, 0.6f, 0.9f);
        c.a = 0.18f;
        centerColors[center] = c;

        return region;
    }

    Color GetColorForCenter(Vector2Int center)
    {
        if (centerColors.TryGetValue(center, out var c)) return c;
        // ensure a region type exists (will populate color)
        GetOrCreateRegionForCenter(center);
        return centerColors[center];
    }

    // --- Public API expected by worldgenaratorescript ---

    // Convert world position (wx,wz) -> chunk -> cell -> region. Deterministic and non-overlapping.
    public MountainRegion GetRegionForPosition(Vector2 pos)
    {
        // Convert world meters to chunk coordinates using chunkSize
        int cx = Mathf.FloorToInt(pos.x / Mathf.Max(1f, chunkSize));
        int cz = Mathf.FloorToInt(pos.y / Mathf.Max(1f, chunkSize)); // pos.y is world Z when worldgen passes (wx,wz)
        var chunk = new Vector2Int(cx, cz);

        if (chunkRegions.TryGetValue(chunk, out var existing)) return existing;

        EnsureChunkAssigned(chunk, chunkSize);
        return chunkRegions[chunk];
    }

    // New: return the color assigned to the region cell at a world position (wx,wz).
    // Use this for per-component coloring (unique color per cell/cluster).
    public Color GetColorForRegionAtPosition(Vector2 worldPos)
    {
        int cx = Mathf.FloorToInt(worldPos.x / Mathf.Max(1f, chunkSize));
        int cz = Mathf.FloorToInt(worldPos.y / Mathf.Max(1f, chunkSize));
        var chunk = new Vector2Int(cx, cz);

        int gx = Mathf.FloorToInt((float)chunk.x / regionSpacingChunks);
        int gy = Mathf.FloorToInt((float)chunk.y / regionSpacingChunks);
        var center = GetCenterForCell(gx, gy);
        return GetColorForCenter(center);
    }

    public RegionModifiers GetModifiersForRegion(MountainRegion region, float peakCoreToBaseRatio, float bumpFactor, float peakSharpness)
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

    public Color GetColorForRegion(MountainRegion region)
    {
        if (!regionDataInitialized) InitializeRegionData(seed);
        if (regionRandomColors.TryGetValue(region, out var c)) return c;
        return plainsRegionColor;
    }

    public string GetNameForRegion(MountainRegion region)
    {
        if (!regionDataInitialized) InitializeRegionData(seed);
        if (regionDisplayNames.TryGetValue(region, out var n)) return n;
        return region.ToString();
    }

    // Per-chunk region management (ensures each chunk maps to exactly one region)
    public bool TryGetChunkRegion(Vector2Int chunk, out MountainRegion region) => chunkRegions.TryGetValue(chunk, out region);

    // Assignment: map chunk -> its cell (gx,gy) and use that cell's center region. No cross-cell nearest checks.
    public void EnsureChunkAssigned(Vector2Int chunk, float /*world*/ chunkSizeMeters)
    {
        if (chunkRegions.ContainsKey(chunk)) return;

        // Determine which spacing cell the chunk belongs to
        int gx = Mathf.FloorToInt((float)chunk.x / regionSpacingChunks);
        int gy = Mathf.FloorToInt((float)chunk.y / regionSpacingChunks);

        // Use center for that cell (guaranteed inside cell) and assign the chunk to the center's region
        var center = GetCenterForCell(gx, gy);
        var region = GetOrCreateRegionForCenter(center);
        chunkRegions[chunk] = region;
    }

    public void RemoveChunkRegion(Vector2Int chunk) => chunkRegions.Remove(chunk);

    public void ClearChunkRegions()
    {
        chunkRegions.Clear();
        centerRegionTypes.Clear();
        centerColors.Clear();
    }

    // Helpers: small stable hash helpers
    static int HashInts(int a, int b, int c)
    {
        unchecked { int h = 17; h = h * 31 + a; h = h * 31 + b; h = h * 31 + c; return h; }
    }

    // Hash that accepts long + ints (used internally)
    private int HashInts(long v1, int v2, int v3)
    {
        unchecked
        {
            int low = (int)(v1 & 0xffffffff);
            int high = (int)((v1 >> 32) & 0xffffffff);
            int h = 17;
            h = h * 31 + low;
            h = h * 31 + high;
            h = h * 31 + v2;
            h = h * 31 + v3;
            return h;
        }
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        regionNoiseScale = Mathf.Clamp(regionNoiseScale, 0.00005f, 0.005f);
        regionSpacingChunks = Mathf.Max(1, regionSpacingChunks);
        regionJitterChunks = Mathf.Max(0, Mathf.Min(regionJitterChunks, regionSpacingChunks / 2));
    }
#endif
}