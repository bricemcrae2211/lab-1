//using System;
//using UnityEngine;
//using UnityEngine.InputSystem;

//public class makeapiletopreseskapeandexit : MonoBehaviour
//{
//    [Header("Pyramid (one-tile mesh)")]
//    public float tileSize = 1f;               // base footprint size (meters)
//    public float pyramidHeight = 5f;          // height in meters (default 5)

//    [Header("Spawn")]
//    public bool spawnOnStart = true;
//    public int maxSpawnAttempts = 20;         // attempts to find valid ground
//    public float spawnCheckInterval = 1f;     // seconds between existence checks

//    [Header("Interaction")]
//    public Transform playerTransform;         // assign player transform (auto-find if null)
//    public Camera targetCamera;               // assign camera (auto-find if null)
//    public float triggerDistance = 5f;        // only show prompt when player is within this distance
//    public string promptText = "Press Escape to exit";

//    [Header("Runtime names")]
//    public string pyramidObjectName = "OneTilePyramid";

//    // internal
//    GameObject pyramid;
//    Vector3 pyramidBaseWorldPos;
//    bool showPrompt;
//    float _nextSpawnCheck;

//    void Start()
//    {
//        if (targetCamera == null) targetCamera = Camera.main;
//        if (playerTransform == null)
//        {
//            var cc = FindObjectOfType<CharacterController>();
//            if (cc != null) playerTransform = cc.transform;
//            else if (Camera.main != null) playerTransform = Camera.main.transform;
//        }

//        if (spawnOnStart) EnsurePyramidExists();
//    }

//    void Update()
//    {
//        // Periodically ensure a pyramid exists (doesn't spawn every frame)
//        if (Time.time >= _nextSpawnCheck)
//        {
//            _nextSpawnCheck = Time.time + Mathf.Max(0.01f, spawnCheckInterval);
//            EnsurePyramidExists();
//        }

//        if (pyramid == null) return;
//        if (playerTransform == null) return;

//        float dist = Vector3.Distance(playerTransform.position, pyramidBaseWorldPos);
//        if (dist <= triggerDistance)
//        {
//            if (targetCamera != null)
//            {
//                Ray ray = targetCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
//                if (Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity))
//                {
//                    if (hit.collider != null && (hit.collider.gameObject == pyramid || hit.collider.transform.IsChildOf(pyramid.transform)))
//                    {
//                        showPrompt = true;

//                        bool pressed = false;
//                        if (Keyboard.current != null)
//                        {
//                            var key = Keyboard.current.escapeKey;
//                            if (key != null) pressed = key.wasPressedThisFrame;
//                        }
//                        if (!pressed)
//                            pressed = Input.GetKeyDown(KeyCode.Escape);

//                        if (pressed)
//                        {
//#if UNITY_EDITOR
//                            UnityEditor.EditorApplication.isPlaying = false;
//#else
//                            Application.Quit();
//#endif
//                        }

//                        return;
//                    }
//                }
//            }
//        }

//        showPrompt = false;
//    }

//    void EnsurePyramidExists()
//    {
//        // If a pyramid GameObject already exists in the scene by name, use it and return.
//        var existing = GameObject.Find(pyramidObjectName);
//        if (existing != null)
//        {
//            pyramid = existing;
//            // Record base position if not set
//            if (pyramid != null)
//            {
//                // base world pos is pyramid.position (we place base at y = terrain height)
//                pyramidBaseWorldPos = new Vector3(pyramid.transform.position.x, pyramid.transform.position.y, pyramid.transform.position.z);
//            }
//            return;
//        }

//        // Otherwise spawn a new pyramid
//        SpawnOneTilePyramid();
//    }

//    void SpawnOneTilePyramid()
//    {
//        // Double-check we don't already have one
//        if (GameObject.Find(pyramidObjectName) != null) return;

//        int attempts = 0;
//        while (attempts < maxSpawnAttempts)
//        {
//            attempts++;

//            Vector3 spawnPos;
//            var terrains = Terrain.activeTerrains;
//            if (terrains != null && terrains.Length > 0)
//            {
//                Terrain t = terrains[UnityEngine.Random.Range(0, terrains.Length)];
//                Vector3 tp = t.transform.position;
//                Vector3 ts = t.terrainData.size;
//                float x = UnityEngine.Random.Range(tp.x, tp.x + ts.x);
//                float z = UnityEngine.Random.Range(tp.z, tp.z + ts.z);
//                float groundY = t.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
//                spawnPos = new Vector3(x, groundY, z);
//            }
//            else
//            {
//                // No Terrain asset: pick random near player and raycast down to find a collider ground.
//                Vector3 center = (playerTransform != null) ? playerTransform.position : Vector3.zero;
//                float radius = 50f;
//                Vector2 rnd = UnityEngine.Random.insideUnitCircle * radius;
//                Vector3 candidate = center + new Vector3(rnd.x, 50f, rnd.y);
//                if (Physics.Raycast(candidate, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
//                {
//                    spawnPos = hit.point;
//                }
//                else
//                {
//                    // try another candidate
//                    continue;
//                }
//            }

//            // create generated pyramid mesh (no prefab)
//            if (pyramid != null)
//            {
//                DestroyImmediate(pyramid);
//                pyramid = null;
//            }

//            pyramid = CreatePyramidMesh(tileSize, pyramidHeight);
//            // Place so the base (local y = 0) sits on the surface
//            pyramid.transform.position = spawnPos;
//            pyramid.name = pyramidObjectName;
//            pyramid.isStatic = true;

//            // Ensure collider exists and matches mesh
//            var mf = pyramid.GetComponent<MeshFilter>();
//            if (mf == null || mf.mesh == null)
//            {
//                DestroyImmediate(pyramid);
//                pyramid = null;
//                continue;
//            }

//            var mc = pyramid.GetComponent<MeshCollider>();
//            if (mc == null) mc = pyramid.AddComponent<MeshCollider>();
//            mc.sharedMesh = mf.mesh;
//            mc.convex = false; // keep as non-convex for static geometry

//            // Verify ground below base (short ray). start a little above base to avoid z-fighting
//            Vector3 checkOrigin = spawnPos + Vector3.up * 0.5f;
//            if (Physics.Raycast(checkOrigin, Vector3.down, out RaycastHit hitInfo, 2f, ~0, QueryTriggerInteraction.Ignore))
//            {
//                // accept spawn only if close to surface
//                if (Mathf.Abs(hitInfo.point.y - spawnPos.y) <= 0.5f)
//                {
//                    pyramidBaseWorldPos = spawnPos;
//                    return;
//                }
//            }

//            DestroyImmediate(pyramid);
//            pyramid = null;
//            // retry
//        }

//        Debug.LogWarning($"makeapiletopreseskapeandexit: failed to spawn pyramid after {maxSpawnAttempts} attempts.");
//    }

//    // Generates a simple square-based pyramid mesh (base centered at local origin, apex at +y)
//    GameObject CreatePyramidMesh(float baseSize, float height)
//    {
//        var go = new GameObject("Pyramid");
//        var mf = go.AddComponent<MeshFilter>();
//        var mr = go.AddComponent<MeshRenderer>();
//        Mesh m = new Mesh();
//        float half = baseSize * 0.5f;

//        // vertices: base 0..3, apex 4
//        Vector3 p0 = new Vector3(-half, 0f, -half);
//        Vector3 p1 = new Vector3(half, 0f, -half);
//        Vector3 p2 = new Vector3(half, 0f, half);
//        Vector3 p3 = new Vector3(-half, 0f, half);
//        Vector3 apex = new Vector3(0f, height, 0f);

//        Vector3[] vertices = new Vector3[]
//        {
//            p0, p1, p2, p3, apex
//        };

//        // triangles: base (two) + four sides
//        int[] tris = new int[]
//        {
//            // base (winding such that normal faces down)
//            0,2,1,
//            0,3,2,
//            // sides (each side triangle wound outward)
//            0,1,4,
//            1,2,4,
//            2,3,4,
//            3,0,4
//        };

//        m.vertices = vertices;
//        m.triangles = tris;
//        m.RecalculateNormals();
//        m.RecalculateBounds();
//        mf.mesh = m;

//        mr.sharedMaterial = new Material(Shader.Find("Standard")) { color = Color.yellow };

//        return go;
//    }

//    void OnGUI()
//    {
//        if (!showPrompt) return;

//        GUIStyle s = new GUIStyle(GUI.skin.label);
//        s.alignment = TextAnchor.MiddleCenter;
//        s.fontSize = 20;
//        s.normal.textColor = Color.white;

//        float w = 300f, h = 40f;
//        Rect r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f + 80f, w, h);
//        GUI.Label(r, promptText, s);
//    }
//}