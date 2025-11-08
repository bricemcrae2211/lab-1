using UnityEngine;

[DisallowMultipleComponent]
public class EnemyFollow : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Player transform. If null the script will try to find GameObject tagged 'Player'.")]
    public Transform player;
    [Tooltip("Camera used to determine if player can see this enemy. If null Camera.main is used.")]
    public Camera playerCamera;

    [Header("Follow")]
    [Tooltip("Horizontal follow radius (meters). Enemy follows player when within this distance).")]
    public float followRadius = 10f;
    [Tooltip("Move speed (meters/sec) while following.")]
    public float moveSpeed = 3f;
    [Tooltip("Rotation speed when turning to face the player.")]
    public float rotationSpeed = 8f;
    [Tooltip("Vertical offset above sampled terrain height to place enemy.")]
    public float heightOffset = 1f;

    [Header("Visibility / Detection")]
    [Tooltip("Maximum distance (meters) from camera for the enemy to be rendered/considered on-camera.")]
    public float maxCameraRenderDistance = 100f;
    [Tooltip("If true will also disable colliders when off-camera (not recommended, may break detection).")]
    public bool disableCollidersWhenOffCamera = false;

    // cached components
    Renderer[] _renderers;
    Collider[] _colliders;

    void Start()
    {
        player = player ?? GameObject.FindGameObjectWithTag("Player")?.transform;
        playerCamera = playerCamera ?? Camera.main;
        CacheComponents();
    }

    void CacheComponents()
    {
        _renderers = GetComponentsInChildren<Renderer>(true);
        _colliders = GetComponentsInChildren<Collider>(true);
    }

    void Update()
    {
        if (player == null)
        {
            player = GameObject.FindGameObjectWithTag("Player")?.transform;
            if (player == null) return;
        }
        if (playerCamera == null) playerCamera = Camera.main;

        // Determine whether enemy should be rendered:
        // - Must be inside camera viewport AND within maxCameraRenderDistance.
        // - No occlusion test: render whenever in view and within distance even if something blocks it.
        bool isOnCamera = IsInCameraViewAndDistance();

        // Renderers: enable only when on-camera; otherwise disable.
        SetRenderersVisible(isOnCamera);

        // follow only when within followRadius AND NOT rendered (i.e. off-camera)
        float horizDist = Vector2.Distance(
            new Vector2(transform.position.x, transform.position.z),
            new Vector2(player.position.x, player.position.z)
        );

        if (horizDist <= followRadius && !isOnCamera)
        {
            FollowPlayer();
        }
    }

    bool IsInCameraViewAndDistance()
    {
        if (playerCamera == null) return false;

        // Viewport check: must be in the camera frustum (on-screen)
        Vector3 vp = playerCamera.WorldToViewportPoint(transform.position);
        bool inViewport = vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
        if (!inViewport) return false;

        // distance check (straight-line distance from camera)
        float distToCamera = Vector3.Distance(playerCamera.transform.position, transform.position);
        if (distToCamera > maxCameraRenderDistance) return false;

        // NOTE: occlusion is intentionally ignored per requirements — if in viewport and within distance, treat as on-camera.
        return true;
    }

    void FollowPlayer()
    {
        // horizontal move towards player while conforming to terrain height
        Vector3 current = transform.position;
        Vector2 curXZ = new Vector2(current.x, current.z);
        Vector2 tgtXZ = new Vector2(player.position.x, player.position.z);

        float step = moveSpeed * Time.deltaTime;
        Vector2 newXZ = Vector2.MoveTowards(curXZ, tgtXZ, step);

        float sampledY = SampleGroundHeight(new Vector3(newXZ.x, current.y + 100f, newXZ.y));
        Vector3 newPos = new Vector3(newXZ.x, sampledY + heightOffset, newXZ.y);
        transform.position = newPos;

        // rotate smoothly to face player (yaw only)
        Vector3 lookDir = player.position - transform.position;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
        }
    }

    float SampleGroundHeight(Vector3 probeWorld)
    {
        // prefer terrain sampling if inside a terrain bounds
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            Vector3 tPos = t.transform.position;
            Vector3 sz = t.terrainData.size;
            if (probeWorld.x >= tPos.x && probeWorld.x <= tPos.x + sz.x &&
                probeWorld.z >= tPos.z && probeWorld.z <= tPos.z + sz.z)
            {
                return t.SampleHeight(probeWorld) + tPos.y;
            }
        }

        // fallback raycast down
        Ray ray = new Ray(new Vector3(probeWorld.x, 10000f, probeWorld.z), Vector3.down);
        if (Physics.Raycast(ray, out RaycastHit hit, Mathf.Infinity, ~0, QueryTriggerInteraction.Ignore))
            return hit.point.y;

        // last fallback: keep current Y
        return transform.position.y;
    }

    void SetRenderersVisible(bool visible)
    {
        if (_renderers == null || _colliders == null) CacheComponents();

        // Renderers: only enabled when on-camera within max distance.
        foreach (var r in _renderers) if (r != null) r.enabled = visible;

        // Colliders optional: toggled only if user enabled the option.
        if (disableCollidersWhenOffCamera)
        {
            foreach (var c in _colliders) if (c != null) c.enabled = visible;
        }
    }
}