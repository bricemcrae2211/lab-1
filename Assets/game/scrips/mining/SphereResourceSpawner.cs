//using System;
//using System.Collections.Generic;
//using UnityEngine;

///// <summary>
///// Spawns full cubes (ResourceBlock_ gx_gy_gz) in a discrete sphere around the player.
///// Improvements:
///// - object pooling for cubes to avoid create/destroy churn
///// - prototype GameObject with MeshFilter/MeshRenderer/BoxCollider created once and reused
///// - increases effective creation throughput by a multiplier (speedupFactor)
///// - minimizes per-spawn allocations and component adds
///// </summary>
//[DisallowMultipleComponent]
//public class SphereResourceSpawner : MonoBehaviour
//{
//    [Header("Center")]
//    public Transform centerTransform;
//    [Min(0)]
//    public int spawnRadiusCells = 10;
//    [Min(0)]
//    public int cleanupRadiusCells = 12;

//    [Header("Grid")]
//    public float tileSide = 1f;
//    public float blockHeight = 1f;

//    [Header("Behavior")]
//    [Tooltip("Small upward pad used when sampling terrain heights")]
//    public float conformPad = 0.002f;

//    [Header("Performance")]
//    public int maxCreatesPerFrame = 200;
//    public int maxDestroysPerFrame = 200;
//    [Tooltip("Multiply create/destroy budget by this factor (helps burst throughput).")]
//    public int speedupFactor = 20;

//    [Header("Visuals")]
//    public Material fillMaterial;

//    float _timer;
//    public float updateInterval = 1f;

//    // bookkeeping
//    readonly HashSet<string> _desired = new HashSet<string>();
//    readonly Dictionary<string, Vector3> _desiredPos = new Dictionary<string, Vector3>();
//    readonly Dictionary<string, Transform> _existing = new Dictionary<string, Transform>();
//    readonly List<string> _tempList = new List<string>();

//    // pooling
//    GameObject _prototype;
//    Transform _poolRoot;
//    readonly Queue<GameObject> _pool = new Queue<GameObject>();
//    int _maxPoolSize = 0;

//    void Start()
//    {
//        if (centerTransform == null)
//        {
//            var byTag = GameObject.FindGameObjectWithTag("Player");
//            if (byTag != null) centerTransform = byTag.transform;
//            else if (Camera.main != null) centerTransform = Camera.main.transform;
//        }

//        EnsurePrototypeAndPool();
//    }

//    void EnsurePrototypeAndPool()
//    {
//        if (_prototype != null) return;

//        // create prototype with required components
//        _prototype = new GameObject("__ResourceBlockPrototype");
//        _prototype.hideFlags = HideFlags.DontSave;
//        var mf = _prototype.AddComponent<MeshFilter>();
//        var mr = _prototype.AddComponent<MeshRenderer>();
//        mf.sharedMesh = TerrainMeshPlacement.GetUnitCube();
//        if (fillMaterial != null) mr.sharedMaterial = fillMaterial;
//        var bc = _prototype.AddComponent<BoxCollider>();
//        bc.center = Vector3.zero;
//        bc.size = Vector3.one; // scaled per-instance
//        _prototype.SetActive(false);

//        // pool root for inactive objects
//        var go = new GameObject("__ResourceBlockPool");
//        go.transform.SetParent(transform, worldPositionStays: false);
//        go.transform.localPosition = Vector3.zero;
//        _poolRoot = go.transform;

//        // heuristics for max pool size: volume of sphere * 1.25
//        int s = Math.Max(0, spawnRadiusCells);
//        int approxCount = (int)((4f / 3f) * Mathf.PI * s * s * s);
//        _maxPoolSize = Mathf.Max(approxCount * 2, 1024); // reasonable upper bound
//    }

//    void Update()
//    {
//        if (!Application.isPlaying) return;
//        _timer += Time.deltaTime;
//        if (_timer >= Mathf.Max(0.01f, updateInterval))
//        {
//            _timer = 0f;
//            PopulateSphere();
//        }
//    }

//    void PopulateSphere()
//    {
//        if (centerTransform == null) return;

//        Vector3 centerWorld = centerTransform.position;
//        int centerCellX = Mathf.RoundToInt(centerWorld.x / tileSide);
//        int centerCellY = Mathf.RoundToInt(centerWorld.y / blockHeight);
//        int centerCellZ = Mathf.RoundToInt(centerWorld.z / tileSide);

//        // Build mapping of subsurface top-most gy per (gx,gz) by scanning Scene objects
//        var subsurfaceMaxGy = new Dictionary<(int gx, int gz), int>();
//        var allTransforms = GameObject.FindObjectsOfType<Transform>();
//        foreach (var tr in allTransforms)
//        {
//            if (tr == null || string.IsNullOrEmpty(tr.name)) continue;
//            if (tr.name.StartsWith("SurfaceBlock_") || tr.name.StartsWith("SurfaceLayer_") || tr.name.StartsWith("SlopedFiller_"))
//            {
//                var parts = tr.name.Split('_');
//                if (parts.Length >= 4)
//                {
//                    if (int.TryParse(parts[1], out int gx) && int.TryParse(parts[2], out int gy) && int.TryParse(parts[3], out int gz))
//                    {
//                        var key = (gx, gz);
//                        if (!subsurfaceMaxGy.TryGetValue(key, out int existing) || gy > existing)
//                            subsurfaceMaxGy[key] = gy;
//                    }
//                }
//                else
//                {
//                    int gx = Mathf.RoundToInt(tr.position.x / tileSide);
//                    int gy = Mathf.RoundToInt(tr.position.y / blockHeight);
//                    int gz = Mathf.RoundToInt(tr.position.z / tileSide);
//                    var key = (gx, gz);
//                    if (!subsurfaceMaxGy.TryGetValue(key, out int existing) || gy > existing)
//                        subsurfaceMaxGy[key] = gy;
//                }
//            }
//        }

//        _desired.Clear();
//        _desiredPos.Clear();

//        int s = Math.Max(0, spawnRadiusCells);
//        int sSq = s * s;
//        float half = tileSide * 0.5f;

//        // Build desired set (3D sphere)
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

//                    if (subsurfaceMaxGy.TryGetValue((gx, gz), out int subsGy) && gy == subsGy) continue;

//                    // default integer gy used for naming/position; may be adjusted if slope is steep
//                    int gyAdjusted = gy;

//                    Vector3 cellCenter = new Vector3(gx * tileSide + half, gy * blockHeight + blockHeight * 0.5f, gz * tileSide + half);

//                    Vector3 sampleCenter = new Vector3(gx * tileSide + half, 0f, gz * tileSide + half);
//                    Terrain terrain = FindTerrainAtPosition(sampleCenter);
//                    if (terrain != null && terrain.terrainData != null)
//                    {
//                        float cx = sampleCenter.x;
//                        float cz = sampleCenter.z;
//                        float minX = cx - half;
//                        float maxX = cx + half;
//                        float minZ = cz - half;
//                        float maxZ = cz + half;

//                        float sCenter = terrain.SampleHeight(new Vector3(cx, 0f, cz)) + terrain.transform.position.y;
//                        float s00 = terrain.SampleHeight(new Vector3(minX, 0f, minZ)) + terrain.transform.position.y;
//                        float s10 = terrain.SampleHeight(new Vector3(maxX, 0f, minZ)) + terrain.transform.position.y;
//                        float s11 = terrain.SampleHeight(new Vector3(maxX, 0f, maxZ)) + terrain.transform.position.y;
//                        float s01 = terrain.SampleHeight(new Vector3(minX, 0f, maxZ)) + terrain.transform.position.y;

//                        float surfaceYmax = Mathf.Max(sCenter, s00, s10, s11, s01) + conformPad;

//                        // compute approximate slope (gradient) across the cell using finite differences
//                        float dxDen = Mathf.Max(0.0001f, maxX - minX);
//                        float dzDen = Mathf.Max(0.0001f, maxZ - minZ);

//                        float dx1 = (s10 - s00) / dxDen;
//                        float dx2 = (s11 - s01) / dxDen;
//                        float avgDx = 0.5f * (dx1 + dx2);

//                        float dz1 = (s01 - s00) / dzDen;
//                        float dz2 = (s11 - s10) / dzDen;
//                        float avgDz = 0.5f * (dz1 + dz2);

//                        float grad = Mathf.Sqrt(avgDx * avgDx + avgDz * avgDz);
//                        float slopeDeg = Mathf.Rad2Deg * Mathf.Atan(grad);

//                        // if slope exceeds 30 degrees, move this cell down by one additional Y (one block)
//                        if (slopeDeg > 30f)
//                        {
//                            gyAdjusted = gy - 1;
//                            // update cellCenter Y for the adjusted gy
//                            cellCenter.y = gyAdjusted * blockHeight + blockHeight * 0.5f;
//                        }

//                        // Recompute cube top for adjusted gy and enforce surface rule
//                        float cubeTop = (gyAdjusted + 1) * blockHeight;
//                        if (cubeTop >= surfaceYmax - 0.0005f)
//                            continue; // do not place on or above surface even after adjustment
//                    }

//                    string name = $"ResourceBlock_{gx}_{gyAdjusted}_{gz}";
//                    _desired.Add(name);
//                    _desiredPos[name] = cellCenter;
//                }
//            }
//        }

//        // Map existing children under root
//        Transform root = GetOrCreateRoot();
//        _existing.Clear();
//        for (int i = 0; i < root.childCount; i++)
//        {
//            var ch = root.GetChild(i);
//            if (ch == null) continue;
//            if (!ch.name.StartsWith("ResourceBlock_")) continue;
//            _existing[ch.name] = ch;
//        }

//        // Create missing (bounded, multiplied by speedupFactor)
//        int created = 0;
//        int createLimit = Math.Max(1, maxCreatesPerFrame * Math.Max(1, speedupFactor));
//        foreach (var kv in _desiredPos)
//        {
//            if (created >= createLimit) break;
//            string name = kv.Key;
//            Vector3 pos = kv.Value;
//            if (_existing.ContainsKey(name)) continue;

//            var go = GetFromPoolOrInstantiate(root, name);
//            // set transform quickly
//            go.transform.SetPositionAndRotation(pos, Quaternion.identity);
//            go.transform.localScale = new Vector3(tileSide, blockHeight, tileSide);
//            go.SetActive(true);

//            _existing[name] = go.transform;
//            created++;
//        }

//        // Return unused existing objects back to pool (destroy outside desired)
//        _tempList.Clear();
//        foreach (var kv in _existing) _tempList.Add(kv.Key);

//        int destroyed = 0;
//        int c = Math.Max(s, cleanupRadiusCells);
//        int cSq = c * c;
//        int destroyLimit = Math.Max(1, maxDestroysPerFrame * Math.Max(1, speedupFactor));
//        for (int i = 0; i < _tempList.Count && destroyed < destroyLimit; i++)
//        {
//            string childName = _tempList[i];
//            if (_desired.Contains(childName)) continue;

//            if (!_existing.TryGetValue(childName, out var tr) || tr == null)
//            {
//                _existing.Remove(childName);
//                continue;
//            }

//            var parts = childName.Split('_');
//            if (parts.Length != 4)
//            {
//                ReleaseToPoolAndRemove(tr.gameObject, childName);
//                destroyed++;
//                continue;
//            }
//            if (!int.TryParse(parts[1], out int gx) || !int.TryParse(parts[2], out int gy) || !int.TryParse(parts[3], out int gz))
//            {
//                ReleaseToPoolAndRemove(tr.gameObject, childName);
//                destroyed++;
//                continue;
//            }

//            int ox = gx - centerCellX;
//            int oy = gy - centerCellY;
//            int oz = gz - centerCellZ;
//            int dist2 = ox * ox + oy * oy + oz * oz;
//            if (dist2 <= cSq) continue;

//            ReleaseToPoolAndRemove(tr.gameObject, childName);
//            destroyed++;
//        }
//    }

//    GameObject GetFromPoolOrInstantiate(Transform parent, string desiredName)
//    {
//        EnsurePrototypeAndPool();
//        GameObject go;
//        if (_pool.Count > 0)
//        {
//            go = _pool.Dequeue();
//            go.name = desiredName;
//            go.transform.SetParent(parent, worldPositionStays: false);
//        }
//        else
//        {
//            go = Instantiate(_prototype, parent, worldPositionStays: false);
//            go.name = desiredName;
//            // ensure prototype's hideFlags not copied
//            go.hideFlags = HideFlags.None;
//        }

//        // Update renderer material if necessary
//        var mr = go.GetComponent<MeshRenderer>();
//        if (mr != null && fillMaterial != null) mr.sharedMaterial = fillMaterial;

//        return go;
//    }

//    void ReleaseToPoolAndRemove(GameObject go, string keyName)
//    {
//        if (go == null)
//        {
//            _existing.Remove(keyName);
//            return;
//        }

//        // deactivate and parent to pool root
//        go.SetActive(false);
//        go.transform.SetParent(_poolRoot, worldPositionStays: false);
//        // cap pool size
//        if (_pool.Count < _maxPoolSize) _pool.Enqueue(go);
//        else Destroy(go);

//        _existing.Remove(keyName);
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

//    // helper to find the terrain containing X/Z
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

//    // cleanup runtime meshes when component destroyed
//    void OnDestroy()
//    {
//        if (_prototype != null) DestroyImmediate(_prototype);
//        if (_poolRoot != null) DestroyImmediate(_poolRoot.gameObject);
//        foreach (var g in _pool) if (g != null) DestroyImmediate(g);
//        _pool.Clear();
//    }
//}