//using UnityEngine;
//using System.Collections.Generic;

//public partial class SimpleTerrainDig : MonoBehaviour
//{
//    public Camera playerCamera;

//    [Range(1, 16)]
//    public int brushCells = 1;

//    [Header("Preview (vertical highlight only)")]
//    public Material highlightMaterial;
//    public Color highlightTint = new Color(1f, 1f, 0.2f, 0.35f);
//    public float highlightHeight = 1f;

//    [Header("Solid Fill")]
//    public Material fillMaterial;
//    public float fillDepth = 1f;
//    public bool addMeshCollider = true;

//    [Header("Placement")]
//    public bool snapTopToLowerInteger = true;
//    public float topExtraOffset = 1f;

//    [Header("Edge Conformance")]
//    [Range(1, 64)]
//    public int edgeSegmentsPerSide = 8;

//    [Header("Range Limit")]
//    public Transform player;
//    public float maxDigDistance = 5f;

//    [Header("Surface gating")]
//    public float carveWhenClearanceBelow = 1f;

//    private Terrain currentTerrain;
//    private TerrainData terrainData;

//    private GameObject highlightGO;
//    private MeshFilter highlightMF;
//    private MeshRenderer highlightRenderer;

//    private static readonly List<HoleFillInfo> s_chunks = new List<HoleFillInfo>();

//    private float _adjacencyRecheckTimer;
//    private const float AdjacencyRecheckInterval = 0.5f;

//    private const float EPS = 1e-3f;
//    private const float HalfWallMinGap = 1f;

//    void OnEnable()
//    {
//        s_chunks.RemoveAll(c => c == null);
//        var existing = FindObjectsOfType<HoleFillInfo>();
//        for (int i = 0; i < existing.Length; i++)
//        {
//            var h = existing[i];
//            if (h != null && !s_chunks.Contains(h))
//                s_chunks.Add(h);
//        }
//    }

//    void Start()
//    {
//        if (!playerCamera) playerCamera = Camera.main;
//        if (!player)
//        {
//            var tagged = GameObject.FindGameObjectWithTag("Player");
//            player = tagged ? tagged.transform : (playerCamera ? playerCamera.transform : null);
//        }

//        // New defensive pass at startup
//        ReconcileDefensive();
//    }

//    void Update()
//    {
//        if (!playerCamera) return;

//        _adjacencyRecheckTimer += Time.deltaTime;
//        if (_adjacencyRecheckTimer >= AdjacencyRecheckInterval)
//        {
//            _adjacencyRecheckTimer = 0f;
//            ReconcileDefensive();
//        }

//        bool prevBackfaces = Physics.queriesHitBackfaces;
//        Physics.queriesHitBackfaces = true;

//        Ray ray = GetAimRay();
//        var hits = Physics.RaycastAll(ray, Mathf.Infinity, ~0, QueryTriggerInteraction.Ignore);
//        if (hits != null && hits.Length > 0)
//        {
//            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

//            Transform origin = player ? player : playerCamera.transform;

//            // 1) Proxies first (skirt pieces)
//            for (int i = 0; i < hits.Length; i++)
//            {
//                var proxy = hits[i].collider.GetComponent<SideClickProxy>();
//                if (proxy == null || proxy.owner == null) continue;

//                if (origin != null && Vector3.Distance(origin.position, hits[i].point) > maxDigDistance)
//                {
//                    HidePreview();
//                    Physics.queriesHitBackfaces = prevBackfaces;
//                    return;
//                }

//                OnProxyHover(proxy.owner, IntToSide(proxy.side));
//                if (Input.GetMouseButtonDown(0))
//                    OnProxyClicked(proxy.owner, IntToSide(proxy.side));

//                Physics.queriesHitBackfaces = prevBackfaces;
//                return;
//            }

//            // 2) Chunk walls/bottom
//            for (int i = 0; i < hits.Length; i++)
//            {
//                var chunk = hits[i].collider.GetComponentInParent<HoleFillInfo>();
//                if (chunk == null) continue;

//                if (origin != null && Vector3.Distance(origin.position, hits[i].point) > maxDigDistance)
//                {
//                    HidePreview();
//                    Physics.queriesHitBackfaces = prevBackfaces;
//                    return;
//                }

//                var side = DetectHitSide(chunk, hits[i]);
//                if (side.HasValue)
//                {
//                    ShowSideClickPreviewForce(chunk, side.Value);

//                    if (Input.GetMouseButtonDown(0))
//                    {
//                        float minClearance = SampleMinClearanceAlongSide(chunk, side.Value);
//                        bool deep = (minClearance >= deepDeleteWhenDeeperThan);
//                        if (deep)
//                            DeleteWallOnSide(chunk, side.Value);
//                        else
//                            SpawnAdjacentFromSideClick(chunk, side.Value);
//                    }
//                }
//                else
//                {
//                    ShowBottomClickPreview(chunk);
//                    if (Input.GetMouseButtonDown(0))
//                        SpawnBelowFromBottomClick(chunk);
//                }

//                Physics.queriesHitBackfaces = prevBackfaces;
//                return;
//            }

//            // 3) Terrain (paint/highlight)
//            for (int i = 0; i < hits.Length; i++)
//            {
//                var hitTerrain = hits[i].collider.GetComponent<Terrain>();
//                if (!hitTerrain) continue;

//                // Prevent highlight spam when aiming from under terrain
//                float surfaceY = hitTerrain.SampleHeight(hits[i].point) + hitTerrain.transform.position.y;
//                bool underByTwo = (surfaceY - hits[i].point.y) >= 2f;
//                bool hittingUnderside = hits[i].normal.y <= 0f;
//                if (underByTwo || hittingUnderside) continue;

//                if (origin != null && Vector3.Distance(origin.position, hits[i].point) > maxDigDistance)
//                {
//                    HidePreview();
//                    Physics.queriesHitBackfaces = prevBackfaces;
//                    return;
//                }

//                if (currentTerrain != hitTerrain)
//                {
//                    currentTerrain = hitTerrain;
//                    terrainData = currentTerrain.terrainData;
//                }

//                ComputeBrushFromPoint(hits[i].point, out int xStart, out int zStart, out int width, out int height);
//                float topY = ComputeTopYFromHit(hits[i].point.y);
//                UpdateHighlightPreview(xStart, zStart, width, height, topY);

//                if (Input.GetMouseButton(0))
//                    PaintHoleAt(hits[i]);

//                Physics.queriesHitBackfaces = prevBackfaces;
//                return;
//            }
//        }

//        HidePreview();
//        Physics.queriesHitBackfaces = prevBackfaces;
//    }
//}