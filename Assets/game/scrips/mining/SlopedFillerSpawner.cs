//using System;
//using System.Collections.Generic;
//using UnityEngine;

///// <summary>
///// Spawns combined filler meshes per Terrain under the player's neighborhood.
///// Produces one merged mesh per Terrain that uses shared grid vertices so there are no seams or visible gaps.
///// </summary>
//[DisallowMultipleComponent]
//public class SlopedFillerSpawner : MonoBehaviour
//{
//    [Header("Center")]
//    public Transform centerTransform;
//    [Min(0)]
//    public int spawnRadiusCells = 5;

//    [Header("Grid")]
//    public float tileSide = 1f;
//    public float blockHeight = 1f;

//    [Header("Subsurface")]
//    public Material subsurfaceMaterial;
//    public float conformPad = 0.002f;
//    [Tooltip("Raise combined mesh by this world-space Y offset (use 1 to move up one unit).")]
//    public float subsurfaceBottomOffset = 1f;

//    [Header("Sampling")]
//    public int terrainSamplesPerAxis = 4;

//    [Header("Update")]
//    public float updateInterval = 0.5f;

//    // bookkeeping
//    readonly Dictionary<string, Transform> _existing = new Dictionary<string, Transform>();
//    readonly HashSet<Mesh> _runtimeMeshes = new HashSet<Mesh>();
//    readonly List<string> _temp = new List<string>();

//    // cache corner heights per terrain node
//    readonly Dictionary<string, float> _cornerHeightCache = new Dictionary<string, float>();

//    float _timer;

//    void Start()
//    {
//        if (centerTransform == null)
//        {
//            var byTag = GameObject.FindGameObjectWithTag("Player");
//            if (byTag != null) centerTransform = byTag.transform;
//            else if (Camera.main != null) centerTransform = Camera.main.transform;
//        }
//    }

//    void Update()
//    {
//        if (!Application.isPlaying) return;
//        _timer += Time.deltaTime;
//        if (_timer >= Mathf.Max(0.01f, updateInterval))
//        {
//            _timer = 0f;
//            RebuildFillers();
//        }
//    }

//    float GetCachedCornerHeight(Terrain t, int nodeX, int nodeZ, float cellSizeX, float cellSizeZ)
//    {
//        if (t == null || t.terrainData == null) return 0f;
//        int tid = t.GetInstanceID();
//        string key = $"{tid}_{nodeX}_{nodeZ}";
//        if (_cornerHeightCache.TryGetValue(key, out var h)) return h;

//        Vector3 tp = t.transform.position;
//        float x = tp.x + nodeX * cellSizeX;
//        float z = tp.z + nodeZ * cellSizeZ;
//        float sampled = t.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
//        _cornerHeightCache[key] = sampled;
//        return sampled;
//    }

//    // Build a single combined mesh (shared vertices) per terrain that covers the requested disk.
//    void RebuildFillers()
//    {
//        if (centerTransform == null) return;

//        Vector3 centerWorld = centerTransform.position;
//        int s = Math.Max(0, spawnRadiusCells);

//        // radius in world units (fills disk of radius s * tileSide)
//        float radiusWorld = s * tileSide;
//        float radiusWorldSq = radiusWorld * radiusWorld;

//        // Map terrains to set of cells to include (cell indices on terrain's grid)
//        var perTerrainCells = new Dictionary<Terrain, HashSet<Vector2Int>>();
//        _cornerHeightCache.Clear();

//        // Iterate each active terrain and compute cell indices that overlap the circle.
//        var terrains = Terrain.activeTerrains;
//        if (terrains != null)
//        {
//            foreach (var terrain in terrains)
//            {
//                if (terrain == null || terrain.terrainData == null) continue;
//                var td = terrain.terrainData;
//                int holesRes = td.holesResolution;
//                if (holesRes <= 0) continue; // nothing to place on

//                Vector3 tp = terrain.transform.position;
//                float terrainMinX = tp.x;
//                float terrainMinZ = tp.z;
//                float terrainMaxX = tp.x + td.size.x;
//                float terrainMaxZ = tp.z + td.size.z;

//                // bounding box of the circle
//                float bboxMinX = centerWorld.x - radiusWorld;
//                float bboxMaxX = centerWorld.x + radiusWorld;
//                float bboxMinZ = centerWorld.z - radiusWorld;
//                float bboxMaxZ = centerWorld.z + radiusWorld;

//                // early-out if terrain does not intersect bounding box
//                if (bboxMaxX < terrainMinX || bboxMinX > terrainMaxX || bboxMaxZ < terrainMinZ || bboxMinZ > terrainMaxZ)
//                    continue;

//                float cellSizeX = td.size.x / holesRes;
//                float cellSizeZ = td.size.z / holesRes;

//                // compute index range inside terrain that covers the circle bbox
//                int minCellX = Mathf.Clamp(Mathf.FloorToInt((bboxMinX - tp.x) / cellSizeX), 0, holesRes - 1);
//                int maxCellX = Mathf.Clamp(Mathf.FloorToInt((bboxMaxX - tp.x) / cellSizeX), 0, holesRes - 1);
//                int minCellZ = Mathf.Clamp(Mathf.FloorToInt((bboxMinZ - tp.z) / cellSizeZ), 0, holesRes - 1);
//                int maxCellZ = Mathf.Clamp(Mathf.FloorToInt((bboxMaxZ - tp.z) / cellSizeZ), 0, holesRes - 1);

//                var set = new HashSet<Vector2Int>();

//                for (int cz = minCellZ; cz <= maxCellZ; cz++)
//                {
//                    for (int cx = minCellX; cx <= maxCellX; cx++)
//                    {
//                        // world cell bounds for this terrain cell
//                        float minX = tp.x + cx * cellSizeX;
//                        float maxX = minX + cellSizeX;
//                        float minZ = tp.z + cz * cellSizeZ;
//                        float maxZ = minZ + cellSizeZ;

//                        // square-vs-circle overlap: closest point on cell square to circle center
//                        float closestX = Mathf.Clamp(centerWorld.x, minX, maxX);
//                        float closestZ = Mathf.Clamp(centerWorld.z, minZ, maxZ);
//                        float dx = closestX - centerWorld.x;
//                        float dz = closestZ - centerWorld.z;
//                        if (dx * dx + dz * dz <= radiusWorldSq)
//                        {
//                            set.Add(new Vector2Int(cx, cz));
//                        }
//                    }
//                }

//                if (set.Count > 0) perTerrainCells[terrain] = set;
//            }
//        }

//        // Destroy any previous generated combined roots
//        foreach (var kv in _existing)
//        {
//            if (kv.Value != null)
//            {
//                if (Application.isPlaying) Destroy(kv.Value.gameObject); else DestroyImmediate(kv.Value.gameObject);
//            }
//        }
//        _existing.Clear();

//        // For each terrain, build one combined mesh using shared vertices grid
//        foreach (var kv in perTerrainCells)
//        {
//            Terrain terrain = kv.Key;
//            var cells = kv.Value;
//            if (cells.Count == 0) continue;

//            var td = terrain.terrainData;
//            float cellSizeX = td.size.x / td.holesResolution;
//            float cellSizeZ = td.size.z / td.holesResolution;
//            Vector3 terrainPos = terrain.transform.position;

//            // determine grid bounds (cells are integer cell indices)
//            int minCellX = int.MaxValue, maxCellX = int.MinValue, minCellZ = int.MaxValue, maxCellZ = int.MinValue;
//            foreach (var c in cells)
//            {
//                if (c.x < minCellX) minCellX = c.x;
//                if (c.x > maxCellX) maxCellX = c.x;
//                if (c.y < minCellZ) minCellZ = c.y;
//                if (c.y > maxCellZ) maxCellZ = c.y;
//            }

//            int cellsX = maxCellX - minCellX + 1;
//            int cellsZ = maxCellZ - minCellZ + 1;
//            int nodesX = cellsX + 1;
//            int nodesZ = cellsZ + 1;

//            // sample top heights for all nodes (shared vertices)
//            var topHeights = new float[nodesZ, nodesX];
//            for (int nz = 0; nz < nodesZ; nz++)
//            {
//                for (int nx = 0; nx < nodesX; nx++)
//                {
//                    int nodeCellX = minCellX + nx;
//                    int nodeCellZ = minCellZ + nz;
//                    float worldX = terrainPos.x + nodeCellX * cellSizeX;
//                    float worldZ = terrainPos.z + nodeCellZ * cellSizeZ;
//                    float sampled = terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + terrainPos.y;
//                    topHeights[nz, nx] = sampled;
//                }
//            }

//            // Build geometry (shared-grid top, bottom, and skirts) - same as previous implementation
//            var verts = new List<Vector3>();
//            var tris = new List<int>();
//            var uvs = new List<Vector2>();

//            // local positions relative to terrain transform
//            for (int nz = 0; nz < nodesZ; nz++)
//            {
//                for (int nx = 0; nx < nodesX; nx++)
//                {
//                    float worldX = terrainPos.x + (minCellX + nx) * cellSizeX;
//                    float worldZ = terrainPos.z + (minCellZ + nz) * cellSizeZ;
//                    float worldY = topHeights[nz, nx];
//                    verts.Add(new Vector3(worldX - terrainPos.x, worldY - terrainPos.y, worldZ - terrainPos.z));
//                    uvs.Add(new Vector2((float)nx / (nodesX - 1), (float)nz / (nodesZ - 1)));
//                }
//            }

//            // top triangles for included cells
//            for (int cz = 0; cz < cellsZ; cz++)
//            {
//                for (int cx = 0; cx < cellsX; cx++)
//                {
//                    int cellIdxX = minCellX + cx;
//                    int cellIdxZ = minCellZ + cz;
//                    if (!cells.Contains(new Vector2Int(cellIdxX, cellIdxZ))) continue;

//                    int v00 = cz * nodesX + cx;
//                    int v10 = v00 + 1;
//                    int v01 = (cz + 1) * nodesX + cx;
//                    int v11 = v01 + 1;

//                    tris.Add(v00); tris.Add(v01); tris.Add(v11);
//                    tris.Add(v00); tris.Add(v11); tris.Add(v10);
//                }
//            }

//            // bottom vertices
//            float bottomWorldOffset = blockHeight;
//            int topVertexCount = verts.Count;
//            for (int i = 0; i < topVertexCount; i++)
//            {
//                Vector3 v = verts[i];
//                verts.Add(new Vector3(v.x, v.y - bottomWorldOffset, v.z));
//                uvs.Add(new Vector2(uvs[i].x, 0f));
//            }

//            int bottomStart = topVertexCount;
//            // bottom triangles
//            for (int cz = 0; cz < cellsZ; cz++)
//            {
//                for (int cx = 0; cx < cellsX; cx++)
//                {
//                    int cellIdxX = minCellX + cx;
//                    int cellIdxZ = minCellZ + cz;
//                    if (!cells.Contains(new Vector2Int(cellIdxX, cellIdxZ))) continue;

//                    int v00 = cz * nodesX + cx;
//                    int v10 = v00 + 1;
//                    int v01 = (cz + 1) * nodesX + cx;
//                    int v11 = v01 + 1;

//                    int b00 = bottomStart + v00;
//                    int b10 = bottomStart + v10;
//                    int b01 = bottomStart + v01;
//                    int b11 = bottomStart + v11;

//                    tris.Add(b00); tris.Add(b11); tris.Add(b01);
//                    tris.Add(b00); tris.Add(b10); tris.Add(b11);
//                }
//            }

//            // perimeter skirt (walls)
//            Action<int, int, int, int> addWallQuad = (topA, topB, bottomB, bottomA) =>
//            {
//                tris.Add(topA); tris.Add(topB); tris.Add(bottomB);
//                tris.Add(topA); tris.Add(bottomB); tris.Add(bottomA);
//            };

//            bool HasCell(int cx, int cz) => cells.Contains(new Vector2Int(cx, cz));

//            // left/right edges
//            for (int cz = 0; cz < cellsZ; cz++)
//            {
//                int worldCellZ = minCellZ + cz;
//                int cxLeft = minCellX;
//                if (!HasCell(cxLeft - 1, worldCellZ))
//                {
//                    int nx = 0;
//                    int vTop0 = cz * nodesX + nx;
//                    int vTop1 = (cz + 1) * nodesX + nx;
//                    int vBot0 = bottomStart + vTop0;
//                    int vBot1 = bottomStart + vTop1;
//                    addWallQuad(vTop0, vTop1, vBot1, vBot0);
//                }

//                int cxRight = maxCellX;
//                if (!HasCell(cxRight + 1, worldCellZ))
//                {
//                    int nxr = nodesX - 1;
//                    int vTop0 = cz * nodesX + nxr;
//                    int vTop1 = (cz + 1) * nodesX + nxr;
//                    int vBot0 = bottomStart + vTop0;
//                    int vBot1 = bottomStart + vTop1;
//                    addWallQuad(vTop1, vTop0, vBot0, vBot1);
//                }
//            }

//            // front/back edges
//            for (int cx = 0; cx < cellsX; cx++)
//            {
//                int worldCellX = minCellX + cx;
//                int czBack = minCellZ;
//                if (!HasCell(worldCellX, czBack - 1))
//                {
//                    int vTop0 = 0 * nodesX + cx;
//                    int vTop1 = 0 * nodesX + (cx + 1);
//                    int vBot0 = bottomStart + vTop0;
//                    int vBot1 = bottomStart + vTop1;
//                    addWallQuad(vTop1, vTop0, vBot0, vBot1);
//                }

//                int czFront = maxCellZ;
//                if (!HasCell(worldCellX, czFront + 1))
//                {
//                    int nzr = nodesZ - 1;
//                    int vTop0 = nzr * nodesX + cx;
//                    int vTop1 = nzr * nodesX + (cx + 1);
//                    int vBot0 = bottomStart + vTop0;
//                    int vBot1 = bottomStart + vTop1;
//                    addWallQuad(vTop0, vTop1, vBot1, vBot0);
//                }
//            }

//            // Create mesh
//            var mesh = new Mesh();
//            mesh.name = $"CombinedFillers_{terrain.name}";
//            mesh.SetVertices(verts);
//            mesh.SetUVs(0, uvs);
//            mesh.SetTriangles(tris, 0);
//            mesh.RecalculateBounds();
//            mesh.RecalculateNormals();

//            // Create GameObject parent for this terrain's combined mesh
//            var go = new GameObject($"SurfaceBlocks_Combined_{terrain.name}");
//            go.transform.SetParent(terrain.transform, worldPositionStays: false);
//            go.transform.localPosition = Vector3.zero;
//            go.transform.localRotation = Quaternion.identity;
//            go.transform.localScale = Vector3.one;

//            var mf = go.AddComponent<MeshFilter>();
//            var mr = go.AddComponent<MeshRenderer>();
//            mf.sharedMesh = mesh;
//            if (subsurfaceMaterial != null) mr.sharedMaterial = subsurfaceMaterial;
//            else { var mat = new Material(Shader.Find("Standard")); mat.color = Color.gray; mr.sharedMaterial = mat; }

//            var bc = go.AddComponent<BoxCollider>();
//            var bounds = mesh.bounds;
//            bc.center = bounds.center;
//            bc.size = bounds.size;

//            _existing[$"Combined_{terrain.GetInstanceID()}"] = go.transform;
//            if (!_runtimeMeshes.Contains(mesh)) _runtimeMeshes.Add(mesh);
//        }
//    }

//    // helper to find the terrain containing X/Z
//    Terrain FindTerrainAtPosition(Vector3 worldPos)
//    {
//        var terrains = Terrain.activeTerrains;
//        if (terrains == null) return null;
//        foreach (var t in terrains)
//        {
//            if (t == null || t.terrainData == null) continue;
//            Vector3 tp = t.transform.position;
//            var td = t.terrainData;
//            if (worldPos.x >= tp.x && worldPos.x <= tp.x + td.size.x &&
//                worldPos.z >= tp.z && worldPos.z <= tp.z + td.size.z)
//                return t;
//        }
//        return null;
//    }

//    void ComputeCellFromPoint(Terrain t, Vector3 worldPoint, out int cellX, out int cellZ,
//        out float minX, out float maxX, out float minZ, out float maxZ)
//    {
//        cellX = cellZ = 0;
//        minX = maxX = minZ = maxZ = 0f;
//        if (t == null || t.terrainData == null) return;

//        var td = t.terrainData;
//        int holesRes = td.holesResolution;
//        if (holesRes <= 0) return;

//        Vector3 relative = worldPoint - t.transform.position;
//        float nx = Mathf.Clamp01(relative.x / td.size.x);
//        float nz = Mathf.Clamp01(relative.z / td.size.z);
//        int px = Mathf.Clamp(Mathf.FloorToInt(nx * holesRes), 0, holesRes - 1);
//        int pz = Mathf.Clamp(Mathf.FloorToInt(nz * holesRes), 0, holesRes - 1);

//        float cellSizeX = td.size.x / holesRes;
//        float cellSizeZ = td.size.z / holesRes;

//        minX = t.transform.position.x + px * cellSizeX;
//        maxX = minX + cellSizeX;
//        minZ = t.transform.position.z + pz * cellSizeZ;
//        maxZ = minZ + cellSizeZ;

//        cellX = px; cellZ = pz;
//    }
//}