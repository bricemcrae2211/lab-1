#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEditor;

// Clean, single-file gizmo preview for worldTERINGEN.
// - World-anchored (does not move with the GameObject).
// - Draws ocean-floor squares (terrain under sea level).
// - Draws static content overlay (seaLevel + offset).
// - Draws jagged content outlines.
// - Draws wire-frame cube per spawned Terrain tile (12 edges).
[ExecuteAlways]
[AddComponentMenu("Environment/World Gen/Spawner Gizmo Preview")]
public class worldgen_gizmo_preview : MonoBehaviour
{
    public worldTERINGEN spawner;                    // optional; auto-find if empty
    public bool drawAlways = true;

    [Header("Sampling")]
    public int samplePx = 33;
    public float sampleMeters = 2000f;
    public float sampleInterval = 0.6f;

    [Header("Gizmo radius clamp")]
    [Tooltip("Maximum gizmo preview radius in meters (samples and draws only inside this radius)")]
    public float gizmoRadius = 2000f;

    [Header("Sea / Content")]
    public bool drawContentMask = true;
    [Tooltip("Content overlay height above sea level (meters)")]
    public float contentOverlayHeightAboveSea = 10f;

    [Header("Visuals")]
    public Color contentMaskColor = new Color(0.1f, 0.85f, 0.3f, 0.6f);
    public Color contentOutlineColor = new Color(0.05f, 0.6f, 0.2f, 1f);
    // island outline color (islands use this outline)
    public Color islandOutlineColor = new Color(1f, 0f, 0f, 1f);
    [Tooltip("Color used for cluster exclusion ring")]
    public Color exclusionRingColor = new Color(1f, 0.55f, 0f, 1f);
    public bool drawSpawnWireCube = true;
    public Color spawnCubeColor = new Color(0f, 0.6f, 1f, 1f);
    [Tooltip("Wire edge width for cube edges")]
    public float spawnCubeEdgeWidth = 3f;

    [Tooltip("Chunk size in world meters (must match spawner CELL_SIZE)")]
    public float chunkSize = 200f;

    [Header("Sampling method")]
    [Tooltip("If true use Physics.Raycast down to find terrain height (requires TerrainCollider). Otherwise sample Terrain APIs.")]
    public bool preferRaycastSampling = true;
    [Tooltip("Raycast start offset above sea level (meters)")]
    public float raycastStartOffset = 200f;
    [Tooltip("Max raycast distance")]
    public float raycastMaxDistance = 1000f;

    double lastSampleTime = 0.0;
    float[,] sampledHeights;
    float[,] sampledSeaMask;
    float[,] sampledContentMask;
    Vector2 sampledCenter = Vector2.zero;

    void Reset()
    {
        if (spawner == null) spawner = GetComponent<worldTERINGEN>();
        samplePx = Mathf.Max(3, samplePx);
        sampleMeters = Mathf.Max(1f, sampleMeters);
    }

    void OnEnable()
    {
        if (spawner == null) spawner = GetComponent<worldTERINGEN>();
        EditorApplication.update += EditorUpdate;
        RequestSampleImmediate();
    }

    void OnDisable()
    {
        EditorApplication.update -= EditorUpdate;
    }

    void EditorUpdate()
    {
        if (spawner == null) spawner = GetComponent<worldTERINGEN>();
        if (spawner == null) return;
        if ((EditorApplication.timeSinceStartup - lastSampleTime) > sampleInterval || sampledHeights == null)
            UpdateSample();
    }

    [ContextMenu("Force Sample Preview")]
    public void RequestSampleImmediate() => UpdateSample();

    void UpdateSample()
    {
        if (spawner == null) spawner = GetComponent<worldTERINGEN>();
        if (spawner == null) return;

        // enforce gizmo radius clamp: only sample inside gizmoRadius
        float useMeters = Mathf.Min(sampleMeters, gizmoRadius);

        float seaLevel = spawner.seaLevel;
        Vector3 worldPos = spawner.transform.position;
        sampledCenter = new Vector2(worldPos.x, worldPos.z);

        int px = Mathf.Max(3, samplePx);
        sampledHeights = new float[px, px];
        sampledSeaMask = new float[px, px];
        sampledContentMask = new float[px, px];

        float half = useMeters * 0.5f;
        float step = useMeters / (px - 1);
        float startX = sampledCenter.x - half;
        float startZ = sampledCenter.y - half;

        bool usedCache = TryUseHBehaviourCache(px, useMeters, out float[,] cachedContent);

        if (!usedCache)
        {
            for (int z = 0; z < px; z++)
            {
                float wz = startZ + z * step;
                for (int x = 0; x < px; x++)
                {
                    float wx = startX + x * step;
                    sampledHeights[x, z] = SampleHeightFromTerrains(wx, wz);
                }
            }
        }

        for (int z = 0; z < px; z++)
            for (int x = 0; x < px; x++)
                sampledSeaMask[x, z] = sampledHeights[x, z] <= seaLevel ? 1f : 0f;

        if (cachedContent != null)
        {
            for (int z = 0; z < px; z++)
                for (int x = 0; x < px; x++)
                    sampledContentMask[x, z] = cachedContent[x, z];
        }
        else if (spawner != null)
        {
            for (int z = 0; z < px; z++)
            {
                float wz = startZ + z * step;
                for (int x = 0; x < px; x++)
                {
                    float wx = startX + x * step;
                    // only ask spawner for mask if point inside gizmoRadius
                    float dx = wx - sampledCenter.x;
                    float dz = wz - sampledCenter.y;
                    if (dx * dx + dz * dz <= (gizmoRadius * gizmoRadius))
                        sampledContentMask[x, z] = spawner.GetContentMaskAtWorld(wx, wz);
                    else
                        sampledContentMask[x, z] = 0f;
                }
            }
        }

        // --- Ensure all clusters are shown green regardless of generator results ---
        // This marks sampledContentMask cells inside any cluster radius as full mask.
        if (spawner != null && spawner.contentClusters != null && spawner.contentClusters.Count > 0)
        {
            for (int z = 0; z < px; z++)
            {
                float wz = startZ + z * step;
                for (int x = 0; x < px; x++)
                {
                    float wx = startX + x * step;
                    // skip if already fully masked
                    if (sampledContentMask[x, z] >= 1f) continue;
                    foreach (var c in spawner.contentClusters)
                    {
                        float dx = wx - c.center.x;
                        float dz = wz - c.center.y;
                        // use same culling radius used elsewhere (1.2x)
                        float r = c.radius * 1.2f;
                        if (dx * dx + dz * dz <= r * r)
                        {
                            sampledContentMask[x, z] = Mathf.Max(sampledContentMask[x, z], 1f);
                            break;
                        }
                    }
                }
            }
        }
        // ----------------------------------------------------------------------

        lastSampleTime = EditorApplication.timeSinceStartup;

        // refresh scene view so gizmos update
        SceneView.RepaintAll();
    }

    bool TryUseHBehaviourCache(int px, float meters, out float[,] outContent)
    {
        outContent = null;
        if (spawner == null) return false;
        var fh = spawner.GetType().GetField("HBehaviour");
        if (fh == null) return false;
        var hInstance = fh.GetValue(spawner) as MonoBehaviour;
        if (hInstance == null) return false;
        var typeH = hInstance.GetType();
        var lastHeightsField = typeH.GetField("lastHeights", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var lastContentField = typeH.GetField("lastContentMask", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var lastSampleCenterField = typeH.GetField("lastSampleCenter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (lastHeightsField == null) return false;
        var obj = lastHeightsField.GetValue(hInstance) as float[,];
        if (obj == null) return false;

        int sx = obj.GetLength(0), sz = obj.GetLength(1);
        if (sx == px && sz == px)
        {
            try { sampledCenter = (Vector2)lastSampleCenterField.GetValue(hInstance); } catch { }
            for (int z = 0; z < px; z++)
                for (int x = 0; x < px; x++)
                    sampledHeights[x, z] = obj[x, z];

            if (lastContentField != null)
            {
                var cm = lastContentField.GetValue(hInstance) as float[,];
                if (cm != null && cm.GetLength(0) == px && cm.GetLength(1) == px)
                {
                    outContent = new float[px, px];
                    for (int z = 0; z < px; z++)
                        for (int x = 0; x < px; x++)
                            outContent[x, z] = cm[x, z];
                }
            }
            return true;
        }
        return false;
    }

    float SampleHeightFromTerrains(float wx, float wz)
    {
        if (preferRaycastSampling)
        {
            float startY = (spawner != null ? spawner.seaLevel : 50f) + raycastStartOffset;
            Vector3 start = new Vector3(wx, startY, wz);
            if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, raycastMaxDistance))
                return hit.point.y;
        }

        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            var pos = t.transform.position;
            var size = t.terrainData.size;
            if (wx >= pos.x && wx <= pos.x + size.x && wz >= pos.z && wz <= pos.z + size.z)
                return t.SampleHeight(new Vector3(wx, 0f, wz)) + pos.y;
        }
        var any = Terrain.activeTerrain;
        if (any != null)
            return any.SampleHeight(new Vector3(wx, 0f, wz)) + any.transform.position.y;
        return (spawner != null) ? spawner.seaLevel - 20f : 0f;
    }

    void OnDrawGizmos()
    {
        if (!drawAlways && !Selection.Contains(gameObject)) return;
        DrawMasksGizmos();
    }

    void OnDrawGizmosSelected()
    {
        DrawMasksGizmos();
    }

    void DrawMasksGizmos()
    {
        int px = samplePx;
        if (sampledHeights != null) px = sampledHeights.GetLength(0);
        float useMeters = Mathf.Min(sampleMeters, gizmoRadius);
        float half = useMeters * 0.5f;
        float step = useMeters / (px - 1);
        Vector3 basePos = new Vector3(sampledCenter.x - half, 0f, sampledCenter.y - half);

        Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;

        if (drawContentMask) DrawContentOverlay(basePos, px, step);

        if (spawner != null && spawner.contentClusters != null)
        {
            foreach (var c in spawner.contentClusters)
            {
                Vector2 center = c.center;
                if (Vector2.Distance(center, sampledCenter) <= gizmoRadius + c.radius)
                {
                    // outline color: islands red, non-islands green
                    Handles.color = c.isIsland ? islandOutlineColor : contentOutlineColor;
                    DrawJaggedOutline(c, spawner.contentNoiseScale);

                    // draw label at cluster center
                    Vector3 labelPos = new Vector3(c.center.x, (spawner != null ? spawner.seaLevel : 50f) + contentOverlayHeightAboveSea + 5f, c.center.y);
                    Handles.color = Color.white;
                    Handles.Label(labelPos, c.label);

                    // draw exclusion ring: ALWAYS use exclusionRingColor (orange)
                    float ringRadius = c.radius + GetSpawnerFloat("exclusionRingMeters", 0f);
                    Vector3 ringCenter = new Vector3(c.center.x, GetSpawnerFloat("seaLevel", 50f) + contentOverlayHeightAboveSea + 0.5f, c.center.y);
                    if (Vector2.Distance(c.center, sampledCenter) <= gizmoRadius + ringRadius)
                    {
                        Handles.color = exclusionRingColor;
                        Handles.DrawWireDisc(ringCenter, Vector3.up, ringRadius);
                    }
                }
            }
        }

        // wire cubes (unchanged)...
        if (drawSpawnWireCube && spawner != null)
        {
            var fi = spawner.GetType().GetField("createdTerrains", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (fi != null)
            {
                var dict = fi.GetValue(spawner);
                if (dict != null)
                {
                    var propValues = dict.GetType().GetProperty("Values");
                    var values = propValues != null ? propValues.GetValue(dict) as IEnumerable : null;
                    if (values != null)
                    {
                        foreach (var v in values)
                        {
                            var terrain = v as Terrain;
                            if (terrain == null) continue;

                            Vector3 tileOrigin = new Vector3(terrain.transform.position.x, 0f, terrain.transform.position.z);
                            Vector3 tileCenterXZ = tileOrigin + new Vector3(chunkSize * 0.5f, 0f, chunkSize * 0.5f);

                            float topY = spawner != null ? spawner.seaLevel : 50f;
                            float bottomY = RaycastMinHeightInTile(tileOrigin.x, tileOrigin.z, chunkSize, topY);
                            bottomY = Mathf.Min(bottomY, topY - 0.01f);

                            float height = Mathf.Max(0.01f, topY - bottomY);
                            Vector3 cubeCenter = new Vector3(tileCenterXZ.x, bottomY + height * 0.5f, tileCenterXZ.z);
                            Vector3 cubeSize = new Vector3(chunkSize, height, chunkSize);

                            DrawWireCubeEdges(cubeCenter, cubeSize, spawnCubeColor, spawnCubeEdgeWidth);
                        }
                    }
                }
            }
        }
    }

    private float RaycastMinHeightInTile(float x, float z, float chunkSize, float topY)
    {
        // sample a small grid across the tile and return minimum sampled height
        int samplesPerAxis = 5;
        samplesPerAxis = Mathf.Clamp(samplesPerAxis, 2, 33);
        float step = chunkSize / (samplesPerAxis - 1);
        float minY = float.MaxValue;
        for (int iz = 0; iz < samplesPerAxis; iz++)
        {
            float wz = z + iz * step + 0.0f;
            for (int ix = 0; ix < samplesPerAxis; ix++)
            {
                float wx = x + ix * step + 0.0f;
                float h = SampleHeightFromTerrains(wx, wz);
                if (h < minY) minY = h;
            }
        }
        if (minY == float.MaxValue) return topY - chunkSize;
        return minY;
    }

    void DrawWireCubeEdges(Vector3 center, Vector3 size, Color color, float lineWidth)
    {
        Vector3 hx = Vector3.right * (size.x * 0.5f);
        Vector3 hy = Vector3.up * (size.y * 0.5f);
        Vector3 hz = Vector3.forward * (size.z * 0.5f);

        Vector3[] corners = new Vector3[8];
        corners[0] = center + (-hx - hy - hz);
        corners[1] = center + (hx - hy - hz);
        corners[2] = center + (hx - hy + hz);
        corners[3] = center + (-hx - hy + hz);
        corners[4] = center + (-hx + hy - hz);
        corners[5] = center + (hx + hy - hz);
        corners[6] = center + (hx + hy + hz);
        corners[7] = center + (-hx + hy + hz);

        Handles.color = color;

        DrawLine(corners[0], corners[1], lineWidth);
        DrawLine(corners[1], corners[2], lineWidth);
        DrawLine(corners[2], corners[3], lineWidth);
        DrawLine(corners[3], corners[0], lineWidth);

        DrawLine(corners[4], corners[5], lineWidth);
        DrawLine(corners[5], corners[6], lineWidth);
        DrawLine(corners[6], corners[7], lineWidth);
        DrawLine(corners[7], corners[4], lineWidth);

        DrawLine(corners[0], corners[4], lineWidth);
        DrawLine(corners[1], corners[5], lineWidth);
        DrawLine(corners[2], corners[6], lineWidth);
        DrawLine(corners[3], corners[7], lineWidth);
    }

    void DrawLine(Vector3 a, Vector3 b, float width)
    {
        Handles.DrawAAPolyLine(width, new Vector3[] { a, b });
    }

    void DrawOceanFloorSquares(Vector3 basePos, int px, float step)
    {
        if (sampledSeaMask == null || sampledHeights == null) return;
        for (int z = 0; z < px; z++)
        {
            for (int x = 0; x < px; x++)
            {
                float mask = sampledSeaMask[x, z];
                if (mask <= 0f) continue;
                float wx = basePos.x + x * step;
                float wz = basePos.z + z * step;
                float terrainY = sampledHeights[x, z];
                Vector3 a = new Vector3(wx - step * 0.5f, terrainY + 0.01f, wz - step * 0.5f);
                Vector3 b = new Vector3(wx + step * 0.5f, terrainY + 0.01f, wz - step * 0.5f);
                Vector3 c = new Vector3(wx + step * 0.5f, terrainY + 0.01f, wz + step * 0.5f);
                Vector3 d = new Vector3(wx - step * 0.5f, terrainY + 0.01f, wz + step * 0.5f);
                Handles.DrawAAConvexPolygon(new Vector3[] { a, b, c, d });
            }
        }
    }

    void DrawContentOverlay(Vector3 basePos, int px, float step)
    {
        if (sampledContentMask == null) return;
        float overlayY = (spawner != null ? spawner.seaLevel : 50f) + contentOverlayHeightAboveSea;
        for (int z = 0; z < px; z++)
        {
            for (int x = 0; x < px; x++)
            {
                float mask = sampledContentMask[x, z];
                if (mask <= 0f) continue;
                float wx = basePos.x + x * step;
                float wz = basePos.z + z * step;
                Color col = contentMaskColor;
                col.a *= Mathf.Clamp01(mask);
                Handles.color = col;
                Vector3 a = new Vector3(wx - step * 0.5f, overlayY, wz - step * 0.5f);
                Vector3 b = new Vector3(wx + step * 0.5f, overlayY, wz - step * 0.5f);
                Vector3 c = new Vector3(wx + step * 0.5f, overlayY, wz + step * 0.5f);
                Vector3 d = new Vector3(wx - step * 0.5f, overlayY, wz + step * 0.5f);
                Handles.DrawAAConvexPolygon(new Vector3[] { a, b, c, d });
            }
        }
    }

    void DrawJaggedOutline(worldTERINGEN.ContentCluster c, float noiseScale)
    {
        int seg = 48;
        Vector3[] pts = new Vector3[seg + 1];
        float overlayY = (spawner != null ? spawner.seaLevel : 50f) + contentOverlayHeightAboveSea;
        for (int i = 0; i <= seg; i++)
        {
            float a = (i / (float)seg) * Mathf.PI * 2f;
            float px = c.center.x + Mathf.Cos(a) * c.radius;
            float pz = c.center.y + Mathf.Sin(a) * c.radius;
            float n = Mathf.PerlinNoise(px * noiseScale + c.noiseOffset, pz * noiseScale + c.noiseOffset);
            float mul = Mathf.Lerp(0.65f, 1.25f, n);
            float r = c.radius * mul;
            float ox = c.center.x + Mathf.Cos(a) * r;
            float oz = c.center.y + Mathf.Sin(a) * r;
            pts[i] = new Vector3(ox, overlayY, oz);
        }
        Handles.DrawAAPolyLine(3f, pts);
    }

    // safe reflection helper: read a float field from spawner with fallback
    float GetSpawnerFloat(string fieldName, float fallback)
    {
        if (spawner == null) return fallback;
        try
        {
            var fi = spawner.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (fi == null) return fallback;
            var v = fi.GetValue(spawner);
            if (v is float f) return f;
            if (v is double d) return (float)d;
            if (v is int i) return (float)i;
        }
        catch { }
        return fallback;
    }
}
#endif