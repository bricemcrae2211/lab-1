using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Deletes any under-mesh GameObject directly beneath terrain holes,
/// regardless of how the hole was painted (Unity editor or custom script).
/// Requires meshes created by MeshUnderAllTerrains.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class DeleteTilesUnderHoles : MonoBehaviour
{
    [Tooltip("Reference to the MeshUnderAllTerrains spawner.")]
    public MeshUnderAllTerrains meshSpawner;

    [Tooltip("Check every N seconds for new or removed holes.")]
    public float checkInterval = 0.1f;

    float _nextCheck;

    void Awake()
    {
        if (!meshSpawner)
            meshSpawner = FindObjectOfType<MeshUnderAllTerrains>();
    }

    void Update()
    {
        if (!meshSpawner) return;
        if (Time.time < _nextCheck) return;

        _nextCheck = Time.time + Mathf.Max(0.1f, checkInterval);

        DeleteMeshesUnderHoles();
    }

    [ContextMenu("Delete all meshes under holes now")]
    public void DeleteMeshesUnderHoles()
    {
        if (!meshSpawner) return;

        foreach (var terrain in Terrain.activeTerrains)
        {
            if (terrain == null || terrain.terrainData == null)
                continue;

            var td = terrain.terrainData;
            int res = td.holesResolution;
            if (res <= 0)
                continue;

            bool[,] holes = td.GetHoles(0, 0, res, res);
            if (holes == null)
                continue;

            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    if (!holes[z, x]) // false = HOLE
                    {
                        string key = $"{terrain.GetInstanceID()}_{x}_{z}";

                        // if exists in meshSpawner, delete it
                        if (meshSpawner != null)
                        {
                            meshSpawner.RemoveCreatedIfExists(key);
                        }

                        // also try to find in scene manually (in case no record)
                        var meshName = $"Under_{terrain.name}_{x}_{z}";
                        var existing = GameObject.Find(meshName);
                        if (existing)
                        {
#if UNITY_EDITOR
                            DestroyImmediate(existing);
#else
                            Destroy(existing);
#endif
                        }
                    }
                }
            }
        }
    }
}
