using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class GlobalTerrainHolePainter : MonoBehaviour
{
    [Header("Dependencies")]
    public CrosshairProvider crosshairProvider;

    void Awake()
    {
        // Ensure every terrain has holes map
        foreach (var terrain in Terrain.activeTerrains)
            EnsureTerrainHasHoles(terrain);

        if (!crosshairProvider)
            crosshairProvider = FindObjectOfType<CrosshairProvider>();
    }

    void Update()
    {
        if (!crosshairProvider) return;
        if (!Input.GetMouseButton(0)) return; // Left-click only

        var crosshairRect = crosshairProvider.crosshairRect;
        if (crosshairRect == null) return;

        // Get camera from crosshair provider
        Camera cam = crosshairProvider.ResolveCanvasCamera();
        if (cam == null) return;

        // Get the exact screen center of the crosshair
        Vector2 screenPos = RectTransformUtility.WorldToScreenPoint(cam, crosshairRect.position);

        // Raycast from crosshair position into world
        Ray ray = cam.ScreenPointToRay(screenPos);
        if (Physics.Raycast(ray, out RaycastHit hit, 5000f))
        {
            Terrain terrain = hit.collider.GetComponent<Terrain>();
            if (terrain != null)
                PaintHoleAtCrosshair(terrain, hit.point);
        }
    }

    void EnsureTerrainHasHoles(Terrain terrain)
    {
        if (!terrain) return;
        TerrainData data = terrain.terrainData;
        if (!data) return;

        int res = data.holesResolution;
        if (res <= 0) return;

        try
        {
            bool[,] current = data.GetHoles(0, 0, res, res);
            if (current == null || current.Length == 0)
            {
                bool[,] full = new bool[res, res];
                for (int x = 0; x < res; x++)
                    for (int y = 0; y < res; y++)
                        full[x, y] = true;
                data.SetHoles(0, 0, full);
            }
        }
        catch
        {
            bool[,] full = new bool[res, res];
            for (int x = 0; x < res; x++)
                for (int y = 0; y < res; y++)
                    full[x, y] = true;
            data.SetHoles(0, 0, full);
        }
    }

    void PaintHoleAtCrosshair(Terrain terrain, Vector3 worldPos)
    {
        TerrainData data = terrain.terrainData;
        if (!data) return;
        EnsureTerrainHasHoles(terrain);

        // Convert hit to terrain local space
        Vector3 localPos = worldPos - terrain.transform.position;

        int res = data.holesResolution;
        Vector3 size = data.size;

        // Convert position to normalized terrain space [0,1]
        float nx = Mathf.Clamp01(localPos.x / size.x);
        float nz = Mathf.Clamp01(localPos.z / size.z);

        // Compute precise cell index — using floor instead of round aligns with the grid
        int hx = Mathf.FloorToInt(nx * res);
        int hz = Mathf.FloorToInt(nz * res);

        // Clamp to valid range
        hx = Mathf.Clamp(hx, 0, res - 1);
        hz = Mathf.Clamp(hz, 0, res - 1);

        // Fetch and update one cell
        bool[,] hole = data.GetHoles(hx, hz, 1, 1);

        // Paint a hole only if not already open
        if (hole[0, 0])
        {
            hole[0, 0] = false; // false = hole (terrain invisible)
            data.SetHoles(hx, hz, hole);
        }
    }
}
