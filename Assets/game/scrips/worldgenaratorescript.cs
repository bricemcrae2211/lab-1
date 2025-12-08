using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CircularHexMaskedTerrainSpawner : MonoBehaviour
{
    public float terrainSize = 200f;
    public float spawnRadius = 5000f; // Radius around player
    public Transform player;

    public InfiniteHexWorld yellowHexGizmo;
    public bool applyBlackMask = true;

    public float buildDelay = 0.0f; // Delay between tiles, 0 = as fast as possible per frame

    private Dictionary<Vector2Int, Terrain> spawnedTerrains = new Dictionary<Vector2Int, Terrain>();
    private HashSet<Vector2Int> pendingCoords = new HashSet<Vector2Int>();

    private void Start()
    {
        StartCoroutine(SpawnTilesClosestFirst());
    }

    private IEnumerator SpawnTilesClosestFirst()
    {
        // Initial 2 second delay at start
        yield return new WaitForSeconds(2f);

        while (true)
        {
            if (player == null)
            {
                yield return null;
                continue;
            }

            Vector3 playerPos = player.position;
            Vector2Int playerCoord = new Vector2Int(
                Mathf.RoundToInt(playerPos.x / terrainSize),
                Mathf.RoundToInt(playerPos.z / terrainSize)
            );

            List<Vector2Int> candidates = new List<Vector2Int>();
            int maxOffset = Mathf.CeilToInt(spawnRadius / terrainSize);

            // Collect all coords that need spawning
            for (int dx = -maxOffset; dx <= maxOffset; dx++)
            {
                for (int dz = -maxOffset; dz <= maxOffset; dz++)
                {
                    Vector2Int coord = new Vector2Int(playerCoord.x + dx, playerCoord.y + dz);
                    if (spawnedTerrains.ContainsKey(coord) || pendingCoords.Contains(coord))
                        continue;

                    Vector3 pos = new Vector3(coord.x * terrainSize, 0, coord.y * terrainSize);
                    if (Vector3.Distance(playerPos, pos) <= spawnRadius)
                        candidates.Add(coord);
                }
            }

            if (candidates.Count > 0)
            {
                // Sort by distance to player (closest first)
                candidates.Sort((a, b) =>
                {
                    Vector3 aPos = new Vector3(a.x * terrainSize, 0, a.y * terrainSize);
                    Vector3 bPos = new Vector3(b.x * terrainSize, 0, b.y * terrainSize);
                    return Vector3.Distance(playerPos, aPos).CompareTo(Vector3.Distance(playerPos, bPos));
                });

                // Spawn **only the closest tile** this frame
                Vector2Int nextCoord = candidates[0];
                pendingCoords.Add(nextCoord);

                Vector3 spawnPos = new Vector3(nextCoord.x * terrainSize, 0, nextCoord.y * terrainSize);
                Terrain terrain = SpawnTerrainTile(nextCoord, spawnPos);
                spawnedTerrains[nextCoord] = terrain;

                ApplyMaskToTerrain(terrain);
                pendingCoords.Remove(nextCoord);

                // Wait a tiny bit to throttle FPS (~60)
                if (buildDelay > 0f)
                    yield return new WaitForSeconds(buildDelay);
                else
                    yield return null; // next frame
            }
            else
            {
                // No missing tiles, wait for next frame
                yield return null;
            }
        }
    }

    private Terrain SpawnTerrainTile(Vector2Int coord, Vector3 pos)
    {
        TerrainData terrainData = new TerrainData
        {
            heightmapResolution = 33,
            size = new Vector3(terrainSize, yellowHexGizmo.blackMaskHeight, terrainSize)
        };

        float[,] heights = new float[terrainData.heightmapResolution, terrainData.heightmapResolution];
        terrainData.SetHeights(0, 0, heights);

        GameObject go = Terrain.CreateTerrainGameObject(terrainData);
        go.transform.position = pos;
        go.name = $"HexTerrain_{coord.x}_{coord.y}";
        return go.GetComponent<Terrain>();
    }

    private void ApplyMaskToTerrain(Terrain terrain)
    {
        if (yellowHexGizmo == null || !applyBlackMask)
            return;

        TerrainData data = terrain.terrainData;
        int res = data.heightmapResolution;
        float[,] heights = new float[res, res];

        Vector3 tilePos = terrain.transform.position;
        float maskHeight = yellowHexGizmo.blackMaskHeight;
        float hexRadius = yellowHexGizmo.maskHexRadius;

        List<Vector3[]> blackHexCorners = new List<Vector3[]>();
        float angleOffset = Mathf.Deg2Rad * 30f;

        foreach (var cluster in yellowHexGizmo.clusters)
        {
            foreach (Vector2Int hexCoord in cluster)
            {
                if (!yellowHexGizmo.hexCenters.ContainsKey(hexCoord)) continue;
                Vector3 center = yellowHexGizmo.hexCenters[hexCoord];

                Vector3[] corners = new Vector3[6];
                for (int i = 0; i < 6; i++)
                {
                    float angle = Mathf.Deg2Rad * (60f * i) + angleOffset;
                    corners[i] = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * hexRadius;
                }
                blackHexCorners.Add(corners);
            }
        }

        float slopeDistance = hexRadius * 0.75f;

        for (int x = 0; x < res; x++)
        {
            for (int z = 0; z < res; z++)
            {
                Vector3 local = new Vector3(
                    ((float)x / (res - 1) - 0.5f) * terrainSize,
                    0,
                    ((float)z / (res - 1) - 0.5f) * terrainSize
                );
                Vector3 worldPoint = tilePos + local;

                bool insideAnyHex = false;
                float minEdgeDist = float.MaxValue;

                foreach (var corners in blackHexCorners)
                {
                    if (IsPointInsidePolygon(worldPoint, corners))
                    {
                        insideAnyHex = true;
                        break;
                    }

                    for (int i = 0; i < 6; i++)
                    {
                        float dist = DistancePointToLineSegment(
                            new Vector2(worldPoint.x, worldPoint.z),
                            new Vector2(corners[i].x, corners[i].z),
                            new Vector2(corners[(i + 1) % 6].x, corners[(i + 1) % 6].z)
                        );
                        if (dist < minEdgeDist)
                            minEdgeDist = dist;
                    }
                }

                float height = 0f;
                if (insideAnyHex)
                {
                    height = maskHeight;
                }
                else if (minEdgeDist <= slopeDistance)
                {
                    height = Mathf.Lerp(maskHeight, 0f, minEdgeDist / slopeDistance);
                }

                heights[z, x] = height / maskHeight;
            }
        }

        data.SetHeights(0, 0, heights);
    }

    private bool IsPointInsidePolygon(Vector3 point, Vector3[] polygon)
    {
        int n = polygon.Length;
        bool inside = false;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            Vector3 pi = polygon[i];
            Vector3 pj = polygon[j];
            if (((pi.z > point.z) != (pj.z > point.z)) &&
                (point.x < (pj.x - pi.x) * (point.z - pi.z) / (pj.z - pi.z) + pi.x))
            {
                inside = !inside;
            }
        }
        return inside;
    }

    private float DistancePointToLineSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        Vector2 ap = p - a;
        float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / ab.sqrMagnitude);
        Vector2 closest = a + t * ab;
        return Vector2.Distance(p, closest);
    }
}
