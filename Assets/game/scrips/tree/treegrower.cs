using UnityEngine;

[DisallowMultipleComponent]
public class treegrower : MonoBehaviour
{
    [Header("Timing")]
    [Tooltip("Base time to reach full size at Time Scale = 1 (seconds).")]
    public float baseDurationSeconds = 5f;

    [Tooltip("Duration multiplier. 1 = 5s, 60 = 5 minutes, etc.")]
    [Min(1f)] public float timeScale = 1f;

    [Header("Growth")]
    [Tooltip("Start growing automatically on enable.")]
    public bool autoStart = true;

    [Tooltip("Starting size as a fraction of full size (0..1).")]
    [Range(0f, 1f)] public float startSize = 0.2f;

    [Tooltip("Shape of the growth curve (0 = start, 1 = full).")]
    public AnimationCurve growthCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Terrain anchoring")]
    [Tooltip("Keep the tree base on the terrain while growing.")]
    public bool anchorToTerrain = true;

    [Tooltip("Extra offset above terrain height (meters).")]
    public float anchorYOffset = 0f;

    private Vector3 _targetScale;
    private Vector3 _startScale;
    private float _elapsed;
    private bool _growing;

    void Awake()
    {
        // Full-grown scale is whatever the object has in the scene/prefab.
        _targetScale = transform.localScale;
    }

    void OnEnable()
    {
        if (autoStart)
            BeginGrowth();
    }

    void Update()
    {
        if (!_growing)
        {
            if (anchorToTerrain) AnchorToTerrain();
            return;
        }

        float dt = Mathf.Max(0f, Time.deltaTime);
        _elapsed += dt;

        float effectiveDuration = Mathf.Max(0.01f, baseDurationSeconds * Mathf.Max(1f, timeScale));
        float t = effectiveDuration <= 0f ? 1f : Mathf.Clamp01(_elapsed / effectiveDuration);
        float k = Mathf.Clamp01(growthCurve.Evaluate(t));

        transform.localScale = Vector3.LerpUnclamped(_startScale, _targetScale, k);

        if (anchorToTerrain) AnchorToTerrain();

        if (t >= 1f)
        {
            _growing = false;
            transform.localScale = _targetScale; // ensure exact final scale
        }
    }

    [ContextMenu("Begin Growth")]
    public void BeginGrowth()
    {
        _elapsed = 0f;
        _growing = true;

        // Ensure a sensible target scale.
        if (_targetScale == Vector3.zero) _targetScale = Vector3.one;

        // Start smaller than full size and grow up.
        _startScale = _targetScale * Mathf.Clamp01(startSize);
        if (_startScale == Vector3.zero) _startScale = _targetScale * 0.001f;

        transform.localScale = _startScale;

        if (anchorToTerrain) AnchorToTerrain();
    }

    [ContextMenu("Reset To Full Size")]
    public void ResetToFullSize()
    {
        _growing = false;
        _elapsed = 0f;
        transform.localScale = _targetScale;
        if (anchorToTerrain) AnchorToTerrain();
    }

    [ContextMenu("Restart Growth")]
    public void RestartGrowth()
    {
        // Reuse current target scale; restart from startSize.
        BeginGrowth();
    }

    void OnValidate()
    {
        baseDurationSeconds = Mathf.Max(0f, baseDurationSeconds);
        timeScale = Mathf.Max(1f, timeScale);
    }

    private void AnchorToTerrain()
    {
        var terrain = Terrain.activeTerrain;
        if (terrain == null) return;

        Vector3 pos = transform.position;
        float baseY = terrain.SampleHeight(pos) + terrain.transform.position.y + anchorYOffset;
        pos.y = baseY;
        transform.position = pos;
    }
}