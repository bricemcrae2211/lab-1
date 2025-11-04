using System.Collections;
using UnityEngine;

public class clampatstart : MonoBehaviour
{
    [Header("Start placement")]
    public float startHoverHeight = 5f;     // Spawn 5 above surface
    public float clampDuration = 30f;       // Clamp XZ to chosen tile for N seconds
    public float resnapAfterSeconds = 5f;   // Re-snap 5 seconds after start

    [Header("Fail-safe")]
    public float respawnThresholdY = -500f; // Re-snap whenever Y <= -500

    Rigidbody rb;

    // Clamp state
    Terrain clampTerrain;
    float clampEndTime;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    void Start()
    {
        // Snap now and clamp
        SnapToNearestTileTallestPoint();

        // Snap again after 5 seconds (e.g., if terrains stream in late)
        StartCoroutine(ResnapAfterDelay(resnapAfterSeconds));
    }

    void Update()
    {
        // If the player ever falls to or below -500, snap again (repeat infinitely as needed)
        if (transform.position.y <= respawnThresholdY)
        {
            SnapToNearestTileTallestPoint();
        }
    }

    void LateUpdate()
    {
        // Clamp inside the chosen terrain's XZ bounds while clamping window is active
        if (clampTerrain != null && Time.time < clampEndTime)
        {
            var td = clampTerrain.terrainData;
            var tp = clampTerrain.transform.position;
            var sz = td.size;

            Vector3 p = transform.position;
            p.x = Mathf.Clamp(p.x, tp.x, tp.x + sz.x);
            p.z = Mathf.Clamp(p.z, tp.z, tp.z + sz.z);
            transform.position = p;
        }
    }

    IEnumerator ResnapAfterDelay(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        SnapToNearestTileTallestPoint();
    }

    void SnapToNearestTileTallestPoint()
    {
        var t = FindNearestTerrain(transform.position);
        if (t == null || t.terrainData == null) return;

        Vector3 tallest = FindTallestPointWorld(t);
        Vector3 spawn = tallest + Vector3.up * startHoverHeight;

        // Place and reset motion
        transform.position = spawn;
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        // Start/refresh clamp window
        clampTerrain = t;
        clampEndTime = Time.time + clampDuration;
    }

    private Terrain FindNearestTerrain(Vector3 from)
    {
        var active = Terrain.activeTerrains;
        if (active == null || active.Length == 0) return null;

        Terrain best = null;
        float bestSqr = float.PositiveInfinity;

        foreach (var t in active)
        {
            // defensive: skip null entries and terrains with missing terrainData
            if (t == null || t.terrainData == null) continue;

            var tp = t.transform.position;
            var sz = t.terrainData.size;

            // Distance in XZ to the tile's AABB (0 if inside)
            float dx = 0f;
            if (from.x < tp.x) dx = tp.x - from.x;
            else if (from.x > tp.x + sz.x) dx = from.x - (tp.x + sz.x);

            float dz = 0f;
            if (from.z < tp.z) dz = tp.z - from.z;
            else if (from.z > tp.z + sz.z) dz = from.z - (tp.z + sz.z);

            float sqr = dx * dx + dz * dz;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = t;
            }
        }

        return best;
    }

    Vector3 FindTallestPointWorld(Terrain t)
    {
        var td = t.terrainData;
        int res = td.heightmapResolution;

        // Read entire height map (normalized 0..1)
        float[,] h = td.GetHeights(0, 0, res, res);

        int bestX = 0, bestZ = 0;
        float bestH = -1f;

        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                float v = h[z, x];
                if (v > bestH)
                {
                    bestH = v;
                    bestX = x;
                    bestZ = z;
                }
            }
        }

        // Convert heightmap indices to world position
        Vector3 tp = t.transform.position;
        Vector3 sz = td.size;

        float nx = bestX / (float)(res - 1);
        float nz = bestZ / (float)(res - 1);

        float wx = tp.x + nx * sz.x;
        float wz = tp.z + nz * sz.z;
        float wy = tp.y + bestH * sz.y;

        // Refine height via SampleHeight at this XZ
        wy = Mathf.Max(wy, t.SampleHeight(new Vector3(wx, 0f, wz)) + tp.y);

        return new Vector3(wx, wy, wz);
    }
}