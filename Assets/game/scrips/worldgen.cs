//using System.Collections;
//using System.Collections.Generic;
//using UnityEngine;

//[ExecuteAlways]
//public class HexTerrainMaskVisualizer : MonoBehaviour
//{
//    public Transform player;
//    public float terrainSize = 200f;
//    public float spawnRadius = 5000f;
//    public InfiniteHexWorld hexWorld;
//    public bool applyBlackMask = true;

//    public float hexGizmoRadius = 50f; // for red land hexes
//    public float maskHexRadius = 100f; // for yellow mask around land
//    public float maskHeight = 20f;     // black mask height

//    private Dictionary<Vector2Int, Terrain> spawnedTerrains = new Dictionary<Vector2Int, Terrain>();

//    private void OnDrawGizmos()
//    {
//        if (hexWorld == null || hexWorld.core == null) return;

//        Vector3 playerPos = player != null ? player.position : Vector3.zero;

//        foreach (var kvp in hexWorld.core.hexCenters)
//        {
//            Vector2Int hex = kvp.Key;
//            Vector3 pos = kvp.Value;

//            // Distance limit
//            if ((pos - playerPos).sqrMagnitude > spawnRadius * spawnRadius)
//                continue;

//            // Determine if part of a cluster
//            Color? clusterColor = hexWorld.GetClusterColorAt(hex); // uses your existing method
//            if (clusterColor != null)
//            {
//                // Red = land
//                Gizmos.color = Color.red;
//                DrawHexGizmo(pos, hexGizmoRadius);

//                // Yellow = surrounding mask
//                Gizmos.color = Color.yellow;
//                DrawHexGizmo(pos, maskHexRadius);
//            }
//        }
//    }

//    private void DrawHexGizmo(Vector3 center, float radius)
//    {
//        Vector3 prev = center + new Vector3(Mathf.Cos(Mathf.Deg2Rad * 30f) * radius, 0, Mathf.Sin(Mathf.Deg2Rad * 30f) * radius);
//        for (int i = 1; i <= 6; i++)
//        {
//            float angle = Mathf.Deg2Rad * (60f * i + 30f);
//            Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
//            Gizmos.DrawLine(prev, next);
//            prev = next;
//        }
//    }

//    public void SpawnTerrainWithMask(Vector2Int coord, Vector3 pos)
//    {
//        if (spawnedTerrains.ContainsKey(coord)) return;

//        TerrainData terrainData = new TerrainData
//        {
//            heightmapResolution = 33,
//            size = new Vector3(terrainSize, maskHeight, terrainSize)
//        };

//        float[,] heights = new float[terrainData.heightmapResolution, terrainData.heightmapResolution];
//        terrainData.SetHeights(0, 0, heights);

//        GameObject go = Terrain.CreateTerrainGameObject(terrainData);
//        go.transform.position = pos;
//        go.name = $"HexTerrain_{coord.x}_{coord.y}";

//        Terrain terrain = go.GetComponent<Terrain>();
//        spawnedTerrains[coord] = terrain;

//        if (applyBlackMask)
//            ApplyMaskToTerrain(terrain);
//    }

//    private void ApplyMaskToTerrain(Terrain terrain)
//    {
//        if (hexWorld == null || !applyBlackMask) return;

//        TerrainData data = terrain.terrainData;
//        int res = data.heightmapResolution;
//        float[,] heights = new float[res, res];
//        Vector3 tilePos = terrain.transform.position;

//        Vector3 playerPos = player != null ? player.position : Vector3.zero;

//        // Iterate all hexes within range
//        foreach (var kvp in hexWorld.core.hexCenters)
//        {
//            Vector2Int hex = kvp.Key;
//            Vector3 center = kvp.Value;

//            if ((center - playerPos).sqrMagnitude > spawnRadius * spawnRadius)
//                continue;

//            if (hexWorld.GetClusterColorAt(hex) == null) continue; // only cluster hexes

//            float slopeDistance = maskHexRadius * 0.75f;

//            for (int x = 0; x < res; x++)
//            {
//                for (int z = 0; z < res; z++)
//                {
//                    Vector3 local = new Vector3(
//                        ((float)x / (res - 1) - 0.5f) * terrainSize,
//                        0,
//                        ((float)z / (res - 1) - 0.5f) * terrainSize
//                    );
//                    Vector3 worldPoint = tilePos + local;

//                    // distance to hex center
//                    float dist = Vector2.Distance(new Vector2(worldPoint.x, worldPoint.z), new Vector2(center.x, center.z));
//                    float h = 0f;

//                    if (dist <= maskHexRadius) h = maskHeight;                 // inside hex
//                    else if (dist <= maskHexRadius + slopeDistance)           // edge slope
//                        h = Mathf.Lerp(maskHeight, 0f, (dist - maskHexRadius) / slopeDistance);

//                    heights[z, x] = Mathf.Max(heights[z, x], h / maskHeight);
//                }
//            }
//        }

//        data.SetHeights(0, 0, heights);
//    }
//}
