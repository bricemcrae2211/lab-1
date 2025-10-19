//using UnityEngine;
//using System.Collections.Generic;

//public partial class SimpleTerrainDig
//{
//    // ---- Adjacency helpers ----

//    static bool Overlaps1D(int a0, int a1, int b0, int b1)
//    {
//        return Mathf.Max(a0, b0) < Mathf.Min(a1, b1);
//    }

//    static bool Overlaps1DWorld(float a0, float a1, float b0, float b1, float eps)
//    {
//        return Mathf.Max(a0, b0) < Mathf.Min(a1, b1) - eps;
//    }

//    static bool ApproxEq(float a, float b, float eps)
//    {
//        return Mathf.Abs(a - b) <= eps * Mathf.Max(1f, Mathf.Max(Mathf.Abs(a), Mathf.Abs(b)));
//    }

//    HoleFillInfo FindNeighborLeft(int xStart, int zStart, int width, int height, Terrain terrain)
//    {
//        int thisZ0 = zStart, thisZ1 = zStart + height;
//        int leftEdgeX = xStart;
//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var c = s_chunks[i];
//            if (c == null || c.terrain != terrain) continue;
//            int nZ0 = c.zStart, nZ1 = c.zStart + c.height;
//            int nRight = c.xStart + c.width;
//            if (nRight == leftEdgeX && Overlaps1D(thisZ0, thisZ1, nZ0, nZ1))
//                return c;
//        }
//        return null;
//    }

//    HoleFillInfo FindNeighborRight(int xStart, int zStart, int width, int height, Terrain terrain)
//    {
//        int thisZ0 = zStart, thisZ1 = zStart + height;
//        int rightEdgeX = xStart + width;
//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var c = s_chunks[i];
//            if (c == null || c.terrain != terrain) continue;
//            int nZ0 = c.zStart, nZ1 = c.zStart + c.height;
//            int nLeft = c.xStart;
//            if (nLeft == rightEdgeX && Overlaps1D(thisZ0, thisZ1, nZ0, nZ1))
//                return c;
//        }
//        return null;
//    }

//    HoleFillInfo FindNeighborBack(int xStart, int zStart, int width, int height, Terrain terrain)
//    {
//        int thisX0 = xStart, thisX1 = xStart + width;
//        int backEdgeZ = zStart;
//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var c = s_chunks[i];
//            if (c == null || c.terrain != terrain) continue;
//            int nX0 = c.xStart, nX1 = c.xStart + c.width;
//            int nFront = c.zStart + c.height;
//            if (nFront == backEdgeZ && Overlaps1D(thisX0, thisX1, nX0, nX1))
//                return c;
//        }
//        return null;
//    }

//    HoleFillInfo FindNeighborFront(int xStart, int zStart, int width, int height, Terrain terrain)
//    {
//        int thisX0 = xStart, thisX1 = xStart + width;
//        int frontEdgeZ = zStart + height;
//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var c = s_chunks[i];
//            if (c == null || c.terrain != terrain) continue;
//            int nX0 = c.xStart, nX1 = c.xStart + c.width;
//            int nBack = c.zStart;
//            if (nBack == frontEdgeZ && Overlaps1D(thisX0, thisX1, nX0, nX1))
//                return c;
//        }
//        return null;
//    }

//    void RebuildChunkMesh(HoleFillInfo info)
//    {
//        if (info == null || info.meshFilter == null) return;

//        Mesh newMesh = BuildConformingWallsMesh(
//            info.minX, info.maxX, info.minZ, info.maxZ,
//            info.bottomY, info.topBaselineY,
//            Mathf.Max(1, info.segments), info.exactMode,
//            info.left, info.right, info.back, info.front,
//            includeBottom: info.hasBottom, includeTop: info.hasTop
//        );

//        info.meshFilter.sharedMesh = newMesh;
//        if (info.meshCollider != null)
//        {
//            info.meshCollider.sharedMesh = null;
//            info.meshCollider.sharedMesh = newMesh;
//        }
//    }

//    // ---- Side-click helpers ----

//    public enum EdgeSide { Left, Right, Back, Front }

//    // Conversion helpers (for proxies)
//    static int SideToInt(EdgeSide s) => (int)s;
//    static EdgeSide IntToSide(int v)
//    {
//        if (v < 0) v = 0; if (v > 3) v = 3;
//        return (EdgeSide)v;
//    }

//    EdgeSide? DetectHitSide(HoleFillInfo owner, RaycastHit hit)
//    {
//        if (owner == null) return null;

//        Vector3 n = hit.normal;
//        float ax = Mathf.Abs(n.x);
//        float ay = Mathf.Abs(n.y);
//        float az = Mathf.Abs(n.z);
//        if (ay > ax && ay > az)
//            return null;

//        float dxMin = Mathf.Abs(hit.point.x - owner.minX);
//        float dxMax = Mathf.Abs(hit.point.x - owner.maxX);
//        float dzMin = Mathf.Abs(hit.point.z - owner.minZ);
//        float dzMax = Mathf.Abs(hit.point.z - owner.maxZ);

//        float best = dxMin;
//        EdgeSide side = EdgeSide.Left;

//        if (dxMax < best) { best = dxMax; side = EdgeSide.Right; }
//        if (dzMin < best) { best = dzMin; side = EdgeSide.Back; }
//        if (dzMax < best) { best = dzMax; side = EdgeSide.Front; }

//        return side;
//    }

//    bool TryGetNeighborBrush(HoleFillInfo owner, EdgeSide side,
//        out int xStart, out int zStart, out int width, out int height)
//    {
//        xStart = zStart = width = height = 0;
//        if (owner == null || owner.terrain == null) return false;

//        var td = owner.terrain.terrainData;
//        int holesRes = td.holesResolution;

//        int nx = owner.xStart;
//        int nz = owner.zStart;
//        int w = owner.width;
//        int h = owner.height;

//        switch (side)
//        {
//            case EdgeSide.Left:
//                nx = owner.xStart - w; nz = owner.zStart; break;
//            case EdgeSide.Right:
//                nx = owner.xStart + w; nz = owner.zStart; break;
//            case EdgeSide.Back:
//                nx = owner.xStart; nz = owner.zStart - h; break;
//            case EdgeSide.Front:
//                nx = owner.xStart; nz = owner.zStart + h; break;
//        }

//        if (nx < 0) { w += nx; nx = 0; }
//        if (nz < 0) { h += nz; nz = 0; }
//        if (nx >= holesRes || nz >= holesRes) return false;
//        if (nx + w > holesRes) w = holesRes - nx;
//        if (nz + h > holesRes) h = holesRes - nz;
//        if (w <= 0 || h <= 0) return false;

//        xStart = nx; zStart = nz; width = w; height = h;
//        return true;
//    }

//    float SampleMinClearanceAlongSide(HoleFillInfo owner, EdgeSide side, int samplesPerEdge = 8)
//    {
//        if (owner == null || owner.terrain == null) return float.NegativeInfinity;
//        var t = owner.terrain;
//        var tp = t.transform.position;
//        samplesPerEdge = Mathf.Max(1, samplesPerEdge);

//        float minClearance = float.PositiveInfinity;

//        if (side == EdgeSide.Left || side == EdgeSide.Right)
//        {
//            float xConst = (side == EdgeSide.Left) ? owner.minX : owner.maxX;
//            for (int i = 0; i <= samplesPerEdge; i++)
//            {
//                float z = Mathf.Lerp(owner.minZ, owner.maxZ, (float)i / samplesPerEdge);
//                float h = t.SampleHeight(new Vector3(xConst, 0f, z)) + tp.y;
//                float clearance = h - owner.topBaselineY;
//                if (clearance < minClearance) minClearance = clearance;
//            }
//        }
//        else
//        {
//            float zConst = (side == EdgeSide.Back) ? owner.minZ : owner.maxZ;
//            for (int i = 0; i <= samplesPerEdge; i++)
//            {
//                float x = Mathf.Lerp(owner.minX, owner.maxX, (float)i / samplesPerEdge);
//                float h = t.SampleHeight(new Vector3(x, 0f, zConst)) + tp.y;
//                float clearance = h - owner.topBaselineY;
//                if (clearance < minClearance) minClearance = clearance;
//            }
//        }

//        return minClearance;
//    }

//    bool IsSideCarvable(HoleFillInfo owner, EdgeSide side, out float minClearance)
//    {
//        minClearance = SampleMinClearanceAlongSide(owner, side);
//        return minClearance <= carveWhenClearanceBelow + EPS;
//    }

//    void ShowSideClickPreview(HoleFillInfo owner, EdgeSide side)
//    {
//        if (owner == null || owner.terrain == null) { HidePreview(); return; }
//        if (!IsSideCarvable(owner, side, out _)) { HidePreview(); return; }
//        if (!TryGetNeighborBrush(owner, side, out int xStart, out int zStart, out int width, out int height))
//        {
//            HidePreview();
//            return;
//        }

//        currentTerrain = owner.terrain;
//        terrainData = currentTerrain.terrainData;

//        UpdateHighlightPreview(xStart, zStart, width, height, owner.bottomY);
//    }

//    void SpawnAdjacentFromSideClick(HoleFillInfo owner, EdgeSide side)
//    {
//        if (owner == null || owner.terrain == null) return;
//        if (!TryGetNeighborBrush(owner, side, out int xStart, out int zStart, out int width, out int height)) return;

//        currentTerrain = owner.terrain;
//        terrainData = currentTerrain.terrainData;

//        // Clearance measured along the clicked owner's side (kept)
//        if (!IsSideCarvable(owner, side, out float minClearance)) return;
//        bool nearSurface = minClearance >= -EPS && minClearance <= carveWhenClearanceBelow + EPS;

//        // Compute neighbor world bounds
//        ComputeWorldBounds(xStart, zStart, width, height,
//            out float minX, out float maxX, out float minZ, out float maxZ,
//            out float centerX, out float centerZ);

//        float topBaselineY = owner.topBaselineY;
//        float bottomY = owner.bottomY;

//        if (nearSurface)
//        {
//            // Carve; no top cap
//            bool[,] holes = terrainData.GetHoles(xStart, zStart, width, height);
//            bool createdAny = false;
//            for (int z = 0; z < height; z++)
//                for (int x = 0; x < width; x++)
//                    if (holes[z, x]) { holes[z, x] = false; createdAny = true; }
//            if (createdAny) terrainData.SetHoles(xStart, zStart, holes);

//            bool buildLeft = true, buildRight = true, buildBack = true, buildFront = true;
//            switch (side)
//            {
//                case EdgeSide.Left: buildRight = false; break;
//                case EdgeSide.Right: buildLeft = false; break;
//                case EdgeSide.Back: buildFront = false; break;
//                case EdgeSide.Front: buildBack = false; break;
//            }

//            bool clipToTerrain = true;
//            int segments = Mathf.Max(1, edgeSegmentsPerSide);
//            bool exactMode = !clipToTerrain;

//            Mesh solidMesh = BuildConformingWallsMesh(
//                minX, maxX, minZ, maxZ,
//                bottomY, topBaselineY,
//                segments, exactMode,
//                buildLeft, buildRight, buildBack, buildFront,
//                includeBottom: true, includeTop: false
//            );

//            GameObject go = new GameObject($"HoleWalls_{xStart}_{zStart}_side");
//            go.transform.SetParent(currentTerrain.transform, worldPositionStays: true);
//            go.transform.position = new Vector3(centerX, bottomY, centerZ);
//            go.transform.rotation = Quaternion.identity;

//            var mf = go.AddComponent<MeshFilter>();
//            mf.sharedMesh = solidMesh;

//            var mr = go.AddComponent<MeshRenderer>();
//            var mat = fillMaterial != null ? fillMaterial : new Material(Shader.Find("Standard")) { color = Color.black };
//            mr.sharedMaterial = mat;

//            MeshCollider mc = null;
//            if (addMeshCollider)
//            {
//                mc = go.AddComponent<MeshCollider>();
//                mc.sharedMesh = solidMesh;
//            }

//            var info = go.AddComponent<HoleFillInfo>();
//            info.terrain = currentTerrain;
//            info.xStart = xStart; info.zStart = zStart;
//            info.width = width; info.height = height;
//            info.minX = minX; info.maxX = maxX; info.minZ = minZ; info.maxZ = maxZ;
//            info.bottomY = bottomY; info.topBaselineY = topBaselineY;
//            info.exactMode = exactMode; info.segments = segments;
//            info.left = buildLeft; info.right = buildRight; info.back = buildBack; info.front = buildFront;
//            info.meshFilter = mf; info.meshCollider = mc;
//            info.hasBottom = true; info.hasTop = false;

//            s_chunks.Add(info);

//            bool ownerChanged = false;
//            switch (side)
//            {
//                case EdgeSide.Left: if (owner.left) { owner.left = false; ownerChanged = true; } break;
//                case EdgeSide.Right: if (owner.right) { owner.right = false; ownerChanged = true; } break;
//                case EdgeSide.Back: if (owner.back) { owner.back = false; ownerChanged = true; } break;
//                case EdgeSide.Front: if (owner.front) { owner.front = false; ownerChanged = true; } break;
//            }
//            if (ownerChanged) RebuildChunkMesh(owner);

//            var nL = FindNeighborLeft(xStart, zStart, width, height, currentTerrain);
//            if (nL != null && nL.right) { nL.right = false; RebuildChunkMesh(nL); }
//            var nR = FindNeighborRight(xStart, zStart, width, height, currentTerrain);
//            if (nR != null && nR.left) { nR.left = false; RebuildChunkMesh(nR); }
//            var nB = FindNeighborBack(xStart, zStart, width, height, currentTerrain);
//            if (nB != null && nB.front) { nB.front = false; RebuildChunkMesh(nB); }
//            var nF = FindNeighborFront(xStart, zStart, width, height, currentTerrain);
//            if (nF != null && nF.back) { nF.back = false; RebuildChunkMesh(nF); }

//            ReconcileAllAdjacency();
//            return;
//        }

//        // Deep tunnel branch stays intact (closed segment with top)
//        bool buildLeftDeep = FindNeighborLeft(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildRightDeep = FindNeighborRight(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildBackDeep = FindNeighborBack(xStart, zStart, width, height, currentTerrain) == null;
//        bool buildFrontDeep = FindNeighborFront(xStart, zStart, width, height, currentTerrain) == null;

//        switch (side)
//        {
//            case EdgeSide.Left: buildRightDeep = false; break;
//            case EdgeSide.Right: buildLeftDeep = false; break;
//            case EdgeSide.Back: buildFrontDeep = false; break;
//            case EdgeSide.Front: buildBackDeep = false; break;
//        }

//        int segmentsDeep = Mathf.Max(1, edgeSegmentsPerSide);
//        bool exactModeDeep = false;
//        bool includeTopDeep = true;

//        Mesh tunnelMesh = BuildConformingWallsMesh(
//            minX, maxX, minZ, maxZ,
//            bottomY, topBaselineY,
//            segmentsDeep, exactModeDeep,
//            buildLeftDeep, buildRightDeep, buildBackDeep, buildFrontDeep,
//            includeBottom: true, includeTop: includeTopDeep
//        );

//        GameObject goDeep = new GameObject($"HoleWalls_{xStart}_{zStart}_side_tunnel");
//        goDeep.transform.SetParent(currentTerrain.transform, worldPositionStays: true);
//        goDeep.transform.position = new Vector3(centerX, bottomY, centerZ);
//        goDeep.transform.rotation = Quaternion.identity;

//        var mfDeep = goDeep.AddComponent<MeshFilter>();
//        mfDeep.sharedMesh = tunnelMesh;

//        var mrDeep = goDeep.AddComponent<MeshRenderer>();
//        var matDeep = fillMaterial != null ? fillMaterial : new Material(Shader.Find("Standard")) { color = Color.black };
//        mrDeep.sharedMaterial = matDeep;

//        MeshCollider mcDeep = null;
//        if (addMeshCollider)
//        {
//            mcDeep = goDeep.AddComponent<MeshCollider>();
//            mcDeep.sharedMesh = tunnelMesh;
//        }

//        var infoDeep = goDeep.AddComponent<HoleFillInfo>();
//        infoDeep.terrain = currentTerrain;
//        infoDeep.xStart = xStart; infoDeep.zStart = zStart;
//        infoDeep.width = width; infoDeep.height = height;
//        infoDeep.minX = minX; infoDeep.maxX = maxX; infoDeep.minZ = minZ; infoDeep.maxZ = maxZ;
//        infoDeep.bottomY = bottomY; infoDeep.topBaselineY = topBaselineY;
//        infoDeep.exactMode = exactModeDeep; infoDeep.segments = segmentsDeep;
//        infoDeep.left = buildLeftDeep; infoDeep.right = buildRightDeep; infoDeep.back = buildBackDeep; infoDeep.front = buildFrontDeep;
//        infoDeep.meshFilter = mfDeep; infoDeep.meshCollider = mcDeep;
//        infoDeep.hasBottom = true; infoDeep.hasTop = includeTopDeep;

//        s_chunks.Add(infoDeep);

//        bool ownerChangedDeep = false;
//        switch (side)
//        {
//            case EdgeSide.Left: if (owner.left) { owner.left = false; ownerChangedDeep = true; } break;
//            case EdgeSide.Right: if (owner.right) { owner.right = false; ownerChangedDeep = true; } break;
//            case EdgeSide.Back: if (owner.back) { owner.back = false; ownerChangedDeep = true; } break;
//            case EdgeSide.Front: if (owner.front) { owner.front = false; ownerChangedDeep = true; } break;
//        }
//        if (ownerChangedDeep) RebuildChunkMesh(owner);

//        BuildOrReplaceSurfaceSkirt(owner, side);

//        var tL = FindNeighborLeft(xStart, zStart, width, height, currentTerrain);
//        if (tL != null && tL.right) { tL.right = false; RebuildChunkMesh(tL); }
//        var tR = FindNeighborRight(xStart, zStart, width, height, currentTerrain);
//        if (tR != null && tR.left) { tR.left = false; RebuildChunkMesh(tR); }
//        var tB = FindNeighborBack(xStart, zStart, width, height, currentTerrain);
//        if (tB != null && tB.front) { tB.front = false; RebuildChunkMesh(tB); }
//        var tF = FindNeighborFront(xStart, zStart, width, height, currentTerrain);
//        if (tF != null && tF.back) { tF.back = false; RebuildChunkMesh(tF); }

//        ReconcileAllAdjacency();
//    }

//    // Build a single-edge “skirt” from the owner’s top plane up to the terrain along the clicked side.
//    // No terrain carving. Lives under the Terrain root (not removed by RemoveAnySeams).
//    void BuildOrReplaceSurfaceSkirt(HoleFillInfo owner, EdgeSide side)
//    {
//        if (owner == null || owner.terrain == null) return;

//        currentTerrain = owner.terrain;
//        terrainData = currentTerrain.terrainData;

//        // Remove any half-wall previously attached on this side to avoid overlap
//        RemoveHalfWall(owner, side);

//        bool buildLeft = false, buildRight = false, buildBack = false, buildFront = false;
//        switch (side)
//        {
//            case EdgeSide.Left: buildLeft = true; break;
//            case EdgeSide.Right: buildRight = true; break;
//            case EdgeSide.Back: buildBack = true; break;
//            case EdgeSide.Front: buildFront = true; break;
//        }

//        float minX = owner.minX, maxX = owner.maxX, minZ = owner.minZ, maxZ = owner.maxZ;
//        float yLow = owner.topBaselineY;

//        int segments = Mathf.Max(1, edgeSegmentsPerSide);
//        // exactMode=false => edges conform to terrain; topBaseline clamps to >= yLow
//        var mesh = BuildConformingWallsMesh(
//            minX, maxX, minZ, maxZ,
//            yLow, yLow,
//            segments, false,
//            buildLeft, buildRight, buildBack, buildFront,
//            includeBottom: false
//        );

//        float cx = (minX + maxX) * 0.5f;
//        float cz = (minZ + maxZ) * 0.5f;

//        string name = $"TunnelSkirt_{side}_{owner.xStart}_{owner.zStart}";
//        var go = new GameObject(name);
//        // Parent under Terrain root so it isn't purged by RemoveAnySeams(owner)
//        go.transform.SetParent(currentTerrain.transform, worldPositionStays: true);
//        go.transform.position = new Vector3(cx, yLow, cz);
//        go.transform.rotation = Quaternion.identity;

//        var mf = go.AddComponent<MeshFilter>();
//        mf.sharedMesh = mesh;

//        var mr = go.AddComponent<MeshRenderer>();
//        var mat = fillMaterial != null ? fillMaterial : new Material(Shader.Find("Standard")) { color = Color.black };
//        mr.sharedMaterial = mat;

//        if (addMeshCollider)
//        {
//            var mc = go.AddComponent<MeshCollider>();
//            mc.sharedMesh = mesh;
//        }

//        // Attach proxy so clicks on this piece are treated as wall clicks
//        var proxy = go.AddComponent<SideClickProxy>();
//        proxy.owner = owner;
//        proxy.side = SideToInt(side);
//    }

//    void RemoveHalfWall(HoleFillInfo info, EdgeSide side)
//    {
//        if (info == null) return;
//        GameObject go = null;
//        switch (side)
//        {
//            case EdgeSide.Left: go = info.halfLeft; info.halfLeft = null; break;
//            case EdgeSide.Right: go = info.halfRight; info.halfRight = null; break;
//            case EdgeSide.Back: go = info.halfBack; info.halfBack = null; break;
//            case EdgeSide.Front: go = info.halfFront; info.halfFront = null; break;
//        }
//        if (go != null)
//        {
//            if (Application.isPlaying) Destroy(go);
//            else DestroyImmediate(go);
//        }
//    }

//    void RemoveAnySeams(HoleFillInfo info)
//    {
//        if (info == null) return;
//        var toDestroy = new List<GameObject>();
//        foreach (Transform child in info.transform)
//        {
//            if (child != null && child.name != null && child.name.StartsWith("Seam_"))
//                toDestroy.Add(child.gameObject);
//        }
//        for (int i = 0; i < toDestroy.Count; i++)
//        {
//            var go = toDestroy[i];
//            if (Application.isPlaying) Destroy(go);
//            else DestroyImmediate(go);
//        }
//    }

//    void BuildOrReplaceHalfWall(HoleFillInfo owner, EdgeSide side,
//        float minX, float maxX, float minZ, float maxZ, float yLow, float yHigh)
//    {
//        if (owner == null || owner.terrain == null) return;

//        RemoveHalfWall(owner, side);

//        currentTerrain = owner.terrain;
//        terrainData = currentTerrain.terrainData;

//        bool buildLeft = false, buildRight = false, buildBack = false, buildFront = false;
//        switch (side)
//        {
//            case EdgeSide.Left: buildLeft = true; break;
//            case EdgeSide.Right: buildRight = true; break;
//            case EdgeSide.Back: buildBack = true; break;
//            case EdgeSide.Front: buildFront = true; break;
//        }

//        var mesh = BuildConformingWallsMesh(
//            minX, maxX, minZ, maxZ,
//            yLow, yHigh,
//            1, true,
//            buildLeft, buildRight, buildBack, buildFront,
//            includeBottom: false
//        );

//        float cx = (minX + maxX) * 0.5f;
//        float cz = (minZ + maxZ) * 0.5f;

//        string name = $"HalfWall_{side}_{owner.xStart}_{owner.zStart}";
//        var go = new GameObject(name);
//        go.transform.SetParent(owner.transform, worldPositionStays: true);
//        go.transform.position = new Vector3(cx, yLow, cz);
//        go.transform.rotation = Quaternion.identity;

//        var mf = go.AddComponent<MeshFilter>();
//        mf.sharedMesh = mesh;

//        var mr = go.AddComponent<MeshRenderer>();
//        var mat = fillMaterial != null ? fillMaterial : new Material(Shader.Find("Standard")) { color = Color.black };
//        mr.sharedMaterial = mat;

//        if (addMeshCollider)
//        {
//            var mc = go.AddComponent<MeshCollider>();
//            mc.sharedMesh = mesh;
//        }

//        // Attach proxy so clicks on this piece are treated as wall clicks
//        var proxy = go.AddComponent<SideClickProxy>();
//        proxy.owner = owner;
//        proxy.side = SideToInt(side);

//        switch (side)
//        {
//            case EdgeSide.Left: owner.halfLeft = go; break;
//            case EdgeSide.Right: owner.halfRight = go; break;
//            case EdgeSide.Back: owner.halfBack = go; break;
//            case EdgeSide.Front: owner.halfFront = go; break;
//        }
//    }

//    void ReconcileAllAdjacency()
//    {
//        if (s_chunks == null || s_chunks.Count == 0) return;

//        s_chunks.RemoveAll(c => c == null);

//        var changed = new HashSet<HoleFillInfo>();

//        for (int i = 0; i < s_chunks.Count; i++)
//            RemoveAnySeams(s_chunks[i]);

//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var a = s_chunks[i];
//            if (a == null || a.terrain == null) continue;

//            for (int j = i + 1; j < s_chunks.Count; j++)
//            {
//                var b = s_chunks[j];
//                if (b == null || b.terrain == null) continue;

//                float yA = a.bottomY;
//                float yB = b.bottomY;
//                float low = Mathf.Min(yA, yB);
//                float high = Mathf.Max(yA, yB);
//                float gap = high - low;

//                if (ApproxEq(a.maxX, b.minX, EPS) && Overlaps1DWorld(a.minZ, a.maxZ, b.minZ, b.maxZ, EPS))
//                {
//                    if (a.right) { a.right = false; changed.Add(a); }
//                    if (b.left) { b.left = false; changed.Add(b); }

//                    float z0 = Mathf.Max(a.minZ, b.minZ);
//                    float z1 = Mathf.Min(a.maxZ, b.maxZ);
//                    float xConst = a.maxX;

//                    if (gap + EPS >= HalfWallMinGap)
//                    {
//                        bool aLower = yA < yB - EPS;
//                        var owner = aLower ? a : b;
//                        var side = aLower ? EdgeSide.Right : EdgeSide.Left;
//                        BuildOrReplaceHalfWall(owner, side, xConst, xConst, z0, z1, low, high);
//                    }
//                    else
//                    {
//                        RemoveHalfWall(a, EdgeSide.Right);
//                        RemoveHalfWall(b, EdgeSide.Left);
//                    }
//                }

//                if (ApproxEq(a.minX, b.maxX, EPS) && Overlaps1DWorld(a.minZ, a.maxZ, b.minZ, b.maxZ, EPS))
//                {
//                    if (a.left) { a.left = false; changed.Add(a); }
//                    if (b.right) { b.right = false; changed.Add(b); }

//                    float z0 = Mathf.Max(a.minZ, b.minZ);
//                    float z1 = Mathf.Min(a.maxZ, b.maxZ);
//                    float xConst = a.minX;

//                    if (gap + EPS >= HalfWallMinGap)
//                    {
//                        bool aLower = yA < yB - EPS;
//                        var owner = aLower ? a : b;
//                        var side = aLower ? EdgeSide.Left : EdgeSide.Right;
//                        BuildOrReplaceHalfWall(owner, side, xConst, xConst, z0, z1, low, high);
//                    }
//                    else
//                    {
//                        RemoveHalfWall(a, EdgeSide.Left);
//                        RemoveHalfWall(b, EdgeSide.Right);
//                    }
//                }

//                if (ApproxEq(a.maxZ, b.minZ, EPS) && Overlaps1DWorld(a.minX, a.maxX, b.minX, b.maxX, EPS))
//                {
//                    if (a.front) { a.front = false; changed.Add(a); }
//                    if (b.back) { b.back = false; changed.Add(b); }

//                    float x0 = Mathf.Max(a.minX, b.minX);
//                    float x1 = Mathf.Min(a.maxX, b.maxX);
//                    float zConst = a.maxZ;

//                    if (gap + EPS >= HalfWallMinGap)
//                    {
//                        bool aLower = yA < yB - EPS;
//                        var owner = aLower ? a : b;
//                        var side = aLower ? EdgeSide.Front : EdgeSide.Back;
//                        BuildOrReplaceHalfWall(owner, side, x0, x1, zConst, zConst, low, high);
//                    }
//                    else
//                    {
//                        RemoveHalfWall(a, EdgeSide.Front);
//                        RemoveHalfWall(b, EdgeSide.Back);
//                    }
//                }

//                if (ApproxEq(a.minZ, b.maxZ, EPS) && Overlaps1DWorld(a.minX, a.maxX, b.minX, b.maxX, EPS))
//                {
//                    if (a.back) { a.back = false; changed.Add(a); }
//                    if (b.front) { b.front = false; changed.Add(b); }

//                    float x0 = Mathf.Max(a.minX, b.minX);
//                    float x1 = Mathf.Min(a.maxX, b.maxX);
//                    float zConst = a.minZ;

//                    if (gap + EPS >= HalfWallMinGap)
//                    {
//                        bool aLower = yA < yB - EPS;
//                        var owner = aLower ? a : b;
//                        var side = aLower ? EdgeSide.Back : EdgeSide.Front;
//                        BuildOrReplaceHalfWall(owner, side, x0, x1, zConst, zConst, low, high);
//                    }
//                    else
//                    {
//                        RemoveHalfWall(a, EdgeSide.Back);
//                        RemoveHalfWall(b, EdgeSide.Front);
//                    }
//                }
//            }
//        }

//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var c = s_chunks[i];
//            if (c == null || c.terrain == null) continue;

//            var nL = FindNeighborLeft(c.xStart, c.zStart, c.width, c.height, c.terrain);
//            if (nL == null || Mathf.Abs(c.bottomY - nL.bottomY) + EPS < HalfWallMinGap)
//                RemoveHalfWall(c, EdgeSide.Left);

//            var nR = FindNeighborRight(c.xStart, c.zStart, c.width, c.height, c.terrain);
//            if (nR == null || Mathf.Abs(c.bottomY - nR.bottomY) + EPS < HalfWallMinGap)
//                RemoveHalfWall(c, EdgeSide.Right);

//            var nB = FindNeighborBack(c.xStart, c.zStart, c.width, c.height, c.terrain);
//            if (nB == null || Mathf.Abs(c.bottomY - nB.bottomY) + EPS < HalfWallMinGap)
//                RemoveHalfWall(c, EdgeSide.Back);

//            var nF = FindNeighborFront(c.xStart, c.zStart, c.width, c.height, c.terrain);
//            if (nF == null || Mathf.Abs(c.bottomY - nF.bottomY) + EPS < HalfWallMinGap)
//                RemoveHalfWall(c, EdgeSide.Front);
//        }

//        foreach (var info in changed)
//            RebuildChunkMesh(info);
//    }
//}