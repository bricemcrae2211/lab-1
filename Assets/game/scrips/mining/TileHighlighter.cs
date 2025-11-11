using UnityEngine;

[DisallowMultipleComponent]
public class TileHighlighter : MonoBehaviour
{
    public CrosshairProvider crosshairProvider;
    public Material wallMaterial;
    public float yOffset = 0.02f;
    public float wallHeight = 0.4f;
    public float wallThickness = 0.03f;

    GameObject root, wN, wS, wE, wW;

    void Update()
    {
        if (!crosshairProvider) { Set(false); return; }

        Camera cam = crosshairProvider.ResolveCanvasCamera();
        if (!cam) { Set(false); return; }

        // Ray from crosshair
        var rect = crosshairProvider.crosshairRect;
        Vector2 sp = RectTransformUtility.WorldToScreenPoint(
            rect.GetComponentInParent<Canvas>().worldCamera, rect.position);
        Ray ray = cam.ScreenPointToRay(sp);

        // Must hit terrain directly
        if (!Physics.Raycast(ray, out RaycastHit hit, 2000f)) { Set(false); return; }
        if (!(hit.collider is TerrainCollider tc)) { Set(false); return; }

        Terrain t = tc.GetComponent<Terrain>();
        TerrainData td = t.terrainData;
        if (!td) { Set(false); return; }

        int res = td.holesResolution;
        Vector3 tp = t.transform.position;

        float nx = (hit.point.x - tp.x) / td.size.x;
        float nz = (hit.point.z - tp.z) / td.size.z;

        int cx = Mathf.Clamp(Mathf.FloorToInt(nx * res), 0, res - 1);
        int cz = Mathf.Clamp(Mathf.FloorToInt(nz * res), 0, res - 1);

        // skip hole
        if (!td.GetHoles(cx, cz, 1, 1)[0, 0]) { Set(false); return; }

        float cellX = td.size.x / res;
        float cellZ = td.size.z / res;

        float x = tp.x + cx * cellX + cellX * 0.5f;
        float z = tp.z + cz * cellZ + cellZ * 0.5f;
        float y = t.SampleHeight(new Vector3(x, 0, z)) + tp.y + yOffset;

        Ensure();

        root.transform.position = new Vector3(x, y, z);
        root.transform.up = td.GetInterpolatedNormal(nx, nz);

        // Position walls at edges
        wN.transform.localPosition = new Vector3(0, wallHeight * 0.5f, +cellZ * 0.5f);
        wS.transform.localPosition = new Vector3(0, wallHeight * 0.5f, -cellZ * 0.5f);
        wE.transform.localPosition = new Vector3(+cellX * 0.5f, wallHeight * 0.5f, 0);
        wW.transform.localPosition = new Vector3(-cellX * 0.5f, wallHeight * 0.5f, 0);

        // Scale cubes to become full walls
        wN.transform.localScale = new Vector3(cellX, wallHeight, wallThickness);
        wS.transform.localScale = new Vector3(cellX, wallHeight, wallThickness);
        wE.transform.localScale = new Vector3(wallThickness, wallHeight, cellZ);
        wW.transform.localScale = new Vector3(wallThickness, wallHeight, cellZ);

        Set(true);
    }

    void Ensure()
    {
        if (root) return;

        root = new GameObject("TileHighlight_Walls");
        wN = MakeWall("North");
        wS = MakeWall("South");
        wE = MakeWall("East");
        wW = MakeWall("West");
    }

    GameObject MakeWall(string name)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(root.transform, false);
        DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = wallMaterial;
        return go;
    }

    void Set(bool v)
    {
        if (root && root.activeSelf != v)
            root.SetActive(v);
    }

    void OnDisable()
    {
        if (root) DestroyImmediate(root);
    }
}
