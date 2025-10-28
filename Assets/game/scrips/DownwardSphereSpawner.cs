using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Spawns a perfect 3D sphere of uniform cubes centered on the player.
/// - Placement X/Z and cube size match MeshUnderAllTerrains cell sizes when a reference terrain under player exists.
/// - Top of the top-most cube in each column is aligned to the bottomWorldY used by MeshUnderAllTerrains
///   (bottomWorldY = Mathf.Floor(minSampledWorldY) for that cell). Cubes extend downward from that top.
/// - Sphere is centered on player's world X/Y/Z and uses a radius in "cell units" (measured using the reference cell size).
/// - Does NOT clip cubes to terrain surface — cubes are positioned deterministically relative to each cell bottom.
/// - Uses prototype + pool and throttles per-frame creates/destroys.
/// - Responds to MeshUnderAllTerrains.HoleToggled: when a cell is toggled to hole the spawner will block that cell
///   (destroy existing cubes for that cell and never respawn while blocked). Clearing the hole unblocks the cell.
/// - Left-clicking a spawned cube (any face) will remove that single cube instance and prevent that specific key
///   from respawning (other cubes in the same column remain).
/// </summary>
[DisallowMultipleComponent]
public class DownwardSphereSpawner : MonoBehaviour
{
    [Header("Center")]
    [Tooltip("If null tries Player tag then Camera.main")]
    public Transform centerTransform;

    [Header("Sphere")]
    [Min(0)]
    [Tooltip("Radius in terrain-cell units (interpreted using reference cell size under player).")]
    public int spawnRadiusCells = 10;

    [Header("Grid / Behavior")]
    [Tooltip("If available, uses this Simplehighlight to match resolution/offsets.")]
    public Simplehighlight highlightSource;
    [Min(0.01f)]
    [Tooltip("Fallback cube size when no terrain is present under player.")]
    public float tileSide = 1f;
    [Tooltip("When true use lowest active terrain Y as world bottom; otherwise use worldBottomY.")]
    public bool useLowestTerrainAsBottom = true;
    [Tooltip("World Y bottom when useLowestTerrainAsBottom is false.")]
    public float worldBottomY = 0f;

    [Header("Performance")]
    [Min(1)]
    public int maxCreatesPerFrame = 200;
    [Min(1)]
    [Tooltip("Multiplier for create budget to allow bursts")]
    public int speedupFactor = 1;
    [Tooltip("How often to refresh (seconds)")]
    public float updateInterval = 1f;

    [Header("Visuals")]
    public Material fillMaterial;

    // runtime
    float _timer;
    readonly HashSet<string> _desired = new HashSet<string>();
    readonly Dictionary<string, Vector3> _desiredPos = new Dictionary<string, Vector3>();
    readonly Dictionary<string, float> _desiredScale = new Dictionary<string, float>();
    readonly Dictionary<string, Transform> _existing = new Dictionary<string, Transform>();
    readonly List<string> _tempList = new List<string>();

    // blocked terrain cells (format: "{terrainInstanceId}_{cellX}_{cellZ}")
    readonly HashSet<string> _blockedCells = new HashSet<string>(StringComparer.Ordinal);

    // blocked individual cube keys (full ResourceBlock_* key). When present the single cube will not respawn.
    readonly HashSet<string> _blockedCubes = new HashSet<string>(StringComparer.Ordinal);

    GameObject _prototype;
    Transform _poolRoot;
    readonly Queue<GameObject> _pool = new Queue<GameObject>();
    int _maxPoolSize = 8192;

    void OnEnable()
    {
        // subscribe to hole toggles from MeshUnderAllTerrains (fired by Simplehighlight.ToggleHole)
        MeshUnderAllTerrains.HoleToggled += HandleHoleToggled;
    }

    void OnDisable()
    {
        MeshUnderAllTerrains.HoleToggled -= HandleHoleToggled;
    }

    void Start()
    {
        if (centerTransform == null)
        {
            var byTag = GameObject.FindGameObjectWithTag("Player");
            if (byTag != null) centerTransform = byTag.transform;
            else if (Camera.main != null) centerTransform = Camera.main.transform;
        }

        EnsurePrototypeAndPool();
    }

    void Update()
    {
        if (!Application.isPlaying) return;

        // Handle direct left-click on spawned cube -> remove that single cube instance and prevent it from respawning
        if (Input.GetMouseButtonDown(0))
        {
            TryDeleteCubeUnderCursorSingle();
        }

        _timer += Time.deltaTime;
        if (_timer >= Mathf.Max(0.01f, updateInterval))
        {
            _timer = 0f;
            BuildAndSyncSphere();
        }
    }

    // Try to delete a single cube (the exact instance hit). Prevent that specific key from respawning.
    void TryDeleteCubeUnderCursorSingle()
    {
        var cam = Camera.main;
        if (cam == null) return;

        Vector2 screenPoint = new Vector2(cam.pixelRect.x + cam.pixelRect.width * 0.5f, cam.pixelRect.y + cam.pixelRect.height * 0.5f);
        Ray ray = cam.ScreenPointToRay(screenPoint);

        if (!Physics.Raycast(ray, out RaycastHit rh, Mathf.Infinity, ~0, QueryTriggerInteraction.Ignore)) return;

        // find the ResourceBlock transform up the hierarchy (if any)
        Transform tr = rh.collider ? rh.collider.transform : null;
        while (tr != null && !tr.name.StartsWith("ResourceBlock_")) tr = tr.parent;
        if (tr == null) return;

        string resourceName = tr.name; // full key used by this spawner
        // Block this specific cube key so BuildAndSyncSphere will skip it
        if (!_blockedCubes.Add(resourceName))
        {
            // already blocked - ensure removal anyway
            if (_existing.TryGetValue(resourceName, out var existTr) && existTr != null)
            {
                ReleaseToPoolAndRemove(existTr.gameObject, resourceName);
            }
            return;
        }

        // remove only this instance
        if (_existing.TryGetValue(resourceName, out var t) && t != null)
        {
            ReleaseToPoolAndRemove(t.gameObject, resourceName);
        }

        Debug.Log($"DownwardSphereSpawner: Blocked single cube {resourceName} at click.");
    }

    void RemoveAllCubesForCell(int instanceId, int cellX, int cellZ)
    {
        var toRemove = new List<string>();
        foreach (var kv in _existing)
        {
            var name = kv.Key;
            if (MatchesCellName(name, instanceId, cellX, cellZ))
                toRemove.Add(name);
        }
        foreach (var k in toRemove)
        {
            if (_existing.TryGetValue(k, out var tr) && tr != null)
                ReleaseToPoolAndRemove(tr.gameObject, k);
        }
    }

    // Called when a highlight/painter toggles a hole. If isHole==true block that terrain cell for the spawner;
    // if false unblock it.
    void HandleHoleToggled(Terrain paintedTerrain, int holeCellX, int holeCellZ, bool isHole)
    {
        if (paintedTerrain == null) return;
        string cellKey = CellKey(paintedTerrain, holeCellX, holeCellZ);
        if (isHole)
        {
            if (_blockedCells.Add(cellKey))
            {
                // remove any existing cubes for that cell immediately
                RemoveAllCubesForCell(paintedTerrain.GetInstanceID(), holeCellX, holeCellZ);
            }
        }
        else
        {
            _blockedCells.Remove(cellKey);
        }
    }

    static string CellKey(Terrain t, int cx, int cz) => $"{t.GetInstanceID()}_{cx}_{cz}";

    static bool MatchesCellName(string resourceName, int instanceId, int cx, int cz)
    {
        // resourceName format: "ResourceBlock_{instance}_{cellX}_{layer}_{cellZ}"
        if (string.IsNullOrEmpty(resourceName)) return false;
        var parts = resourceName.Split('_');
        if (parts.Length < 5) return false;
        if (!int.TryParse(parts[1], out int id)) return false;
        if (!int.TryParse(parts[2], out int parsedCx)) return false;
        if (!int.TryParse(parts[4], out int parsedCz)) return false;
        return id == instanceId && parsedCx == cx && parsedCz == cz;
    }

    // Build sphere centered at player. Top of top-most cube in each column aligns with MeshUnderAllTerrains bottom (floor min sample).
    void BuildAndSyncSphere()
    {
        if (centerTransform == null) return;

        Vector3 centerWorld = centerTransform.position;
        const float terrainEps = 0.0005f;

        // reference terrain under player (highest that contains player X/Z)
        Terrain refTerrain = null;
        float refTerrainY = float.NegativeInfinity;
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            var td = t.terrainData;
            float nx = (centerWorld.x - t.transform.position.x) / td.size.x;
            float nz = (centerWorld.z - t.transform.position.z) / td.size.z;
            if (nx < 0f || nx > 1f || nz < 0f || nz > 1f) continue;
            if (t.transform.position.y > refTerrainY)
            {
                refTerrain = t;
                refTerrainY = t.transform.position.y;
            }
        }

        // reference cell/cube size and origin for horizontal grid (used for radius measurement)
        float refCellSize = tileSide;
        Vector2 refOrigin = Vector2.zero;
        if (refTerrain != null && refTerrain.terrainData != null)
        {
            var td = refTerrain.terrainData;
            int holes = td.holesResolution;
            if (holes <= 0) holes = 1;
            float cellSizeX = td.size.x / (float)holes;
            float cellSizeZ = td.size.z / (float)holes;
            refCellSize = Mathf.Max(cellSizeX, cellSizeZ);
            refOrigin = new Vector2(refTerrain.transform.position.x, refTerrain.transform.position.z);
        }

        // world bottom Y
        float worldBottom;
        if (useLowestTerrainAsBottom)
        {
            float lowest = float.PositiveInfinity;
            foreach (var t in Terrain.activeTerrains)
                if (t != null) lowest = Math.Min(lowest, t.transform.position.y);
            worldBottom = float.IsInfinity(lowest) ? worldBottomY : lowest;
        }
        else worldBottom = worldBottomY;

        int s = Math.Max(0, spawnRadiusCells);
        float sSq = s * s;

        _desired.Clear();
        _desiredPos.Clear();
        _desiredScale.Clear();

        // iterate all terrains and their cells (we need per-cell bottomWorldY like MeshUnderAllTerrains)
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            var td = t.terrainData;
            int holes = td.holesResolution;
            if (holes <= 0) holes = 1;

            float cellSizeX = td.size.x / (float)holes;
            float cellSizeZ = td.size.z / (float)holes;
            float cellSize = Mathf.Max(cellSizeX, cellSizeZ);
            float halfCell = cellSize * 0.5f;

            for (int cz = 0; cz < holes; cz++)
            {
                for (int cx = 0; cx < holes; cx++)
                {
                    float minX = t.transform.position.x + cx * cellSizeX;
                    float maxX = minX + cellSizeX;
                    float minZ = t.transform.position.z + cz * cellSizeZ;
                    float maxZ = minZ + cellSizeZ;
                    float centerX = (minX + maxX) * 0.5f;
                    float centerZ = (minZ + maxZ) * 0.5f;

                    // skip cells explicitly blocked by painter/highlight or direct deletion
                    string cellKey = $"{t.GetInstanceID()}_{cx}_{cz}";
                    if (_blockedCells.Contains(cellKey)) continue;

                    // horizontal distance from player in reference-cell units
                    float dxCells = (centerX - centerWorld.x) / refCellSize;
                    float dzCells = (centerZ - centerWorld.z) / refCellSize;
                    if (dxCells * dxCells + dzCells * dzCells > sSq) continue;

                    // sample same five points as MeshUnderAllTerrains
                    float sCenter = t.SampleHeight(new Vector3(centerX, 0f, centerZ)) + t.transform.position.y;
                    float s00 = t.SampleHeight(new Vector3(minX, 0f, minZ)) + t.transform.position.y;
                    float s10 = t.SampleHeight(new Vector3(maxX, 0f, minZ)) + t.transform.position.y;
                    float s11 = t.SampleHeight(new Vector3(maxX, 0f, maxZ)) + t.transform.position.y;
                    float s01 = t.SampleHeight(new Vector3(minX, 0f, maxZ)) + t.transform.position.y;

                    float surfaceYmax = Mathf.Max(sCenter, s00, s10, s11, s01);
                    float minSampledWorldY = Mathf.Min(sCenter, s00, s10, s11, s01);

                    // bottom aligned same as MeshUnderAllTerrains
                    float bottomWorldY = Mathf.Floor(minSampledWorldY);

                    // top of top-most cube should equal bottomWorldY
                    float topCubeTopY = bottomWorldY;
                    // top cube center:
                    float topCenterY = topCubeTopY - halfCell;

                    // spawn downward from topCenterY until bottom (worldBottom)
                    int layer = 0;
                    for (; ; layer++)
                    {
                        float cubeCenterY = topCenterY - layer * cellSize;
                        float cubeBottomY = cubeCenterY - halfCell;
                        if (cubeBottomY < worldBottom - 0.0001f) break; // reached below world bottom

                        // check spherical inclusion using reference cell units
                        float dyCells = (cubeCenterY - centerWorld.y) / refCellSize;
                        float distSq = dxCells * dxCells + dzCells * dzCells + dyCells * dyCells;
                        if (distSq <= sSq)
                        {
                            // key uniquely identifies grid column and layer index (layer 0 is top-most)
                            string key = $"ResourceBlock_{t.GetInstanceID()}_{cx}_{layer}_{cz}";

                            // skip if this exact cube was individually blocked by user click
                            if (_blockedCubes.Contains(key)) continue;

                            Vector3 pos = new Vector3(centerX, cubeCenterY, centerZ);
                            _desired.Add(key);
                            _desiredPos[key] = pos;
                            _desiredScale[key] = cellSize;
                        }
                        // continue until below world bottom
                        // safety: prevent runaway
                        if (layer > 10000) break;
                    }
                }
            }
        }

        // map existing under root
        Transform root = GetOrCreateRoot();
        _existing.Clear();
        for (int i = 0; i < root.childCount; i++)
        {
            var ch = root.GetChild(i);
            if (ch == null) continue;
            if (!ch.name.StartsWith("ResourceBlock_")) continue;
            _existing[ch.name] = ch;
        }

        // create missing (throttled)
        int created = 0;
        int createLimit = Math.Max(1, maxCreatesPerFrame * Math.Max(1, speedupFactor));
        foreach (var kv in _desiredPos)
        {
            if (created >= createLimit) break;
            string name = kv.Key;
            Vector3 pos = kv.Value;
            if (_existing.ContainsKey(name)) continue;

            var go = GetFromPoolOrInstantiate(root, name);
            go.transform.SetPositionAndRotation(pos, Quaternion.identity);

            float size = _desiredScale.TryGetValue(name, out var sVal) ? sVal : tileSide;
            go.transform.localScale = new Vector3(size, size, size);

            go.SetActive(true);
            _existing[name] = go.transform;
            created++;
        }

        // return unused to pool (throttled)
        _tempList.Clear();
        foreach (var kv in _existing) _tempList.Add(kv.Key);

        int destroyed = 0;
        int destroyLimit = createLimit;
        for (int i = 0; i < _tempList.Count && destroyed < destroyLimit; i++)
        {
            string childName = _tempList[i];
            if (_desired.Contains(childName)) continue;

            if (!_existing.TryGetValue(childName, out var tr) || tr == null)
            {
                _existing.Remove(childName);
                continue;
            }

            ReleaseToPoolAndRemove(tr.gameObject, childName);
            destroyed++;
        }
    }

    void EnsurePrototypeAndPool()
    {
        if (_prototype != null) return;

        _prototype = new GameObject("__ResourceBlockPrototype");
        _prototype.hideFlags = HideFlags.DontSave;
        var mf = _prototype.AddComponent<MeshFilter>();
        var mr = _prototype.AddComponent<MeshRenderer>();
        try
        {
            var mesh = TerrainMeshPlacement.GetUnitCube();
            if (mesh != null) mf.sharedMesh = mesh;
            else mf.sharedMesh = CreateUnitCubeMesh();
        }
        catch
        {
            mf.sharedMesh = CreateUnitCubeMesh();
        }
        if (fillMaterial != null) mr.sharedMaterial = fillMaterial;
        var bc = _prototype.AddComponent<BoxCollider>();
        bc.center = Vector3.zero;
        bc.size = Vector3.one;
        _prototype.SetActive(false);

        var pool = new GameObject("__ResourceBlockPool");
        pool.transform.SetParent(transform, worldPositionStays: false);
        pool.transform.localPosition = Vector3.zero;
        _poolRoot = pool.transform;
    }

    GameObject GetFromPoolOrInstantiate(Transform parent, string desiredName)
    {
        EnsurePrototypeAndPool();
        GameObject go;
        if (_pool.Count > 0)
        {
            go = _pool.Dequeue();
            go.name = desiredName;
            go.transform.SetParent(parent, worldPositionStays: false);
        }
        else
        {
            go = Instantiate(_prototype, parent, worldPositionStays: false);
            go.name = desiredName;
            go.hideFlags = HideFlags.None;
        }

        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null && fillMaterial != null) mr.sharedMaterial = fillMaterial;
        return go;
    }

    void ReleaseToPoolAndRemove(GameObject go, string keyName)
    {
        if (go == null)
        {
            _existing.Remove(keyName);
            return;
        }

        go.SetActive(false);
        go.transform.SetParent(_poolRoot, worldPositionStays: false);
        if (_pool.Count < _maxPoolSize) _pool.Enqueue(go);
        else Destroy(go);

        _existing.Remove(keyName);
    }

    Transform GetOrCreateRoot()
    {
        const string rootName = "ResourceFillers_Player";
        var found = transform.Find(rootName);
        if (found != null) return found;
        var go = new GameObject(rootName);
        go.transform.SetParent(transform, worldPositionStays: false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go.transform;
    }

    static Mesh CreateUnitCubeMesh()
    {
        var mesh = new Mesh();
        var verts = new Vector3[]
        {
            new Vector3(-0.5f,-0.5f,-0.5f), new Vector3(0.5f,-0.5f,-0.5f), new Vector3(0.5f,-0.5f,0.5f), new Vector3(-0.5f,-0.5f,0.5f),
            new Vector3(-0.5f,0.5f,-0.5f), new Vector3(0.5f,0.5f,-0.5f), new Vector3(0.5f,0.5f,0.5f), new Vector3(-0.5f,0.5f,0.5f)
        };
        int[] tris = {
            0,2,1, 0,3,2,
            4,5,6, 4,6,7,
            0,1,5, 0,5,4,
            1,2,6, 1,6,5,
            2,3,7, 2,7,6,
            3,0,4, 3,4,7
        };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    void OnDestroy()
    {
        MeshUnderAllTerrains.HoleToggled -= HandleHoleToggled;
        if (_prototype != null) DestroyImmediate(_prototype);
        if (_poolRoot != null) DestroyImmediate(_poolRoot.gameObject);
        foreach (var g in _pool) if (g != null) DestroyImmediate(g);
        _pool.Clear();
    }
}