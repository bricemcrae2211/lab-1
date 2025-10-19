using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[ExecuteAlways]
public class SimpleTerrainDig : MonoBehaviour
{
    [Header("Placement / Parameters")]
    public Camera playerCamera;
    public Material fillMaterial;
    [Tooltip("Distance (world units) to lower the filler cubes from the surface when placeTopAtSurface is false.")]
    public float placeDownOffset = 1f;
    public float blockHeight = 1f;
    [Tooltip("Number of tiles (square) in the placement brush. 1 = single tile, 3 = 3x3, etc.")]
    public int brushCells = 1;

    [Header("Auto populate")]
    public bool autoPopulateUnderTiles = true;
    [Tooltip("Seconds between refresh passes (min 0.001).")]
    public float populateInterval = 1f;
    [Tooltip("Cube radius (world units) around the camera in X/Z to populate.")]
    public float populateRadius = 25f;
    [Tooltip("Distance (world units) from camera beyond which filler objects are removed.")]
    public float cleanupDistance = 100f;

    [Tooltip("Hard world bottom clamp (do not create meshes below this Y).")]
    public float worldBottom = -400f;

    [Header("Placement options")]
    [Tooltip("If true the TOP of the filler cube is placed at the terrain surface (so cube sits 'on' the terrain). If false the cube is inset below the surface using placeDownOffset.")]
    public bool placeTopAtSurface = true;

    // New: if true, top layer will be created as a cube with NO top face;
    // lower layers (L1..LN) will be full cubes (with top).
    public bool topLayerIsToplessCube = true;

    [Tooltip("Small upward pad added to sampled terrain heights to avoid tiny gaps / z-fighting.")]
    public float conformPad = 0.002f;

    // --- Preview settings (hover highlight + click to paint/mark) ---
    [Header("Editor / Hover Preview")]
    public Material previewMaterial;
    public float previewHeight = 1f;

    // New: left-click paint behavior options (moved from LEFTCLICK PAINTHOLE)
    [Header("Left-click paint")]
    [Tooltip("If true, paint immediately while hovering. Otherwise use left-click to toggle.")]
    public bool immediateWhileHover = false;

    double _lastPopulateTime = 0.0;

    // Cached shared meshes (do not destroy)
    Mesh _sharedCubeWithTop;
    Mesh _sharedCubeNoTop;

    // track runtime meshes we created so we can destroy them later
    // maps Mesh instance -> true (set semantics)
    readonly HashSet<Mesh> _runtimeMeshes = new HashSet<Mesh>();

    // Tracks last painted rect per terrain so immediate mode doesn't spam SetHoles
    readonly Dictionary<int, (int xs, int zs, int xe, int ze)> _lastPainted =
        new Dictionary<int, (int, int, int, int)>();

    // GUID helper for naming generated meshes to make them easy to find/clean
    System.Random _rng = new System.Random();

    // Preview runtime objects
    GameObject _previewGO;
    MeshFilter _previewMF;
    MeshRenderer _previewMR;

    void Awake()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        EnsureSharedMeshes();
    }

    void OnEnable()
    {
        // ensure one immediate run when enabled
        _lastPopulateTime = 0.0;
        EnsureSharedMeshes();
    }

    void OnDisable()
    {
        // optional: in editor, we do not auto-destroy runtime meshes here because they should
        // be destroyed by the removal pass. But let's be safe and attempt to clean up runtime meshes
        // that are still tracked when the component is disabled.

    }

    void EnsureSharedMeshes()
    {
        // cache the outward cube meshes from your helper to avoid accidentally destroying them
        try
        {
            _sharedCubeWithTop = TerrainMeshPlacement.GetOutwardCubeMesh(true);
            _sharedCubeNoTop = TerrainMeshPlacement.GetOutwardCubeMesh(false);
        }
        catch
        {
            _sharedCubeWithTop = null;
            _sharedCubeNoTop = null;
        }
    }

    void Update()
    {
        // Hover preview and click handling — integrated LEFTCLICK behavior here.
        try
        {
            HandleHoverPreviewAndClick();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"SimpleTerrainDig: Exception in hover preview: {e.Message}\n{e.StackTrace}");
        }

        if (!autoPopulateUnderTiles) return;

        double now = Time.realtimeSinceStartup;
        double interval = Mathf.Max(0.001f, populateInterval);
        if (now - _lastPopulateTime >= interval)
        {
            try
            {
                PopulateCubeAroundPlayer(populateRadius);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"SimpleTerrainDig: Exception during PopulateCubeAroundPlayer: {e.Message}\n{e.StackTrace}");
            }
            _lastPopulateTime = now;
        }
    }

    // -------------------- Hover preview & left-click paint moved from LEFTCLICK PAINTHOLE --------------------
    void HandleHoverPreviewAndClick()
    {
        Camera cam = playerCamera != null ? playerCamera : Camera.main;
        if (cam == null) { HidePreview(); return; }

        Ray ray = GetAimRay();
        if (!Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, ~0, QueryTriggerInteraction.Ignore))
        {
            HidePreview();
            return;
        }

        // If the ray hit one of our filler children, allow direct layer deletion on click.
        var hitGO = hit.collider ? hit.collider.gameObject : null;
        if (hitGO != null && hitGO.name.StartsWith("HoleBlock_"))
        {
            // Parse name: HoleBlock_{i}_{j} or HoleBlock_{i}_{j}_L{n}
            var parts = hitGO.name.Split('_');
            if (parts.Length >= 3 && int.TryParse(parts[1], out int cx) && int.TryParse(parts[2], out int cz))
            {
                int layerIndex = 0;
                if (parts.Length >= 4 && parts[3].StartsWith("L") && int.TryParse(parts[3].Substring(1), out int li))
                    layerIndex = li;

                if (Input.GetMouseButtonDown(0))
                {
                    // Only allow deletion for layer 2 or deeper (L2, L3, ...)
                    if (layerIndex >= 2)
                    {
                        // Check for blocking colliders between camera and the filler.
                        // If any collider that is NOT a filler (name starting with "HoleBlock_") exists closer than the hit,
                        // block the deletion.
                        bool blocked = false;
                        float maxDist = Mathf.Max(0.0001f, hit.distance - 0.0001f);

                        // reuse the already-declared 'ray' from the top of HandleHoverPreviewAndClick
                        var preHits = Physics.RaycastAll(ray, maxDist, ~0, QueryTriggerInteraction.Ignore);
                        foreach (var ph in preHits)
                        {
                            if (ph.collider == null) continue;
                            // ignore the filler family if they are earlier in ray (rare) — consider only objects not named "HoleBlock_*"
                            var go = ph.collider.gameObject;
                            if (!go.name.StartsWith("HoleBlock_"))
                            {
                                blocked = true;
                                break;
                            }
                        }

                        if (blocked)
                        {
                            // Deletion blocked by other collider in front of the filler.
                            Debug.Log("SimpleTerrainDig: deletion blocked by collider between camera and filler.");
                            HidePreview();
                            return;
                        }

                        // Proceed with deletion and persistent per-layer marker so it won't respawn.
                        Transform root = hitGO.transform.parent;

                        // Detach & destroy runtime mesh if tracked
                        var mf = hitGO.GetComponent<MeshFilter>();
                        if (mf != null)
                        {
                            Mesh m = mf.sharedMesh;
                            mf.sharedMesh = null;
                            if (m != null && _runtimeMeshes.Contains(m))
                            {
                                _runtimeMeshes.Remove(m);
                                if (Application.isPlaying) UnityEngine.Object.Destroy(m);
                                else UnityEngine.Object.DestroyImmediate(m);
                            }
                        }

                        // Destroy the filler GameObject
                        if (Application.isPlaying) UnityEngine.Object.Destroy(hitGO);
                        else UnityEngine.Object.DestroyImmediate(hitGO);

                        // Create a per-layer DoNotPlace marker so PopulateCubeAroundPlayer will skip this specific layer in future
                        string markerName = $"DoNotPlace_{cx}_{cz}_L{layerIndex}";
                        if (root != null && root.Find(markerName) == null)
                        {
                            var mgo = new GameObject(markerName);
                            mgo.transform.SetParent(root, worldPositionStays: true);
                            // position marker at the hit point (or terrain Y if you prefer)
                            mgo.transform.position = hit.point;
                        }

                        HidePreview();
                        return;
                    }
                }
            }

            // If we hit a filler but didn't delete it, hide preview (keep prior behavior)
            HidePreview();
            return;
        }

        // Existing path: only proceed when we hit terrain
        var terrain = hit.collider ? hit.collider.GetComponent<Terrain>() : null;
        if (terrain == null)
        {
            HidePreview();
            return;
        }

        // Compute hovered cell
        ComputeCellFromPoint(terrain, hit.point, out int cellX, out int cellZ,
            out float singleMinX, out float singleMaxX, out float singleMinZ, out float singleMaxZ);

        var td = terrain.terrainData;
        int holesRes = (td != null) ? td.holesResolution : 0;
        if (holesRes <= 0)
        {
            HidePreview();
            return;
        }

        // Compute brush rectangle in hole indices
        int half = Mathf.Max(0, brushCells / 2);
        int xStart = Mathf.Clamp(cellX - half, 0, holesRes - 1);
        int zStart = Mathf.Clamp(cellZ - half, 0, holesRes - 1);
        int xEnd = Mathf.Clamp(cellX + half, 0, holesRes - 1);
        int zEnd = Mathf.Clamp(cellZ + half, 0, holesRes - 1);

        // Convert indices to world X/Z bounds (include full cells)
        float cellSizeX = td.size.x / (float)holesRes;
        float cellSizeZ = td.size.z / (float)holesRes;
        float minX = terrain.transform.position.x + xStart * cellSizeX;
        float maxX = terrain.transform.position.x + (xEnd + 1) * cellSizeX;
        float minZ = terrain.transform.position.z + zStart * cellSizeZ;
        float maxZ = terrain.transform.position.z + (zEnd + 1) * cellSizeZ;

        float topY = terrain.SampleHeight(hit.point) + terrain.transform.position.y;
        UpdatePreview(minX, maxX, minZ, maxZ, topY + 0.01f);

        // Action: immediate or on click (toggle paint/erase)
        bool shiftToErase = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        if (immediateWhileHover)
        {
            var key = terrain.GetInstanceID();
            if (!_lastPainted.TryGetValue(key, out var last) || last.xs != xStart || last.zs != zStart || last.xe != xEnd || last.ze != zEnd)
            {
                // Pass the exact cell the user is pointing at (cellX, cellZ) so we can erase only that tile when appropriate.
                ToggleHoleRect(terrain, xStart, zStart, xEnd, zEnd, cellX, cellZ, shiftToErase);
                _lastPainted[key] = (xStart, zStart, xEnd, zEnd);
            }
        }
        else
        {
            if (Input.GetMouseButtonDown(0))
            {
                ToggleHoleRect(terrain, xStart, zStart, xEnd, zEnd, cellX, cellZ, shiftToErase);
                HidePreview();
            }
        }
    }

    // Toggle: if any cell in rect is currently a hole => erase only the targeted cell in the rect (not the whole rect).
    // If shiftToErase==true then erase the entire rect (legacy behavior / explicit erase).
    void ToggleHoleRect(Terrain terrain, int xStart, int zStart, int xEnd, int zEnd, int targetCellX, int targetCellZ, bool shiftToErase)
    {
        if (terrain == null || terrain.terrainData == null) return;
        var td = terrain.terrainData;
        int res = td.holesResolution;
        if (res <= 0) return;

        int xs = Mathf.Clamp(xStart, 0, res - 1);
        int zs = Mathf.Clamp(zStart, 0, res - 1);
        int xe = Mathf.Clamp(xEnd, 0, res - 1);
        int ze = Mathf.Clamp(zEnd, 0, res - 1);
        if (xe < xs || ze < zs) return;

        // Ensure target is inside rect
        int tx = Mathf.Clamp(targetCellX, xs, xe);
        int tz = Mathf.Clamp(targetCellZ, zs, ze);

        int width = xe - xs + 1;
        int height = ze - zs + 1;

        bool[,] current;
        try
        {
            current = td.GetHoles(xs, zs, width, height);
        }
        catch
        {
            // if GetHoles not supported in this Unity version, assume not-holes
            current = new bool[height, width];
        }

        bool anyHole = false;
        for (int z = 0; z < height && !anyHole; z++)
            for (int x = 0; x < width && !anyHole; x++)
                if (current[z, x]) anyHole = true;

        // New logic:
        // - If shiftToErase => erase entire rect (legacy behavior).
        // - Else if anyHole => erase only the targeted cell (tx,tz).
        // - Else => paint entire rect.
        bool eraseEntire = shiftToErase;
        bool eraseSingle = false;
        if (!eraseEntire && anyHole)
            eraseSingle = true;

#if UNITY_EDITOR
        string undoLabel = eraseEntire ? "Erase Terrain Holes" : eraseSingle ? "Erase Single Terrain Hole" : "Paint Terrain Holes";
        UnityEditor.Undo.RecordObject(td, undoLabel);
#endif

        bool[,] holes = new bool[height, width];

        if (eraseEntire)
        {
            // set whole rect to non-holes (false)
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                    holes[z, x] = false;
        }
        else if (eraseSingle)
        {
            // start from current state and clear only the targeted cell
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                    holes[z, x] = current[z, x];

            int relX = tx - xs;
            int relZ = tz - zs;
            if (relZ >= 0 && relZ < height && relX >= 0 && relX < width)
                holes[relZ, relX] = false; // remove hole at targeted cell
        }
        else
        {
            // paint entire rect (set true)
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                    holes[z, x] = true;
        }

        try
        {
            td.SetHoles(xs, zs, holes);
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"SetHoles failed: {ex.Message}");
        }
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(td);
#endif

        // Root for filler objects and markers
        Transform root = GetOrCreateRoot(terrain);

        if (!eraseEntire && !eraseSingle)
        {
            // Painting: same as before — remove any HoleBlock_* child that belongs to the painted rect (includes "_L..." variants)
            List<Transform> toRemove = null;
            for (int i = 0; i < root.childCount; i++)
            {
                var ch = root.GetChild(i);
                if (ch == null) continue;
                if (!ch.name.StartsWith("HoleBlock_")) continue;
                var parts = ch.name.Split('_');
                if (parts.Length < 3) continue;
                if (!int.TryParse(parts[1], out int cx)) continue;
                if (!int.TryParse(parts[2], out int cz)) continue;
                if (cx >= xs && cx <= xe && cz >= zs && cz <= ze)
                {
                    if (toRemove == null) toRemove = new List<Transform>();
                    toRemove.Add(ch);
                }
            }

            if (toRemove != null)
            {
                foreach (var t in toRemove)
                {
                    if (t == null) continue;

                    // Detach mesh reference to avoid leaks and destroy runtime meshes named "SlopedFiller_*"
                    var mf = t.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        Mesh m = mf.sharedMesh;
                        mf.sharedMesh = null;
                        if (m != null && m.name != null && m.name.StartsWith("SlopedFiller_"))
                        {
                            if (_runtimeMeshes.Contains(m)) _runtimeMeshes.Remove(m);
                            if (Application.isPlaying) UnityEngine.Object.Destroy(m);
                            else UnityEngine.Object.DestroyImmediate(m);
                        }
                    }

                    if (Application.isPlaying) UnityEngine.Object.Destroy(t.gameObject);
                    else UnityEngine.Object.DestroyImmediate(t.gameObject);
                }
            }

            // Create persistent markers for every cell in the painted rect so fillers are never recreated.
            float cellSizeX = td.size.x / (float)res;
            float cellSizeZ = td.size.z / (float)res;
            for (int cz = zs; cz <= ze; cz++)
            {
                for (int cx = xs; cx <= xe; cx++)
                {
                    string markerName = $"DoNotPlace_{cx}_{cz}";
                    if (root.Find(markerName) != null) continue;
                    var mgo = new GameObject(markerName);
                    mgo.transform.SetParent(root, worldPositionStays: true);
                    float centerX = terrain.transform.position.x + (cx + 0.5f) * cellSizeX;
                    float centerZ = terrain.transform.position.z + (cz + 0.5f) * cellSizeZ;
                    mgo.transform.position = new Vector3(centerX, terrain.transform.position.y, centerZ);
                    // marker has no renderer/collider; serialized as a child so it persists
                }
            }
        }
        else if (eraseSingle)
        {
            // Erasing a single tile: remove only the DoNotPlace marker for the targeted cell so population can recreate fillers.
            string markerName = $"DoNotPlace_{tx}_{tz}";
            var existing = root.Find(markerName);
            if (existing != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(existing.gameObject);
                else UnityEngine.Object.DestroyImmediate(existing.gameObject);
            }
        }
        else // eraseEntire
        {
            // Erasing entire rect: remove DoNotPlace markers in the rect so population can recreate fillers
            List<Transform> markersToRemove = null;
            for (int cz = zs; cz <= ze; cz++)
            {
                for (int cx = xs; cx <= xe; cx++)
                {
                    string markerName = $"DoNotPlace_{cx}_{cz}";
                    var existing = root.Find(markerName);
                    if (existing != null)
                    {
                        if (markersToRemove == null) markersToRemove = new List<Transform>();
                        markersToRemove.Add(existing);
                    }
                }
            }

            if (markersToRemove != null)
            {
                foreach (var t in markersToRemove)
                {
                    if (t == null) continue;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(t.gameObject);
                    else UnityEngine.Object.DestroyImmediate(t.gameObject);
                }
            }
        }
    }
    // ------------------------------------------------------------------------------------------------------------

    // Populate tiles only inside an X/Z cube around the camera.
    // Also removes filler children farther than cleanupDistance to reduce total objects.
    void PopulateCubeAroundPlayer(float radius)
    {
        if (playerCamera == null) return;
        Vector3 camPos = playerCamera.transform.position;
        float cleanupSqr = cleanupDistance * cleanupDistance;

        // compute minimum allowed Y for placement based on worldBottom only
        float minAllowedY = worldBottom;

        var terrains = Terrain.activeTerrains;
        if (terrains == null || terrains.Length == 0) return;

        for (int ti = 0; ti < terrains.Length; ti++)
        {
            var t = terrains[ti];
            if (t == null || t.terrainData == null) continue;
            var td = t.terrainData;
            int holesRes = td.holesResolution;
            if (holesRes <= 0) continue;

            float cellX = td.size.x / holesRes;
            float cellZ = td.size.z / holesRes;
            float tileSide = Mathf.Max(0.01f, Mathf.Min(cellX, cellZ));
            float heightY = Mathf.Max(0.05f, blockHeight);

            Vector3 terrainPos = t.transform.position;

            float invCellX = 1f / cellX;
            float minCenterX = camPos.x - radius;
            float maxCenterX = camPos.x + radius;
            int iMin = Mathf.FloorToInt((minCenterX - terrainPos.x) * invCellX - 0.5f);
            int iMax = Mathf.FloorToInt((maxCenterX - terrainPos.x) * invCellX - 0.5f);
            iMin = Mathf.Clamp(iMin, 0, holesRes - 1);
            iMax = Mathf.Clamp(iMax, 0, holesRes - 1);
            if (iMax < iMin) continue;

            float invCellZ = 1f / cellZ;
            float minCenterZ = camPos.z - radius;
            float maxCenterZ = camPos.z + radius;
            int jMin = Mathf.FloorToInt((minCenterZ - terrainPos.z) * invCellZ - 0.5f);
            int jMax = Mathf.FloorToInt((maxCenterZ - terrainPos.z) * invCellZ - 0.5f);
            jMin = Mathf.Clamp(jMin, 0, holesRes - 1);
            jMax = Mathf.Clamp(jMax, 0, holesRes - 1);
            if (jMax < jMin) continue;

            Transform root = GetOrCreateRoot(t);
            if (root == null) continue;

            float verticalOffset = 0.0f;
            Vector3 desiredScaleTop = new Vector3(tileSide, heightY, tileSide);

            HashSet<Transform> visited = new HashSet<Transform>();

            EnsureSharedMeshes();
            Mesh cubeWithTopMesh = _sharedCubeWithTop;
            Mesh cubeNoTopMesh = _sharedCubeNoTop;

            for (int j = jMin; j <= jMax; j++)
            {
                for (int i = iMin; i <= iMax; i++)
                {
                    float worldX = terrainPos.x + (i + 0.5f) * cellX;
                    float worldZ = terrainPos.z + (j + 0.5f) * cellZ;

                    // quick X/Z cull using radius parameter (unchanged)
                    if (Mathf.Abs(worldX - camPos.x) > radius || Mathf.Abs(worldZ - camPos.z) > radius) continue;
                    if (root.Find($"DoNotPlace_{i}_{j}") != null) continue;

                    bool isHole = false;
                    try
                    {
                        bool[,] h = td.GetHoles(i, j, 1, 1);
                        if (h != null && h.Length > 0) isHole = h[0, 0];
                    }
                    catch { isHole = false; }

                    // compute surface samples we'll need
                    float minX = terrainPos.x + i * cellX;
                    float maxX = terrainPos.x + (i + 1) * cellX;
                    float minZ = terrainPos.z + j * cellZ;
                    float maxZ = terrainPos.z + (j + 1) * cellZ;

                    // preserve existing deletion/logic for non-hole top and L1
                    if (!isHole)
                    {
                        // moved to dedicated helper to avoid touching this logic again
                        SimpleTerrainLayerManager.RemoveTopAndL1IfNonHole(root, i, j, _runtimeMeshes);
                    }

                    // center sample for top alignment
                    Vector3 sample = new Vector3(worldX, 0f, worldZ);
                    float surfaceCenterY = t.SampleHeight(sample) + terrainPos.y;

                    float centerYTop;
                    if (placeTopAtSurface)
                        centerYTop = surfaceCenterY + (heightY * 0.5f) - placeDownOffset;
                    else
                        centerYTop = surfaceCenterY - placeDownOffset - (heightY * 0.5f);

                    // Keep startLayer semantics unchanged (preserve L1 handling)
                    int startLayer = !isHole ? 2 : 0;

                    // Create layers downward from top until out of 3D radius or hit worldBottom.
                    int createdForTile = 0;
                    int maxLayersToTry = 512; // safety hard loop cap
                    for (int layer = startLayer; layer < maxLayersToTry; layer++)
                    {
                        // If there is a per-layer DoNotPlace marker, skip this layer
                        string perLayerMarker = $"DoNotPlace_{i}_{j}_L{layer}";
                        if (root.Find(perLayerMarker) != null)
                            continue;

                        float centerY = centerYTop - layer * (heightY + verticalOffset);
                        Vector3 centerPos = new Vector3(worldX, centerY, worldZ);

                        // enforce world bottom clamp
                        if (centerPos.y < minAllowedY || centerPos.y < worldBottom)
                            break;

                        // 3D distance from camera
                        float dx = centerPos.x - camPos.x;
                        float dy = centerPos.y - camPos.y;
                        float dz = centerPos.z - camPos.z;
                        float d2 = dx * dx + dy * dy + dz * dz;
                        if (d2 > radius * radius)
                        {
                            // layer out of camera 3D radius: stop creating lower layers for this tile
                            break;
                        }

                        string name = layer == 0 ? $"HoleBlock_{i}_{j}" : $"HoleBlock_{i}_{j}_L{layer}";

                        bool forceOutwardCubeNoTop = (layer == 0 && topLayerIsToplessCube) || (layer == 1);
                        bool useOutwardCubeWithTop = !forceOutwardCubeNoTop;

                        Transform existing = root.Find(name);
                        if (existing != null)
                        {
                            visited.Add(existing);

                            var mf = existing.GetComponent<MeshFilter>();
                            Mesh existingMesh = mf ? mf.sharedMesh : null;

                            bool posScaleMatch = (existing.position - centerPos).sqrMagnitude < 0.0001f
                                                && (existing.localScale - desiredScaleTop).sqrMagnitude < 0.0001f;
                            bool meshMatches = forceOutwardCubeNoTop
                                ? (existingMesh == cubeNoTopMesh || (existingMesh != null && existingMesh.name != null && existingMesh.name.StartsWith("SlopedFiller_")))
                                : existingMesh == cubeWithTopMesh;

                            if (posScaleMatch && meshMatches)
                            {
                                createdForTile++;
                                continue;
                            }
                        }

                        PlaceOrUpdateFiller(root, name, centerPos, tileSide, heightY, fillMaterial, useOutwardCubeWithTop, forceOutwardCubeNoTop);

                        var child = root.Find(name);
                        if (child != null) visited.Add(child);

                        createdForTile++;
                    }
                }
            }

            // cleanup distant unvisited children (now uses full 3D distance)
            List<Transform> toDestroy = null;
            for (int ci = 0; ci < root.childCount; ci++)
            {
                var ch = root.GetChild(ci);
                if (ch == null) continue;
                if (!ch.name.StartsWith("HoleBlock_")) continue;
                if (visited.Contains(ch)) continue;

                Vector3 p = ch.position;
                float dx = p.x - camPos.x;
                float dy = p.y - camPos.y;
                float dz = p.z - camPos.z;
                float d2 = dx * dx + dy * dy + dz * dz;
                if (d2 > cleanupSqr)
                {
                    if (toDestroy == null) toDestroy = new List<Transform>();
                    toDestroy.Add(ch);
                }
            }

            if (toDestroy != null)
            {
                foreach (var ch in toDestroy)
                {
                    if (ch == null) continue;
                    var mf = ch.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        Mesh mesh = mf.sharedMesh;
                        mf.sharedMesh = null;
                        if (mesh != null)
                        {
                            if (_runtimeMeshes.Contains(mesh))
                            {
                                _runtimeMeshes.Remove(mesh);
                                if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
                                else UnityEngine.Object.DestroyImmediate(mesh);
                            }
                        }
                    }

                    if (Application.isPlaying) UnityEngine.Object.Destroy(ch.gameObject);
                    else UnityEngine.Object.DestroyImmediate(ch.gameObject);
                }
            }
        }
    }

    Transform GetOrCreateRoot(Terrain t)
    {
        if (t == null) return null;
        string rootName = $"HoleFillers_{t.name}";
        var found = t.transform.Find(rootName);
        if (found != null) return found;
        var go = new GameObject(rootName);
        // parent without preserving world position so children align with terrain local coords
        go.transform.SetParent(t.transform, worldPositionStays: false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go.transform;
    }

    // Updated signature: two flags:
    // - useOutwardCubeWithTop: true -> use cube-with-top mesh
    // - forceOutwardCubeNoTop: true -> use cube-no-top mesh (overrides sloped behaviour)
    void PlaceOrUpdateFiller(Transform parentRoot, string name, Vector3 centerPos, float side, float heightY, Material mat, bool useOutwardCubeWithTop, bool forceOutwardCubeNoTop)
    {
        if (parentRoot == null) return;

        // reuse by name
        Transform child = parentRoot.Find(name);
        GameObject go;
        if (child != null) go = child.gameObject;
        else
        {
            go = new GameObject(name);
            // Set parent and keep local transform relative to terrain
            go.transform.SetParent(parentRoot, worldPositionStays: false);
        }

        // Place object at desired center and reset rotation
        go.transform.position = centerPos;
        go.transform.rotation = Quaternion.identity;

        // Compute half extents in X/Z (we use side as full side length)
        float halfX = side * 0.5f;
        float halfZ = side * 0.5f;

        var mf = go.GetComponent<MeshFilter>();
        if (!mf) mf = go.AddComponent<MeshFilter>();

        var mr = go.GetComponent<MeshRenderer>();
        if (!mr) mr = go.AddComponent<MeshRenderer>();
        if (mat != null) mr.sharedMaterial = mat;
        else if (mr.sharedMaterial == null) mr.sharedMaterial = new Material(Shader.Find("Standard")) { color = Color.black };

        // Find the terrain (search up the parent chain) so we can sample corner heights.
        // We perform this lookup early because the topless cube case now builds a per-instance
        // sloped (no-top) mesh that conforms to the terrain corners when possible.
        Terrain foundTerrain = parentRoot.GetComponent<Terrain>();
        if (foundTerrain == null)
        {
            Transform p = parentRoot;
            while (p != null && foundTerrain == null)
            {
                foundTerrain = p.GetComponent<Terrain>();
                p = p.parent;
            }
        }

        // If the MeshFilter already has a runtime mesh assigned that we created earlier, detach and destroy it
        if (mf.sharedMesh != null && mf.sharedMesh.name != null && mf.sharedMesh.name.StartsWith("SlopedFiller_"))
        {
            Mesh old = mf.sharedMesh;
            mf.sharedMesh = null;
            if (_runtimeMeshes.Contains(old))
            {
                _runtimeMeshes.Remove(old);
                if (Application.isPlaying) UnityEngine.Object.Destroy(old);
                else UnityEngine.Object.DestroyImmediate(old);
            }
        }

        // If forceOutwardCubeNoTop -> create a topless mesh that CONFORMS its top vertices to the terrain corners.
        if (forceOutwardCubeNoTop)
        {
            float bottomLocal = -heightY * 0.5f;

            if (foundTerrain != null && foundTerrain.terrainData != null)
            {
                float minX = centerPos.x - halfX;
                float maxX = centerPos.x + halfX;
                float minZ = centerPos.z - halfZ;
                float maxZ = centerPos.z + halfZ;

                // sample terrain heights at corners (world Y) and add small pad to avoid gaps/z-fighting
                float surface00 = foundTerrain.SampleHeight(new Vector3(minX, 0f, minZ)) + foundTerrain.transform.position.y + conformPad; // minX, minZ
                float surface10 = foundTerrain.SampleHeight(new Vector3(maxX, 0f, minZ)) + foundTerrain.transform.position.y + conformPad; // maxX, minZ
                float surface11 = foundTerrain.SampleHeight(new Vector3(maxX, 0f, maxZ)) + foundTerrain.transform.position.y + conformPad; // maxX, maxZ
                float surface01 = foundTerrain.SampleHeight(new Vector3(minX, 0f, maxZ)) + foundTerrain.transform.position.y + conformPad; // minX, maxZ

                // Convert world top heights to local (mesh) Y relative to centerPos
                float topLocal00 = surface00 - centerPos.y;
                float topLocal10 = surface10 - centerPos.y;
                float topLocal11 = surface11 - centerPos.y;
                float topLocal01 = surface01 - centerPos.y;

                // Ensure top vertices are not below bottom to avoid inverted geometry
                float minTop = bottomLocal + 0.0001f;
                topLocal00 = Mathf.Max(topLocal00, minTop);
                topLocal10 = Mathf.Max(topLocal10, minTop);
                topLocal11 = Mathf.Max(topLocal11, minTop);
                topLocal01 = Mathf.Max(topLocal01, minTop);

                float[] topLocal = new float[4] { topLocal00, topLocal10, topLocal11, topLocal01 };

                Mesh slopedTopless = null;
                try
                {
                    slopedTopless = TerrainMeshPlacement.BuildSlopedFillerMesh(halfX, halfZ, topLocal, bottomLocal);
                }
                catch (Exception ex)
                {
                    // fallback to shared topless cube if the procedural builder fails for any reason
                    Debug.LogWarning($"SimpleTerrainDig: BuildSlopedFillerMesh failed: {ex.Message}\nFalling back to shared topless cube.");
                }

                if (slopedTopless != null)
                {
                    // tag mesh with recognizable name and track it
                    slopedTopless.name = $"SlopedFiller_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
                    mf.sharedMesh = slopedTopless;
                    _runtimeMeshes.Add(slopedTopless);

                    // mesh encodes horizontal extents — keep scale 1
                    go.transform.localScale = Vector3.one;

                    // approximate collider (simple AABB)
                    var bc2 = go.GetComponent<BoxCollider>();
                    if (!bc2) bc2 = go.AddComponent<BoxCollider>();
                    bc2.center = Vector3.zero;
                    bc2.size = new Vector3(side, heightY, side);
                    return;
                }
                // else fallthrough to shared mesh case
            }

            // fallback to legacy shared topless cube when no terrain available or builder failed
            EnsureSharedMeshes();
            if (_sharedCubeNoTop != null)
            {
                mf.sharedMesh = _sharedCubeNoTop;
                go.transform.localScale = new Vector3(side, heightY, side);
                var bc = go.GetComponent<BoxCollider>();
                if (!bc) bc = go.AddComponent<BoxCollider>();
                bc.center = Vector3.zero;
                bc.size = new Vector3(side, heightY, side);
                return;
            }
            else
            {
                // Last resort: create a tiny sloped box via BuildSlopedFillerMesh with flat top
                Mesh fallback = CreateFlatToplessCubeMesh();
                fallback.name = $"SlopedFiller_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
                mf.sharedMesh = fallback;
                _runtimeMeshes.Add(fallback);
                go.transform.localScale = Vector3.one;
                var bc = go.GetComponent<BoxCollider>();
                if (!bc) bc = go.AddComponent<BoxCollider>();
                bc.center = Vector3.zero;
                bc.size = new Vector3(side, heightY, side);
                return;
            }
        }

        // If useOutwardCubeWithTop -> standard cube with top
        if (useOutwardCubeWithTop)
        {
            EnsureSharedMeshes();
            if (_sharedCubeWithTop != null)
            {
                mf.sharedMesh = _sharedCubeWithTop;
                go.transform.localScale = new Vector3(side, heightY, side);
                var bc = go.GetComponent<BoxCollider>();
                if (!bc) bc = go.AddComponent<BoxCollider>();
                bc.center = Vector3.zero;
                bc.size = new Vector3(side, heightY, side);
                return;
            }
            // else fallthrough to sloped builder below if shared missing
        }

        // Otherwise: build sloped/topless filler that conforms to terrain corners.

        // Sample heights at corners (world Y). Use center-based fallback if terrain not found.
        float surface00b = centerPos.y + (heightY * 0.5f);
        float surface10b = surface00b;
        float surface11b = surface00b;
        float surface01b = surface00b;

        float minXb = centerPos.x - halfX;
        float maxXb = centerPos.x + halfX;
        float minZb = centerPos.z - halfZ;
        float maxZb = centerPos.z + halfZ;

        if (foundTerrain != null && foundTerrain.terrainData != null)
        {
            surface00b = foundTerrain.SampleHeight(new Vector3(minXb, 0f, minZb)) + foundTerrain.transform.position.y + conformPad;
            surface10b = foundTerrain.SampleHeight(new Vector3(maxXb, 0f, minZb)) + foundTerrain.transform.position.y + conformPad;
            surface11b = foundTerrain.SampleHeight(new Vector3(maxXb, 0f, maxZb)) + foundTerrain.transform.position.y + conformPad;
            surface01b = foundTerrain.SampleHeight(new Vector3(minXb, 0f, maxZb)) + foundTerrain.transform.position.y + conformPad;
        }

        // Convert world top heights to local (mesh) Y relative to centerPos
        float topLocal00b = surface00b - centerPos.y;
        float topLocal10b = surface10b - centerPos.y;
        float topLocal11b = surface11b - centerPos.y;
        float topLocal01b = surface01b - centerPos.y;

        // bottom local Y relative to center (center is at centerPos.y)
        float bottomLocalb = -heightY * 0.5f;

        // Build sloped mesh (no top face) with per-corner top local Y values
        float[] topLocalb = new float[4] { topLocal00b, topLocal10b, topLocal11b, topLocal01b };
        Mesh slopedMesh = null;
        try
        {
            slopedMesh = TerrainMeshPlacement.BuildSlopedFillerMesh(halfX, halfZ, topLocalb, bottomLocalb);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"SimpleTerrainDig: BuildSlopedFillerMesh failed in fallback: {ex.Message}");
        }

        if (slopedMesh != null)
        {
            slopedMesh.name = $"SlopedFiller_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
            mf.sharedMesh = slopedMesh;
            _runtimeMeshes.Add(slopedMesh);
            // mesh encodes horizontal extents — keep scale 1
            go.transform.localScale = Vector3.one;

            // approximate collider (simple AABB)
            var bc2b = go.GetComponent<BoxCollider>();
            if (!bc2b) bc2b = go.AddComponent<BoxCollider>();
            bc2b.center = Vector3.zero;
            bc2b.size = new Vector3(side, heightY, side);
            return;
        }

        // Last-ditch fallback: use shared cube meshes if available, or create a tiny procedural mesh.
        EnsureSharedMeshes();
        if (_sharedCubeWithTop != null)
        {
            mf.sharedMesh = _sharedCubeWithTop;
            go.transform.localScale = new Vector3(side, heightY, side);
            var bc = go.GetComponent<BoxCollider>();
            if (!bc) bc = go.AddComponent<BoxCollider>();
            bc.center = Vector3.zero;
            bc.size = new Vector3(side, heightY, side);
            return;
        }

        // If everything else fails, create a tiny procedural cube-like mesh we track and assign.
        Mesh finalFallback = CreateFlatToplessCubeMesh();
        finalFallback.name = $"SlopedFiller_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
        mf.sharedMesh = finalFallback;
        _runtimeMeshes.Add(finalFallback);
        go.transform.localScale = Vector3.one;
        var bc3 = go.GetComponent<BoxCollider>();
        if (!bc3) bc3 = go.AddComponent<BoxCollider>();
        bc3.center = Vector3.zero;
        bc3.size = new Vector3(side, heightY, side);
    }

    // small helper to create a minimal flat topless cube mesh for fallback cases.
    Mesh CreateFlatToplessCubeMesh()
    {
        Mesh m = new Mesh();
        // build a simple 8-vertex box without a top face — coordinates relative to unit extents;
        // We'll keep it minimal; the actual sizing is done via transform.localScale later.
        Vector3[] verts = new Vector3[]
        {
            // bottom quad (y = -0.5)
            new Vector3(-0.5f, -0.5f, -0.5f), // 0
            new Vector3( 0.5f, -0.5f, -0.5f), // 1
            new Vector3( 0.5f, -0.5f,  0.5f), // 2
            new Vector3(-0.5f, -0.5f,  0.5f), // 3

            // top rim (we create four verts to allow sloping if needed)
            new Vector3(-0.5f,  0.5f, -0.5f), // 4
            new Vector3( 0.5f,  0.5f, -0.5f), // 5
            new Vector3( 0.5f,  0.5f,  0.5f), // 6
            new Vector3(-0.5f,  0.5f,  0.5f)  // 7
        };

        // Triangles: create sides and bottom, omit top face.
        int[] tris = new int[]
        {
            // bottom
            0,2,1,
            0,3,2,

            // front (z+)
            3,6,2,
            3,7,6,

            // back (z-)
            0,1,5,
            0,5,4,

            // left (x-)
            0,4,7,
            0,7,3,

            // right (x+)
            1,2,6,
            1,6,5
        };

        Vector3[] normals = new Vector3[verts.Length];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;

        Vector2[] uv = new Vector2[verts.Length];
        uv[0] = new Vector2(0, 0);
        uv[1] = new Vector2(1, 0);
        uv[2] = new Vector2(1, 1);
        uv[3] = new Vector2(0, 1);
        uv[4] = uv[0];
        uv[5] = uv[1];
        uv[6] = uv[2];
        uv[7] = uv[3];

        m.vertices = verts;
        m.triangles = tris;
        m.normals = normals;
        m.uv = uv;
        m.RecalculateBounds();
        return m;
    }

    // -------------------- Preview helpers (unchanged) --------------------
    void EnsurePreview()
    {
        if (_previewGO != null) return;

        _previewGO = new GameObject("SimpleTerrainDig_PaintPreview") { hideFlags = HideFlags.DontSave };
        _previewMF = _previewGO.AddComponent<MeshFilter>();
        _previewMR = _previewGO.AddComponent<MeshRenderer>();
        _previewMF.sharedMesh = TerrainMeshPlacement.GetUnitCube();

        Material mat = previewMaterial != null ? new Material(previewMaterial) : new Material(Shader.Find("Standard"));
        if (mat.HasProperty("_Mode")) mat.SetFloat("_Mode", 3f);
        if (mat.HasProperty("_Color")) mat.color = new Color(1f, 1f, 0.2f, 0.35f);
        mat.renderQueue = 4000;
        _previewMR.material = mat;
        _previewMR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _previewMR.receiveShadows = false;
        _previewMR.enabled = true;
    }

    void HidePreview()
    {
        if (_previewMR != null) _previewMR.enabled = false;
    }

    void UpdatePreview(float minX, float maxX, float minZ, float maxZ, float topY)
    {
        EnsurePreview();
        float h = Mathf.Max(0.001f, previewHeight);
        _previewGO.transform.SetParent(null, worldPositionStays: true);
        _previewGO.transform.position = new Vector3((minX + maxX) * 0.5f, topY + h * 0.5f, (minZ + maxZ) * 0.5f);
        _previewGO.transform.rotation = Quaternion.identity;
        _previewGO.transform.localScale = new Vector3(Mathf.Max(0.001f, maxX - minX), h, Mathf.Max(0.001f, maxZ - minZ));
        if (!_previewMR.enabled) _previewMR.enabled = true;
    }
    // ------------------------------------------------------------------------------------------------------------

    // Compute which hole cell a world point maps to (returns that cell bounds too)
    void ComputeCellFromPoint(Terrain t, Vector3 worldPoint, out int cellX, out int cellZ,
        out float minX, out float maxX, out float minZ, out float maxZ)
    {
        cellX = cellZ = 0;
        minX = maxX = minZ = maxZ = 0f;
        if (t == null || t.terrainData == null) return;

        var td = t.terrainData;
        int holesRes = td.holesResolution;
        if (holesRes <= 0) return;

        Vector3 relative = worldPoint - t.transform.position;
        float nx = Mathf.Clamp01(relative.x / td.size.x);
        float nz = Mathf.Clamp01(relative.z / td.size.z);
        int px = Mathf.Clamp(Mathf.FloorToInt(nx * holesRes), 0, holesRes - 1);
        int pz = Mathf.Clamp(Mathf.FloorToInt(nz * holesRes), 0, holesRes - 1);

        float cellSizeX = td.size.x / holesRes;
        float cellSizeZ = td.size.z / holesRes;

        minX = t.transform.position.x + px * cellSizeX;
        maxX = minX + cellSizeX;
        minZ = t.transform.position.z + pz * cellSizeZ;
        maxZ = minZ + cellSizeZ;

        cellX = px; cellZ = pz;
    }

    // Use the component's playerCamera (falls back to Camera.main)
    Ray GetAimRay()
    {
        Camera cam = playerCamera != null ? playerCamera : Camera.main;
        if (cam == null) return default;
        if (Cursor.lockState == CursorLockMode.Locked)
            return cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        return cam.ScreenPointToRay(Input.mousePosition);
    }
}