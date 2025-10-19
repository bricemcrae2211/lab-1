//using System.Collections.Generic;
//using UnityEngine;

//[DisallowMultipleComponent]
//public class LEFTCLICKPAINTHOLE : MonoBehaviour
//{
//    [Header("References")]
//    public Camera playerCamera;
//    public Material previewMaterial;

//    [Header("Brush")]
//    [Tooltip("Number of tiles (square) to paint. 1 = single tile, 3 = 3x3, etc.")]
//    public int brushCells = 1;

//    [Header("Behavior")]
//    [Tooltip("If true, paint/erase immediately while hovering. Otherwise use left-click to toggle.")]
//    public bool immediateWhileHover = false;

//    [Header("Preview")]
//    public float previewHeight = 1f;

//    GameObject _previewGO;
//    MeshFilter _previewMF;
//    MeshRenderer _previewMR;

//    // Tracks last painted rect per terrain so immediate mode doesn't spam SetHoles
//    readonly Dictionary<int, (int xs, int zs, int xe, int ze)> _lastPainted =
//        new Dictionary<int, (int, int, int, int)>();

//    void Awake()
//    {
//        if (playerCamera == null) playerCamera = Camera.main;
//    }

//    void Update()
//    {
//        if (playerCamera == null) return;

//        Ray ray = GetAimRay();
//        if (!Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, ~0, QueryTriggerInteraction.Ignore))
//        {
//            HidePreview();
//            return;
//        }

//        var terrain = hit.collider ? hit.collider.GetComponent<Terrain>() : null;
//        if (terrain == null)
//        {
//            HidePreview();
//            return;
//        }

//        // Compute hovered cell
//        ComputeCellFromPoint(terrain, hit.point, out int cellX, out int cellZ,
//            out float singleMinX, out float singleMaxX, out float singleMinZ, out float singleMaxZ);

//        var td = terrain.terrainData;
//        int holesRes = (td != null) ? td.holesResolution : 0;
//        if (holesRes <= 0)
//        {
//            HidePreview();
//            return;
//        }

//        // Compute brush rectangle in hole indices
//        int half = Mathf.Max(0, brushCells / 2);
//        int xStart = Mathf.Clamp(cellX - half, 0, holesRes - 1);
//        int zStart = Mathf.Clamp(cellZ - half, 0, holesRes - 1);
//        int xEnd = Mathf.Clamp(cellX + half, 0, holesRes - 1);
//        int zEnd = Mathf.Clamp(cellZ + half, 0, holesRes - 1);

//        // Convert indices to world X/Z bounds (include full cells)
//        float cellSizeX = td.size.x / (float)holesRes;
//        float cellSizeZ = td.size.z / (float)holesRes;
//        float minX = terrain.transform.position.x + xStart * cellSizeX;
//        float maxX = terrain.transform.position.x + (xEnd + 1) * cellSizeX;
//        float minZ = terrain.transform.position.z + zStart * cellSizeZ;
//        float maxZ = terrain.transform.position.z + (zEnd + 1) * cellSizeZ;

//        float topY = terrain.SampleHeight(hit.point) + terrain.transform.position.y;
//        UpdatePreview(minX, maxX, minZ, maxZ, topY + 0.01f);

//        // Action: immediate or on click
//        if (immediateWhileHover)
//        {
//            var key = terrain.GetInstanceID();
//            if (!_lastPainted.TryGetValue(key, out var last) || last.xs != xStart || last.zs != zStart || last.xe != xEnd || last.ze != zEnd)
//            {
//                ToggleHoleRect(terrain, xStart, zStart, xEnd, zEnd, shiftToErase: Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
//                _lastPainted[key] = (xStart, zStart, xEnd, zEnd);
//            }
//        }
//        else
//        {
//            if (Input.GetMouseButtonDown(0))
//            {
//                ToggleHoleRect(terrain, xStart, zStart, xEnd, zEnd, shiftToErase: Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
//                HidePreview();
//            }
//        }
//    }

//    // Toggle: if any cell in rect is currently a hole => erase entire rect; otherwise paint entire rect.
//    // If shiftToErase==true then always erase.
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
//        UnityEditor.Undo.RecordObject(td, erase ? "Erase Terrain Holes" : "Paint Terrain Holes");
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
//        }
//#if UNITY_EDITOR
//        UnityEditor.EditorUtility.SetDirty(td);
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

//        // When PAINTING (holes created) remove filler GameObjects for the whole cell (including stacked layers)
//        // and create a persistent DoNotPlace marker so SimpleTerrainDig never recreates top fillers.
//        // When ERASING, remove the DoNotPlace markers so fillers can be repopulated.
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
//                    // place marker at ground level (Y = terrain position Y) to be visible in hierarchy and scene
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

//    // Preview helpers
//    void EnsurePreview()
//    {
//        if (_previewGO != null) return;

//        _previewGO = new GameObject("LeftClick_PaintPreview") { hideFlags = HideFlags.DontSave };
//        _previewMF = _previewGO.AddComponent<MeshFilter>();
//        _previewMR = _previewGO.AddComponent<MeshRenderer>();
//        _previewMF.sharedMesh = TerrainMeshPlacement.GetUnitCube();

//        Material mat = previewMaterial != null ? new Material(previewMaterial) : new Material(Shader.Find("Standard"));
//        if (mat.HasProperty("_Mode")) mat.SetFloat("_Mode", 3f);
//        if (mat.HasProperty("_Color")) mat.color = new Color(1f, 1f, 0.2f, 0.35f);
//        mat.renderQueue = 4000;
//        _previewMR.material = mat;
//        _previewMR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
//        _previewMR.receiveShadows = false;
//        _previewMR.enabled = true;
//    }

//    void HidePreview()
//    {
//        if (_previewMR != null) _previewMR.enabled = false;
//    }

//    void UpdatePreview(float minX, float maxX, float minZ, float maxZ, float topY)
//    {
//        EnsurePreview();
//        float h = Mathf.Max(0.001f, previewHeight);
//        _previewGO.transform.SetParent(null, worldPositionStays: true);
//        _previewGO.transform.position = new Vector3((minX + maxX) * 0.5f, topY + h * 0.5f, (minZ + maxZ) * 0.5f);
//        _previewGO.transform.rotation = Quaternion.identity;
//        _previewGO.transform.localScale = new Vector3(Mathf.Max(0.001f, maxX - minX), h, Mathf.Max(0.001f, maxZ - minZ));
//        if (!_previewMR.enabled) _previewMR.enabled = true;
//    }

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

//    Ray GetAimRay()
//    {
//        if (playerCamera == null) return default;
//        if (Cursor.lockState == CursorLockMode.Locked)
//            return playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
//        return playerCamera.ScreenPointToRay(Input.mousePosition);
//    }
//}