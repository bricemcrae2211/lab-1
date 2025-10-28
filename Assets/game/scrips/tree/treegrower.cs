using System;
using UnityEngine;

[DisallowMultipleComponent]
public class treegrower : MonoBehaviour
{
    [Header("Growth")]
    [Tooltip("Additive Y scale added per second (local scale units).")]
    public float growPerSecond = 0.00001f;

    [Tooltip("Fraction of height growth used to compute width growth rate (local-scale units/sec).")]
    [Range(0f, 1f)]
    public float widthFactor = 0.1f;

    [Tooltip("Use unscaled time (real seconds) so growth ignores Time.timeScale).")]
    public bool useUnscaledTime = true;

    [Header("Height range (meters)")]
    [Tooltip("Minimum final world height for this instance (meters)")]
    public float minHeightMeters = 5f;
    [Tooltip("Maximum final world height for this instance (meters)")]
    public float maxHeightMeters = 40f;

    [Header("Behavior")]
    [Tooltip("If true the tree starts from its current local scale and is never forced down.")]
    public bool usePlacementAsStart = true;

    [Header("Runtime")]
    [Tooltip("If false growth is paused")]
    public bool enabledGrowth = true;

    // planner-provided explicit target local-scales (preferred). When set, grow toward these.
    Vector3 _targetLocalScale = Vector3.zero;
    bool _hasTargetLocalScale = false;

    // Per-instance chosen final world height (meters) used if planner didn't set explicit local-scale targets
    float _chosenTargetMeters;

    Vector3 _startScale;

    void Awake()
    {
        _startScale = transform.localScale;
        if (!usePlacementAsStart)
        {
            // ensure not zero (avoid degenerate scale)
            _startScale = new Vector3(
                Mathf.Max(_startScale.x, 1e-6f),
                Mathf.Max(_startScale.y, 1e-6f),
                Mathf.Max(_startScale.z, 1e-6f)
            );
            transform.localScale = _startScale;
        }

        // sanitize height range and pick per-instance random target (fallback)
        if (minHeightMeters > maxHeightMeters)
        {
            float tmp = minHeightMeters;
            minHeightMeters = maxHeightMeters;
            maxHeightMeters = tmp;
        }
        _chosenTargetMeters = UnityEngine.Random.Range(minHeightMeters, maxHeightMeters);
    }

    void Update()
    {
        if (!enabledGrowth) return;

        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 s = transform.localScale;

        // If planner supplied explicit target local scale, use it (this avoids stretching small meshes to weird proportions).
        if (_hasTargetLocalScale)
        {
            // Width (X/Z): grow toward target by additive amounts derived from widthFactor*growPerSecond (local units/sec)
            float addXZPerSec = Mathf.Max(0f, growPerSecond * widthFactor);
            float addXZ = addXZPerSec * dt;

            // Apply to X
            float dx = _targetLocalScale.x - s.x;
            if (dx > 1e-6f)
                s.x += Mathf.Min(addXZ, dx);

            // Apply to Z
            float dz = _targetLocalScale.z - s.z;
            if (dz > 1e-6f)
                s.z += Mathf.Min(addXZ, dz);

            // Height (Y): grow toward target using growPerSecond (local units/sec)
            float dy = _targetLocalScale.y - s.y;
            if (dy > 1e-6f)
            {
                float addY = growPerSecond * dt;
                s.y += Mathf.Min(addY, dy);
            }

            transform.localScale = s;

            // Clear flag if reached (all axes within epsilon)
            if (Mathf.Abs(_targetLocalScale.x - s.x) <= 1e-5f &&
                Mathf.Abs(_targetLocalScale.y - s.y) <= 1e-5f &&
                Mathf.Abs(_targetLocalScale.z - s.z) <= 1e-5f)
            {
                _hasTargetLocalScale = false;
                // stop automatic height growth when target reached
                enabledGrowth = false;
            }

            return; // done this frame
        }

        // Fallback behavior when planner didn't provide explicit local-scale target:
        // Keep previous simple behavior: height grows toward chosen world height (non-shrinking),
        // width grows as fraction of growPerSecond up to per-height caps (unchanged).
        float currentWorldHeight = GetWorldHeight();

        if (_chosenTargetMeters > 0f)
        {
            if (currentWorldHeight < _chosenTargetMeters - 1e-6f)
            {
                float addY = growPerSecond * dt;
                s.y += addY;
                transform.localScale = s;
            }
            else
            {
                enabledGrowth = false;
            }
        }
    }

    // Called by treeplanter.ConvertInstancesToGameObjects immediately after instantiation.
    // prefabLocalScale = prefab.transform.localScale
    // finalHeightScale = finalHeightScale computed by planter (finalMeters / prototypeHeight)
    // finalWidthScale = finalWidthScale computed by planter
    // This configures the grower to grow local-scale from its current placed localScale up TO prefabLocalScale * finalScale (never shrinking).
    public void SetPlannerTargetLocalScale(Vector3 prefabLocalScale, float finalHeightScale, float finalWidthScale)
    {
        if (prefabLocalScale == Vector3.zero) prefabLocalScale = Vector3.one;
        Vector3 plannerTarget = new Vector3(prefabLocalScale.x * finalWidthScale, prefabLocalScale.y * finalHeightScale, prefabLocalScale.z * finalWidthScale);

        // If current localScale already >= planner target on all axes, do nothing (no shrinking)
        Vector3 cur = transform.localScale;
        if (cur.x >= plannerTarget.x - 1e-6f && cur.y >= plannerTarget.y - 1e-6f && cur.z >= plannerTarget.z - 1e-6f)
        {
            _hasTargetLocalScale = false;
            enabledGrowth = false;
            return;
        }

        _targetLocalScale = plannerTarget;
        _hasTargetLocalScale = true;
        enabledGrowth = true;
    }

    float GetWorldHeight()
    {
        var rends = GetComponentsInChildren<Renderer>(true);
        if (rends != null && rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            return b.size.y;
        }
        return transform.localScale.y;
    }

    float GetWorldWidth()
    {
        var rends = GetComponentsInChildren<Renderer>(true);
        if (rends != null && rends.Length > 0)
        {
            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
            return (b.size.x + b.size.z) * 0.5f;
        }
        return (transform.localScale.x + transform.localScale.z) * 0.5f;
    }
}