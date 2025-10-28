//using System;
//using System.Collections.Generic;
//using Unity.VisualScripting;
//using UnityEngine;

///// <summary>
///// Combined behaviour:
///// - maintains ResourceBlock cubes in a discrete 3D cell sphere around the player
///// - maintains Subsurface topless meshes (one subsurface mesh per X/Z column)
///// Ensures subsurface topless meshes remain top-most in their column and ResourceBlock cubes
///// are never placed so they overlap those subsurface meshes. Resource sphere follows centerTransform.
///// </summary>
//[DisallowMultipleComponent]
//public partial class SimpleTerrainDig : MonoBehaviour
//{
//    [Header("Center")]
//    [Tooltip("Optional transform to center the spheres on (e.g. your player). If null the component will try GameObject with tag 'Player', then Camera.main.")]
//    public Transform centerTransform;

//    [Header("Radii")]
//    [Tooltip("Spawn radius as number of cells from player (integer).")]
//    [Min(0)]
//    public int spawnRadiusCells = 8;
//    [Tooltip("Cleanup radius as number of cells from player (integer).")]
//    [Min(0)]
//    public int cleanupRadiusCells = 12;

//    [Header("Grid")]
//    [Tooltip("Side length of each cube in world units (X/Z).")]
//    public float tileSide = 1f;
//    [Tooltip("Height of each cube (Y)")]
//    public float blockHeight = 1f;
//    [Tooltip("If true, snap the grid so the player sits centered on a grid cell.")]
//    public bool snapGridToCenter = true;

//    [Header("Behavior")]
//    [Tooltip("Small upward pad added to sampled terrain heights to avoid tiny gaps / z-fighting).")]
//    public float conformPad = 0.002f;
//    [Tooltip("Inspector toggle left for compatibility; resource population in code now ignores terrain culling to guarantee a full sphere.")]
//    public bool skipIfAboveTerrain = false;

//    [Header("Performance")]
//    public int maxCreatesPerFrame = 200;
//    public int maxDestroysPerFrame = 200;

//    [Header("Update")]
//    [Tooltip("How often (seconds) to fully rebuild/update subsurface and resource spheres.")]
//    public float updateInterval = 1f;

//    [Header("Materials")]
//    public Material fillMaterial;
//    [Tooltip("Material used for subsurface topless fillers.")]
//    public Material subsurfaceMaterial;

//    [Header("Tile highlight (terrain)")]
//    [Tooltip("Vertical offset above terrain where highlight sits")]
//    public float tileHighlightYOffset = 0.02f;
//    [Tooltip("Height of the highlight visual (small)")]
//    public float tileHighlightHeight = 0.04f;
//    [Tooltip("Material used for per-tile highlight")]
//    public Material tileHighlightMaterial;

//    [Header("Cursor highlight (follow)")]
//    [Tooltip("Show single tile highlight under the mouse cursor (follows cursor).")]
//    public bool enableCursorFollowHighlight = true;
//    [Tooltip("Camera used for cursor picking. If null Camera.main is used.")]
//    public Camera cursorHighlightCamera;
//    [Tooltip("If true, cursor highlight will be placed one tile above terrain (the requested 'shoots up one tile').")]
//    public bool cursorHighlightOneTileAbove = true;

//    [Header("Paint (left click)")]
//    [Tooltip("Number of tiles (square) to toggle when painting. 1 = single tile.")]
//    public int paintBrushCells = 1;
//    [Tooltip("If true, paint immediately while hovering (no click).")]
//    public bool immediatePaintWhileHover = false;
//    [Tooltip("If true, left click will toggle paint/erase on the hovered tile(s).")]
//    public bool paintOnLeftClick = true;
//    [Tooltip("If true hold Shift while painting to force erase.")]
//    public bool paintEraseWithShift = true;
//    [Tooltip("If null, cursorHighlightCamera / Camera.main is used for painting raycasts.")]
//    public Camera paintCamera;

//    [Header("Subsurface alignment")]
//    [Tooltip("Vertical offset applied to subsurface mesh GameObject position (world units). Use ~0.0254 for 1 inch.")]
//    public float subsurfaceYOffset = 0.0254f;
//    [Tooltip("Vertical offset applied to subsurface mesh vertices (world units). Use small value (e.g. 0.005) to nudge verts up a few pixels at creation only.")]
//    public float subsurfaceVertexOffset = 0.005f;

//    // bookkeeping for resource blocks
//    readonly HashSet<string> _desired = new HashSet<string>();
//    readonly Dictionary<string, Vector3> _desiredPos = new Dictionary<string, Vector3>();
//    readonly Dictionary<string, Transform> _existing = new Dictionary<string, Transform>();
//    readonly List<string> _tempList = new List<string>();

//    // bookkeeping for subsurface
//    readonly HashSet<string> _desiredSub = new HashSet<string>();
//    readonly Dictionary<string, Vector3> _desiredPosSub = new Dictionary<string, Vector3>();
//    readonly Dictionary<string, Transform> _existingSub = new Dictionary<string, Transform>();

//    // per-column subsurface top Y (kept for compatibility if needed)
//    readonly Dictionary<(int gx, int gz), float> subsurfaceTopWorldY = new Dictionary<(int gx, int gz), float>();

//    // runtime cursor-follow highlight transform + runtime mesh reference
//    Transform _cursorTileHighlight;
//    Mesh _cursorHighlightMesh;

//    // possibly runtime meshes (for example, sloped fillers) that we've created and need to keep track of
//    readonly HashSet<Mesh> _runtimeMeshes = new HashSet<Mesh>();

//    float _updateTimer;

//    void Start()
//    {
//        if (centerTransform == null)
//        {
//            var byTag = GameObject.FindGameObjectWithTag("Player");
//            if (byTag != null) centerTransform = byTag.transform;
//            else if (Camera.main != null) centerTransform = Camera.main.transform;
//        }

//        if (cursorHighlightCamera == null) cursorHighlightCamera = Camera.main;
//        if (paintCamera == null) paintCamera = cursorHighlightCamera ?? Camera.main;
//    }

//    void Update()
//    {
//        if (!Application.isPlaying) return;

//        if (centerTransform == null)
//        {
//            var byTag = GameObject.FindGameObjectWithTag("Player");
//            if (byTag != null) centerTransform = byTag.transform;
//            else if (Camera.main != null) centerTransform = Camera.main.transform;
//            else return;
//        }

//        // update cursor-follow highlight every frame (independent of periodic rebuild)
//        if (enableCursorFollowHighlight)
//            UpdateCursorFollowHighlight();
//        else
//            HideCursorFollowHighlight();

//        // paint / toggle holes under cursor (immediate or on click)
//        HandlePaintInput();

//        // accumulate and run full updates on an interval so meshes update ~once per second (configurable)
//        _updateTimer += Time.deltaTime;
//        if (_updateTimer >= Mathf.Max(0.01f, updateInterval))
//        {
//            _updateTimer = 0f;

//            // subsurface next so resource placement can respect those tops if needed
//            PopulateSubsurfaceColumns();

//            // then fill full discrete sphere around the player (terrain culling enforced: never spawn on/above surface)
//            PopulateResourceBlocks();
//        }
//    }

//    // --- Paint input: left click (or immediate while hover) to toggle terrain holes ---
//    void HandlePaintInput()
//    {
//        // decide camera
//        Camera cam = paintCamera ?? cursorHighlightCamera ?? Camera.main;
//        if (cam == null) return;

//        // Ray for aim
//        Ray ray = GetAimRay(cam);

//        // Try physics first, then terrain-collider fallback
//        bool hitAny = false;
//        RaycastHit hit;
//        Terrain hitTerrain = null;
//        Vector3 hitPoint = Vector3.zero;

//        if (Physics.Raycast(ray, out hit, Mathf.Infinity))
//        {
//            var t = hit.collider ? hit.collider.GetComponent<Terrain>() : null;
//            if (t != null)
//            {
//                hitAny = true;
//                hitTerrain = t;
//                hitPoint = hit.point;
//            }
//            else
//            {
//                // If hit a child object of a filler chunk, attempt to find parent terrain via HoleFillInfo (best-effort)
//                var parentTerrain = hit.collider.GetComponentInParent<Terrain>();
//                if (parentTerrain != null)
//                {
//                    hitAny = true;
//                    hitTerrain = parentTerrain;
//                    hitPoint = hit.point;
//                }
//            }
//        }

//        if (!hitAny)
//        {
//            if (RaycastToTerrain(ray, out RaycastHit thit))
//            {
//                hitAny = true;
//                hitTerrain = thit.collider ? thit.collider.GetComponent<Terrain>() : null;
//                hitPoint = thit.point;
//            }
//        }

//        if (!hitAny || hitTerrain == null || hitTerrain.terrainData == null)
//            return;

//        // Compute cell indices
//        ComputeCellFromPoint(hitTerrain, hitPoint, out int cellX, out int cellZ, out _, out _, out _, out _);

//        int half = Mathf.Max(0, paintBrushCells / 2);
//        int xStart = Mathf.Clamp(cellX - half, 0, hitTerrain.terrainData.holesResolution - 1);
//        int zStart = Mathf.Clamp(cellZ - half, 0, hitTerrain.terrainData.holesResolution - 1);
//        int xEnd = Mathf.Clamp(cellX + half, 0, hitTerrain.terrainData.holesResolution - 1);
//        int zEnd = Mathf.Clamp(cellZ + half, 0, hitTerrain.terrainData.holesResolution - 1);

//        bool shiftToErase = paintEraseWithShift && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));

//        if (immediatePaintWhileHover)
//        {
//            ToggleHoleRect(hitTerrain, xStart, zStart, xEnd, zEnd, shiftToErase: shiftToErase);
//        }
//        else if (paintOnLeftClick && Input.GetMouseButtonDown(0))
//        {
//            ToggleHoleRect(hitTerrain, xStart, zStart, xEnd, zEnd, shiftToErase: shiftToErase);
//        }
//    }

//    // --- Cursor follow tile highlight ---
//    void UpdateCursorFollowHighlight()
//    {
//        Camera cam = cursorHighlightCamera ?? Camera.main;
//        if (cam == null) { HideCursorFollowHighlight(); return; }

//        Ray ray = cam.ScreenPointToRay(Input.mousePosition);

//        // prefer physics raycast (colliders on terrain); fallback to TerrainCollider raycasts if present
//        if (Physics.Raycast(ray, out RaycastHit hit, 1000f))
//        {
//            ShowCursorTileAtWorldXZ(hit.point.x, hit.point.z);
//            return;
//        }

//        if (RaycastToTerrain(ray, out RaycastHit thit))
//        {
//            ShowCursorTileAtWorldXZ(thit.point.x, thit.point.z);
//            return;
//        }

//        // nothing hit
//        HideCursorFollowHighlight();
//    }

//    void ShowCursorTileAtWorldXZ(float worldX, float worldZ)
//    {
//        if (_cursorTileHighlight == null) EnsureCursorTileHighlight();

//        Terrain terrain = FindTerrainAtPosition(new Vector3(worldX, 0f, worldZ));
//        if (terrain == null)
//        {
//            HideCursorFollowHighlight();
//            return;
//        }

//        // Determine which hole cell is under the cursor
//        ComputeCellFromPoint(terrain, new Vector3(worldX, 0f, worldZ),
//                            out int cellX, out int cellZ,
//                            out float singleMinX, out float singleMaxX, out float singleMinZ, out float singleMaxZ);

//        // Compute brush rectangle in hole indices (brushCells centered on cellX/cellZ)
//        int halfBrush = Mathf.Max(0, paintBrushCells / 2);
//        int holesRes = terrain.terrainData.holesResolution;
//        int xStart = Mathf.Clamp(cellX - halfBrush, 0, holesRes - 1);
//        int zStart = Mathf.Clamp(cellZ - halfBrush, 0, holesRes - 1);
//        int xEnd = Mathf.Clamp(cellX + halfBrush, 0, holesRes - 1);
//        int zEnd = Mathf.Clamp(cellZ + halfBrush, 0, holesRes - 1);

//        // Convert indices to world X/Z bounds (exact cell-aligned, covers full cells, no gaps)
//        float cellSizeX = terrain.terrainData.size.x / holesRes;
//        float cellSizeZ = terrain.terrainData.size.z / holesRes;
//        float minX = terrain.transform.position.x + xStart * cellSizeX;
//        float maxX = terrain.transform.position.x + (xEnd + 1) * cellSizeX;
//        float minZ = terrain.transform.position.z + zStart * cellSizeZ;
//        float maxZ = terrain.transform.position.z + (zEnd + 1) * cellSizeZ;

//        // Sample a few points and take the max surface Y to place highlight consistently on slopes
//        float pad = conformPad;
//        float cx = (minX + maxX) * 0.5f;
//        float cz = (minZ + maxZ) * 0.5f;
//        float halfX = (maxX - minX) * 0.5f;
//        float halfZ = (maxZ - minZ) * 0.5f;

//        float sCenter = terrain.SampleHeight(new Vector3(cx, 0f, cz)) + terrain.transform.position.y;
//        float s00 = terrain.SampleHeight(new Vector3(minX, 0f, minZ)) + terrain.transform.position.y;
//        float s10 = terrain.SampleHeight(new Vector3(maxX, 0f, minZ)) + terrain.transform.position.y;
//        float s11 = terrain.SampleHeight(new Vector3(maxX, 0f, maxZ)) + terrain.transform.position.y;
//        float s01 = terrain.SampleHeight(new Vector3(minX, 0f, maxZ)) + terrain.transform.position.y;
//        float surfaceYmax = Mathf.Max(sCenter, s00, s10, s11, s01) + pad;

//        // Determine highlight Y
//        float y;
//        if (cursorHighlightOneTileAbove)
//            y = surfaceYmax + tileHighlightYOffset + (blockHeight * 0.5f);
//        else
//            y = surfaceYmax + tileHighlightYOffset + (tileHighlightHeight * 0.5f);

//        // Position and scale preview/highlight to exactly cover painted hole cells (no gaps)
//        Vector3 highlightPos = new Vector3(cx, y, cz);
//        _cursorTileHighlight.position = highlightPos;

//        // The baked mesh was built for one tileSide x tileHighlightHeight x tileSide.
//        // Scale it so its X/Z exactly equals (maxX - minX) / tileSide * 1.
//        float scaleX = Mathf.Max(0.00001f, (maxX - minX) / tileSide);
//        float scaleZ = Mathf.Max(0.00001f, (maxZ - minZ) / tileSide);
//        _cursorTileHighlight.localScale = new Vector3(scaleX, 1f, scaleZ);

//        if (!_cursorTileHighlight.gameObject.activeSelf) _cursorTileHighlight.gameObject.SetActive(true);
//    }

//    void HideCursorFollowHighlight()
//    {
//        if (_cursorTileHighlight != null && _cursorTileHighlight.gameObject.activeSelf)
//            _cursorTileHighlight.gameObject.SetActive(false);
//    }

//    void EnsureCursorTileHighlight()
//    {
//        if (_cursorTileHighlight != null) return;

//        var root = GetOrCreateTileHighlightsRoot();
//        var go = new GameObject("CursorTileHighlight");

//        go.transform.SetParent(root, worldPositionStays: false);
//        go.transform.localRotation = Quaternion.identity;

//        // Build a topless box mesh sized to exactly tileSide x tileHighlightHeight x tileSide:
//        // half extents equals half of those world sizes.
//        float halfX = tileSide * 0.5f;
//        float halfY = tileHighlightHeight * 0.5f; // << use small visual height
//        float halfZ = tileSide * 0.5f;

//        Mesh mesh = BuildBoxWithoutTopMesh(halfX, halfY, halfZ);
//        mesh.name = $"CursorTileHighlightMesh_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
//        _cursorHighlightMesh = mesh;

//        var mf = go.AddComponent<MeshFilter>();
//        mf.sharedMesh = mesh;

//        var mr = go.AddComponent<MeshRenderer>();
//        if (tileHighlightMaterial != null) mr.sharedMaterial = tileHighlightMaterial;
//        else
//        {
//            var mat = new Material(Shader.Find("Standard"));
//            mat.color = new Color(0.2f, 0.8f, 1f, 0.35f);
//            mat.SetFloat("_Mode", 3);
//            mr.sharedMaterial = mat;
//        }

//        // ensure no collider
//        var col = go.GetComponent<Collider>();
//        if (col != null) DestroyImmediateIfEditor(col);

//        // keep world size baked into mesh; scale at show-time to match hole cell sizes
//        go.transform.localScale = Vector3.one;

//        go.hideFlags = HideFlags.DontSave;
//        go.SetActive(false);

//        _cursorTileHighlight = go.transform;
//    }

//    // Ray helper used for painting and other aim operations
//    Ray GetAimRay(Camera cam)
//    {
//        if (cam == null) return default;
//        if (Cursor.lockState == CursorLockMode.Locked)
//            return cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
//        return cam.ScreenPointToRay(Input.mousePosition);
//    }

//    bool RaycastToTerrain(Ray ray, out RaycastHit hit)
//    {
//        // Raycast against terrain colliders (if present)
//        foreach (var t in Terrain.activeTerrains)
//        {
//            if (t == null || t.terrainData == null) continue;
//            var tc = t.GetComponent<TerrainCollider>();
//            if (tc == null) continue;
//            if (tc.Raycast(ray, out hit, Mathf.Infinity)) return true;
//        }
//        hit = default;
//        return false;
//    }

//    void DestroyImmediateIfEditor(UnityEngine.Object o)
//    {
//        if (o == null) return;
//        if (Application.isPlaying) Destroy(o);
//        else DestroyImmediate(o);
//    }

//    // --- Tile highlights root factory (used by cursor highlight) ---
//    Transform GetOrCreateTileHighlightsRoot()
//    {
//        const string rootName = "TileHighlights_Player";
//        var found = transform.Find(rootName);
//        if (found != null) return found;
//        var go = new GameObject(rootName);
//        go.transform.SetParent(transform, worldPositionStays: false);
//        go.transform.localPosition = Vector3.zero;
//        go.transform.localRotation = Quaternion.identity;
//        go.transform.localScale = Vector3.one;
//        return go.transform;
//    }

//    // --- Subsurface (topless meshes) ---
//    // Replace the existing PopulateSubsurfaceColumns method with this tightened version.
//    // Key changes:
//    // - larger guaranteed overlap to eliminate micro-gaps (epsilonOverlap = 0.001f)
//    // - force exact cell centers for positions and exact local vertex X/Z to min/max local extents
//    // - ensure transform.localScale == Vector3.one and mesh bounds are recalculated / uploaded
//    void PopulateSubsurfaceColumns()
//    {
//        if (centerTransform == null) return;

//        Vector3 centerWorld = centerTransform.position;
//        if (snapGridToCenter)
//        {
//            centerWorld.x = Mathf.Round(centerWorld.x / tileSide) * tileSide;
//            centerWorld.y = Mathf.Round(centerWorld.y / blockHeight) * blockHeight;
//            centerWorld.z = Mathf.Round(centerWorld.z / tileSide) * tileSide;
//        }

//        int centerCellX = Mathf.RoundToInt(centerWorld.x / tileSide);
//        int centerCellZ = Mathf.RoundToInt(centerWorld.z / tileSide);
//        int s = Mathf.Max(0, spawnRadiusCells);

//        // collect per-terrain cells
//        var terrainCells = new Dictionary<Terrain, List<(int gx, int gz, float minX, float maxX, float minZ, float maxZ, float topY)>>();

//        // Remove previous combined surface children so we rebuild deterministically.
//        for (int i = root.childCount - 1; i >= 0; i--)
//        {
//            var ch = root.GetChild(i);
//            if (ch == null) continue;
//            if (Application.isPlaying) Destroy(ch.gameObject); else DestroyImmediate(ch.gameObject);
//        }
//        _existingSub.Clear();
//        subsurfaceTopWorldY.Clear();

//        // Collect cells (gx,gz) and per-cell exact world bounds + computed subsurface top Y
//        var cells = new List<(int gx, int gz, float minX, float maxX, float minZ, float maxZ, float topY)>();
//        for (int oz = -s; oz <= s; oz++)
//        {
//            for (int ox = -s; ox <= s; ox++)
//            {
//                int d2 = ox * ox + oz * oz;
//                if (d2 > s * s) continue;

//                int gx = centerCellX + ox;
//                int gz = centerCellZ + oz;

//                float halfTile = tileSide * 0.5f;
//                Vector3 sampleCenter = new Vector3(gx * tileSide + halfTile, 0f, gz * tileSide + halfTile);
//                Terrain terrain = FindTerrainAtPosition(sampleCenter);
//                if (terrain == null || terrain.terrainData == null) continue;

//                ComputeCellFromPoint(terrain, sampleCenter, out int cellX, out int cellZ,
//                                     out float minX, out float maxX, out float minZ, out float maxZ);

//                // robust 5-sample to get surface Y and compute subsurface cell/top
//                float cx = (minX + maxX) * 0.5f;
//                float cz = (minZ + maxZ) * 0.5f;
//                float sCenter = terrain.SampleHeight(new Vector3(cx, 0f, cz)) + terrain.transform.position.y;
//                float s00 = terrain.SampleHeight(new Vector3(minX, 0f, minZ)) + terrain.transform.position.y;
//                float s10 = terrain.SampleHeight(new Vector3(maxX, 0f, minZ)) + terrain.transform.position.y;
//                float s11 = terrain.SampleHeight(new Vector3(maxX, 0f, maxZ)) + terrain.transform.position.y;
//                float s01 = terrain.SampleHeight(new Vector3(minX, 0f, maxZ)) + terrain.transform.position.y;
//                float surfaceYmax = Mathf.Max(sCenter, s00, s10, s11, s01) + conformPad;

//                int surfaceCellIndex = Mathf.FloorToInt((surfaceYmax - 0.0001f) / blockHeight);
//                // top world Y of the subsurface layer (use integer cell top)
//                float topY = surfaceCellIndex * blockHeight + subsurfaceYOffset;

//                if (!terrainCells.TryGetValue(terrain, out var list))
//                {
//                    list = new List<(int, int, float, float, float, float, float)>();
//                    terrainCells[terrain] = list;
//                }
//                list.Add((gx, gz, minX, maxX, minZ, maxZ, topY));
//            }
//        }

//        // Clear global subsurface root children (we create per-terrain children)
//        Transform globalRoot = GetOrCreateSubsurfaceRoot();
//        if (globalRoot == null) return;

//        // remove previous children
//        for (int i = globalRoot.childCount - 1; i >= 0; i--)
//        {
//            var keys = new[] {
//                CornerKey(ci.minX, ci.minZ),
//                CornerKey(ci.maxX, ci.minZ),
//                CornerKey(ci.maxX, ci.maxZ),
//                CornerKey(ci.minX, ci.maxZ)
//            };
//            foreach (var k in keys)
//            {
//                if (!cornerTop.TryGetValue(k, out float cur)) cornerTop[k] = ci.topY;
//                else cornerTop[k] = Mathf.Max(cur, ci.topY);
//            }
//        }

//        // compute bottom (top - blockHeight) per corner
//        var cornerBottom = new Dictionary<string, float>();
//        foreach (var kv in cornerTop) cornerBottom[kv.Key] = kv.Value - blockHeight;

//        // vertex dedupe and mesh build
//        var vertIndex = new Dictionary<string, int>();
//        var verts = new List<Vector3>();
//        var uvs = new List<Vector2>();
//        Func<float, float, float, int> GetVertexIndex = (x, z, y) =>
//        {
//            string k = x.ToString("R") + "|" + z.ToString("R") + "|" + y.ToString("R");
//            if (vertIndex.TryGetValue(k, out int idx)) return idx;
//            idx = verts.Count;
//            vertIndex[k] = idx;
//            verts.Add(new Vector3(x, y, z));
//            uvs.Add(new Vector2(x, z));
//            return idx;
//        };

//        var tris = new List<int>();

//        // For each cell create bottom face and 4 sides (no top). Shared corner vertices ensure exact tiling.
//        foreach (var ci in cells)
//        {
//            float x0 = ci.minX, x1 = ci.maxX, z0 = ci.minZ, z1 = ci.maxZ;
//            string k00 = CornerKey(x0, z0);
//            string k10 = CornerKey(x1, z0);
//            string k11 = CornerKey(x1, z1);
//            string k01 = CornerKey(x0, z1);

//            float t00 = cornerTop[k00], t10 = cornerTop[k10], t11 = cornerTop[k11], t01 = cornerTop[k01];
//            float b00 = cornerBottom[k00], b10 = cornerBottom[k10], b11 = cornerBottom[k11], b01 = cornerBottom[k01];

//            int bt00 = GetVertexIndex(x0, z0, b00);
//            int bt10 = GetVertexIndex(x1, z0, b10);
//            int bt11 = GetVertexIndex(x1, z1, b11);
//            int bt01 = GetVertexIndex(x0, z1, b01);

//            int tp00 = GetVertexIndex(x0, z0, t00);
//            int tp10 = GetVertexIndex(x1, z0, t10);
//            int tp11 = GetVertexIndex(x1, z1, t11);
//            int tp01 = GetVertexIndex(x0, z1, t01);

//            // bottom (two triangles) - winding: downwards
//            tris.AddRange(new[] { bt00, bt11, bt10 });
//            tris.AddRange(new[] { bt00, bt01, bt11 });

//            // side 0: (x0,z0)->(x1,z0)
//            tris.AddRange(new[] { bt00, bt10, tp10 });
//            tris.AddRange(new[] { bt00, tp10, tp00 });

//            // side 1: (x1,z0)->(x1,z1)
//            tris.AddRange(new[] { bt10, bt11, tp11 });
//            tris.AddRange(new[] { bt10, tp11, tp10 });

//            // side 2: (x1,z1)->(x0,z1)
//            tris.AddRange(new[] { bt11, bt01, tp01 });
//            tris.AddRange(new[] { bt11, tp01, tp11 });

//            // side 3: (x0,z1)->(x0,z0)
//            tris.AddRange(new[] { bt01, bt00, tp00 });
//            tris.AddRange(new[] { bt01, tp00, tp01 });

//            // record center top Y per cell for lookup (used by PopulateResourceBlocks through subsurface children normally)
//            subsurfaceTopWorldY[(ci.gx, ci.gz)] = Mathf.Max(t00, t10, t11, t01);
//        }

//        var mesh = new Mesh();
//        mesh.indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
//        mesh.SetVertices(verts);
//        mesh.SetTriangles(tris, 0);
//        mesh.SetUVs(0, uvs);
//        mesh.RecalculateNormals();
//        mesh.RecalculateBounds();
//#if UNITY_2017_3_OR_NEWER
//        try { mesh.UploadMeshData(false); } catch { }
//#endif

//        string goName = $"SlopedFiller_SurfaceMesh_{centerCellX}_{centerCellZ}";
//        mesh.name = goName;

//        var go = new GameObject(goName);
//        go.transform.SetParent(root, worldPositionStays: false);
//        go.transform.localPosition = Vector3.zero;
//        go.transform.localRotation = Quaternion.identity;
//        go.transform.localScale = Vector3.one;

//        var mf = go.AddComponent<MeshFilter>();
//        var mr = go.AddComponent<MeshRenderer>();
//        mf.sharedMesh = mesh;
//        if (subsurfaceMaterial != null) mr.sharedMaterial = subsurfaceMaterial;
//        else
//        {
//            var mat = new Material(Shader.Find("Standard"));
//            mat.color = Color.gray;
//            mr.sharedMaterial = mat;
//        }

//        // conservative collider so other systems that expect a collider don't throw
//        var bc = go.AddComponent<BoxCollider>();
//        float minXAll = float.MaxValue, maxXAll = float.MinValue, minZAll = float.MaxValue, maxZAll = float.MinValue;
//        float minYAll = float.MaxValue, maxYAll = float.MinValue;
//        foreach (var v in verts)
//        {
//            minXAll = Math.Min(minXAll, v.x); maxXAll = Math.Max(maxXAll, v.x);
//            minZAll = Math.Min(minZAll, v.z); maxZAll = Math.Max(maxZAll, v.z);
//            minYAll = Math.Min(minYAll, v.y); maxYAll = Math.Max(maxYAll, v.y);
//        }
//        bc.center = new Vector3((minXAll + maxXAll) * 0.5f, (minYAll + maxYAll) * 0.5f, (minZAll + maxZAll) * 0.5f);
//        bc.size = new Vector3(Mathf.Max(0.001f, maxXAll - minXAll), Mathf.Max(0.001f, maxYAll - minYAll), Mathf.Max(0.001f, maxZAll - minZAll));

//        // register runtime mesh so we can clean it up later
//        if (!_runtimeMeshes.Contains(mesh)) _runtimeMeshes.Add(mesh);

//        // record created transform so other code that searches for subsurface children can detect it
//        _existingSub[go.name] = go.transform;
//    }

//    // --- Resource blocks (full discrete sphere around player) ---
//    void PopulateResourceBlocks()
//    {
//        Vector3 centerWorld = centerTransform.position; // DO NOT snap here — follow player's exact X/Z/Y

//        int centerCellX = Mathf.RoundToInt(centerWorld.x / tileSide);
//        int centerCellY = Mathf.RoundToInt(centerWorld.y / blockHeight);
//        int centerCellZ = Mathf.RoundToInt(centerWorld.z / tileSide);

//        // Build mapping of subsurface top-most gy per (gx,gz) — only used to prevent placing a ResourceBlock at the exact same integer cell as a subsurface top.
//        var subsurfaceMaxGy = new Dictionary<(int gx, int gz), int>();
//        GameObject globalSubsRootGo = GameObject.Find("SubsurfaceFillers_Player");
//        Transform subsRoot = globalSubsRootGo != null ? globalSubsRootGo.transform : transform.Find("SubsurfaceFillers_Player");
//        if (subsRoot != null)
//        {
//            for (int i = 0; i < subsRoot.childCount; i++)
//            {
//                var ch = subsRoot.GetChild(i);
//                if (ch == null) continue;
//                if (!ch.name.StartsWith("SphereBlock_") && !ch.name.StartsWith("SlopedFiller_")) continue;

//                int gx = Mathf.RoundToInt(ch.position.x / tileSide);
//                int gy = Mathf.RoundToInt(ch.position.y / blockHeight);
//                int gz = Mathf.RoundToInt(ch.position.z / tileSide);

//                var parts = ch.name.Split('_');
//                if (parts.Length >= 4)
//                {
//                    if (int.TryParse(parts[1], out int px)) gx = px;
//                    if (int.TryParse(parts[2], out int py)) gy = py;
//                    if (int.TryParse(parts[3], out int pz)) gz = pz;
//                }

//                var key = (gx, gz);
//                if (!subsurfaceMaxGy.TryGetValue(key, out int existing) || gy > existing)
//                    subsurfaceMaxGy[key] = gy;
//            }
//        }

//        int s = Mathf.Max(0, spawnRadiusCells);
//        int c = Mathf.Max(s, cleanupRadiusCells);
//        int sSq = s * s;
//        int cSq = c * c;

//        Transform root = GetOrCreateRoot();
//        if (root == null) return;

//        _desired.Clear();
//        _desiredPos.Clear();

//        // full discrete sphere (3D) - always spawn in radius except skip exact cell index occupied by subsurface top
//        for (int oy = -s; oy <= s; oy++)
//        {
//            for (int oz = -s; oz <= s; oz++)
//            {
//                for (int ox = -s; ox <= s; ox++)
//                {
//                    int d2 = ox * ox + oy * oy + oz * oz;
//                    if (d2 > sSq) continue;

//                    int gx = centerCellX + ox;
//                    int gy = centerCellY + oy;
//                    int gz = centerCellZ + oz;

//                    // skip only when this cube would be placed at the exact same integer cell index as the subsurface top
//                    if (subsurfaceMaxGy.TryGetValue((gx, gz), out int subsGy) && gy == subsGy)
//                        continue;

//                    Vector3 cellCenter = new Vector3(
//                        gx * tileSide + tileSide * 0.5f,
//                        gy * blockHeight + blockHeight * 0.5f,
//                        gz * tileSide + tileSide * 0.5f
//                    );

//                    // TERRAIN ENFORCEMENT:
//                    // Never place a ResourceBlock whose TOP would be on or above the terrain surface in this X/Z column.
//                    Vector3 sampleCenter = new Vector3(gx * tileSide + tileSide * 0.5f, 0f, gz * tileSide + tileSide * 0.5f);
//                    Terrain terrain = FindTerrainAtPosition(sampleCenter);
//                    if (terrain != null && terrain.terrainData != null)
//                    {
//                        float half = tileSide * 0.5f;
//                        float cx = sampleCenter.x;
//                        float cz = sampleCenter.z;
//                        float minX = cx - half;
//                        float maxX = cx + half;
//                        float minZ = cz - half;
//                        float maxZ = cz + half;

//                        // 5-sample (center + 4 corners) sampling then take maximum (robust against slopes)
//                        float sCenter = terrain.SampleHeight(new Vector3(cx, 0f, cz)) + terrain.transform.position.y;
//                        float s00 = terrain.SampleHeight(new Vector3(minX, 0f, minZ)) + terrain.transform.position.y;
//                        float s10 = terrain.SampleHeight(new Vector3(maxX, 0f, minZ)) + terrain.transform.position.y;
//                        float s11 = terrain.SampleHeight(new Vector3(maxX, 0f, maxZ)) + terrain.transform.position.y;
//                        float s01 = terrain.SampleHeight(new Vector3(minX, 0f, maxZ)) + terrain.transform.position.y;

//                        float surfaceYmax = Mathf.Max(sCenter, s00, s10, s11, s01) + conformPad;

//                        float cellTop = cellCenter.y + (blockHeight * 0.5f);

//                        // enforce: do NOT place if cellTop is >= surfaceYmax (on or above surface)
//                        if (cellTop >= surfaceYmax - 0.0005f)
//                            continue;
//                    }

//                    string name = $"ResourceBlock_{gx}_{gy}_{gz}";
//                    _desired.Add(name);
//                    _desiredPos[name] = cellCenter;
//                }
//            }
//        }

//        // map existing children (only care about ResourceBlock_ under root)
//        _existing.Clear();
//        for (int i = 0; i < root.childCount; i++)
//        {
//            var ch = root.GetChild(i);
//            if (ch == null) continue;
//            if (!ch.name.StartsWith("ResourceBlock_")) continue;
//            _existing[ch.name] = ch;
//        }

//        // create missing (bounded)
//        int created2 = 0;
//        foreach (var kv in _desiredPos)
//        {
//            if (created2 >= maxCreatesPerFrame) break;
//            string name = kv.Key;
//            Vector3 pos = kv.Value;
//            if (_existing.ContainsKey(name)) continue;

//            CreateCube(root, name, pos);
//            var tr = root.Find(name);
//            if (tr != null) _existing[name] = tr;
//            created2++;
//        }

//        // destroy outside cleanup sphere (bounded)
//        _tempList.Clear();
//        foreach (var kv in _existing) _tempList.Add(kv.Key);

//        int destroyed2 = 0;
//        for (int i = 0; i < _tempList.Count && destroyed2 < maxDestroysPerFrame; i++)
//        {
//            string childName = _tempList[i];
//            if (_desired.Contains(childName)) continue;

//            var tr = _existing[childName];
//            if (tr == null) continue;

//            var parts = childName.Split('_');
//            if (parts.Length != 4) continue;
//            if (!int.TryParse(parts[1], out int gx)) continue;
//            if (!int.TryParse(parts[2], out int gy)) continue;
//            if (!int.TryParse(parts[3], out int gz)) continue;

//            int ox = gx - centerCellX;
//            int oy = gy - centerCellY;
//            int oz = gz - centerCellZ;
//            int dist2 = ox * ox + oy * oy + oz * oz;
//            if (dist2 <= cSq) continue;

//            if (Application.isPlaying) Destroy(tr.gameObject);
//            else DestroyImmediate(tr.gameObject);
//            destroyed2++;
//        }
//    }

//    // shared helpers
//    void CreateCube(Transform parent, string name, Vector3 worldPos)
//    {
//        var existing = parent.Find(name);
//        GameObject go;
//        if (existing == null)
//        {
//            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
//            go.name = name;
//            go.transform.SetParent(parent, worldPositionStays: false);
//        }
//        else
//        {
//            go = existing.gameObject;
//        }

//        go.transform.position = worldPos;
//        go.transform.rotation = Quaternion.identity;
//        go.transform.localScale = new Vector3(tileSide, blockHeight, tileSide);

//        var mr = go.GetComponent<MeshRenderer>();
//        if (mr != null && fillMaterial != null) mr.sharedMaterial = fillMaterial;

//        var bc = go.GetComponent<BoxCollider>() ?? go.AddComponent<BoxCollider>();
//        bc.center = Vector3.zero;
//        bc.size = new Vector3(tileSide, blockHeight, tileSide);
//    }

//    Transform GetOrCreateRoot()
//    {
//        const string rootName = "ResourceFillers_Player";
//        var found = transform.Find(rootName);
//        if (found != null) return found;
//        var go = new GameObject(rootName);
//        go.transform.SetParent(transform, worldPositionStays: false);
//        go.transform.localPosition = Vector3.zero;
//        go.transform.localRotation = Quaternion.identity;
//        go.transform.localScale = Vector3.one;
//        return go.transform;
//    }

//    Transform GetOrCreateSubsurfaceRoot()
//    {
//        const string rootName = "SubsurfaceFillers_Player";
//        var found = transform.Find(rootName);
//        if (found != null) return found;
//        var go = new GameObject(rootName);
//        go.transform.SetParent(transform, worldPositionStays: false);
//        go.transform.localPosition = Vector3.zero;
//        go.transform.localRotation = Quaternion.identity;
//        go.transform.localScale = Vector3.one;
//        return go.transform;
//    }

//    Mesh BuildBoxWithoutTopMesh(float halfX, float halfY, float halfZ)
//    {
//        var m = new Mesh();
//        Vector3[] v = new Vector3[]
//        {
//                    new Vector3(-halfX, -halfY, -halfZ),
//                    new Vector3( halfX, -halfY, -halfZ),
//                    new Vector3( halfX, -halfY,  halfZ),
//                    new Vector3(-halfX, -halfY,  halfZ),
//                    new Vector3(-halfX,  halfY, -halfZ),
//                    new Vector3( halfX,  halfY, -halfZ),
//                    new Vector3( halfX,  halfY,  halfZ),
//                    new Vector3(-halfX,  halfY,  halfZ),
//        };

//        List<int> tris = new List<int>();
//        tris.AddRange(new int[] { 0, 2, 1, 0, 3, 2 });
//        tris.AddRange(new int[] { 4, 1, 0, 4, 5, 1 });
//        tris.AddRange(new int[] { 5, 2, 1, 5, 6, 2 });
//        tris.AddRange(new int[] { 7, 3, 2, 7, 2, 6 });
//        tris.AddRange(new int[] { 4, 0, 3, 4, 3, 7 });

//        m.vertices = v;
//        m.triangles = tris.ToArray();

//        Vector2[] uv = new Vector2[v.Length];
//        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(v[i].x / (halfX * 2f) + 0.5f, v[i].z / (halfZ * 2f) + 0.5f);
//        m.uv = uv;
//        m.RecalculateNormals();
//        m.RecalculateBounds();
//        return m;
//    }

//    // find first terrain that contains X/Z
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

//    // --- Paint utilities (copied/adapted from LEFTCLICK PAINTHOLE.cs) ---

//    // Compute which hole cell a world point maps to (returns that cell bounds too)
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

//    // rest of ToggleHoleRect unchanged...
//    void ToggleHoleRect(Terrain terrain, int xStart, int zStart, int xEnd, int zEnd, bool shiftToErase)
//    {
//        if (terrain == null || terrain.terrainData == null) return;
//        var td = terrain.terrainData;
//        int res = td.holesResolution;
//        if (res <= 0) return;

//        int xs = Mathf.Clamp(xStart, 0, res - 1);
//        int zs = Mathf.Clamp(zStart, 0, res - 1);
//        int xe = Mathf.Clamp(xEnd, 0, res - 1);
//        int ze = Mathf.Clamp(zEnd, 0, res - 1);
//        if (xe < xs || ze < zs) return;

//        int width = xe - xs + 1;
//        int height = ze - zs + 1;

//        bool[,] current;
//        try
//        {
//            current = td.GetHoles(xs, zs, width, height);
//        }
//        catch
//        {
//            // if GetHoles not supported in this Unity version, assume not-holes
//            current = new bool[height, width];
//        }

//        bool anyHole = false;
//        for (int z = 0; z < height && !anyHole; z++)
//            for (int x = 0; x < width && !anyHole; x++)
//                if (current[z, x]) anyHole = true;

//        bool erase = shiftToErase || anyHole;

//#if UNITY_EDITOR
//        try { UnityEditor.Undo.RecordObject(td, erase ? "Erase Terrain Holes" : "Paint Terrain Holes"); } catch { }
//#endif
//        bool[,] holes = new bool[height, width];
//        for (int z = 0; z < height; z++)
//            for (int x = 0; x < width; x++)
//                holes[z, x] = !erase; // if erase => false; else true (paint)

//        try
//        {
//            td.SetHoles(xs, zs, holes);
//        }
//        catch (System.Exception ex)
//        {
//            Debug.LogWarning($"SetHoles failed: {ex.Message}");
//            return;
//        }
//#if UNITY_EDITOR
//        try { UnityEditor.EditorUtility.SetDirty(td); } catch { }
//#endif

//        // Root for filler objects and markers
//        string rootName = $"HoleFillers_{terrain.name}";
//        Transform root = terrain.transform.Find(rootName);
//        if (root == null)
//        {
//            // create root so markers have a place; keep it serialized (no DontSave)
//            var goRoot = new GameObject(rootName);
//            goRoot.transform.SetParent(terrain.transform, worldPositionStays: false);
//            goRoot.transform.localPosition = Vector3.zero;
//            goRoot.transform.localRotation = Quaternion.identity;
//            goRoot.transform.localScale = Vector3.one;
//            root = goRoot.transform;
//        }

//        if (!erase)
//        {
//            // remove any HoleBlock_* child that belongs to the painted rect (includes "_L..." variants)
//            List<Transform> toRemove = null;
//            for (int i = 0; i < root.childCount; i++)
//            {
//                var ch = root.GetChild(i);
//                if (ch == null) continue;
//                if (!ch.name.StartsWith("HoleBlock_")) continue;
//                var parts = ch.name.Split('_');
//                // Accept names with at least "HoleBlock", "x", "z" (suffixes allowed)
//                if (parts.Length < 3) continue;
//                if (!int.TryParse(parts[1], out int cx)) continue;
//                if (!int.TryParse(parts[2], out int cz)) continue;
//                if (cx >= xs && cx <= xe && cz >= zs && cz <= ze)
//                {
//                    if (toRemove == null) toRemove = new List<Transform>();
//                    toRemove.Add(ch);
//                }
//            }

//            if (toRemove != null)
//            {
//                foreach (var t in toRemove)
//                {
//                    if (t == null) continue;
//                    if (Application.isPlaying) Destroy(t.gameObject);
//                    else DestroyImmediate(t.gameObject);
//                }
//            }

//            // Create persistent markers for every cell in the painted rect so fillers are never recreated.
//            float cellSizeX = td.size.x / (float)res;
//            float cellSizeZ = td.size.z / (float)res;
//            for (int cz = zs; cz <= ze; cz++)
//            {
//                for (int cx = xs; cx <= xe; cx++)
//                {
//                    string markerName = $"DoNotPlace_{cx}_{cz}";
//                    if (root.Find(markerName) != null) continue;
//                    var mgo = new GameObject(markerName);
//                    mgo.transform.SetParent(root, worldPositionStays: true);
//                    float centerX = terrain.transform.position.x + (cx + 0.5f) * cellSizeX;
//                    float centerZ = terrain.transform.position.z + (cz + 0.5f) * cellSizeZ;
//                    // place marker at ground level (Y = terrain position Y) to be visible   in hierarchy and scene
//                    mgo.transform.position = new Vector3(centerX, terrain.transform.position.y, centerZ);
//                    // marker has no renderer/collider; serialized as a child so it persists
//                }
//            }
//        }
//        else
//        {
//            // Erasing: remove DoNotPlace markers in the rect so population can recreate fillers
//            List<Transform> markersToRemove = null;
//            for (int cz = zs; cz <= ze; cz++)
//            {
//                for (int cx = xs; cx <= xe; cx++)
//                {
//                    string markerName = $"DoNotPlace_{cx}_{cz}";
//                    var existing = root.Find(markerName);
//                    if (existing != null)
//                    {
//                        if (markersToRemove == null) markersToRemove = new List<Transform>();
//                        markersToRemove.Add(existing);
//                    }
//                }
//            }

//            if (markersToRemove != null)
//            {
//                foreach (var t in markersToRemove)
//                {
//                    if (t == null) continue;
//                    if (Application.isPlaying) Destroy(t.gameObject);
//                    else DestroyImmediate(t.gameObject);
//                }
//            }
//        }
//    }
//}