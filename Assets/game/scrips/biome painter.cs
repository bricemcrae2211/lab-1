using System.Collections.Generic;
using UnityEngine;

public class biomepainter : MonoBehaviour
{
    [Header("Layers (assign TerrainLayers to use for biomes)")]
    public TerrainLayer[] layers;

    [Header("Auto Paint On Chunk Spawn")]
    [Tooltip("Paint this layer on new chunks when they appear.")]
    public int initialLayerIndex = 0;
    public bool repaintExistingAtStart = true;
    public bool logActions = true;

    // Tracks which terrains we've already processed
    private readonly HashSet<int> knownTerrains = new HashSet<int>();

    void OnEnable()
    {
        // Optionally process already-present terrains
        if (repaintExistingAtStart)
            ProcessAllActiveTerrains();
    }

    void Update()
    {
        // Periodically scan for new chunks (terrains spawned by your world generator)
        var active = Terrain.activeTerrains;
        for (int i = 0; i < active.Length; i++)
        {
            var t = active[i];
            if (t == null) continue;

            int id = t.GetInstanceID();
            if (knownTerrains.Contains(id)) continue;

            HandleNewTerrain(t);
        }

        // Clean up entries whose terrains were destroyed
        // (rare, but happens when chunks are despawned)
        CleanupDestroyedTerrains();
    }

    private void ProcessAllActiveTerrains()
    {
        var active = Terrain.activeTerrains;
        for (int i = 0; i < active.Length; i++)
        {
            if (active[i] == null) continue;
            HandleNewTerrain(active[i]);
        }
    }

    private void HandleNewTerrain(Terrain terrain)
    {
        if (terrain == null) return;
        var td = terrain.terrainData;
        if (td == null) return;

        // Register first to avoid double work if multiple found in same frame
        knownTerrains.Add(terrain.GetInstanceID());

        if (layers == null || layers.Length == 0)
        {
            if (logActions) Debug.LogWarning("biomepainter: No TerrainLayers assigned. Skipping paint.", this);
            return;
        }

        // Clamp target layer index
        int layerIdx = Mathf.Clamp(initialLayerIndex, 0, layers.Length - 1);

        // Ensure the terrain has exactly these layers
        AssignLayersIfDifferent(td, layers);

        // Fill the whole chunk with the chosen layer
        FillWholeTerrain(td, layerIdx);

        if (logActions)
            Debug.Log($"biomepainter: Painted chunk '{terrain.name}' with layer #{layerIdx} ({layers[layerIdx].name}).", terrain);
    }

    private void AssignLayersIfDifferent(TerrainData td, TerrainLayer[] target)
    {
        var current = td.terrainLayers;
        bool same = current != null && current.Length == target.Length;
        if (same)
        {
            for (int i = 0; i < current.Length; i++)
            {
                if (current[i] != target[i]) { same = false; break; }
            }
        }
        if (!same)
        {
            td.terrainLayers = target;
        }
    }

    private void FillWholeTerrain(TerrainData td, int targetLayer)
    {
        int res = td.alphamapResolution;
        int layersCount = Mathf.Max(1, td.alphamapLayers);

        // If alphamap layer count doesn't match our array (e.g., Unity resized), bail safely
        if (layersCount != layers.Length)
        {
            // try to reassign, then re-read count
            td.terrainLayers = layers;
            layersCount = td.alphamapLayers;
        }

        var maps = new float[res, res, layersCount];

        for (int z = 0; z < res; z++)
        {
            for (int x = 0; x < res; x++)
            {
                for (int l = 0; l < layersCount; l++)
                    maps[z, x, l] = (l == targetLayer) ? 1f : 0f;
            }
        }

        td.SetAlphamaps(0, 0, maps);
    }

    private void CleanupDestroyedTerrains()
    {
        // Remove IDs that are no longer active
        var active = Terrain.activeTerrains;
        var activeIds = new HashSet<int>();
        for (int i = 0; i < active.Length; i++)
            if (active[i] != null) activeIds.Add(active[i].GetInstanceID());

        var toRemove = new List<int>();
        foreach (var id in knownTerrains)
            if (!activeIds.Contains(id)) toRemove.Add(id);

        for (int i = 0; i < toRemove.Count; i++)
            knownTerrains.Remove(toRemove[i]);
    }
}