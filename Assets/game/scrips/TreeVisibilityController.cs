using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public class TreeVisibilityController : MonoBehaviour
{
    [Header("Camera / player")]
    [Tooltip("Camera used to test visibility. If null -> tries Player's camera (tag 'Player') then Camera.main.")]
    public Camera viewCamera;

    [Header("Distance thresholds (meters)")]
    [Tooltip("Distance under which trees render fully")]
    public float fullRenderDistance = 100f;
    [Tooltip("Distance at which we stop rendering shadows / reduce detail")]
    public float shadowReduceDistance = 200f;
    [Tooltip("Start of fade-out (meters)")]
    public float fadeStartDistance = 200f;
    [Tooltip("End of fade-out / full cull (meters)")]
    public float fadeEndDistance = 500f;
    [Tooltip("Distance beyond which the tree is fully culled (disabled)")]
    public float cullDistance = 500f;

    [Header("Terrain edge culling")]
    [Tooltip("If true and a tree is within edgeMargin of its terrain tile edge it will be culled.")]
    public bool cullNearTerrainEdges = true;
    [Tooltip("Margin (meters) from terrain tile edge to consider 'near edge'.")]
    public float edgeMargin = 5f;

    [Header("Behavior")]
    [Tooltip("If true tree is only considered for rendering when inside camera frustum (viewport); otherwise only distance rules apply.")]
    public bool requireInViewport = true;
    [Tooltip("If true, disabling renderers when culled will also disable colliders.")]
    public bool disableCollidersWhenCulled = false;

    // cached components
    Renderer[] _renderers;
    Collider[] _colliders;
    MaterialPropertyBlock[] _mpbs;
    Color[][] _originalColors; // per renderer, per material

    int _colorPropId;

    void Awake()
    {
        // Prefer explicit viewCamera, otherwise try to find the player's camera, then fallback to Camera.main
        viewCamera = viewCamera ?? FindPlayerCamera() ?? Camera.main;
        CacheComponents();
        _colorPropId = Shader.PropertyToID("_Color");
    }

    void CacheComponents()
    {
        _renderers = GetComponentsInChildren<Renderer>(true);
        _colliders = GetComponentsInChildren<Collider>(true);

        if (_renderers != null && _renderers.Length > 0)
        {
            _mpbs = new MaterialPropertyBlock[_renderers.Length];
            _originalColors = new Color[_renderers.Length][];
            for (int i = 0; i < _renderers.Length; i++)
            {
                _mpbs[i] = new MaterialPropertyBlock();
                var mr = _renderers[i];
                // capture original _Color when available (per-material)
                var mats = mr.sharedMaterials;
                _originalColors[i] = new Color[mats.Length];
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    Color c = Color.white;
                    if (mat != null && mat.HasProperty(_colorPropId))
                        c = mat.GetColor(_colorPropId);
                    _originalColors[i][m] = c;
                }
            }
        }
    }

    void Update()
    {
        if (_renderers == null) CacheComponents();
        // If viewCamera was not set / became destroyed, try to re-resolve (tries player's camera first).
        if (viewCamera == null) viewCamera = FindPlayerCamera() ?? Camera.main;

        // compute distance from camera (straight-line)
        float dist = viewCamera != null ? Vector3.Distance(viewCamera.transform.position, transform.position) : float.MaxValue;

        // viewport test (if requested)
        bool inViewport = true;
        if (requireInViewport && viewCamera != null)
        {
            Vector3 vp = viewCamera.WorldToViewportPoint(transform.position);
            inViewport = (vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f);
        }

        // terrain edge check
        bool nearEdge = false;
        if (cullNearTerrainEdges)
            nearEdge = IsNearTerrainEdge(edgeMargin);

        // decide state
        if (!inViewport || dist > cullDistance || nearEdge)
        {
            // fully cull
            SetRenderersEnabled(false);
            if (disableCollidersWhenCulled) SetCollidersEnabled(false);
            return;
        }

        // ensure colliders enabled when visible or fading (unless user requested otherwise)
        if (disableCollidersWhenCulled) SetCollidersEnabled(true);

        // fade region
        if (dist >= fadeStartDistance && dist <= fadeEndDistance)
        {
            float t = Mathf.InverseLerp(fadeEndDistance, fadeStartDistance, dist); // 1 at near, 0 at far
            ApplyFadeToRenderers(t);
            SetShadowsEnabled(false);
            return;
        }

        // shadow-reduced region (between shadowReduceDistance and fadeStartDistance)
        if (dist >= shadowReduceDistance && dist < fadeStartDistance)
        {
            SetRenderersEnabled(true);
            ApplyFadeToRenderers(1f);
            SetShadowsEnabled(false);
            return;
        }

        // full render (close)
        if (dist < shadowReduceDistance)
        {
            SetRenderersEnabled(true);
            ApplyFadeToRenderers(1f);
            SetShadowsEnabled(true);
            return;
        }

        // fallback: ensure disabled
        SetRenderersEnabled(false);
        if (disableCollidersWhenCulled) SetCollidersEnabled(false);
    }

    // Try find a Camera attached to the Player GameObject (tagged "Player") or its children.
    Camera FindPlayerCamera()
    {
        var playerGO = GameObject.FindWithTag("Player");
        if (playerGO == null) return null;
        var cam = playerGO.GetComponentInChildren<Camera>();
        if (cam != null) return cam;
        // also check if the player GO itself is a Camera (rare)
        return playerGO.GetComponent<Camera>();
    }

    bool IsNearTerrainEdge(float margin)
    {
        if (margin <= 0f) return false;
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            Vector3 pos = transform.position;
            Vector3 tp = t.transform.position;
            Vector3 sz = t.terrainData.size;
            if (pos.x >= tp.x && pos.x <= tp.x + sz.x && pos.z >= tp.z && pos.z <= tp.z + sz.z)
            {
                float dx = Mathf.Min(pos.x - tp.x, tp.x + sz.x - pos.x);
                float dz = Mathf.Min(pos.z - tp.z, tp.z + sz.z - pos.z);
                float minEdge = Mathf.Min(dx, dz);
                if (minEdge <= margin) return true;
                return false;
            }
        }
        return false;
    }

    void SetRenderersEnabled(bool enabled)
    {
        if (_renderers == null) return;
        for (int i = 0; i < _renderers.Length; i++)
        {
            var r = _renderers[i];
            if (r == null) continue;
            r.enabled = enabled;
            // When re-enabling restore original color
            if (enabled) RestoreOriginalColors(i);
        }
    }

    void SetCollidersEnabled(bool enabled)
    {
        if (_colliders == null) return;
        foreach (var c in _colliders) if (c != null) c.enabled = enabled;
    }

    void SetShadowsEnabled(bool enabled)
    {
        if (_renderers == null) return;
        foreach (var r in _renderers)
        {
            if (r == null) continue;
            r.shadowCastingMode = enabled ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = enabled;
        }
    }

    void ApplyFadeToRenderers(float alphaMultiplier)
    {
        if (_renderers == null || _mpbs == null) return;
        alphaMultiplier = Mathf.Clamp01(alphaMultiplier);

        for (int i = 0; i < _renderers.Length; i++)
        {
            var r = _renderers[i];
            if (r == null) continue;

            // try to fade using MaterialPropertyBlock if shader supports _Color
            var mats = r.sharedMaterials;
            bool supported = false;
            for (int m = 0; m < mats.Length; m++)
            {
                var mat = mats[m];
                if (mat != null && mat.HasProperty(_colorPropId)) { supported = true; break; }
            }

            if (!supported)
            {
                // fallback: enable/disable renderer instead of fading
                r.enabled = (alphaMultiplier > 0.01f);
                continue;
            }

            _mpbs[i].Clear();
            // build color per material by multiplying original alpha
            // Note: MaterialPropertyBlock.SetColor applies to whole renderer; for multiple materials a shader variant or different approach would be needed.
            // We'll use the first material color as representative and multiply its alpha.
            Color baseColor = _originalColors != null && _originalColors.Length > i && _originalColors[i].Length > 0 ? _originalColors[i][0] : Color.white;
            Color c = baseColor;
            c.a = Mathf.Clamp01(c.a * alphaMultiplier);
            _mpbs[i].SetColor(_colorPropId, c);
            r.SetPropertyBlock(_mpbs[i]);
            r.enabled = (c.a > 0.01f);
        }
    }

    void RestoreOriginalColors(int rendererIndex)
    {
        if (_renderers == null || _originalColors == null) return;
        var r = _renderers[rendererIndex];
        if (r == null) return;
        // clear property block to restore sharedMaterial colors
        _mpbs[rendererIndex].Clear();
        r.SetPropertyBlock(_mpbs[rendererIndex]);
    }
}