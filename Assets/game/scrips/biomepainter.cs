using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[AddComponentMenu("Environment/Terrain Gizmo Outliner Cluster")]
public class TerrainGizmoOutlinerCluster : MonoBehaviour
{
    [Header("Cluster Settings")]
    [Tooltip("Minimum number of clusters to generate.")]
    public int minClusters = 4;

    [Tooltip("Maximum number of clusters to generate.")]
    public int maxClusters = 10;

    [Tooltip("If true the generator will use maxClusters every run (useful to get many small clusters).")]
    public bool forceMaxClusters = false;

    [Tooltip("Base seed used in Editor/Gizmos. When Play mode starts a runtime seed will be chosen if runtimeRandomizeSeed is true.")]
    public int clusterSeed = 12345;

    [Tooltip("When playing, choose a new random seed each run.")]
    public bool runtimeRandomizeSeed = true;

    [Tooltip("When runtimeRandomizeSeed is true this becomes the generated in-game seed (for debugging you can write it here).")]
    public int runtimeSeed = 0;

    [Tooltip("Radius (half-size) in world units used when distributing cluster centers at runtime. Lower => tighter/more frequent clusters.")]
    public float clusterSpread = 2000f;

    [Tooltip("Distance (meters) around the player to guarantee cluster coverage.")]
    public float playerPreviewRadius = 400f;

    [Header("Biome Definitions (name + color + material + layer)")]
    [Tooltip("Per-biome definition. Name, color, optional Material and optional TerrainLayer.")]
    public List<BiomeGizmo> biomeGizmos = new List<BiomeGizmo>()
    {
        new BiomeGizmo { name = "Grass", color = Color.green },
        new BiomeGizmo { name = "Desert", color = Color.yellow },
        new BiomeGizmo { name = "Tundra", color = Color.cyan }
    };

    [Header("Player / Runtime")]
    [Tooltip("Optional reference to player transform. If null the script will use Camera.main.transform at runtime.")]
    public Transform player;

    [Header("Gizmo Settings")]
    public bool showGizmos = true;
    public float outlineOffset = 1f;
    public float labelHeightOffset = 10f;

    [Header("Dynamic Cluster Runtime Settings")]
    [Tooltip("Delete clusters beyond this distance from player.")]
    public float clusterDeleteRadius = 3000f;

    [Tooltip("Spawn new clusters within this distance from player.")]
    public float clusterSpawnDistance = 1000f;

    // internal
    private int clusterCount = 0;
    private Vector2[] clusterCenters;

    // cache which biome we applied to avoid reapplying every frame
    private readonly Dictionary<int, int> appliedBiomeByTerrainInstanceId = new Dictionary<int, int>();

    // remember biome for each cluster position
    private readonly Dictionary<Vector2, int> clusterMap = new Dictionary<Vector2, int>();

    void OnValidate()
    {
        if (minClusters < 1) minClusters = 1;
        if (maxClusters < minClusters) maxClusters = minClusters;
        if (clusterSpread <= 0f) clusterSpread = 2000f;

        EnsureBiomeGizmos();
    }

    void OnEnable()
    {
        if (!Application.isPlaying) return;
        GenerateClustersRuntime();
    }

    void Start()
    {
        if (Application.isPlaying)
        {
            if (runtimeRandomizeSeed)
                runtimeSeed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);

            if (player == null && Camera.main != null)
                player = Camera.main.transform;

            GenerateClustersRuntime();
            ApplyBiomeToAllTerrainsIfNeeded();
        }
    }

    void GenerateClustersEditor()
    {
        System.Random r = new System.Random(clusterSeed);
        clusterCount = forceMaxClusters ? maxClusters : r.Next(minClusters, maxClusters + 1);
        clusterCenters = new Vector2[clusterCount];

        int biomeCount = GetBiomeCount();
        for (int i = 0; i < clusterCount; i++)
        {
            float x = (float)(r.NextDouble() * 2.0 - 1.0) * clusterSpread;
            float z = (float)(r.NextDouble() * 2.0 - 1.0) * clusterSpread;
            clusterCenters[i] = new Vector2(x, z);

            // assign biome index to clusterMap
            clusterMap[clusterCenters[i]] = i % biomeCount;
        }

        EnsureBiomeGizmos();
    }

    void GenerateClustersRuntime()
    {
        int seed = runtimeRandomizeSeed ? runtimeSeed : clusterSeed;
        System.Random r = new System.Random(seed);
        clusterCount = forceMaxClusters ? maxClusters : r.Next(minClusters, maxClusters + 1);
        clusterCenters = new Vector2[clusterCount];

        Vector2 center = player != null ? new Vector2(player.position.x, player.position.z) : Vector2.zero;
        int biomeCount = GetBiomeCount();

        for (int i = 0; i < clusterCount; i++)
        {
            float angle = (float)(r.NextDouble() * Math.PI * 2.0);
            float radius = (float)(r.NextDouble()) * clusterSpread;
            float x = center.x + Mathf.Cos(angle) * radius;
            float z = center.y + Mathf.Sin(angle) * radius;

            Vector2 newCluster = new Vector2(x, z);
            clusterCenters[i] = newCluster;

            int biomeIndex = i % biomeCount;
            clusterMap[newCluster] = biomeIndex;
        }

        EnsureBiomeGizmos();
    }

    void EnsureBiomeGizmos()
    {
        if (biomeGizmos == null) biomeGizmos = new List<BiomeGizmo>();
        if (biomeGizmos.Count == 0)
        {
            biomeGizmos.Add(new BiomeGizmo { name = "Biome", color = Color.magenta });
        }

        // fill up names if any missing
        for (int i = 0; i < biomeGizmos.Count; i++)
        {
            if (string.IsNullOrEmpty(biomeGizmos[i].name))
                biomeGizmos[i].name = $"Biome_{i}";
        }
    }

    int GetBiomeCount()
    {
        return Math.Max(1, biomeGizmos != null ? biomeGizmos.Count : 1);
    }

    BiomeGizmo GetBiomeGizmo(int index)
    {
        if (biomeGizmos == null || biomeGizmos.Count == 0)
            return new BiomeGizmo { name = "Biome", color = Color.magenta };
        return biomeGizmos[index % biomeGizmos.Count];
    }

    public string GetBiomeNameAt(Vector3 worldPos)
    {
        int bi = GetBiomeIndexAt(worldPos.x, worldPos.z);
        var g = GetBiomeGizmo(bi);
        return (g != null && !string.IsNullOrEmpty(g.name)) ? g.name : "Biome";
    }

    public Color GetBiomeColorAt(Vector3 worldPos)
    {
        int bi = GetBiomeIndexAt(worldPos.x, worldPos.z);
        var g = GetBiomeGizmo(bi);
        return (g != null) ? g.color : Color.magenta;
    }

    public int GetBiomeIndexAt(float worldX, float worldZ)
    {
        if (clusterCenters == null || clusterCenters.Length == 0)
        {
            if (Application.isPlaying) GenerateClustersRuntime();
            else GenerateClustersEditor();
        }

        int best = 0;
        float bestDist = float.MaxValue;

        for (int i = 0; i < clusterCenters.Length; i++)
        {
            float dx = clusterCenters[i].x - worldX;
            float dz = clusterCenters[i].y - worldZ;
            float d = dx * dx + dz * dz;
            if (d < bestDist)
            {
                bestDist = d;
                best = i;
            }
        }

        Vector2 closest = clusterCenters[best];
        if (clusterMap.TryGetValue(closest, out int biomeIndex))
            return biomeIndex;

        return best % GetBiomeCount();
    }

    void OnDrawGizmos()
    {
        if (!showGizmos || clusterCenters == null || clusterCenters.Length == 0) return;

        Terrain[] terrains = Terrain.activeTerrains;
        for (int i = 0; i < terrains.Length; i++)
        {
            Terrain t = terrains[i];
            if (t == null || t.terrainData == null) continue;

            Vector3 pos = t.transform.position;
            Vector3 size = t.terrainData.size;
            Vector3 center = pos + size * 0.5f;

            string name = GetBiomeNameAt(pos);
            Color c = GetBiomeColorAt(pos);
            Gizmos.color = c;
            Vector3 expanded = size + Vector3.one * outlineOffset;
            Gizmos.DrawWireCube(center, expanded);

#if UNITY_EDITOR
            Vector3 labelPos = center + Vector3.up * (size.y + labelHeightOffset);
            GUIStyle style = new GUIStyle();
            style.normal.textColor = Color.white;
            Handles.Label(labelPos, name, style);
#endif
        }

#if UNITY_EDITOR
        for (int i = 0; i < clusterCenters.Length; i++)
        {
            Color cc = GetBiomeGizmo(i).color;
            Gizmos.color = cc;
            Vector2 c = clusterCenters[i];
            Gizmos.DrawSphere(new Vector3(c.x, 0.5f, c.y), Math.Max(8f, clusterSpread * 0.02f));
#if UNITY_EDITOR
            Handles.Label(new Vector3(c.x, 0.5f, c.y) + Vector3.up * 6f, $"Cluster_{i}");
#endif
        }
#endif
    }

    void Update()
    {
        if (!Application.isPlaying || player == null) return;

        Vector2 playerPos = new Vector2(player.position.x, player.position.z);

        // Remove distant clusters
        for (int i = clusterCenters.Length - 1; i >= 0; i--)
        {
            if (Vector2.Distance(playerPos, clusterCenters[i]) > clusterDeleteRadius)
            {
                clusterMap.Remove(clusterCenters[i]);
                var list = new List<Vector2>(clusterCenters);
                list.RemoveAt(i);
                clusterCenters = list.ToArray();
            }
        }

        // Spawn new clusters dynamically
        int targetClusterCount = forceMaxClusters ? maxClusters : UnityEngine.Random.Range(minClusters, maxClusters + 1);
        System.Random r = new System.Random();
        while (clusterCenters.Length < targetClusterCount)
        {
            Vector2 newCluster = playerPos + UnityEngine.Random.insideUnitCircle * clusterSpawnDistance;
            if (!clusterMap.ContainsKey(newCluster))
            {
                int biomeIndex = clusterMap.Count % GetBiomeCount();
                clusterMap[newCluster] = biomeIndex;

                var list = new List<Vector2>(clusterCenters);
                list.Add(newCluster);
                clusterCenters = list.ToArray();
            }
            else
            {
                // to avoid pathological infinite loops, break
                break;
            }
        }

        ApplyBiomeToAllTerrainsIfNeeded();
    }

    void ApplyBiomeToAllTerrainsIfNeeded()
    {
        var terrains = Terrain.activeTerrains;
        if (terrains == null) return;

        foreach (var t in terrains)
        {
            if (t == null || t.terrainData == null) continue;

            int terrainId = t.GetInstanceID();
            int biomeIndex = GetBiomeIndexAt(t.transform.position.x, t.transform.position.z);

            if (appliedBiomeByTerrainInstanceId.TryGetValue(terrainId, out int applied) && applied == biomeIndex)
                continue;

            BiomeGizmo giz = GetBiomeGizmo(biomeIndex);
            TerrainLayer layerToApply = (giz != null && giz.terrainLayer != null) ? giz.terrainLayer : null;

            if (layerToApply != null)
            {
                ApplySingleLayerToTerrain(t.terrainData, layerToApply);
                appliedBiomeByTerrainInstanceId[terrainId] = biomeIndex;
#if UNITY_EDITOR
                if (!Application.isPlaying) EditorUtility.SetDirty(t.terrainData);
#endif
            }

            // Apply material if provided by BiomeGizmo
            if (giz != null && giz.material != null)
            {
                try
                {
                    t.materialTemplate = giz.material;
#if UNITY_EDITOR
                    if (!Application.isPlaying) EditorUtility.SetDirty(t);
#endif
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"TerrainGizmoOutlinerCluster: failed to set terrain material: {e.Message}");
                }
            }
        }
    }

    void ApplySingleLayerToTerrain(TerrainData td, TerrainLayer layer)
    {
        if (td == null || layer == null) return;

        td.terrainLayers = new TerrainLayer[] { layer };

        int res = td.alphamapResolution;
        int targetLayers = Mathf.Max(1, td.terrainLayers.Length);
        var maps = new float[res, res, targetLayers];

        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                for (int l = 0; l < targetLayers; l++)
                    maps[z, x, l] = (l == 0) ? 1f : 0f;

        try
        {
            td.SetAlphamaps(0, 0, maps);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"TerrainGizmoOutlinerCluster: failed to set alphamaps: {e.Message}");
        }
    }
}