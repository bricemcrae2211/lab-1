using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// ///////////////////////// you can not touch this code /////////////////////////
/// </summary>
[ExecuteAlways]
[AddComponentMenu("Grid/Merged Honeycomb Hex Grid Core")]
public class MergedHoneycombHexGridCore : MonoBehaviour
{
    public float hexRadius = 2000f;
    public Transform player;
    public float spawnRadius = 50000f; // radius around player to spawn
    public float despawnMargin = 10000f; // extra distance beyond spawnRadius to remove hexes

    [Header("Hex Center Visualization")]
    public bool showHexCenters = true;
    public float centerSphereSize = 0.3f;
    public Color centerColor = Color.red;

    [HideInInspector] public List<Vector3> vertices = new List<Vector3>();
    [HideInInspector] public HashSet<Edge> edges = new HashSet<Edge>();
    [HideInInspector] public Dictionary<Vector3, int> vertexLookup = new Dictionary<Vector3, int>(new Vector3Comparer());
    public List<List<Vector3>> allHexes = new List<List<Vector3>>();

    private Dictionary<Vector2Int, List<Vector3>> hexDict = new Dictionary<Vector2Int, List<Vector3>>();

    // <-- NEW: Expose hex centers for other scripts
    public Dictionary<Vector2Int, Vector3> hexCenters { get; private set; } = new Dictionary<Vector2Int, Vector3>();

    private void Update()
    {
        if (player == null) return;
        SpawnAroundPlayer();
        DespawnFarHexes();
    }

    private void SpawnAroundPlayer()
    {
        float hexWidth = Mathf.Sqrt(3f) * hexRadius;
        float hexHeight = 2f * hexRadius;
        float vertDist = 0.75f * hexHeight;

        Vector3 playerPos = player.position;

        // Determine player's current hex coordinates
        int playerQ = Mathf.RoundToInt(playerPos.x / hexWidth);
        int playerR = Mathf.RoundToInt(playerPos.z / vertDist);

        int maxCols = Mathf.CeilToInt(spawnRadius / hexWidth);
        int maxRows = Mathf.CeilToInt(spawnRadius / vertDist);

        for (int rOffset = -maxRows; rOffset <= maxRows; rOffset++)
        {
            int r = playerR + rOffset;
            float z = r * vertDist;
            float rowOffset = (r % 2 == 0) ? 0f : hexWidth / 2f;

            for (int qOffset = -maxCols; qOffset <= maxCols; qOffset++)
            {
                int q = playerQ + qOffset;
                float x = q * hexWidth + rowOffset;
                Vector3 hexCenter = new Vector3(x, 0, z);

                // Only spawn hexes inside circular radius
                if (Vector3.Distance(hexCenter, playerPos) <= spawnRadius)
                {
                    Vector2Int hexCoord = new Vector2Int(q, r);
                    if (!hexDict.ContainsKey(hexCoord))
                    {
                        List<Vector3> hexVerts = CreateHexVertices(hexCenter, 30f);
                        allHexes.Add(hexVerts);
                        hexDict[hexCoord] = hexVerts;

                        // <-- NEW: Add center
                        hexCenters[hexCoord] = hexCenter;
                    }
                }
            }
        }
    }

    private List<Vector3> CreateHexVertices(Vector3 center, float rotation)
    {
        Vector3[] hexVerts = new Vector3[6];

        for (int i = 0; i < 6; i++)
        {
            float angle = Mathf.Deg2Rad * (60f * i + rotation);
            Vector3 v = center + new Vector3(Mathf.Cos(angle) * hexRadius, 0, Mathf.Sin(angle) * hexRadius);

            if (!vertexLookup.ContainsKey(v))
            {
                vertexLookup[v] = vertices.Count;
                vertices.Add(v);
            }

            hexVerts[i] = v;
        }

        for (int i = 0; i < 6; i++)
        {
            int a = vertexLookup[hexVerts[i]];
            int b = vertexLookup[hexVerts[(i + 1) % 6]];
            edges.Add(new Edge(a, b));
        }

        return new List<Vector3>(hexVerts);
    }

    private void DespawnFarHexes()
    {
        Vector3 playerPos = player.position;
        List<Vector2Int> toRemove = new List<Vector2Int>();

        foreach (var kvp in hexDict)
        {
            // Calculate center of hex
            Vector3 center = Vector3.zero;
            foreach (var v in kvp.Value) center += v;
            center /= kvp.Value.Count;

            if (Vector3.Distance(center, playerPos) > spawnRadius + despawnMargin)
                toRemove.Add(kvp.Key);
        }

        // Remove far hexes
        foreach (var coord in toRemove)
        {
            List<Vector3> verts = hexDict[coord];
            allHexes.Remove(verts);

            foreach (var v in verts)
            {
                vertexLookup.Remove(v);
            }

            hexDict.Remove(coord);

            // <-- NEW: Remove center
            hexCenters.Remove(coord);
        }
    }

    private void OnDrawGizmos()
    {
        if (!showHexCenters) return;

        Gizmos.color = centerColor;
        foreach (var hex in allHexes)
        {
            Vector3 center = Vector3.zero;
            foreach (var v in hex) center += v;
            center /= hex.Count;
            Gizmos.DrawSphere(center, hexRadius * centerSphereSize);
        }

        Gizmos.color = Color.gray;
        foreach (var e in edges)
        {
            Gizmos.DrawLine(vertices[e.a], vertices[e.b]);
        }
    }

    public struct Edge
    {
        public int a, b;
        public Edge(int a, int b) => (this.a, this.b) = (Mathf.Min(a, b), Mathf.Max(a, b));
        public override bool Equals(object obj) => obj is Edge e && a == e.a && b == e.b;
        public override int GetHashCode() => a.GetHashCode() ^ b.GetHashCode();
    }

    private class Vector3Comparer : IEqualityComparer<Vector3>
    {
        private const float eps = 0.01f;
        public bool Equals(Vector3 a, Vector3 b) => Vector3.SqrMagnitude(a - b) < eps * eps;
        public int GetHashCode(Vector3 v) => v.GetHashCode();
    }
}
