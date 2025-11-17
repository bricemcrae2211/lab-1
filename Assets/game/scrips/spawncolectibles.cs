using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Assets.game.scrips; // TerrainSpawnWatcher

namespace Assets.game.scrips
{
    // Spawns N items per Terrain when the Terrain appears (and for existing terrains at Start).
    // Now spawns 5 different shapes (Sphere, Star, Pyramid, Diamond, Square) and uses one material per shape.
    [DisallowMultipleComponent]
    public class Spawn200PerTerrain : MonoBehaviour
    {
        [Header("Spawn")]
        [Tooltip("Items to spawn per terrain when it appears")]
        public int spawnPerTerrain = 200;

        [Tooltip("Delay between instantiations; set to 0 for immediate spawn")]
        public float spawnDelay = 0f;

        [Header("Placement")]
        [Tooltip("Vertical offset above sampled terrain height")]
        public float spawnYOffset = 2f; // changed to 2f as requested

        [Header("Visuals")]
        [Tooltip("Materials assigned per-shape. Assign exactly 5 materials (Sphere, Star, Pyramid, Diamond, Square)")]
        public Material[] shapeMaterials = new Material[5];

        [Tooltip("Uniform local scale applied to spawned items")]
        public float itemScale = 1f;

        [Header("Behavior")]
        [Tooltip("If true removes Collider after creation to reduce physics cost (ignored if DestroyOnPlayerCollision is enabled)")]
        public bool removeCollider = true;
        [Tooltip("Add simple bobbing component to spawned items")]
        public bool addBobbing = true;

        [Header("Player pickup")]
        [Tooltip("If true spawned items will be destroyed when the player collides with them")]
        public bool destroyOnPlayerCollision = true;
        [Tooltip("Tag to identify the player GameObject")]
        public string playerTag = "Player";
        [Tooltip("Approximate trigger radius used for collision for procedural shapes")]
        public float collisionRadius = 0.5f;

        // runtime
        MaterialPropertyBlock _mpb;
        int _shapeIndexCounter = 0;
        HashSet<int> _spawnedTerrainIds = new HashSet<int>();

        void OnEnable()
        {
            TerrainSpawnWatcher.TerrainSpawned += HandleTerrainSpawned;
        }

        void OnDisable()
        {
            TerrainSpawnWatcher.TerrainSpawned -= HandleTerrainSpawned;
        }

        void Start()
        {
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            // spawn for existing terrains now
            var terrains = new List<Terrain>(Terrain.activeTerrains);
            foreach (var t in FindObjectsOfType<Terrain>())
                if (!terrains.Contains(t)) terrains.Add(t);

            if (spawnDelay > 0f)
                StartCoroutine(SpawnForTerrainsCoroutine(terrains));
            else
            {
                foreach (var t in terrains) SpawnForTerrainImmediate(t);
            }
        }

        void HandleTerrainSpawned(Terrain t)
        {
            if (t == null) return;
            if (spawnDelay > 0f)
                StartCoroutine(SpawnForTerrainCoroutine(t));
            else
                SpawnForTerrainImmediate(t);
        }

        void SpawnForTerrainImmediate(Terrain t)
        {
            if (t == null || t.terrainData == null) return;
            int id = t.GetInstanceID();
            if (_spawnedTerrainIds.Contains(id)) return;
            _spawnedTerrainIds.Add(id);

            string groupName = "Collectibles_Group_" + t.gameObject.name;
            Transform existing = t.transform.Find(groupName);
            GameObject groupGO;
            if (existing == null)
            {
                groupGO = new GameObject(groupName);
                groupGO.transform.SetParent(t.transform, false);
            }
            else groupGO = existing.gameObject;

            var td = t.terrainData;
            var tp = t.transform.position;
            var sz = td.size;

            int spawned = 0;
            int attempts = 0;
            while (spawned < spawnPerTerrain && attempts < spawnPerTerrain * 10)
            {
                float rx = tp.x + Random.value * sz.x;
                float rz = tp.z + Random.value * sz.z;
                float hy = t.SampleHeight(new Vector3(rx, 0f, rz)) + tp.y;
                Vector3 pos = new Vector3(rx, hy + spawnYOffset, rz);
                CreateShapeAt(pos, groupGO.transform, _shapeIndexCounter++);
                spawned++;
                attempts++;
            }

            Debug.Log($"Spawned {spawned} items on terrain '{t.gameObject.name}'.");
        }

        IEnumerator SpawnForTerrainCoroutine(Terrain t)
        {
            if (t == null || t.terrainData == null) yield break;
            int id = t.GetInstanceID();
            if (_spawnedTerrainIds.Contains(id)) yield break;
            _spawnedTerrainIds.Add(id);

            string groupName = "Collectibles_Group_" + t.gameObject.name;
            // capture transform reference safely (terrain may be destroyed during coroutine)
            Transform terrainTransform = (t != null) ? t.transform : null;
            if (terrainTransform == null) yield break;

            Transform existing = terrainTransform.Find(groupName);
            GameObject groupGO;
            if (existing == null)
            {
                groupGO = new GameObject(groupName);
                groupGO.transform.SetParent(terrainTransform, false);
            }
            else groupGO = existing.gameObject;

            var td = t.terrainData;
            var tp = t.transform.position;
            var sz = td.size;

            int spawned = 0;
            int attempts = 0;
            while (spawned < spawnPerTerrain && attempts < spawnPerTerrain * 10)
            {
                // check if terrain still valid each iteration (other systems may destroy it)
                if (t == null) break;
                if (t.terrainData == null) break;
                tp = t.transform.position;
                td = t.terrainData;
                sz = td.size;

                float rx = tp.x + Random.value * sz.x;
                float rz = tp.z + Random.value * sz.z;
                float hy;
                try
                {
                    hy = t.SampleHeight(new Vector3(rx, 0f, rz)) + tp.y;
                }
                catch (MissingReferenceException)
                {
                    // terrain was destroyed mid-iteration
                    break;
                }
                Vector3 pos = new Vector3(rx, hy + spawnYOffset, rz);
                CreateShapeAt(pos, groupGO.transform, _shapeIndexCounter++);
                spawned++;
                attempts++;
                if (spawnDelay > 0f) yield return new WaitForSeconds(spawnDelay);
                else yield return null;
            }

            Debug.Log($"(Coroutine) Spawned {spawned} items on terrain '{t.gameObject.name}'.");
        }

        IEnumerator SpawnForTerrainsCoroutine(List<Terrain> terrains)
        {
            foreach (var t in terrains)
            {
                if (t == null) continue;
                if (t.terrainData == null) continue;
                if (_spawnedTerrainIds.Contains(t.GetInstanceID())) continue;
                // start and wait for the terrain coroutine to finish
                yield return StartCoroutine(SpawnForTerrainCoroutine(t));
            }
        }

        // shapeIndex cycles through 0..4 to pick shape & material
        void CreateShapeAt(Vector3 pos, Transform parent, int shapeIndex)
        {
            int s = (shapeIndex % 5 + 5) % 5; // ensure 0..4
            GameObject go = null;
            switch (s)
            {
                case 0: // Sphere
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    break;
                case 1: // Star (flat 2D star mesh)
                    go = new GameObject("star_vis", typeof(MeshFilter), typeof(MeshRenderer));
                    var mfStar = go.GetComponent<MeshFilter>();
                    mfStar.sharedMesh = CreateStarMesh(0.5f * itemScale);
                    break;
                case 2: // Pyramid
                    go = new GameObject("pyramid_vis", typeof(MeshFilter), typeof(MeshRenderer));
                    var mfPyr = go.GetComponent<MeshFilter>();
                    mfPyr.sharedMesh = CreatePyramidMesh();
                    break;
                case 3: // Diamond (octahedron)
                    go = new GameObject("diamond_vis", typeof(MeshFilter), typeof(MeshRenderer));
                    var mfDiam = go.GetComponent<MeshFilter>();
                    mfDiam.sharedMesh = CreateDiamondMesh();
                    break;
                case 4: // Square (quad)
                    go = new GameObject("square_vis", typeof(MeshFilter), typeof(MeshRenderer));
                    var mfQuad = go.GetComponent<MeshFilter>();
                    mfQuad.sharedMesh = CreateQuadMesh();
                    break;
            }

            if (go == null) return;

            go.name = $"collectible_vis_{s}";
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * itemScale;

            // apply material per shape (if assigned)
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null)
            {
                mr = go.AddComponent<MeshRenderer>();
            }

            if (shapeMaterials != null && shapeMaterials.Length > s && shapeMaterials[s] != null)
            {
                mr.sharedMaterial = shapeMaterials[s];
            }
            else
            {
                mr.sharedMaterial = new Material(Shader.Find("Standard"));
            }

            // colliders: add trigger collider if destroyOnPlayerCollision, otherwise respect removeCollider setting
            if (destroyOnPlayerCollision)
            {
                Collider col = go.GetComponent<Collider>();
                if (col == null)
                {
                    var sc = go.AddComponent<SphereCollider>();
                    sc.isTrigger = true;
                    sc.radius = collisionRadius;
                }
                else
                {
                    col.isTrigger = true;
                    // if sphere collider present, try set radius
                    if (col is SphereCollider sCol) sCol.radius = collisionRadius;
                }

                // add a kinematic Rigidbody so triggers reliably fire
                var rb = go.GetComponent<Rigidbody>();
                if (rb == null) rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;

                // add collision component
                var cc = go.GetComponent<CollectibleCollision>();
                if (cc == null) cc = go.AddComponent<CollectibleCollision>();
                cc.playerTag = playerTag;
            }
            else
            {
                // if user requested removal of colliders and we do not need collision for pickup, remove any collider
                if (removeCollider)
                {
                    var col = go.GetComponent<Collider>();
                    if (col != null) Destroy(col);
                }
            }

            // add bobbing if requested
            if (addBobbing)
            {
                var floating = go.AddComponent<FloatingCollectible>();
                floating.amplitude = 0.25f;
                floating.speed = 1f;
                floating.phaseOffset = Random.Range(0f, Mathf.PI * 2f);
            }
        }

        // ---- Procedural meshes ----
        static Mesh CreatePyramidMesh()
        {
            var mesh = new Mesh();
            Vector3[] verts = new Vector3[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3( 0.5f, 0f, -0.5f),
                new Vector3( 0.5f, 0f,  0.5f),
                new Vector3(-0.5f, 0f,  0.5f),
                new Vector3( 0f,  1f,  0f) // apex
            };
            int[] tris = {
                0,1,4,
                1,2,4,
                2,3,4,
                3,0,4,
                3,1,0,
                3,2,1
            };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh CreateDiamondMesh()
        {
            var mesh = new Mesh();
            Vector3[] verts = new Vector3[]
            {
                new Vector3(0, 0.5f, 0), // top 0
                new Vector3(-0.5f, 0, 0), // 1
                new Vector3(0, 0, 0.5f), // 2
                new Vector3(0.5f, 0, 0), // 3
                new Vector3(0, 0, -0.5f), // 4
                new Vector3(0, -0.5f, 0) // bottom 5
            };
            int[] tris = {
                0,1,2,
                0,2,3,
                0,3,4,
                0,4,1,
                5,2,1,
                5,3,2,
                5,4,3,
                5,1,4
            };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh CreateStarMesh(float radius)
        {
            int points = 5;
            List<Vector3> verts = new List<Vector3> { Vector3.zero };
            float outer = radius;
            float inner = radius * 0.45f;
            for (int i = 0; i < points * 2; i++)
            {
                float ang = Mathf.PI * 2f * i / (points * 2);
                float r = (i % 2 == 0) ? outer : inner;
                verts.Add(new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r));
            }
            List<int> tris = new List<int>();
            for (int i = 1; i <= points * 2; i++)
            {
                int a = 0;
                int b = i;
                int c = i % (points * 2) + 1;
                tris.Add(a); tris.Add(b); tris.Add(c);
            }
            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh CreateQuadMesh()
        {
            var mesh = new Mesh();
            Vector3[] verts = new Vector3[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3(0.5f, 0f, -0.5f),
                new Vector3(0.5f, 0f, 0.5f),
                new Vector3(-0.5f, 0f, 0.5f)
            };
            int[] tris = { 0, 1, 2, 0, 2, 3 };
            Vector2[] uv = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.uv = uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // bobbing component
        class FloatingCollectible : MonoBehaviour
        {
            public float amplitude = 0.25f;
            public float speed = 1f;
            public float phaseOffset = 0f;
            Vector3 startPos;
            void Start() { startPos = transform.position; }
            void Update()
            {
                if (amplitude == 0f || speed == 0f) return;
                float y = amplitude * Mathf.Sin((Time.time * speed) + phaseOffset);
                transform.position = startPos + Vector3.up * y;
            }
        }

        // small component to destroy collectible when player collides
        class CollectibleCollision : MonoBehaviour
        {
            [HideInInspector] public string playerTag = "Player";

            void OnTriggerEnter(Collider other)
            {
                if (other == null) return;
                if (other.CompareTag(playerTag))
                {
                    Destroy(gameObject);
                }
            }

            void OnCollisionEnter(Collision col)
            {
                if (col.collider == null) return;
                if (col.collider.CompareTag(playerTag))
                {
                    Destroy(gameObject);
                }
            }
        }
    }
}