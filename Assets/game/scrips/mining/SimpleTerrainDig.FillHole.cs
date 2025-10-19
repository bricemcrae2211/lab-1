//using UnityEngine;

//public partial class SimpleTerrainDig
//{
//    // Spawn a closed segment (with top) into the hole you're aiming at.
//    // Returns the created chunk info or null if nothing was placed.
//    public HoleFillInfo FillHoleUnderAim()
//    {
//        if (!playerCamera) return null;

//        // Ray from your existing aim
//        Ray ray = GetAimRay();
//        if (!Physics.Raycast(ray, out RaycastHit hit))
//            return null;

//        // Accept hits on terrain or any child of a chunk, but place on that terrain grid.
//        Terrain t = hit.collider.GetComponent<Terrain>();
//        HoleFillInfo hitChunk = null;
//        if (!t)
//        {
//            hitChunk = hit.collider.GetComponentInParent<HoleFillInfo>();
//            if (hitChunk == null || hitChunk.terrain == null)
//                return null;
//            t = hitChunk.terrain;
//        }

//        // Range check to match your tool behavior
//        Transform origin = player ? player : playerCamera.transform;
//        if (origin && Vector3.Distance(origin.position, hit.point) > maxDigDistance)
//            return null;

//        currentTerrain = t;
//        terrainData = currentTerrain.terrainData;

//        // Determine the brush rect at the hit point
//        ComputeBrushFromPoint(hit.point, out int xStart, out int zStart, out int width, out int height);

//        // Ensure we’re actually targeting a hole area (at least one cell carved)
//        bool[,] holes = terrainData.GetHoles(xStart, zStart, width, height);
//        bool anyCarved = false;
//        for (int z = 0; z < height && !anyCarved; z++)
//            for (int x = 0; x < width && !anyCarved; x++)
//                if (!holes[z, x]) anyCarved = true;

//        if (!anyCarved)
//            return null; // nothing carved here, skip

//        // Compute world bounds for the brush
//        ComputeWorldBounds(
//            xStart, zStart, width, height,
//            out float minX, out float maxX, out float minZ, out float maxZ,
//            out float centerX, out float centerZ);

//        // Try to match Y from an overlapping chunk if possible
//        float bottomY, topBaselineY;
//        if (TryGetReferenceYForBrush(currentTerrain, xStart, zStart, width, height, out float refBottom, out float refTop))
//        {
//            bottomY = refBottom;
//            topBaselineY = refTop;
//        }
//        else
//        {
//            // Fallback: sample terrain around perimeter for a reasonable top, then use fillDepth for bottom
//            float y0 = currentTerrain.SampleHeight(new Vector3(minX, 0f, minZ)) + currentTerrain.transform.position.y;
//            float y1 = currentTerrain.SampleHeight(new Vector3(minX, 0f, maxZ)) + currentTerrain.transform.position.y;
//            float y2 = currentTerrain.SampleHeight(new Vector3(maxX, 0f, minZ)) + currentTerrain.transform.position.y;
//            float y3 = currentTerrain.SampleHeight(new Vector3(maxX, 0f, maxZ)) + currentTerrain.transform.position.y;
//            topBaselineY = Mathf.Min(Mathf.Min(y0, y1), Mathf.Min(y2, y3));
//            bottomY = topBaselineY - Mathf.Max(1f, fillDepth);
//        }

//        // Build walls only where no neighbor already exists. Closed from above and below.
//        bool buildLeft  = FindNeighborLeft (xStart, zStart, width, height, currentTerrain) == null;
//        bool buildRight = FindNeighborRight(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildBack  = FindNeighborBack (xStart, zStart, width, height, currentTerrain) == null;
//        bool buildFront = FindNeighborFront(xStart, zStart, width, height, currentTerrain) == null;

//        int segments = Mathf.Max(1, edgeSegmentsPerSide);
//        bool exactMode = false;     // conform edges to terrain
//        bool includeTop = true;     // closed from above
//        bool includeBottom = true;  // keep floor

//        Mesh mesh = BuildConformingWallsMesh(
//            minX, maxX, minZ, maxZ,
//            bottomY, topBaselineY,
//            segments, exactMode,
//            buildLeft, buildRight, buildBack, buildFront,
//            includeBottom: includeBottom, includeTop: includeTop
//        );

//        GameObject go = new GameObject($"HoleWalls_{xStart}_{zStart}_closed");
//        go.transform.SetParent(currentTerrain.transform, worldPositionStays: true);
//        go.transform.position = new Vector3(centerX, bottomY, centerZ);
//        go.transform.rotation = Quaternion.identity;

//        var mf = go.AddComponent<MeshFilter>();
//        mf.sharedMesh = mesh;

//        var mr = go.AddComponent<MeshRenderer>();
//        var mat = fillMaterial != null ? fillMaterial : new Material(Shader.Find("Standard")) { color = Color.black };
//        mr.sharedMaterial = mat;

//        MeshCollider mc = null;
//        if (addMeshCollider)
//        {
//            mc = go.AddComponent<MeshCollider>();
//            mc.sharedMesh = mesh;
//        }

//        var info = go.AddComponent<HoleFillInfo>();
//        info.terrain = currentTerrain;
//        info.xStart = xStart; info.zStart = zStart;
//        info.width = width; info.height = height;
//        info.minX = minX; info.maxX = maxX; info.minZ = minZ; info.maxZ = maxZ;
//        info.bottomY = bottomY; info.topBaselineY = topBaselineY;
//        info.exactMode = exactMode; info.segments = segments;
//        info.left = buildLeft; info.right = buildRight; info.back = buildBack; info.front = buildFront;
//        info.meshFilter = mf; info.meshCollider = mc;
//        info.hasBottom = includeBottom; info.hasTop = includeTop;

//        s_chunks.Add(info);

//        // Let adjacency clean up any overlaps or half-walls
//        ReconcileAllAdjacency();

//        return info;
//    }

//    // Try to find an overlapping chunk to copy its Y range (best visual continuity)
//    bool TryGetReferenceYForBrush(Terrain terrain, int xStart, int zStart, int width, int height,
//        out float bottomY, out float topBaselineY)
//    {
//        bottomY = 0f; topBaselineY = 0f;
//        if (s_chunks == null) return false;

//        int x0 = xStart, x1 = xStart + width;
//        int z0 = zStart, z1 = zStart + height;

//        HoleFillInfo best = null;
//        int bestOverlap = 0;

//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var c = s_chunks[i];
//            if (c == null || c.terrain != terrain) continue;

//            int cx0 = c.xStart, cx1 = c.xStart + c.width;
//            int cz0 = c.zStart, cz1 = c.zStart + c.height;

//            int ox = Mathf.Max(0, Mathf.Min(x1, cx1) - Mathf.Max(x0, cx0));
//            int oz = Mathf.Max(0, Mathf.Min(z1, cz1) - Mathf.Max(z0, cz0));
//            int area = ox * oz;

//            if (area > bestOverlap)
//            {
//                bestOverlap = area;
//                best = c;
//            }
//        }

//        if (best != null)
//        {
//            bottomY = best.bottomY;
//            topBaselineY = best.topBaselineY;
//            return true;
//        }

//        return false;
//    }

//    // Optional: quick test hook you can invoke from the component’s context menu.
//    [ContextMenu("Fill Hole Under Aim")]
//    void ContextMenu_FillHoleUnderAim()
//    {
//        FillHoleUnderAim();
//    }
//}