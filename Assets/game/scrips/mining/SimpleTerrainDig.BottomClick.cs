//using UnityEngine;

//public partial class SimpleTerrainDig
//{
//    // Preview over a chunk’s bottom area
//    void ShowBottomClickPreview(HoleFillInfo info)
//    {
//        if (info == null || info.terrain == null) { HidePreview(); return; }
//        currentTerrain = info.terrain;
//        terrainData = currentTerrain.terrainData;

//        // Use the chunk’s XZ and its bottom Y as the preview base
//        UpdateHighlightPreview(info.xStart, info.zStart, info.width, info.height, info.bottomY);
//    }

//    // Spawn a new chunk one level below this chunk and remove this chunk’s bottom face
//    void SpawnBelowFromBottomClick(HoleFillInfo above)
//    {
//        if (above == null || above.terrain == null) return;

//        currentTerrain = above.terrain;
//        terrainData = currentTerrain.terrainData;

//        int xStart = above.xStart;
//        int zStart = above.zStart;
//        int width = above.width;
//        int height = above.height;

//        float minX = above.minX;
//        float maxX = above.maxX;
//        float minZ = above.minZ;
//        float maxZ = above.maxZ;

//        float topBaselineY = above.bottomY;
//        float bottomY = topBaselineY - fillDepth;

//        bool buildLeft = FindNeighborLeft(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildRight = FindNeighborRight(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildBack = FindNeighborBack(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildFront = FindNeighborFront(xStart, zStart, width, height, currentTerrain) == null;

//        Mesh solidMesh = BuildConformingWallsMesh(
//            minX, maxX, minZ, maxZ,
//            bottomY, topBaselineY,
//            1, true,
//            buildLeft, buildRight, buildBack, buildFront,
//            includeBottom: true, includeTop: false
//        );

//        float centerX = (minX + maxX) * 0.5f;
//        float centerZ = (minZ + maxZ) * 0.5f;

//        GameObject go = new GameObject($"HoleWalls_{xStart}_{zStart}_down");
//        go.transform.SetParent(currentTerrain.transform, worldPositionStays: true);
//        go.transform.position = new Vector3(centerX, bottomY, centerZ);
//        go.transform.rotation = Quaternion.identity;

//        var mf = go.AddComponent<MeshFilter>();
//        mf.sharedMesh = solidMesh;

//        var mr = go.AddComponent<MeshRenderer>();
//        var mat = fillMaterial != null
//            ? fillMaterial
//            : new Material(Shader.Find("Standard")) { color = Color.black };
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
//        info.bottomY = bottomY; info.topBaselineY = topBaselineY;
//        info.exactMode = true; info.segments = 1;
//        info.left = buildLeft; info.right = buildRight; info.back = buildBack; info.front = buildFront;
//        info.meshFilter = mf; info.meshCollider = mc;
//        info.hasBottom = true;
//        info.hasTop = false;

//        s_chunks.Add(info);

//        if (above.hasBottom)
//        {
//            above.hasBottom = false;
//            RebuildChunkMesh(above);
//        }

//        var leftNeighbor = FindNeighborLeft(xStart, zStart, width, height, currentTerrain);
//        if (leftNeighbor != null && leftNeighbor.right) { leftNeighbor.right = false; RebuildChunkMesh(leftNeighbor); }
//        var rightNeighbor = FindNeighborRight(xStart, zStart, width, height, currentTerrain);
//        if (rightNeighbor != null && rightNeighbor.left) { rightNeighbor.left = false; RebuildChunkMesh(rightNeighbor); }
//        var backNeighbor = FindNeighborBack(xStart, zStart, width, height, currentTerrain);
//        if (backNeighbor != null && backNeighbor.front) { backNeighbor.front = false; RebuildChunkMesh(backNeighbor); }
//        var frontNeighbor = FindNeighborFront(xStart, zStart, width, height, currentTerrain);
//        if (frontNeighbor != null && frontNeighbor.back) { frontNeighbor.back = false; RebuildChunkMesh(frontNeighbor); }

//        ReconcileAllAdjacency();
//    }
//}