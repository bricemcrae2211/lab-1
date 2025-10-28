using System;
using UnityEngine;

[DisallowMultipleComponent]
public class Simplehighlight : MonoBehaviour
{
    [Header("Cameras / Crosshair")]
    public Camera cursorCamera;            // optional, falls back to Camera.main
    public RectTransform crosshairRect;    // optional: position to use for placement (CrosshairUI)
    [Tooltip("Optional: tag to find the crosshair RectTransform at runtime (e.g. 'Crosshair'). Leave empty to skip tag search.")]
    public string crosshairTag = "Crosshair";

    [Header("Highlight placement")]
    [Tooltip("Per-vertex offset (world units) added so mesh sits above terrain surface.")]
    public float bottomOffsetWorld = 0.002f;
    public Material highlightMaterial;         // assign a visible material (Unlit recommended)
    [Tooltip("Additional vertical offset (world units) to raise the whole highlight GameObject above the terrain (does not change mesh conformity).")]
    public float verticalOffsetWorld = 0f;

    [Header("Mesh / collider")]
    [Tooltip("Number of subdivisions per tile side. Higher => more verts (performance cost). Minimum 1.")]
    public int meshResolution = 8;
    [Tooltip("Enable MeshCollider if you need physics on the highlight. Disable for visual-only overlay (recommended).")]
    public bool useMeshCollider = false;

    [Header("Behavior")]
    public bool createOnStart = true;       // create persistent mesh at Start
    public bool debugLogs = false;
    public bool enableHighlight = true;  // controls whether spawner uses bottomOffsetWorld when building meshes

    GameObject _highlightGO;
    MeshFilter _mf;
    MeshRenderer _mr;
    MeshCollider _mc;
    Mesh _mesh;

    Terrain _currentTerrain;
    int _currentCellX, _currentCellZ;

    // last built mesh context (avoid rebuilding unnecessarily)
    Terrain _meshTerrain;
    int _meshCellX = -1, _meshCellZ = -1;
    int _meshResolutionBuilt = -1;

    void Start()
    {
        cursorCamera = cursorCamera ?? Camera.main;
        ResolveCrosshairRect();
        if (createOnStart) EnsureHighlightExists();
    }

    void Update()
    {
        cursorCamera = cursorCamera ?? Camera.main;
        if (cursorCamera == null) { SetVisible(false); return; }

        if (crosshairRect == null) ResolveCrosshairRect();

        Vector2 screenPoint;
        if (crosshairRect != null)
        {
            var parentCanvas = crosshairRect.GetComponentInParent<Canvas>();
            Camera canvasCam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? parentCanvas.worldCamera : null;
            screenPoint = RectTransformUtility.WorldToScreenPoint(canvasCam, crosshairRect.position);
        }
        else
        {
            var r = cursorCamera.pixelRect;
            screenPoint = new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f);
        }

        Ray ray = cursorCamera.ScreenPointToRay(screenPoint);
        if (debugLogs) Debug.DrawRay(ray.origin, ray.direction * 200f, Color.yellow);

        if (!RaycastToTerrain(ray, out Terrain terrain, out Vector3 hitPoint))
        {
            if (debugLogs) Debug.Log("Simplehighlight: not looking at terrain -> hiding highlight");
            SetVisible(false);
            return;
        }

        ComputeCellFromPoint(terrain, hitPoint, out int cellX, out int cellZ, out float minX, out float maxX, out float minZ, out float maxZ);
        _currentTerrain = terrain;
        _currentCellX = cellX;
        _currentCellZ = cellZ;

        // Position highlight GO at terrain base + verticalOffsetWorld (so mesh vertices are local offsets)
        float centerX = (minX + maxX) * 0.5f;
        float centerZ = (minZ + maxZ) * 0.5f;
        float terrainBaseY = terrain.transform.position.y;

        EnsureHighlightExists();

        _highlightGO.transform.position = new Vector3(centerX, terrainBaseY + verticalOffsetWorld, centerZ);
        _highlightGO.transform.rotation = Quaternion.identity;
        _highlightGO.transform.localScale = Vector3.one;

        int res = Mathf.Clamp(meshResolution, 1, 256);
        if (_meshTerrain != terrain || _meshCellX != cellX || _meshCellZ != cellZ || _meshResolutionBuilt != res)
        {
            BuildMeshForTile(terrain, minX, maxX, minZ, maxZ, res);
            _meshTerrain = terrain;
            _meshCellX = cellX;
            _meshCellZ = cellZ;
            _meshResolutionBuilt = res;
        }

        if (debugLogs)
        {
            var td = terrain.terrainData;
            float normX = Mathf.Clamp01((centerX - terrain.transform.position.x) / td.size.x);
            float normZ = Mathf.Clamp01((centerZ - terrain.transform.position.z) / td.size.z);
            float centerHeightWorld = terrain.transform.position.y + td.GetInterpolatedHeight(normX, normZ) + bottomOffsetWorld + verticalOffsetWorld;
            Debug.Log($"Simplehighlight: showing highlight at cell {cellX},{cellZ} center=({centerX:F2},{centerHeightWorld:F2},{centerZ:F2}) res={res}");
        }

        SetVisible(true);

        // toggle hole on left click (paint/erase)
        if (Input.GetMouseButtonDown(0))
        {
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            ToggleHole(_currentTerrain, _currentCellX, _currentCellZ, shift);
        }
    }

    void ResolveCrosshairRect()
    {
        if (crosshairRect != null) return;

        if (!string.IsNullOrEmpty(crosshairTag))
        {
            try
            {
                var tagged = GameObject.FindWithTag(crosshairTag);
                if (tagged != null)
                {
                    var rt = tagged.GetComponent<RectTransform>() ?? tagged.GetComponentInChildren<RectTransform>();
                    if (rt != null) { crosshairRect = rt; return; }
                }
            }
            catch { }
        }

        var byName = GameObject.Find("Crosshair");
        if (byName != null)
        {
            var rt = byName.GetComponent<RectTransform>() ?? byName.GetComponentInChildren<RectTransform>();
            if (rt != null) { crosshairRect = rt; return; }
        }

        var rects = GameObject.FindObjectsOfType<RectTransform>();
        foreach (var rt in rects)
        {
            if (rt.name.Equals("Crosshair", StringComparison.OrdinalIgnoreCase))
            {
                crosshairRect = rt;
                return;
            }
        }
    }

    void EnsureHighlightExists()
    {
        if (_highlightGO != null) return;

        _highlightGO = new GameObject("TerrainHighlightChild");
        _highlightGO.transform.SetParent(transform, worldPositionStays: false);
        _highlightGO.transform.localPosition = Vector3.zero;
        _highlightGO.transform.localRotation = Quaternion.identity;
        _highlightGO.transform.localScale = Vector3.one;

        _mf = _highlightGO.AddComponent<MeshFilter>();
        _mr = _highlightGO.AddComponent<MeshRenderer>();
        _mc = _highlightGO.AddComponent<MeshCollider>();

        _mesh = new Mesh { name = "SimpleHighlight_Grid" };
        _mf.sharedMesh = _mesh;

        // set index format later depending on vertex count in BuildMeshForTile

        // Collider assigned only if requested (avoids frequent MeshCollider updates)
        _mc.sharedMesh = null;
        _mc.convex = false;
        _mc.enabled = useMeshCollider;

        // material handling: always instantiate to avoid modifying asset and ensure visibility
        if (highlightMaterial != null)
        {
            // instantiate so runtime changes don't affect the original asset
            var inst = new Material(highlightMaterial);
            ApplyDefaultMaterialSettings(inst);
            _mr.sharedMaterial = inst;
        }
        else
        {
            // fallback unlit transparent material
            Shader s = Shader.Find("UI/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            var mat = new Material(s);
            if (mat.HasProperty("_Color")) mat.color = new Color(0.2f, 0.8f, 1f, 0.45f);
            ApplyDefaultMaterialSettings(mat);
            _mr.sharedMaterial = mat;
        }

        _mr.enabled = false;
        _mf.sharedMesh = _mesh;
    }

    void ApplyDefaultMaterialSettings(Material mat)
    {
        if (mat == null) return;

        // push transparent queue so highlight renders after terrain; try to disable depth write to reduce z-fighting
        mat.renderQueue = 3000;
        // Try to set ZWrite off and blending properties if shader exposes them.
        try
        {
            mat.SetInt("_ZWrite", 0);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.EnableKeyword("_ALPHABLEND_ON");
        }
        catch { /* shader may not support these properties; it's OK */ }
    }

    // Build a vertex grid that matches the given tile bounds and samples terrain height per vertex.
    // The highlight GO is placed at (centerX, terrainBaseY + verticalOffsetWorld, centerZ).
    // Vertices' local Y are heights above the terrain base + bottomOffsetWorld, so world vertex Y =
    // terrainBaseY + verticalOffsetWorld + vertex.y.
    void BuildMeshForTile(Terrain terrain, float minX, float maxX, float minZ, float maxZ, int resolution)
    {
        if (terrain == null || terrain.terrainData == null) return;

        var td = terrain.terrainData;
        resolution = Mathf.Max(1, resolution);
        int vertsPerSide = resolution + 1;
        int vertCount = vertsPerSide * vertsPerSide;
        int triCount = resolution * resolution * 2;

        // set index format according to vertex count
        _mesh.indexFormat = (vertCount > 65535) ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;

        Vector3[] verts = new Vector3[vertCount];
        Vector2[] uvs = new Vector2[vertCount];
        int[] tris = new int[triCount * 3];

        float centerX = (minX + maxX) * 0.5f;
        float centerZ = (minZ + maxZ) * 0.5f;

        int vi = 0;
        for (int z = 0; z <= resolution; z++)
        {
            float tZ = (float)z / resolution;
            float worldZ = Mathf.Lerp(minZ, maxZ, tZ);
            // normalized coords for TerrainData sampling
            float normZ = (worldZ - terrain.transform.position.z) / td.size.z;
            normZ = Mathf.Clamp01(normZ);

            for (int x = 0; x <= resolution; x++)
            {
                float tX = (float)x / resolution;
                float worldX = Mathf.Lerp(minX, maxX, tX);
                float normX = (worldX - terrain.transform.position.x) / td.size.x;
                normX = Mathf.Clamp01(normX);

                // sample height from TerrainData (height relative to terrain base)
                float sampledLocal = td.GetInterpolatedHeight(normX, normZ);

                float localY = sampledLocal + bottomOffsetWorld; // per-vertex offset above terrain surface
                float localX = worldX - centerX;
                float localZ = worldZ - centerZ;

                verts[vi] = new Vector3(localX, localY, localZ);
                uvs[vi] = new Vector2(tX, tZ);
                vi++;
            }
        }

        int ti = 0;
        for (int z = 0; z < resolution; z++)
        {
            for (int x = 0; x < resolution; x++)
            {
                int a = z * (resolution + 1) + x;
                int b = a + 1;
                int c = a + (resolution + 1);
                int d = c + 1;

                tris[ti++] = a;
                tris[ti++] = b;
                tris[ti++] = d;

                tris[ti++] = a;
                tris[ti++] = d;
                tris[ti++] = c;
            }
        }

        _mesh.Clear();
        _mesh.vertices = verts;
        _mesh.triangles = tris;
        _mesh.uv = uvs;
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();

        _mf.sharedMesh = _mesh;

        // assign collider only when requested; avoid thrashing MeshCollider if disabled
        try
        {
            if (useMeshCollider)
            {
                _mc.sharedMesh = null;
                _mc.sharedMesh = _mesh;
                _mc.convex = false;
                _mc.enabled = true;
            }
            else
            {
                _mc.sharedMesh = null;
                _mc.enabled = false;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Simplehighlight: MeshCollider assignment failed: {e.Message}");
        }
    }

    void SetVisible(bool visible)
    {
        if (_mr != null) _mr.enabled = visible;
        if (_mc != null) _mc.enabled = visible && useMeshCollider;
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

    // Replace ToggleHole(...) in Simplehighlight with this — notifies spawner via HoleToggled event.
    void ToggleHole(Terrain terrain, int cx, int cz, bool shiftToErase = false)
    {
        if (terrain == null || terrain.terrainData == null) return;
        var td = terrain.terrainData;
        int holes = td.holesResolution;
        if (holes <= 0) return;

        int x = Mathf.Clamp(cx, 0, holes - 1);
        int z = Mathf.Clamp(cz, 0, holes - 1);

        bool[,] current;
        try { current = td.GetHoles(x, z, 1, 1); }
        catch { current = new bool[1, 1] { { false } }; }

        bool isHole = current[0, 0];
        bool erase = shiftToErase || isHole;
        bool[,] outHoles = new bool[1, 1];
        outHoles[0, 0] = !erase;

        try
        {
            td.SetHoles(x, z, outHoles);
            if (debugLogs) Debug.Log($"Simplehighlight: SetHoles({x},{z}) -> {outHoles[0, 0]}");

            // Notify spawner / other subscribers (if present)
            try { MeshUnderAllTerrains.HoleToggled?.Invoke(terrain, x, z, outHoles[0, 0]); } catch { }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"SetHoles failed: {e.Message}");
        }
    }
}