using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// Standalone mesh spawner: creates one mesh per terrain cell (bottom + 4 walls, NO top).
// All highlight / crosshair / deletion/ hole-painting code removed so this runs independently.
[DisallowMultipleComponent]
public class MeshUnderAllTerrains : MonoBehaviour
{
    [Tooltip("Fallback resolution per cell side.")]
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

    [Tooltip("Optional transform used as center for ordering creation (defaults to Camera.main).")]
    public Transform orderingCenter;

    [Tooltip("When true blocked cells are persisted to PlayerPrefs between play sessions. When false blocks last only for current play session.")]
    public bool persistBlocked = false;

    // bookkeeping: key => created GameObject
    Dictionary<string, GameObject> _created = new Dictionary<string, GameObject>(StringComparer.Ordinal);
    Dictionary<string, int> _createdParentTerrainId = new Dictionary<string, int>(StringComparer.Ordinal);
    Queue<(Terrain terrain, int cx, int cz)> _pending = new Queue<(Terrain, int, int)>();
    float _nextSync = 0f;

    // blocked keys (never spawn while blocked). Key format matches Key(...)
    HashSet<string> _blocked = new HashSet<string>(StringComparer.Ordinal);

    // Disabled flag: when true the spawner stops creating any meshes
    bool _disabled = false;

    public enum TerrainSpawnMode
    {
        TopMostOnly,
        AllTerrainsTopToBottom,
        BottomMostOnly
    }

    [Tooltip("Which terrain(s) to spawn meshes for when multiple stacked terrains overlap at the same XY.")]
    public TerrainSpawnMode spawnMode = TerrainSpawnMode.TopMostOnly;

    void Awake()
    {
        if (orderingCenter == null && Camera.main != null) orderingCenter = Camera.main.transform;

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

    void Update()
    {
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
                    // skip if blocked
                    if (_blocked.Contains(key)) { created++; continue; }

                    // skip if already created
                    if (_created.ContainsKey(key) && _created[key] != null) { created++; continue; }

                    // --- skip if terrain cell is a hole (NEW) ---
                    if (IsHoleAt(terrain, cx, cz))
                    {
                        // ensure any stray object is removed
                        RemoveCreatedIfExists(key);
                        created++;
                        continue;
                    }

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

    // RaycastToTerrain: treat any non-terrain collider hit as an occluder (used by other modules if needed)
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

            terrainOut = null;
            hitPoint = default;
            return false;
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
        CleanupNonChildMeshes();
    }

    void EnqueueAllCellsOrderedByDistance()
    {
        if (_disabled) return;
        _pending.Clear();

        Vector3 centerPos = orderingCenter != null ? orderingCenter.position :
                            (Camera.main != null ? Camera.main.transform.position : transform.position);

        var all = new List<(Terrain t, int cx, int cz, float centerX, float centerZ, float dist2, float y)>();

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
                    float cellSizeX = td.size.x / (float)holes;
                    float cellSizeZ = td.size.z / (float)holes;
                    float minX = t.transform.position.x + cx * cellSizeX;
                    float minZ = t.transform.position.z + cz * cellSizeZ;
                    float centerX = minX + cellSizeX * 0.5f;
                    float centerZ = minZ + cellSizeZ * 0.5f;

                    float dx = centerX - centerPos.x;
                    float dz = centerZ - centerPos.z;
                    float dist2 = dx * dx + dz * dz;

                    all.Add((t, cx, cz, centerX, centerZ, dist2, t.transform.position.y));
                }
            }
        }

        if (all.Count == 0) return;

        var groups = all.GroupBy(e =>
        {
            long kx = Mathf.RoundToInt(e.centerX * 1000f);
            long kz = Mathf.RoundToInt(e.centerZ * 1000f);
            return (kx, kz);
        });

        var selected = new List<(Terrain t, int cx, int cz, float dist2)>();

        foreach (var g in groups)
        {
            var entries = g.ToList();

            switch (spawnMode)
            {
                case TerrainSpawnMode.TopMostOnly:
                    {
                        var pick = entries.OrderByDescending(e => e.y).First();
                        selected.Add((pick.t, pick.cx, pick.cz, pick.dist2));
                    }
                    break;
                case TerrainSpawnMode.BottomMostOnly:
                    {
                        var pick = entries.OrderBy(e => e.y).First();
                        selected.Add((pick.t, pick.cx, pick.cz, pick.dist2));
                    }
                    break;
                case TerrainSpawnMode.AllTerrainsTopToBottom:
                    {
                        foreach (var e in entries.OrderByDescending(e => e.y))
                            selected.Add((e.t, e.cx, e.cz, e.dist2));
                    }
                    break;
            }
        }

        selected.Sort((a, b) => a.dist2.CompareTo(b.dist2));
        foreach (var s in selected)
            _pending.Enqueue((s.t, s.cx, s.cz));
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

    // --- NEW: check whether the given terrain cell is a hole ---
    bool IsHoleAt(Terrain terrain, int cx, int cz)
    {
        if (terrain == null || terrain.terrainData == null) return false;
        var td = terrain.terrainData;
        int res = td.holesResolution;
        if (res <= 0) return false;

        cx = Mathf.Clamp(cx, 0, res - 1);
        cz = Mathf.Clamp(cz, 0, res - 1);
        try
        {
            bool[,] h = td.GetHoles(cx, cz, 1, 1);
            if (h != null && h.Length > 0)
            {
                // TerrainData holes: true = filled/solid, false = hole
                return !h[0, 0];
            }
        }
        catch { }
        return false;
    }

    // Mesh generation (unchanged behaviour aside from removing highlight dependencies)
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

        int resolution = fallbackResolution;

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

        float bottomWorldY = Mathf.Floor(minSampledWorldY);

        idx = 0;
        int vi = 0;
        float bottomOffsetUsed = bottomOffsetWorld;
        for (int z = 0; z <= resolution; z++)
        {
            float tz = (float)z / resolution;
            float worldZ = Mathf.Lerp(minZ, maxZ, tz);
            for (int x = 0; x <= resolution; x++)
            {
                float tx = (float)x / resolution;
                float worldX = Mathf.Lerp(minX, maxX, tx);

                float sampledWorldY = sampledWorldYs[idx++];

                float localY = (sampledWorldY - bottomWorldY) + bottomOffsetUsed;

                float localX = worldX - centerX;
                float localZ = worldZ - centerZ;
                verts[vi] = new Vector3(localX, localY, localZ);
                uvs[vi] = new Vector2(tx, tz);
                vi++;
            }
        }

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
        for (int z = 0; z < resolution; z++)
        {
            for (int x = 0; x < resolution; x++)
            {
                int a = z * (resolution + 1) + x;
                int b = a + 1;
                int c = a + (resolution + 1);
                int d = c + 1;

                tris.Add(b + bottomOffset); tris.Add(d + bottomOffset); tris.Add(a + bottomOffset);
                tris.Add(d + bottomOffset); tris.Add(c + bottomOffset); tris.Add(a + bottomOffset);
            }
        }

        var perim = new List<int>(vertsPerSide * 4);
        for (int x = 0; x <= resolution; x++) perim.Add(0 * (resolution + 1) + x);
        for (int z = 1; z <= resolution; z++) perim.Add(z * (resolution + 1) + resolution);
        for (int x = resolution - 1; x >= 0; x--) perim.Add(resolution * (resolution + 1) + x);
        for (int z = resolution - 1; z >= 1; z--) perim.Add(z * (resolution + 1) + 0);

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

        try
        {
            var normals = mesh.normals;
            for (int i = bottomOffset; i < totalVerts && i < normals.Length; i++) normals[i] = Vector3.down;
            mesh.normals = normals;
        }
        catch { }

        mesh.RecalculateBounds();

        var go = new GameObject(mesh.name);
        go.transform.position = new Vector3(centerX, bottomWorldY, centerZ) + new Vector3(0f, verticalOffsetWorld, 0f);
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
        try { mat.renderQueue = 3000; } catch { }
        return mat;
    }

    // Persistence helpers
    void SaveBlocked()
    {
        try
        {
            if (!persistBlocked) return;
            var keyName = GetBlockedPrefsKey();
            string joined = string.Join(";", _blocked);
            PlayerPrefs.SetString(keyName, joined);
            PlayerPrefs.Save();
        }
        catch (Exception) { }
    }

    void LoadBlocked()
    {
        try
        {
            if (!persistBlocked) return;
            var keyName = GetBlockedPrefsKey();
            if (!PlayerPrefs.HasKey(keyName)) return;
            string joined = PlayerPrefs.GetString(keyName, "");
            if (string.IsNullOrEmpty(joined)) return;
            var parts = joined.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in parts) _blocked.Add(p);
        }
        catch (Exception) { }
    }

    void LoadDisabled()
    {
        try
        {
            var keyName = GetDisabledPrefsKey();
            if (PlayerPrefs.HasKey(keyName))
                _disabled = PlayerPrefs.GetInt(keyName, 0) != 0;
        }
        catch (Exception) { }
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
                if (_blocked.Contains(key)) continue;
                if (_created.ContainsKey(key) && _created[key] != null) continue;

                // --- skip if terrain cell is a hole (NEW) ---
                if (IsHoleAt(terrain, cx, cz))
                {
                    RemoveCreatedIfExists(key);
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
