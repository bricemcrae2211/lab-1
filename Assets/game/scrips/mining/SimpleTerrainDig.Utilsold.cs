//using System.Collections.Generic;
//using UnityEditor;
//using UnityEngine;

//public partial class SimpleTerrainDig
//{
//    // Paint and spawn using the hit height with optional snapping and offset
//    void PaintHoleAt(RaycastHit hit)
//    {
//        if (!terrainData) return;

//        ComputeBrushFromPoint(hit.point, out int xStart, out int zStart, out int width, out int height);
//        bool[,] holes = terrainData.GetHoles(xStart, zStart, width, height);

//        bool createdAny = false;
//        for (int z = 0; z < height; z++)
//        {
//            for (int x = 0; x < width; x++)
//            {
//                if (holes[z, x])
//                {
//                    holes[z, x] = false;
//                    createdAny = true;
//                }
//            }
//        }

//        terrainData.SetHoles(xStart, zStart, holes);

//        float topY = ComputeTopYFromHit(hit.point.y);
//        UpdateHighlightPreview(xStart, zStart, width, height, topY);

//        if (createdAny)
//        {
//            SpawnSolidFillMesh(xStart, zStart, width, height);
//            ReconcileAllAdjacency();
//        }
//    }

//    // Highlight only: build a vertical rectangular “beam” over the selected square(s)
//    void UpdateHighlightPreview(int xStart, int zStart, int width, int height, float topY)
//    {
//        if (!terrainData || !currentTerrain) return;

//        ComputeWorldBounds(xStart, zStart, width, height,
//            out float minX, out float maxX, out float minZ, out float maxZ,
//            out float centerX, out float centerZ);

//        EnsureHighlightGO();

//        float bottomY = topY;
//        Mesh beam = BuildConformingWallsMesh(
//            minX, maxX, minZ, maxZ,
//            bottomY, bottomY + Mathf.Max(0.01f, highlightHeight),
//            1, true,
//            buildLeft: true, buildRight: true, buildBack: true, buildFront: true,
//            includeBottom: false
//        );

//        highlightMF.sharedMesh = beam;
//        highlightGO.transform.SetParent(currentTerrain.transform, worldPositionStays: true);
//        highlightGO.transform.position = new Vector3(centerX, bottomY, centerZ);
//        highlightGO.transform.rotation = Quaternion.identity;

//        if (!highlightRenderer.enabled) highlightRenderer.enabled = true;
//    }

//    void HidePreview()
//    {
//        if (highlightRenderer != null) highlightRenderer.enabled = false;
//    }

//    void EnsureHighlightGO()
//    {
//        if (highlightGO != null && highlightMF != null && highlightRenderer != null) return;

//        highlightGO = new GameObject("HolePreviewHighlight");
//        highlightMF = highlightGO.AddComponent<MeshFilter>();
//        highlightRenderer = highlightGO.AddComponent<MeshRenderer>();

//        Material hlMat;
//        if (highlightMaterial != null)
//        {
//            hlMat = highlightRenderer.material = new Material(highlightMaterial);
//        }
//        else
//        {
//            hlMat = new Material(Shader.Find("Standard"));
//            highlightRenderer.material = hlMat;
//        }
//        if (hlMat.HasProperty("_Color"))
//            hlMat.color = highlightTint;

//        if (hlMat.HasProperty("_EmissionColor"))
//        {
//            hlMat.EnableKeyword("_EMISSION");
//            hlMat.SetColor("_EmissionColor", highlightTint * 0.5f);
//        }

//        highlightRenderer.enabled = true;
//    }

//    void SpawnSolidFillMesh(int xStart, int zStart, int width, int height)
//    {
//        if (!terrainData || !currentTerrain) return;

//        ComputeWorldBounds(xStart, zStart, width, height,
//            out float minX, out float maxX, out float minZ, out float maxZ,
//            out float centerX, out float centerZ);

//        float sizeX = Mathf.Max(0f, maxX - minX);
//        float sizeZ = Mathf.Max(0f, maxZ - minZ);
//        if (sizeX <= 0f || sizeZ <= 0f) return;

//        float lowestCornerY = GetLowestCornerWorldY(minX, maxX, minZ, maxZ);
//        float conformingTopBaselineY = Mathf.Floor(lowestCornerY);
//        float bottomY = conformingTopBaselineY - fillDepth;

//        bool buildLeft = FindNeighborLeft(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildRight = FindNeighborRight(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildBack = FindNeighborBack(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildFront = FindNeighborFront(xStart, zStart, width, height, currentTerrain) == null;

//        int segments = Mathf.Max(1, edgeSegmentsPerSide);
//        Mesh solidMesh = BuildConformingWallsMesh(
//            minX, maxX, minZ, maxZ, bottomY, conformingTopBaselineY,
//            segments, false,
//            buildLeft, buildRight, buildBack, buildFront,
//            includeBottom: true
//        );

//        GameObject go = new GameObject($"HoleWalls_{xStart}_{zStart}");
//        go.transform.SetParent(currentTerrain.transform, worldPositionStays: true);
//        go.transform.position = new Vector3(centerX, bottomY, centerZ);
//        go.transform.rotation = Quaternion.identity;

//        var mf = go.AddComponent<MeshFilter>();
//        mf.sharedMesh = solidMesh;

//        var mr = go.AddComponent<MeshRenderer>();
//        var mat = fillMaterial != null ? fillMaterial : new Material(Shader.Find("Standard")) { color = Color.black };
//        mr.sharedMaterial = mat;

//        MeshCollider mc = null;
//        if (addMeshCollider)
//        {
//            mc = go.AddComponent<MeshCollider>();
//            mc.sharedMesh = solidMesh;
//        }

//        var info = go.AddComponent<HoleFillInfo>();
//        info.terrain = currentTerrain;
//        info.xStart = xStart; info.zStart = zStart;
//        info.width = width; info.height = height;
//        info.minX = minX; info.maxX = maxX; info.minZ = minZ; info.maxZ = maxZ;
//        info.bottomY = bottomY; info.topBaselineY = conformingTopBaselineY;
//        info.exactMode = false; info.segments = segments;
//        info.left = buildLeft; info.right = buildRight; info.back = buildBack; info.front = buildFront;
//        info.meshFilter = mf; info.meshCollider = mc;
//        info.hasBottom = true;

//        s_chunks.Add(info);

//        var leftNeighbor = FindNeighborLeft(xStart, zStart, width, height, currentTerrain);
//        if (leftNeighbor != null && leftNeighbor.right) { leftNeighbor.right = false; RebuildChunkMesh(leftNeighbor); }
//        var rightNeighbor = FindNeighborRight(xStart, zStart, width, height, currentTerrain);
//        if (rightNeighbor != null && rightNeighbor.left) { rightNeighbor.left = false; RebuildChunkMesh(rightNeighbor); }
//        var backNeighbor = FindNeighborBack(xStart, zStart, width, height, currentTerrain);
//        if (backNeighbor != null && backNeighbor.front) { backNeighbor.front = false; RebuildChunkMesh(backNeighbor); }
//        var frontNeighbor = FindNeighborFront(xStart, zStart, width, height, currentTerrain);
//        if (frontNeighbor != null && frontNeighbor.back) { frontNeighbor.back = false; RebuildChunkMesh(frontNeighbor); }
//    }

//    // Build walls around the rectangle.
//    Mesh BuildConformingWallsMesh(
//        float minX, float maxX, float minZ, float maxZ,
//        float bottomY, float topBaselineY, int segments, bool exactMode,
//        bool buildLeft, bool buildRight, bool buildBack, bool buildFront,
//        bool includeBottom, bool includeTop = false)
//    {
//        var verts = new List<Vector3>();
//        var norms = new List<Vector3>();
//        var uvs = new List<Vector2>();
//        var tris = new List<int>();

//        float centerX = (minX + maxX) * 0.5f;
//        float centerZ = (minZ + maxZ) * 0.5f;

//        Vector3 pivot = new Vector3(centerX, bottomY, centerZ);

//        float SampleTop(float x, float z)
//        {
//            if (exactMode) return topBaselineY;
//            float h = currentTerrain.SampleHeight(new Vector3(x, 0f, z));
//            return Mathf.Max(h + currentTerrain.transform.position.y, topBaselineY);
//        }

//        void AddWallAlongZ(float xConst, float z0, float z1, Vector3 outwardNormal, bool outwardPositiveX)
//        {
//            int baseIndex = verts.Count;
//            for (int i = 0; i <= segments; i++)
//            {
//                float t = (segments == 0) ? 0f : (float)i / segments;
//                float z = Mathf.Lerp(z0, z1, t);
//                float top = SampleTop(xConst, z);

//                verts.Add(new Vector3(xConst - pivot.x, 0f, z - pivot.z));
//                norms.Add(outwardNormal);
//                uvs.Add(new Vector2(0f, t));

//                verts.Add(new Vector3(xConst - pivot.x, top - bottomY, z - pivot.z));
//                norms.Add(outwardNormal);
//                uvs.Add(new Vector2(1f, t));
//            }

//            for (int i = 0; i < segments; i++)
//            {
//                int v0 = baseIndex + i * 2;
//                int v1 = v0 + 1;
//                int v2 = v0 + 2;
//                int v3 = v2 + 1;

//                if (outwardPositiveX)
//                {
//                    tris.Add(v0); tris.Add(v2); tris.Add(v1);
//                    tris.Add(v2); tris.Add(v3); tris.Add(v1);
//                }
//                else
//                {
//                    tris.Add(v0); tris.Add(v1); tris.Add(v2);
//                    tris.Add(v2); tris.Add(v1); tris.Add(v3);
//                }
//            }
//        }

//        void AddWallAlongX(float zConst, float x0, float x1, Vector3 outwardNormal, bool outwardPositiveZ)
//        {
//            int baseIndex = verts.Count;
//            for (int i = 0; i <= segments; i++)
//            {
//                float t = (segments == 0) ? 0f : (float)i / segments;
//                float x = Mathf.Lerp(x0, x1, t);
//                float top = SampleTop(x, zConst);

//                verts.Add(new Vector3(x - pivot.x, 0f, zConst - pivot.z));
//                norms.Add(outwardNormal);
//                uvs.Add(new Vector2(0f, t));

//                verts.Add(new Vector3(x - pivot.x, top - bottomY, zConst - pivot.z));
//                norms.Add(outwardNormal);
//                uvs.Add(new Vector2(1f, t));
//            }

//            for (int i = 0; i < segments; i++)
//            {
//                int v0 = baseIndex + i * 2;
//                int v1 = v0 + 1;
//                int v2 = v0 + 2;
//                int v3 = v2 + 1;

//                if (outwardPositiveZ)
//                {
//                    tris.Add(v0); tris.Add(v1); tris.Add(v2);
//                    tris.Add(v2); tris.Add(v1); tris.Add(v3);
//                }
//                else
//                {
//                    tris.Add(v0); tris.Add(v2); tris.Add(v1);
//                    tris.Add(v2); tris.Add(v3); tris.Add(v1);
//                }
//            }
//        }

//        if (buildLeft) AddWallAlongZ(minX, minZ, maxZ, Vector3.left, false);
//        if (buildRight) AddWallAlongZ(maxX, minZ, maxZ, Vector3.right, true);
//        if (buildBack) AddWallAlongX(minZ, minX, maxX, Vector3.back, false);
//        if (buildFront) AddWallAlongX(maxZ, minX, maxX, Vector3.forward, true);

//        if (includeBottom)
//        {
//            int b = verts.Count;
//            Vector3 bl = new Vector3(minX - pivot.x, 0f, minZ - pivot.z);
//            Vector3 br = new Vector3(maxX - pivot.x, 0f, minZ - pivot.z);
//            Vector3 tr = new Vector3(maxX - pivot.x, 0f, maxZ - pivot.z);
//            Vector3 tl = new Vector3(minX - pivot.x, 0f, maxZ - pivot.z);

//            verts.Add(bl); norms.Add(Vector3.down); uvs.Add(new Vector2(0, 0));
//            verts.Add(br); norms.Add(Vector3.down); uvs.Add(new Vector2(1, 0));
//            verts.Add(tr); norms.Add(Vector3.down); uvs.Add(new Vector2(1, 1));
//            verts.Add(tl); norms.Add(Vector3.down); uvs.Add(new Vector2(0, 1));

//            tris.Add(b + 0); tris.Add(b + 2); tris.Add(b + 1);
//            tris.Add(b + 0); tris.Add(b + 3); tris.Add(b + 2);
//        }

//        if (includeTop)
//        {
//            int t0 = verts.Count;
//            float yTop = topBaselineY - bottomY;

//            Vector3 tbl = new Vector3(minX - pivot.x, yTop, minZ - pivot.z);
//            Vector3 tbr = new Vector3(maxX - pivot.x, yTop, minZ - pivot.z);
//            Vector3 ttr = new Vector3(maxX - pivot.x, yTop, maxZ - pivot.z);
//            Vector3 ttl = new Vector3(minX - pivot.x, yTop, maxZ - pivot.z);

//            verts.Add(tbl); norms.Add(Vector3.up); uvs.Add(new Vector2(0, 0)); // 0
//            verts.Add(tbr); norms.Add(Vector3.up); uvs.Add(new Vector2(1, 0)); // 1
//            verts.Add(ttr); norms.Add(Vector3.up); uvs.Add(new Vector2(1, 1)); // 2
//            verts.Add(ttl); norms.Add(Vector3.up); uvs.Add(new Vector2(0, 1)); // 3

//            // Flip winding so the top faces upward (front-face)
//            tris.Add(t0 + 0); tris.Add(t0 + 1); tris.Add(t0 + 2);
//            tris.Add(t0 + 0); tris.Add(t0 + 2); tris.Add(t0 + 3);
//        }

//        var mesh = new Mesh { name = exactMode ? "HoleExactWalls" : "HoleConformingWalls" };
//        mesh.SetVertices(verts);
//        mesh.SetNormals(norms);
//        mesh.SetUVs(0, uvs);
//        mesh.SetTriangles(tris, 0);
//        mesh.RecalculateBounds();
//        return mesh;
//    }

//    void OnDisable()
//    {
//        if (highlightGO != null)
//        {
//            if (Application.isPlaying) Destroy(highlightGO);
//            else DestroyImmediate(highlightGO);
//        }
//    }

//    // ---- Shared helpers ----

//    Ray GetAimRay()
//    {
//        if (!playerCamera) return default;
//        if (Cursor.lockState == CursorLockMode.Locked)
//            return playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
//        return playerCamera.ScreenPointToRay(Input.mousePosition);
//    }

//    void ComputeBrushFromPoint(Vector3 worldPoint, out int xStart, out int zStart, out int width, out int height)
//    {
//        int holesRes = terrainData.holesResolution;

//        Vector3 terrainPos = worldPoint - currentTerrain.transform.position;
//        float normX = terrainPos.x / terrainData.size.x;
//        float normZ = terrainPos.z / terrainData.size.z;

//        int px = Mathf.Clamp(Mathf.FloorToInt(normX * holesRes), 0, holesRes - 1);
//        int pz = Mathf.Clamp(Mathf.FloorToInt(normZ * holesRes), 0, holesRes - 1);

//        int half = brushCells / 2;
//        xStart = Mathf.Clamp(px - half, 0, holesRes - 1);
//        zStart = Mathf.Clamp(pz - half, 0, holesRes - 1);
//        width = Mathf.Min(brushCells, holesRes - xStart);
//        height = Mathf.Min(brushCells, holesRes - zStart);
//    }

//    float ComputeTopYFromHit(float hitY)
//    {
//        float y = snapTopToLowerInteger ? Mathf.Floor(hitY) : hitY;
//        y += topExtraOffset;

//        Vector3 terrOrigin = currentTerrain.transform.position;
//        float terrMinY = terrOrigin.y;
//        float terrMaxY = terrOrigin.y + terrainData.size.y;
//        return Mathf.Clamp(y, terrMinY, terrMaxY);
//    }

//    void ComputeWorldBounds(int xStart, int zStart, int width, int height,
//        out float minX, out float maxX, out float minZ, out float maxZ,
//        out float centerX, out float centerZ)
//    {
//        int holesRes = terrainData.holesResolution;
//        Vector3 terrainOrigin = currentTerrain.transform.position;

//        float cellSizeX = terrainData.size.x / holesRes;
//        float cellSizeZ = terrainData.size.z / holesRes;

//        minX = terrainOrigin.x + xStart * cellSizeX;
//        maxX = terrainOrigin.x + (xStart + width) * cellSizeX;

//        minZ = terrainOrigin.z + zStart * cellSizeZ;
//        maxZ = terrainOrigin.z + (zStart + height) * cellSizeZ;

//        float terrMaxX = terrainOrigin.x + terrainData.size.x;
//        float terrMaxZ = terrainOrigin.z + terrainData.size.z;
//        minX = Mathf.Max(minX, terrainOrigin.x);
//        maxX = Mathf.Min(maxX, terrMaxX);
//        minZ = Mathf.Max(minZ, terrainOrigin.z);
//        maxZ = Mathf.Min(maxZ, terrMaxZ);

//        centerX = (minX + maxX) * 0.5f;
//        centerZ = (minZ + maxZ) * 0.5f;
//    }

//    float GetLowestCornerWorldY(float minX, float maxX, float minZ, float maxZ)
//    {
//        float minY = float.PositiveInfinity;
//        Vector3[] corners =
//        {
//            new Vector3(minX, 0f, minZ),
//            new Vector3(maxX, 0f, minZ),
//            new Vector3(maxX, 0f, maxZ),
//            new Vector3(minX, 0f, maxZ)
//        };

//        var terrains = Terrain.activeTerrains;
//        for (int c = 0; c < corners.Length; c++)
//        {
//            Vector3 p = corners[c];
//            bool foundAny = false;
//            float cornerMin = float.PositiveInfinity;

//            for (int i = 0; i < terrains.Length; i++)
//            {
//                Terrain t = terrains[i];
//                if (t == null) continue;

//                Vector3 tp = t.transform.position;
//                Vector3 ts = t.terrainData.size;

//                if (p.x >= tp.x && p.x <= tp.x + ts.x &&
//                    p.z >= tp.z && p.z <= tp.z + ts.z)
//                {
//                    float y = t.SampleHeight(p) + tp.y;
//                    if (y < cornerMin) cornerMin = y;
//                    foundAny = true;
//                }
//            }

//            if (!foundAny && currentTerrain != null)
//            {
//                float y = currentTerrain.SampleHeight(p) + currentTerrain.transform.position.y;
//                cornerMin = y;
//                foundAny = true;
//            }

//            if (foundAny && cornerMin < minY) minY = cornerMin;
//        }

//        if (float.IsInfinity(minY))
//            minY = currentTerrain != null ? currentTerrain.transform.position.y : 0f;

//        return minY;
//    }
//}