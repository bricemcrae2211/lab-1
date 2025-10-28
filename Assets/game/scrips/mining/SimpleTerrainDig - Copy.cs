using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// Pure mesh spawning: creates one mesh per terrain cell (bottom + 4 walls, NO top).
// Throttled, distance LOD and basic bookkeeping. All hole/painting logic removed — but exposes HoleToggled event.
[DisallowMultipleComponent]
public class MeshUnderAllTerrains : MonoBehaviour
{
    [Tooltip("If available, uses this Simplehighlight to match resolution/offsets. Otherwise configure below.")]
    public Simplehighlight highlightSource;

    [Tooltip("Fallback resolution per cell side when no highlightSource is assigned.")]
    [Range(1, 64)]
    public int fallbackResolution = 8;

    [Tooltip("Per-vertex offset above sampled terrain.")]
    public float bottomOffsetWorld = 0.002f;

    [Tooltip("Vertical offset applied to the GameObject transform.")]
    public float verticalOffsetWorld = 0f;

    [Tooltip("Material applied to created meshes.")]
    public Material meshMaterial;

    [Tooltip("Attach MeshCollider to each created mesh.")]
    public bool addMeshCollider = false;

    [Header("Performance")]
    [Tooltip("When true the component will (re)sync meshes automatically every interval seconds.")]
    public bool autoSync = false;
    public float syncInterval = 1f;

    [Tooltip("Maximum meshes created (or recreated) per frame to avoid hitches.")]
    public int maxCreationsPerFrame = 32;

    [Tooltip("Skip creating meshes farther than this world distance from camera. 0 = no limit.")]
    public float maxDistanceToCreate = 0f;

    [Tooltip("If true the script uses highlightSource.meshResolution to pick resolution; otherwise uses fallbackResolution.")]
    public bool useHighlightResolution = true;

    [Tooltip("Optional transform used as center for ordering creation (defaults to Camera.main).")]
    public Transform orderingCenter;

    [Tooltip("When true blocked cells are persisted to PlayerPrefs between play sessions. When false blocks last only for current play session.")]
    public bool persistBlocked = false;

    // bookkeeping: key => created GameObject
    Dictionary<string, GameObject> _created = new Dictionary<string, GameObject>(StringComparer.Ordinal);
    Dictionary<string, int> _createdParentTerrainId = new Dictionary<string, int>(StringComparer.Ordinal);
    Queue<(Terrain terrain, int cx, int cz)> _pending = new Queue<(Terrain, int, int)>();
    float _nextSync = 0f;

    // Event used by painting UI to notify the spawner about holes (terrain, cellX, cellZ, isHole)
    // NOTE: use public static Action instead of event so external callers (Simplehighlight) can invoke it.
    public static Action<Terrain, int, int, bool> HoleToggled;

    // blocked keys (never spawn while blocked). Key format matches Key(...)
    HashSet<string> _blocked = new HashSet<string>(StringComparer.Ordinal);

    // Disabled flag: when true the spawner stops creating any meshes (set by DisableAndBanAll)
    bool _disabled = false;

    void Awake()
    {
        if (highlightSource == null) highlightSource = FindObjectOfType<Simplehighlight>();
        if (orderingCenter == null && Camera.main != null) orderingCenter = Camera.main.transform;

        // subscribe so painting code can notify without a singleton
        HoleToggled += HandleHoleToggled;

        // load persistent blocked keys + disabled flag
        LoadBlocked();
        LoadDisabled();

        // Ensure we are enabled at startup and clear runtime-only blocks when persistence is off
        _disabled = false;
        if (!persistBlocked)
        {
            _blocked.Clear();
        }

        // Enqueue cells and spawn them immediately so meshes are present at start.
        EnqueueAllCellsOrderedByDistance();
        SpawnAllPendingImmediate();

        // reset next sync to allow immediate autoSync when enabled
        _nextSync = Time.time;
    }

    void OnDestroy()
    {
        HoleToggled -= HandleHoleToggled;
    }

    void HandleHoleToggled(Terrain paintedTerrain, int holeCellX, int holeCellZ, bool isHole)
    {
        if (paintedTerrain == null || paintedTerrain.terrainData == null) return;

        // compute painted cell world center
        var tdBase = paintedTerrain.terrainData;
        int holesBase = tdBase.holesResolution;
        if (holesBase <= 0) holesBase = 1;
        float cellSizeX = tdBase.size.x / (float)holesBase;
        float cellSizeZ = tdBase.size.z / (float)holesBase;
        float minX = paintedTerrain.transform.position.x + holeCellX * cellSizeX;
        float minZ = paintedTerrain.transform.position.z + holeCellZ * cellSizeZ;
        float centerX = minX + cellSizeX * 0.5f;
        float centerZ = minZ + cellSizeZ * 0.5f;
        float paintedY = paintedTerrain.transform.position.y;
        float eps = 0.05f;

        // remove any created mesh whose world center matches the painted center and which sits on a lower terrain
        var keysToRemove = new List<string>();
        foreach (var kv in _created)
        {
            var key = kv.Key;
            var go = kv.Value;
            if (go == null) { keysToRemove.Add(key); continue; }

            var parts = key.Split('_');
            if (parts.Length < 3) continue;
            if (!int.TryParse(parts[0], out int instanceId)) continue;
            if (!int.TryParse(parts[1], out int createdCx)) continue;
            if (!int.TryParse(parts[2], out int createdCz)) continue;

            var createdTerrain = Terrain.activeTerrains.FirstOrDefault(t => t != null && t.GetInstanceID() == instanceId);
            if (createdTerrain == null) continue;

            var tdCreated = createdTerrain.terrainData;
            int holesCreated = tdCreated.holesResolution;
            if (holesCreated <= 0) holesCreated = 1;
            float cCellSizeX = tdCreated.size.x / (float)holesCreated;
            float cCellSizeZ = tdCreated.size.z / (float)holesCreated;
            float cMinX = createdTerrain.transform.position.x + createdCx * cCellSizeX;
            float cMinZ = createdTerrain.transform.position.z + createdCz * cCellSizeZ;
            float cCenterX = cMinX + cCellSizeX * 0.5f;
            float cCenterZ = cMinZ + cCellSizeZ * 0.5f;

            if (Mathf.Abs(cCenterX - centerX) <= eps && Mathf.Abs(cCenterZ - centerZ) <= eps)
            {
                if (createdTerrain.transform.position.y < paintedY)
                    keysToRemove.Add(key);
            }
        }

        foreach (var k in keysToRemove) RemoveCreatedIfExists(k);

        // update blocked set for lower terrains: when painted => block spawn below; when cleared => unblock and recreate
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            if (t.transform.position.y >= paintedY) continue; // only lower terrains

            var td = t.terrainData;
            int holes = td.holesResolution;
            if (holes <= 0) holes = 1;

            float nx = (centerX - t.transform.position.x) / td.size.x;
            float nz = (centerZ - t.transform.position.z) / td.size.z;
            if (nx < 0f || nx > 1f || nz < 0f || nz > 1f) continue;

            int cx = Mathf.Clamp(Mathf.FloorToInt(nx * holes), 0, holes - 1);
            int cz = Mathf.Clamp(Mathf.FloorToInt(nz * holes), 0, holes - 1);

            string key = Key(t, cx, cz);
            if (isHole)
            {
                _blocked.Add(key);
            }
            else
            {
                // hole cleared -> unblock and try to recreate
                _blocked.Remove(key);

                if (!_created.TryGetValue(key, out var existing) || existing == null)
                {
                    try
                    {
                        var go = BuildMeshForCell(t, cx, cz);
                        _created[key] = go;
                        int parentId = 0;
                        if (go != null && go.transform.parent != null)
                        {
                            var parentTerrain = go.transform.parent.GetComponent<Terrain>();
                            if (parentTerrain != null) parentId = parentTerrain.GetInstanceID();
                        }
                        _createdParentTerrainId[key] = parentId;
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"MeshUnderAllTerrains: recreate after hole clear failed for {t.name} {cx},{cz}: {e.Message}");
                    }
                }
            }
        }

        // persist blocked changes
        SaveBlocked();
    }

    void Update()
    {
        // left-click handling: ban/destroy meshes under cursor highlight cell
        HandleLeftClickBan();

        // If disabled, do nothing (spawner fully off)
        if (_disabled) return;

        if (autoSync && Time.time >= _nextSync)
        {
            _nextSync = Time.time + Mathf.Max(0.05f, syncInterval);
            EnqueueAllCellsOrderedByDistance();

            // cleanup non-child/orphan meshes
            CleanupNonChildMeshes();
        }

        if (_pending.Count > 0)
        {
            int created = 0;
            while (_pending.Count > 0 && created < Math.Max(1, maxCreationsPerFrame))
            {
                var (terrain, cx, cz) = _pending.Dequeue();
                string key = Key(terrain, cx, cz);

                try
                {
                    // skip if blocked (a painted hole above has marked this cell blocked)
                    if (_blocked.Contains(key)) { created++; continue; }

                    // skip if already created
                    if (_created.ContainsKey(key) && _created[key] != null) { created++; continue; }

                    // distance check
                    if (ShouldSkipByDistance(terrain, cx, cz))
                    {
                        created++;
                        continue;
                    }

                    var go = BuildMeshForCell(terrain, cx, cz);
                    _created[key] = go;

                    int parentId = 0;
                    if (go != null && go.transform.parent != null)
                    {
                        var parentTerrain = go.transform.parent.GetComponent<Terrain>();
                        if (parentTerrain != null) parentId = parentTerrain.GetInstanceID();
                    }
                    _createdParentTerrainId[key] = parentId;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"MeshUnderAllTerrains: failed cell {terrain?.name} {cx},{cz}: {e.Message}");
                }
                created++;
            }
        }
    }

    // ----- Left-click helpers -----
    void HandleLeftClickBan()
    {
        if (!Input.GetMouseButtonDown(0)) return;

        var cam = Camera.main;
        if (cam == null) return;

        // Use screen center (same as Simplehighlight crosshair) to raycast
        Vector2 screenPoint = new Vector2(cam.pixelRect.x + cam.pixelRect.width * 0.5f, cam.pixelRect.y + cam.pixelRect.height * 0.5f);
        Ray ray = cam.ScreenPointToRay(screenPoint);

        if (!RaycastToTerrain(ray, out Terrain t, out Vector3 hitPoint)) return;
        if (t == null || t.terrainData == null) return;

        ComputeCellFromPoint(t, hitPoint, out int cx, out int cz, out float minX, out float maxX, out float minZ, out float maxZ);
        float centerX = (minX + maxX) * 0.5f;
        float centerZ = (minZ + maxZ) * 0.5f;

        // compute highlight Y (terrain base + sampled height + highlight offsets if available)
        var td = t.terrainData;
        float sNormX = Mathf.Clamp01((centerX - t.transform.position.x) / td.size.x);
        float sNormZ = Mathf.Clamp01((centerZ - t.transform.position.z) / td.size.z);
        float sampledLocal = td.GetInterpolatedHeight(sNormX, sNormZ);
        float highlightY = t.transform.position.y + sampledLocal;
        if (highlightSource != null)
        {
            highlightY += highlightSource.bottomOffsetWorld + highlightSource.verticalOffsetWorld;
        }
        else
        {
            highlightY += bottomOffsetWorld + verticalOffsetWorld;
        }

        // destroy + block column under cursor
        BanColumnAt(centerX, centerZ, highlightY);
    }

    bool RaycastToTerrain(Ray r, out Terrain terrainOut, out Vector3 hitPoint)
    {
        if (Physics.Raycast(r, out RaycastHit rh, Mathf.Infinity, ~0, QueryTriggerInteraction.Ignore))
        {
            var t = rh.collider ? rh.collider.GetComponent<Terrain>() : null;
            if (t == null) t = rh.collider.GetComponentInParent<Terrain>();
            if (t != null)
            {
                terrainOut = t;
                hitPoint = rh.point;
                return true;
            }
        }

        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            var tc = t.GetComponent<TerrainCollider>();
            if (tc == null) continue;
            if (tc.Raycast(r, out RaycastHit th, Mathf.Infinity))
            {
                terrainOut = t;
                hitPoint = th.point;
                return true;
            }
        }

        terrainOut = null;
        hitPoint = default;
        return false;
    }

    void ComputeCellFromPoint(Terrain t, Vector3 worldPoint, out int cellX, out int cellZ, out float minX, out float maxX, out float minZ, out float maxZ)
    {
        cellX = cellZ = 0;
        minX = maxX = minZ = maxZ = 0f;
        if (t == null || t.terrainData == null) return;

        var td = t.terrainData;
        int holes = td.holesResolution;
        if (holes <= 0)
        {
            minX = t.transform.position.x;
            maxX = minX + td.size.x;
            minZ = t.transform.position.z;
            maxZ = minZ + td.size.z;
            return;
        }

        Vector3 rel = worldPoint - t.transform.position;
        float nx = Mathf.Clamp01(rel.x / td.size.x);
        float nz = Mathf.Clamp01(rel.z / td.size.z);
        int px = Mathf.Clamp(Mathf.FloorToInt(nx * holes), 0, holes - 1);
        int pz = Mathf.Clamp(Mathf.FloorToInt(nz * holes), 0, holes - 1);

        float cellSizeX = td.size.x / (float)holes;
        float cellSizeZ = td.size.z / (float)holes;

        minX = t.transform.position.x + px * cellSizeX;
        maxX = minX + cellSizeX;
        minZ = t.transform.position.z + pz * cellSizeZ;
        maxZ = minZ + cellSizeZ;

        cellX = px; cellZ = pz;
    }

    bool ShouldSkipByDistance(Terrain terrain, int cx, int cz)
    {
        if (maxDistanceToCreate <= 0f) return false;
        var cam = Camera.main;
        if (cam == null) return false;

        float holes = Math.Max(1, terrain.terrainData.holesResolution);
        float cellSizeX = terrain.terrainData.size.x / holes;
        float cellSizeZ = terrain.terrainData.size.z / holes;
        float minX = terrain.transform.position.x + cx * cellSizeX;
        float maxX = minX + cellSizeX;
        float minZ = terrain.transform.position.z + cz * cellSizeZ;
        float maxZ = minZ + cellSizeZ;
        float centerX = (minX + maxX) * 0.5f;
        float centerZ = (minZ + maxZ) * 0.5f;
        Vector3 center = new Vector3(centerX, terrain.transform.position.y, centerZ);
        float d = Vector3.Distance(cam.transform.position, center);
        return d > maxDistanceToCreate;
    }

    [ContextMenu("Create meshes for all terrains now")]
    public void CreateMeshesForAllTerrains()
    {
        EnqueueAllCellsOrderedByDistance();
        // processing will occur over next frames (throttled)
        CleanupNonChildMeshes();
    }

    void EnqueueAllCellsOrderedByDistance()
    {
        // If disabled do not enqueue anything
        if (_disabled) return;

        _pending.Clear();

        Vector3 centerPos = orderingCenter != null ? orderingCenter.position :
                            (Camera.main != null ? Camera.main.transform.position : transform.position);

        // collect pairs with distance^2 to avoid sqrt
        var list = new List<(Terrain t, int cx, int cz, float dist2)>();

        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            var td = t.terrainData;
            int holes = td.holesResolution;
            if (holes <= 0) holes = 1;
            for (int cz = 0; cz < holes; cz++)
            {
                for (int cx = 0; cx < holes; cx++)
                {
                    // compute world center of cell
                    float cellSizeX = td.size.x / (float)holes;
                    float cellSizeZ = td.size.z / (float)holes;
                    float minX = t.transform.position.x + cx * cellSizeX;
                    float minZ = t.transform.position.z + cz * cellSizeZ;
                    float centerX = minX + cellSizeX * 0.5f;
                    float centerZ = minZ + cellSizeZ * 0.5f;

                    string key = Key(t, cx, cz);
                    // skip blocked cells (painted hole above)
                    if (_blocked.Contains(key)) continue;

                    // planar distance squared
                    float dx = centerX - centerPos.x;
                    float dz = centerZ - centerPos.z;
                    float dist2 = dx * dx + dz * dz;

                    list.Add((t, cx, cz, dist2));
                }
            }
        }

        // sort ascending distance (closest first)
        list.Sort((a, b) => a.dist2.CompareTo(b.dist2));

        // enqueue in sorted order
        foreach (var entry in list)
            _pending.Enqueue((entry.t, entry.cx, entry.cz));
    }

    [ContextMenu("Clear created meshes")]
    public void ClearAllCreated()
    {
        foreach (var kv in _created)
        {
            if (kv.Value == null) continue;
#if UNITY_EDITOR
            DestroyImmediate(kv.Value);
#else
            Destroy(kv.Value);
#endif
        }
        _created.Clear();
        _createdParentTerrainId.Clear();
        _pending.Clear();
        // DO NOT clear _blocked here — blocked keys are persistent and should stay blocked permanently
    }

    string Key(Terrain t, int cx, int cz) => $"{t.GetInstanceID()}_{cx}_{cz}";

    public void RemoveCreatedIfExists(string key)
    {
        if (!_created.TryGetValue(key, out var go) || go == null)
        {
            _created.Remove(key);
            _createdParentTerrainId.Remove(key);
            return;
        }

#if UNITY_EDITOR
        DestroyImmediate(go);
#else
        Destroy(go);
#endif
        _created.Remove(key);
        _createdParentTerrainId.Remove(key);
    }

    // Remove any meshes that are not parented under a Terrain or have invalid parent; keeps bookkeeping clean.
    void CleanupNonChildMeshes()
    {
        if (_created.Count == 0) return;
        var keys = _created.Keys.ToList();
        foreach (var key in keys)
        {
            if (!_created.TryGetValue(key, out var go) || go == null)
            {
                _created.Remove(key);
                _createdParentTerrainId.Remove(key);
                continue;
            }

            var parent = go.transform.parent;
            if (parent == null)
            {
                RemoveCreatedIfExists(key);
                continue;
            }

            var parentTerrain = parent.GetComponent<Terrain>();
            if (parentTerrain == null)
            {
                RemoveCreatedIfExists(key);
                continue;
            }
        }
    }

    // -------------------------
    // Mesh generation (unchanged behavior)
    // -------------------------
    GameObject BuildMeshForCell(Terrain terrain, int cellX, int cellZ)
    {
        var td = terrain.terrainData;
        int holes = td.holesResolution;
        if (holes <= 0) holes = 1;

        cellX = Mathf.Clamp(cellX, 0, holes - 1);
        cellZ = Mathf.Clamp(cellZ, 0, holes - 1);

        float cellSizeX = td.size.x / (float)holes;
        float cellSizeZ = td.size.z / (float)holes;

        float minX = terrain.transform.position.x + cellX * cellSizeX;
        float maxX = minX + cellSizeX;
        float minZ = terrain.transform.position.z + cellZ * cellSizeZ;
        float maxZ = minZ + cellSizeZ;

        float centerX = (minX + maxX) * 0.5f;
        float centerZ = (minZ + maxZ) * 0.5f;

        // pick sampling terrain = highest terrain that contains centerX/centerZ (falls back to current terrain)
        Terrain samplingTerrain = null;
        float samplingTerrainY = float.NegativeInfinity;
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            float nx = (centerX - t.transform.position.x) / t.terrainData.size.x;
            float nz = (centerZ - t.transform.position.z) / t.terrainData.size.z;
            if (nx < 0f || nx > 1f || nz < 0f || nz > 1f) continue;
            if (t.transform.position.y > samplingTerrainY)
            {
                samplingTerrain = t;
                samplingTerrainY = t.transform.position.y;
            }
        }
        Terrain tdSampleTerrain = samplingTerrain ?? terrain;
        var tdSample = tdSampleTerrain.terrainData;
        float samplingTerrainBaseY = tdSampleTerrain.transform.position.y;

        // choose resolution
        int resolution = fallbackResolution;
        if (highlightSource != null && useHighlightResolution) resolution = Mathf.Clamp(highlightSource.meshResolution, 1, 256);

        var cam = Camera.main;
        if (cam != null)
        {
            float dist = Vector3.Distance(cam.transform.position, new Vector3(centerX, cam.transform.position.y, centerZ));
            float near = 20f, far = 80f;
            float t = Mathf.Clamp01((dist - near) / (far - near));
            int minRes = 1;
            resolution = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(resolution, minRes, t)), minRes, resolution);
        }

        int vertsPerSide = resolution + 1;
        int topCount = vertsPerSide * vertsPerSide;
        int totalVerts = topCount * 2; // top grid + bottom grid

        var verts = new Vector3[totalVerts];
        var uvs = new Vector2[totalVerts];
        var tris = new List<int>();

        // Sample top grid and find minimum sampled world Y
        float minSampledWorldY = float.MaxValue;
        var sampledWorldYs = new float[topCount];
        int idx = 0;
        for (int z = 0; z <= resolution; z++)
        {
            float tz = (float)z / resolution;
            float worldZ = Mathf.Lerp(minZ, maxZ, tz);
            float sNormZ = Mathf.Clamp01((worldZ - tdSampleTerrain.transform.position.z) / tdSample.size.z);
            for (int x = 0; x <= resolution; x++)
            {
                float tx = (float)x / resolution;
                float worldX = Mathf.Lerp(minX, maxX, tx);
                float sNormX = Mathf.Clamp01((worldX - tdSampleTerrain.transform.position.x) / tdSample.size.x);

                float sampled = tdSample.GetInterpolatedHeight(sNormX, sNormZ);
                float sampledWorldY = samplingTerrainBaseY + sampled;
                sampledWorldYs[idx++] = sampledWorldY;
                if (sampledWorldY < minSampledWorldY) minSampledWorldY = sampledWorldY;
            }
        }

        // Bottom transform Y must be exact integer floor of lowest sampled top (user requested).
        float bottomWorldY = Mathf.Floor(minSampledWorldY);

        // Build top vertices local to transform at bottomWorldY:
        // localY = sampledWorldY - bottomWorldY + bottomOffsetWorld
        idx = 0;
        int vi = 0;
        for (int z = 0; z <= resolution; z++)
        {
            float tz = (float)z / resolution;
            float worldZ = Mathf.Lerp(minZ, maxZ, tz);
            for (int x = 0; x <= resolution; x++)
            {
                float tx = (float)x / resolution;
                float worldX = Mathf.Lerp(minX, maxX, tx);

                float sampledWorldY = sampledWorldYs[idx++];

                // modified line: toggle bottomOffsetWorld based on highlight/color property
                float localY = (sampledWorldY - bottomWorldY) + ((highlightSource != null && highlightSource.enableHighlight) ? bottomOffsetWorld : 0f);

                float localX = worldX - centerX;
                float localZ = worldZ - centerZ;
                verts[vi] = new Vector3(localX, localY, localZ);
                uvs[vi] = new Vector2(tx, tz);
                vi++;
            }
        }

        // Build bottom grid: localY = 0 so transform.y == bottomWorldY (exact integer)
        for (int z = 0; z <= resolution; z++)
        {
            float tz = (float)z / resolution;
            float worldZ = Mathf.Lerp(minZ, maxZ, tz);
            for (int x = 0; x <= resolution; x++)
            {
                float tx = (float)x / resolution;
                float worldX = Mathf.Lerp(minX, maxX, tx);

                float localX = worldX - centerX;
                float localZ = worldZ - centerZ;
                verts[vi] = new Vector3(localX, 0f, localZ);
                uvs[vi] = new Vector2(tx, tz);
                vi++;
            }
        }

        int bottomOffset = topCount;
        // bottom cap triangles (normals pointing down)
        for (int z = 0; z < resolution; z++)
        {
            for (int x = 0; x < resolution; x++)
            {
                int a = z * (resolution + 1) + x;
                int b = a + 1;
                int c = a + (resolution + 1);
                int d = c + 1;

                // bottom face uses bottom grid indices, wound so normals point down
                tris.Add(b + bottomOffset); tris.Add(d + bottomOffset); tris.Add(a + bottomOffset);
                tris.Add(d + bottomOffset); tris.Add(c + bottomOffset); tris.Add(a + bottomOffset);
            }
        }

        // walls (perimeter quads between top perimeter and bottom perimeter)
        var perim = new List<int>(vertsPerSide * 4);
        for (int x = 0; x <= resolution; x++) perim.Add(0 * (resolution + 1) + x); // front row z=0
        for (int z = 1; z <= resolution; z++) perim.Add(z * (resolution + 1) + resolution); // right col
        for (int x = resolution - 1; x >= 0; x--) perim.Add(resolution * (resolution + 1) + x); // back row
        for (int z = resolution - 1; z >= 1; z--) perim.Add(z * (resolution + 1) + 0); // left col

        for (int p = 0; p < perim.Count; p++)
        {
            int i0 = perim[p];
            int i1 = perim[(p + 1) % perim.Count];

            int top0 = i0;
            int top1 = i1;
            int bot0 = i0 + bottomOffset;
            int bot1 = i1 + bottomOffset;

            tris.Add(top0); tris.Add(top1); tris.Add(bot1);
            tris.Add(top0); tris.Add(bot1); tris.Add(bot0);
        }

        var mesh = new Mesh { name = $"Under_{tdSampleTerrain.name}_{cellX}_{cellZ}" };
        mesh.indexFormat = (verts.Length > 65535) ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris.ToArray();
        mesh.RecalculateNormals();

        // Force bottom vertices normals down to avoid lighting artifacts
        try
        {
            var normals = mesh.normals;
            for (int i = bottomOffset; i < totalVerts && i < normals.Length; i++) normals[i] = Vector3.down;
            mesh.normals = normals;
        }
        catch { /* ignore mismatch */ }

        mesh.RecalculateBounds();

        var go = new GameObject(mesh.name);
        // put transform exactly at integer bottomWorldY (no decimals) as requested
        go.transform.position = new Vector3(centerX, bottomWorldY, centerZ);
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = meshMaterial != null ? new Material(meshMaterial) : CreateDefaultMaterial();

        if (addMeshCollider)
        {
            var mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = false;
            mc.enabled = true;
        }

        // parent under sampling terrain so it follows that terrain's transform
        if (tdSampleTerrain != null)
            go.transform.SetParent(tdSampleTerrain.transform, worldPositionStays: true);
        else
            go.transform.SetParent(this.transform, worldPositionStays: true);

        return go;
    }

    static Material CreateDefaultMaterial()
    {
        Shader s = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
        var mat = new Material(s);
        if (mat.HasProperty("_Color")) mat.color = new Color(0.2f, 0.8f, 1f, 0.45f);
        try
        {
            mat.renderQueue = 3000;
        }
        catch { }
        return mat;
    }

    // add this public method inside the MeshUnderAllTerrains class (anywhere among other public methods)
    public void BanColumnAt(float worldCenterX, float worldCenterZ, float highlightY, float eps = 0.05f)
    {
        if (_created == null || _created.Count == 0) return;

        var keysToBan = new List<string>();

        // collect keys to ban (avoid modifying collection while enumerating)
        foreach (var kv in _created)
        {
            var key = kv.Key;
            var go = kv.Value;
            if (go == null) { keysToBan.Add(key); continue; }

            var p = go.transform.position;
            if (Mathf.Abs(p.x - worldCenterX) <= eps && Mathf.Abs(p.z - worldCenterZ) <= eps)
            {
                // only ban if highlight is above the mesh
                if (highlightY > p.y + 0.0001f)
                    keysToBan.Add(key);
            }
        }

        if (keysToBan.Count == 0) return;

        foreach (var k in keysToBan)
        {
            // remove GameObject and bookkeeping
            RemoveCreatedIfExists(k);
            // ensure it never spawns again
            _blocked.Add(k);
        }

        // persist blocked set
        SaveBlocked();

        Debug.Log($"MeshUnderAllTerrains: BanColumnAt destroyed+blocked {keysToBan.Count} meshes at ({worldCenterX:F2},{worldCenterZ:F2}).");
    }

    // Persistence helpers for blocked keys
    void SaveBlocked()
    {
        try
        {
            if (!persistBlocked) return; // do not persist unless user explicitly enabled it

            var keyName = GetBlockedPrefsKey();
            string joined = string.Join(";", _blocked);
            PlayerPrefs.SetString(keyName, joined);
            PlayerPrefs.Save();
        }
        catch (Exception) { /* ignore */ }
    }

    void LoadBlocked()
    {
        try
        {
            if (!persistBlocked) return; // do not load persisted blocks unless user explicitly enabled it

            var keyName = GetBlockedPrefsKey();
            if (!PlayerPrefs.HasKey(keyName)) return;
            string joined = PlayerPrefs.GetString(keyName, "");
            if (string.IsNullOrEmpty(joined)) return;
            var parts = joined.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in parts) _blocked.Add(p);
        }
        catch (Exception) { /* ignore */ }
    }

    void LoadDisabled()
    {
        try
        {
            var keyName = GetDisabledPrefsKey();
            if (!PlayerPrefs.HasKey(keyName)) return;
            _disabled = PlayerPrefs.GetInt(keyName, 0) != 0;
        }
        catch (Exception) { /* ignore */ }
    }

    string GetBlockedPrefsKey()
    {
        var scene = SceneManager.GetActiveScene();
        var sceneName = string.IsNullOrEmpty(scene.name) ? "default" : scene.name;
        return $"MeshUnderAllTerrains_Blocked_{sceneName}";
    }

    string GetDisabledPrefsKey()
    {
        var scene = SceneManager.GetActiveScene();
        var sceneName = string.IsNullOrEmpty(scene.name) ? "default" : scene.name;
        return $"MeshUnderAllTerrains_Disabled_{sceneName}";
    }

    void SpawnAllPendingImmediate()
    {
        if (_pending == null || _pending.Count == 0) return;

        // snapshot pending to avoid modifying while iterating
        var list = _pending.ToList();
        _pending.Clear();

        int createdCount = 0;
        foreach (var item in list)
        {
            Terrain terrain = item.terrain;
            int cx = item.cx;
            int cz = item.cz;
            if (terrain == null || terrain.terrainData == null) continue;

            string key = Key(terrain, cx, cz);

            try
            {
                // respect explicit blocks and already-created entries
                if (_blocked.Contains(key)) continue;
                if (_created.ContainsKey(key) && _created[key] != null) continue;

                var go = BuildMeshForCell(terrain, cx, cz);
                _created[key] = go;

                int parentId = 0;
                if (go != null && go.transform.parent != null)
                {
                    var parentTerrain = go.transform.parent.GetComponent<Terrain>();
                    if (parentTerrain != null) parentId = parentTerrain.GetInstanceID();
                }
                _createdParentTerrainId[key] = parentId;
                createdCount++;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"MeshUnderAllTerrains: SpawnAllPendingImmediate failed for {terrain?.name} {cx},{cz}: {e.Message}");
            }
        }

        if (createdCount > 0)
            Debug.Log($"MeshUnderAllTerrains: SpawnAllPendingImmediate created {createdCount} mesh(es) at startup.");
    }
}