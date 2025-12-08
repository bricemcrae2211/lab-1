using UnityEngine;
using System.Collections.Generic;

[ExecuteAlways]
[AddComponentMenu("Grid/Infinite Hex Clusters Static")]
public class InfiniteHexWorld : MonoBehaviour
{
    public MergedHoneycombHexGridCore core;
    public Transform player;

    [Header("Cluster Settings")]
    public long seed = 1337;
    public int minClusterSize = 20;
    public int maxClusterSize = 40;
    public int minDistanceBetweenClusters = 15;

    [Header("Colors")]
    public Color[] clusterColors = new Color[]
    {
        Color.green,
        Color.yellow,
        new Color(1f,0.5f,0f),
        new Color(0.5f,0f,0.5f)
    };

    [Header("Gizmos")]
    public float hexSphereSize = 0.35f;
    public float drawRadius = 50000f;

    [Header("Mask Settings")]
    public float blackMaskHeight = 100f;

    // Expose for other scripts
    public List<List<Vector2Int>> clusters = new List<List<Vector2Int>>();
    private Dictionary<Vector2Int, Color> hexColors = new Dictionary<Vector2Int, Color>();
    private HashSet<Vector2Int> computedHexes = new HashSet<Vector2Int>();

    // Expose maskHexRadius for other scripts
    public float maskHexRadius => core != null ? core.hexRadius : 1f;

    // Expose hexCenters
    public Dictionary<Vector2Int, Vector3> hexCenters => core != null ? core.hexCenters : null;

    private void OnDrawGizmos()
    {
        if (core == null || core.hexCenters == null) return;

        Vector3 playerPos = player != null ? player.position : Vector3.zero;

        // Step 1: Precompute all clusters if not yet computed
        foreach (var kvp in core.hexCenters)
        {
            Vector2Int hex = kvp.Key;
            if (!computedHexes.Contains(hex))
            {
                ComputeCluster(hex);
            }
        }

        // Step 2: Draw all hexes
        foreach (var kvp in core.hexCenters)
        {
            Vector2Int hex = kvp.Key;
            Vector3 pos = kvp.Value;

            // Draw only within draw radius
            if ((pos - playerPos).sqrMagnitude > drawRadius * drawRadius) continue;

            Color color = hexColors.ContainsKey(hex) ? hexColors[hex] : Color.green;
            Gizmos.color = color;
            Gizmos.DrawSphere(pos + Vector3.up * 2f, core.hexRadius * hexSphereSize);

            if (computedHexes.Contains(hex))
            {
                // Draw black mask
                Gizmos.color = Color.black;
                DrawHexGizmo(pos + Vector3.up * blackMaskHeight, core.hexRadius);
            }
        }

        // Step 3: Draw yellow mask only around cluster hulls
        Gizmos.color = Color.yellow;
        foreach (var cluster in clusters)
        {
            HashSet<Vector2Int> hullHexes = GetClusterHull(cluster);
            foreach (var hex in hullHexes)
            {
                if (!core.hexCenters.ContainsKey(hex)) continue;
                Vector3 pos = core.hexCenters[hex];
                DrawHexGizmo(pos, core.hexRadius);
            }
        }
    }

    private void ComputeCluster(Vector2Int hex)
    {
        int hash = HashCoords(hex.x, hex.y, seed);
        System.Random prng = new System.Random(hash);

        if (hash % 100 < 5)
        {
            int clusterSize = prng.Next(minClusterSize, maxClusterSize + 1);
            List<Vector2Int> clusterHexes = GenerateConnectedCluster(hex, clusterSize, prng);

            // Skip if too close to other clusters
            foreach (var existingHex in computedHexes)
            {
                foreach (var h in clusterHexes)
                {
                    if (HexDistance(existingHex, h) < minDistanceBetweenClusters)
                        return;
                }
            }

            // Add hexes
            foreach (var h in clusterHexes)
            {
                computedHexes.Add(h);
                if (!hexColors.ContainsKey(h))
                    hexColors[h] = clusterColors[prng.Next(clusterColors.Length)];
            }

            clusters.Add(clusterHexes);
        }
    }

    private HashSet<Vector2Int> GetClusterHull(List<Vector2Int> cluster)
    {
        HashSet<Vector2Int> hull = new HashSet<Vector2Int>();
        foreach (var hex in cluster)
        {
            foreach (var n in GetNeighbors(hex))
            {
                if (!cluster.Contains(n))
                    hull.Add(n);
            }
        }
        return hull;
    }

    private void DrawHexGizmo(Vector3 center, float radius)
    {
        float angleOffset = Mathf.Deg2Rad * 30f;
        Vector3 prev = center + new Vector3(Mathf.Cos(angleOffset) * radius, 0, Mathf.Sin(angleOffset) * radius);
        for (int i = 1; i <= 6; i++)
        {
            float angle = Mathf.Deg2Rad * (60f * i) + angleOffset;
            Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }

    private List<Vector2Int> GenerateConnectedCluster(Vector2Int center, int totalHexes, System.Random prng)
    {
        List<Vector2Int> cluster = new List<Vector2Int> { center };
        Queue<Vector2Int> frontier = new Queue<Vector2Int>();
        frontier.Enqueue(center);

        while (cluster.Count < totalHexes && frontier.Count > 0)
        {
            Vector2Int current = frontier.Dequeue();
            List<Vector2Int> neighbors = GetNeighbors(current);

            // Shuffle neighbors
            for (int i = neighbors.Count - 1; i > 0; i--)
            {
                int j = prng.Next(i + 1);
                Vector2Int temp = neighbors[i];
                neighbors[i] = neighbors[j];
                neighbors[j] = temp;
            }

            foreach (var n in neighbors)
            {
                if (!cluster.Contains(n))
                {
                    cluster.Add(n);
                    frontier.Enqueue(n);
                    if (cluster.Count >= totalHexes) break;
                }
            }
        }

        return cluster;
    }

    private List<Vector2Int> GetNeighbors(Vector2Int hex)
    {
        int q = hex.x, r = hex.y;
        return new List<Vector2Int>
        {
            new Vector2Int(q+1,r),
            new Vector2Int(q-1,r),
            new Vector2Int(q,r+1),
            new Vector2Int(q,r-1),
            new Vector2Int(q+1,r-1),
            new Vector2Int(q-1,r+1)
        };
    }

    private int HexDistance(Vector2Int a, Vector2Int b)
    {
        int x1 = a.x, z1 = a.y, y1 = -a.x - a.y;
        int x2 = b.x, z2 = b.y, y2 = -b.x - b.y;
        return Mathf.Max(Mathf.Abs(x1 - x2), Mathf.Abs(y1 - y2), Mathf.Abs(z1 - z2));
    }

    private int HashCoords(int x, int y, long seed)
    {
        int h = x * 73856093 ^ y * 19349663 ^ (int)seed;
        return h & 0x7FFFFFFF;
    }
}
