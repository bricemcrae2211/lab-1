using UnityEngine;
using System.Collections.Generic;

public partial class SimpleTerrainDig : MonoBehaviour
{
    public Camera playerCamera;

    [Range(1, 16)]
    public int brushCells = 1; // 1 = one small hole square; increase for larger square brushes

    [Header("Preview (vertical highlight only)")]
    public Material highlightMaterial;      // Optional: material for vertical highlight
    public Color highlightTint = new Color(1f, 1f, 0.2f, 0.35f);
    public float highlightHeight = 1f;      // How high the highlight “beam” rises up

    [Header("Solid Fill")]
    public Material fillMaterial;     // Material for the solid mesh (fallbacks to black)
    public float fillDepth = 1f;      // Depth (thickness) of the solid block that fills the hole
    public bool addMeshCollider = true;

    [Header("Placement")]
    public bool snapTopToLowerInteger = true; // If true: top = floor(hitY)
    public float topExtraOffset = 1f;         // Additional upward shift applied after snapping

    [Header("Edge Conformance")]
    [Range(1, 64)]
    public int edgeSegmentsPerSide = 8;       // More segments = better conformance to terrain along edges

    [Header("Range Limit")]
    public Transform player;                  // Origin for range checks (fallbacks to camera if null)
    public float maxDigDistance = 5f;        // Max distance allowed from player to dig

    [Header("Surface gating")]
    public float carveWhenClearanceBelow = 1f; // Only carve a side if terrain is within this vertical distance

    private Terrain currentTerrain;
    private TerrainData terrainData;

    // Preview object (vertical highlight only)
    private GameObject highlightGO;
    private MeshFilter highlightMF;
    private MeshRenderer highlightRenderer;

    // Registry of spawned fill-chunks to handle adjacency
    private static readonly List<HoleFillInfo> s_chunks = new List<HoleFillInfo>();

    // Periodic reconciliation (fix missed walls post-placement)
    private float _adjacencyRecheckTimer;
    private const float AdjacencyRecheckInterval = 0.5f;

    // Small epsilon for float comparisons
    private const float EPS = 1e-3f;
    private const float HalfWallMinGap = 1f; // require at least 1.0f Y gap to build a half wall

    void OnEnable()
    {
        // Rebuild registry from scene so adjacency has a correct, non-stale set.
        s_chunks.RemoveAll(c => c == null);
        var existing = FindObjectsOfType<HoleFillInfo>();
        for (int i = 0; i < existing.Length; i++)
        {
            var h = existing[i];
            if (h != null && !s_chunks.Contains(h))
                s_chunks.Add(h);
        }
    }

    void Start()
    {
        if (!playerCamera) playerCamera = Camera.main;
        if (!player)
        {
            var tagged = GameObject.FindGameObjectWithTag("Player");
            player = tagged ? tagged.transform : (playerCamera ? playerCamera.transform : null);
        }

        // Initial clean-up pass in case some meshes already exist
        ReconcileAllAdjacency();
    }

    void Update()
    {
        if (!playerCamera) return;

        // Periodically fix any missed walls
        _adjacencyRecheckTimer += Time.deltaTime;
        if (_adjacencyRecheckTimer >= AdjacencyRecheckInterval)
        {
            _adjacencyRecheckTimer = 0f;
            ReconcileAllAdjacency();
        }

        // Allow hitting mesh backfaces so the bottom cap can be raycast from above
        bool prevBackfaces = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;

        // Aim with center when cursor is locked, otherwise with the mouse cursor (matches your crosshair)
        Ray ray = GetAimRay();
        if (Physics.Raycast(ray, out RaycastHit hit))
        {
            // Enforce range from player (or camera if player missing)
            Transform origin = player ? player : playerCamera.transform;
            if (origin != null && Vector3.Distance(origin.position, hit.point) > maxDigDistance)
            {
                HidePreview();
                Physics.queriesHitBackfaces = prevBackfaces;
                return;
            }

            Terrain hitTerrain = hit.collider.GetComponent<Terrain>();
            if (hitTerrain)
            {
                if (currentTerrain != hitTerrain)
                {
                    currentTerrain = hitTerrain;
                    terrainData = currentTerrain.terrainData;
                }

                // Compute brush rect and preview top Y
                ComputeBrushFromPoint(hit.point, out int xStart, out int zStart, out int width, out int height);
                float topY = ComputeTopYFromHit(hit.point.y);

                // Show/update vertical highlight preview
                UpdateHighlightPreview(xStart, zStart, width, height, topY);

                // Dig while holding mouse
                if (Input.GetMouseButton(0))
                    PaintHoleAt(hit);

                Physics.queriesHitBackfaces = prevBackfaces;
                return;
            }
            else
            {
                // Hovering a spawned chunk or one of its children (half-walls)
                var chunk = hit.collider.GetComponentInParent<HoleFillInfo>();
                if (chunk != null)
                {
                    var side = DetectHitSide(chunk, hit);
                    if (side.HasValue)
                    {
                        ShowSideClickPreview(chunk, side.Value);
                        if (Input.GetMouseButtonDown(0))
                            SpawnAdjacentFromSideClick(chunk, side.Value);
                    }
                    else
                    {
                        // Likely bottom cap (or ambiguous): keep existing behavior
                        ShowBottomClickPreview(chunk);
                        if (Input.GetMouseButtonDown(0))
                            SpawnBelowFromBottomClick(chunk);
                    }

                    Physics.queriesHitBackfaces = prevBackfaces;
                    return;
                }
            }
        }

        // No valid hit -> hide preview
        HidePreview();
        Physics.queriesHitBackfaces = prevBackfaces;
    }
}