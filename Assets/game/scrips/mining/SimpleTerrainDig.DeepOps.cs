using UnityEngine;

public partial class SimpleTerrainDig
{
    [Header("Deep ops")]
    [Tooltip("Delete on click when the minimum terrain clearance along the clicked side is at least this value (in world units).")]
    public float deepDeleteWhenDeeperThan = 1.0f; // 1 block below surface

    public void ProxyHidePreview() => HidePreview();

    public void OnDeepMeshHover(HoleFillInfo owner)
    {
        if (owner == null || owner.terrain == null) { HidePreview(); return; }

        Ray ray = GetAimRay();
        if (!Physics.Raycast(ray, out RaycastHit hit)) { HidePreview(); return; }

        var h = hit.collider.GetComponentInParent<HoleFillInfo>();
        if (h != owner) { HidePreview(); return; }

        var side = DetectHitSide(owner, hit);
        if (!side.HasValue) { HidePreview(); return; }

        float minClearance = SampleMinClearanceAlongSide(owner, side.Value);
        bool deep = (minClearance >= deepDeleteWhenDeeperThan);

        if (deep) ShowSideClickPreviewForce(owner, side.Value);
        else ShowSideClickPreview(owner, side.Value);
    }

    public void OnDeepMeshClick(HoleFillInfo owner)
    {
        if (owner == null || owner.terrain == null) return;

        Transform origin = player ? player : (playerCamera ? playerCamera.transform : null);
        if (origin != null && Vector3.Distance(origin.position, owner.transform.position) > maxDigDistance)
        {
            HidePreview();
            return;
        }

        Ray ray = GetAimRay();
        if (!Physics.Raycast(ray, out RaycastHit hit)) return;

        var h = hit.collider.GetComponentInParent<HoleFillInfo>();
        if (h != owner) return;

        var side = DetectHitSide(owner, hit);
        if (!side.HasValue) return;

        float minClearance = SampleMinClearanceAlongSide(owner, side.Value);
        bool deep = (minClearance >= deepDeleteWhenDeeperThan);

        if (deep) DeleteWallOnSide(owner, side.Value);
        // else: near-surface behavior stays in Update()
    }

    public void OnProxyHover(HoleFillInfo owner, EdgeSide side)
    {
        ShowSideClickPreviewForce(owner, side);
    }

    public void OnProxyClicked(HoleFillInfo owner, EdgeSide side)
    {
        if (owner == null || owner.terrain == null) return;

        Transform origin = player ? player : (playerCamera ? playerCamera.transform : null);
        if (origin != null && Vector3.Distance(origin.position, owner.transform.position) > maxDigDistance)
        {
            HidePreview();
            return;
        }

        float minClearance = SampleMinClearanceAlongSide(owner, side);
        bool deep = (minClearance >= deepDeleteWhenDeeperThan);

        if (deep) DeleteWallOnSide(owner, side);
        else ShowSideClickPreview(owner, side);
    }

    void ShowSideClickPreviewForce(HoleFillInfo owner, EdgeSide side)
    {
        if (owner == null || owner.terrain == null) { HidePreview(); return; }
        if (!TryGetNeighborBrush(owner, side, out int xStart, out int zStart, out int width, out int height))
        {
            HidePreview();
            return;
        }
        currentTerrain = owner.terrain;
        terrainData = currentTerrain.terrainData;
        UpdateHighlightPreview(xStart, zStart, width, height, owner.bottomY);
    }

    void CleanupSkirtsAndProxies(HoleFillInfo owner, EdgeSide side)
    {
#if UNITY_2023_1_OR_NEWER
        var proxies = Object.FindObjectsByType<SideClickProxy>(FindObjectsSortMode.None);
#else
        var proxies = Object.FindObjectsOfType<SideClickProxy>();
#endif
        for (int i = 0; i < proxies.Length; i++)
        {
            var p = proxies[i];
            if (p != null && p.owner == owner && p.side == (int)side)
            {
                var go = p.gameObject;
                if (Application.isPlaying) UnityEngine.Object.Destroy(go);
                else UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }

    void DeleteWallOnSide(HoleFillInfo owner, EdgeSide side)
    {
        if (owner == null || owner.terrain == null) return;

        bool changed = false;
        switch (side)
        {
            case EdgeSide.Left:  if (owner.left)  { owner.left  = false; changed = true; } break;
            case EdgeSide.Right: if (owner.right) { owner.right = false; changed = true; } break;
            case EdgeSide.Back:  if (owner.back)  { owner.back  = false; changed = true; } break;
            case EdgeSide.Front: if (owner.front) { owner.front = false; changed = true; } break;
        }

        RemoveHalfWall(owner, side);
        CleanupSkirtsAndProxies(owner, side);

        if (changed) RebuildChunkMesh(owner);

        // Do not touch any neighbor walls; keep existing pieces exactly as they are.
        SpawnClosedNeighborWithTop(owner, side);

        // Intentionally skip global reconciliation to avoid moving other walls.
    }

    // Spawns a closed segment (bottom + top) adjacent to owner in the given direction.
    // Independent piece: does not modify any other chunk’s walls.
    void SpawnClosedNeighborWithTop(HoleFillInfo owner, EdgeSide side)
    {
        if (owner == null || owner.terrain == null) return;
        currentTerrain = owner.terrain;
        terrainData = currentTerrain.terrainData;

        if (!TryGetNeighborBrush(owner, side, out int xStart, out int zStart, out int width, out int height))
            return;

        ComputeWorldBounds(xStart, zStart, width, height,
            out float minX, out float maxX, out float minZ, out float maxZ,
            out float centerX, out float centerZ);

        // Same vertical range as the owner to keep a clean L junction
        float topBaselineY = owner.topBaselineY;
        float bottomY = owner.bottomY;

        // Independent: build all four walls
        bool buildLeft  = true;
        bool buildRight = true;
        bool buildBack  = true;
        bool buildFront = true;

        int segments = Mathf.Max(1, edgeSegmentsPerSide);
        bool exactMode = true; // flat top at topBaselineY, no terrain conformance

        Mesh mesh = BuildConformingWallsMesh(
            minX, maxX, minZ, maxZ,
            bottomY, topBaselineY,
            segments, exactMode,
            buildLeft, buildRight, buildBack, buildFront,
            includeBottom: true, includeTop: true
        );

        GameObject go = new GameObject($"HoleWalls_{xStart}_{zStart}_closed");
        go.transform.SetParent(currentTerrain.transform, worldPositionStays: true);
        go.transform.position = new Vector3(centerX, bottomY, centerZ);
        go.transform.rotation = Quaternion.identity;

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        var mr = go.AddComponent<MeshRenderer>();
        var mat = fillMaterial != null ? fillMaterial : new Material(Shader.Find("Standard")) { color = Color.black };
        mr.sharedMaterial = mat;

        MeshCollider mc = null;
        if (addMeshCollider)
        {
            mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
        }

        var info = go.AddComponent<HoleFillInfo>();
        info.terrain = currentTerrain;
        info.xStart = xStart; info.zStart = zStart;
        info.width = width; info.height = height;
        info.minX = minX; info.maxX = maxX; info.minZ = minZ; info.maxZ = maxZ;
        info.bottomY = bottomY; info.topBaselineY = topBaselineY;
        info.exactMode = exactMode; info.segments = segments;
        info.left = buildLeft; info.right = buildRight; info.back = buildBack; info.front = buildFront;
        info.meshFilter = mf; info.meshCollider = mc;
        info.hasBottom = true; info.hasTop = true;

        s_chunks.Add(info);

        // Add a vertical “skirt” from the top of the new piece up to terrain
        // along the seam where the original wall was removed.
        BuildSurfaceSkirtPassive(info, Opposite(side));
    }

    // Build a single-edge skirt from piece.topBaselineY up to terrain along 'side'.
    // No removals, no proxies, no adjacency changes. Parent under Terrain root.
    void BuildSurfaceSkirtPassive(HoleFillInfo piece, EdgeSide side)
    {
        if (piece == null || piece.terrain == null) return;
        currentTerrain = piece.terrain;
        terrainData = currentTerrain.terrainData;

        float minX = piece.minX, maxX = piece.maxX, minZ = piece.minZ, maxZ = piece.maxZ;
        float yLow = piece.topBaselineY;

        bool buildLeft = false, buildRight = false, buildBack = false, buildFront = false;
        switch (side)
        {
            case EdgeSide.Left:  buildLeft  = true; break;
            case EdgeSide.Right: buildRight = true; break;
            case EdgeSide.Back:  buildBack  = true; break;
            case EdgeSide.Front: buildFront = true; break;
        }

        int segments = Mathf.Max(1, edgeSegmentsPerSide);
        // exactMode=false => wall conforms up to terrain from yLow
        var mesh = BuildConformingWallsMesh(
            minX, maxX, minZ, maxZ,
            yLow, yLow,
            segments, false,
            buildLeft, buildRight, buildBack, buildFront,
            includeBottom: false
        );

        float cx = (minX + maxX) * 0.5f;
        float cz = (minZ + maxZ) * 0.5f;

        string name = $"Skirt_{side}_{piece.xStart}_{piece.zStart}";
        var go = new GameObject(name);
        go.transform.SetParent(currentTerrain.transform, worldPositionStays: true);
        go.transform.position = new Vector3(cx, yLow, cz);
        go.transform.rotation = Quaternion.identity;

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        var mr = go.AddComponent<MeshRenderer>();
        var mat = fillMaterial != null ? fillMaterial : new Material(Shader.Find("Standard")) { color = Color.black };
        mr.sharedMaterial = mat;

        if (addMeshCollider)
        {
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
        }
    }

    static EdgeSide Opposite(EdgeSide side)
    {
        switch (side)
        {
            case EdgeSide.Left:  return EdgeSide.Right;
            case EdgeSide.Right: return EdgeSide.Left;
            case EdgeSide.Back:  return EdgeSide.Front;
            default:             return EdgeSide.Back; // Front
        }
    }
}