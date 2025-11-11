using System;
using UnityEngine;

[DisallowMultipleComponent]
public class TreeGrower : MonoBehaviour
{
    [Header("Growth Settings")]
    [Tooltip("Additive Y scale added per second (local scale units).")]
    public float growPerSecond = 0.00001f;

    [Tooltip("Fraction of height growth used to compute width growth rate (local-scale units/sec).")]
    [Range(0f, 1f)]
    public float widthFactor = 0.1f;

    [Tooltip("Use unscaled time (real seconds) so growth ignores Time.timeScale).")]
    public bool useUnscaledTime = true;

    [Header("Height range (meters)")]
    public float minHeightMeters = 5f;
    public float maxHeightMeters = 40f;

    [Header("Behavior")]
    public bool usePlacementAsStart = true;

    // NOTE: Master growth state is now centralized in MasterGrower.Enabled.
    // Instance uses that value to decide whether to run growth logic.

    private Vector3 _targetLocalScale = Vector3.zero;
    private bool _hasTargetLocalScale = false;
    private float _chosenTargetMeters;
    private Vector3 _startScale;

    void Awake()
    {
        _startScale = transform.localScale;
        if (!usePlacementAsStart)
        {
            _startScale = new Vector3(
                Mathf.Max(_startScale.x, 1e-6f),
                Mathf.Max(_startScale.y, 1e-6f),
                Mathf.Max(_startScale.z, 1e-6f)
            );
            transform.localScale = _startScale;
        }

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
        // Check centralized master flag
        if (!MasterGrower.Enabled) return;

        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 s = transform.localScale;

        if (_hasTargetLocalScale)
        {
            float addXZPerSec = Mathf.Max(0f, growPerSecond * widthFactor);
            float addXZ = addXZPerSec * dt;

            float dx = _targetLocalScale.x - s.x;
            if (dx > 1e-6f) s.x += Mathf.Min(addXZ, dx);

            float dz = _targetLocalScale.z - s.z;
            if (dz > 1e-6f) s.z += Mathf.Min(addXZ, dz);

            float dy = _targetLocalScale.y - s.y;
            if (dy > 1e-6f)
            {
                float addY = growPerSecond * dt;
                s.y += Mathf.Min(addY, dy);
            }

            transform.localScale = s;

            if (Mathf.Abs(_targetLocalScale.x - s.x) <= 1e-5f &&
                Mathf.Abs(_targetLocalScale.y - s.y) <= 1e-5f &&
                Mathf.Abs(_targetLocalScale.z - s.z) <= 1e-5f)
            {
                _hasTargetLocalScale = false;
            }

            return;
        }

        float currentWorldHeight = GetWorldHeight();
        if (_chosenTargetMeters > 0f)
        {
            if (currentWorldHeight < _chosenTargetMeters - 1e-6f)
            {
                float addY = growPerSecond * dt;
                s.y += addY;
                transform.localScale = s;
            }
        }
    }

    public void SetPlannerTargetLocalScale(Vector3 prefabLocalScale, float finalHeightScale, float finalWidthScale)
    {
        if (prefabLocalScale == Vector3.zero) prefabLocalScale = Vector3.one;
        Vector3 plannerTarget = new Vector3(
            prefabLocalScale.x * finalWidthScale,
            prefabLocalScale.y * finalHeightScale,
            prefabLocalScale.z * finalWidthScale
        );

        Vector3 cur = transform.localScale;
        if (cur.x >= plannerTarget.x - 1e-6f &&
            cur.y >= plannerTarget.y - 1e-6f &&
            cur.z >= plannerTarget.z - 1e-6f)
        {
            _hasTargetLocalScale = false;
            return;
        }

        _targetLocalScale = plannerTarget;
        _hasTargetLocalScale = true;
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

    // Backwards-compatible helper — calls central master controller
    public static void SetMasterGrowthEnabled(bool enabled)
    {
        MasterGrower.SetEnabled(enabled);
    }
}
