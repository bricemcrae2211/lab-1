//using UnityEngine;
//using System.Collections.Generic;

//[ExecuteAlways]
//[AddComponentMenu("Grid/Gray Hex with Green Star and Yellow Edges")]
//public class GrayHexWithGreenStarYellowEdgesGizmo : MonoBehaviour
//{
//    public MergedHoneycombHexGridCore gridCore;
//    public Color edgeColor = Color.gray;
//    public Color greenCenterColor = Color.green;
//    public Color yellowEdgeColor = Color.yellow;
//    public float greenSphereSize = 0.3f;

//    [Header("Deterministic Seed for Green Hex Selection")]
//    public int seed = 12345;
//    public int clusterCount = 5;
//    public int minHexesPerCluster = 5;
//    public int maxHexesPerCluster = 10;

//    public List<Vector3> hexCenters = new List<Vector3>();
//    public List<List<int>> clusters = new List<List<int>>();

//    #region Movable Yellow Mask
//    [Header("Yellow Mask Settings")]
//    public bool showYellowMask = true;
//    public Vector3 yellowMaskPosition = Vector3.zero;
//    public float yellowMaskRadius = 1f;
//    #endregion

//    #region Movable Mask Points
//    [Header("Movable Yellow Mask Points")]
//    public int maskPointsPerHex = 100;
//    public float maskPointSize = 0.05f;
//    #endregion

//    #region Black Mask (Connected Hex)
//    [Header("Black Mask Settings")]
//    public bool showBlackMask = true;
//    public float blackMaskHeight = 100f;
//    public Color blackMaskColor = Color.black;
//    #endregion

//    private HashSet<int> blackHexes = new HashSet<int>();
//    private HashSet<int> yellowHexes = new HashSet<int>();

//    private void OnValidate()
//    {
//        if (gridCore == null) return;
//        BuildHexCenters();
//        BuildClusters();
//    }

//    private void BuildHexCenters()
//    {
//        hexCenters.Clear();
//        if (gridCore == null) return;

//        float hexWidth = Mathf.Sqrt(3f) * gridCore.hexRadius;
//        float hexHeight = 2f * gridCore.hexRadius;
//        float vertDist = 0.75f * hexHeight;

//        int cols = Mathf.CeilToInt(gridCore.spawnRadius / hexWidth);
//        int rows = Mathf.CeilToInt(gridCore.spawnRadius / vertDist);

//        for (int r = -rows; r <= rows; r++)
//        {
//            float z = r * vertDist;
//            float rowOffset = (r % 2 == 0) ? 0f : hexWidth / 2f;

//            for (int q = -cols; q <= cols; q++)
//            {
//                float x = q * hexWidth + rowOffset;
//                Vector3 pos = new Vector3(x, 0f, z);

//                if (new Vector2(pos.x, pos.z).magnitude <= gridCore.spawnRadius)
//                {
//                    hexCenters.Add(pos);
//                }
//            }
//        }
//    }

//    private void BuildClusters()
//    {
//        clusters.Clear();
//        clusters.Capacity = clusterCount;
//        blackHexes.Clear();
//        yellowHexes.Clear();

//        System.Random rng = new System.Random(seed);
//        HashSet<int> usedIndices = new HashSet<int>();

//        // Build black clusters
//        for (int c = 0; c < clusterCount; c++)
//        {
//            List<int> cluster = new List<int>();
//            List<int> available = new List<int>();
//            for (int i = 0; i < hexCenters.Count; i++)
//                if (!usedIndices.Contains(i)) available.Add(i);

//            if (available.Count == 0) break;

//            int startIndex = available[rng.Next(available.Count)];
//            cluster.Add(startIndex);
//            usedIndices.Add(startIndex);
//            blackHexes.Add(startIndex);

//            int hexesInCluster = rng.Next(minHexesPerCluster, maxHexesPerCluster + 1);

//            for (int i = 1; i < hexesInCluster; i++)
//            {
//                List<int> possibleNext = new List<int>();
//                foreach (int idx in available)
//                {
//                    if (usedIndices.Contains(idx)) continue;
//                    foreach (int existing in cluster)
//                    {
//                        float d = Vector3.Distance(hexCenters[idx], hexCenters[existing]);
//                        if (d <= gridCore.hexRadius * 2.1f)
//                        {
//                            possibleNext.Add(idx);
//                            break;
//                        }
//                    }
//                }
//                if (possibleNext.Count == 0) break;
//                int nextIndex = possibleNext[rng.Next(possibleNext.Count)];
//                cluster.Add(nextIndex);
//                usedIndices.Add(nextIndex);
//                blackHexes.Add(nextIndex);
//            }
//            clusters.Add(cluster);
//        }

//        // Build yellow surrounding hexes
//        for (int i = 0; i < hexCenters.Count; i++)
//        {
//            if (blackHexes.Contains(i)) continue;

//            foreach (int b in blackHexes)
//            {
//                float d = Vector3.Distance(hexCenters[i], hexCenters[b]);
//                if (d > gridCore.hexRadius && d <= gridCore.hexRadius * 2.1f)
//                {
//                    yellowHexes.Add(i);
//                    break;
//                }
//            }
//        }
//    }

//    private void OnDrawGizmos()
//    {
//        if (gridCore == null || hexCenters.Count == 0) return;

//        // Draw black mask clusters
//        if (showBlackMask)
//        {
//            Gizmos.color = blackMaskColor;
//            DrawHexes(blackHexes, gridCore.hexRadius, blackMaskHeight);
//        }

//        // Draw yellow surrounding hexes
//        Gizmos.color = yellowEdgeColor;
//        DrawHexes(yellowHexes, gridCore.hexRadius, 0f);

//        // Draw green centers inside black hexes
//        Gizmos.color = greenCenterColor;
//        foreach (var idx in blackHexes)
//        {
//            Gizmos.DrawSphere(hexCenters[idx], gridCore.hexRadius * greenSphereSize);
//        }

//        // Draw gray edges
//        Gizmos.color = edgeColor;
//        foreach (var edge in gridCore.edges)
//            Gizmos.DrawLine(gridCore.vertices[edge.a], gridCore.vertices[edge.b]);

//        // Draw movable yellow mask
//        if (showYellowMask)
//        {
//            Gizmos.color = new Color(1f, 1f, 0f, 0.3f);
//            Gizmos.DrawSphere(yellowMaskPosition, yellowMaskRadius);
//        }

//        // Draw yellow mask points around clusters
//        DrawYellowMaskPoints();
//    }

//    private void DrawHexes(HashSet<int> hexSet, float radius, float heightOffset)
//    {
//        float angleOffset = Mathf.Deg2Rad * 30f;
//        foreach (var idx in hexSet)
//        {
//            Vector3 center = hexCenters[idx] + Vector3.up * heightOffset;
//            Vector3[] verts = new Vector3[6];

//            for (int i = 0; i < 6; i++)
//            {
//                float angle = 60f * i * Mathf.Deg2Rad + angleOffset;
//                verts[i] = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
//            }

//            for (int i = 0; i < 6; i++)
//                Gizmos.DrawLine(verts[i], verts[(i + 1) % 6]);
//        }
//    }

//    private void DrawYellowMaskPoints()
//    {
//        if (gridCore == null) return;

//        foreach (var idx in yellowHexes)
//        {
//            Vector3 center = hexCenters[idx];
//            for (int i = 0; i < maskPointsPerHex; i++)
//            {
//                float angle = Random.Range(0f, Mathf.PI * 2f);
//                float radius = Random.Range(0f, gridCore.hexRadius * 0.95f);
//                Vector3 pointPos = center + new Vector3(Mathf.Cos(angle) * radius, 0, Mathf.Sin(angle) * radius);
//                Gizmos.color = new Color(1f, 1f, 0f, 0.8f);
//                Gizmos.DrawSphere(pointPos, maskPointSize);
//            }
//        }
//    }
//}
