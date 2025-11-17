using System;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(EnemyHealth))]
public class EnemyHealthBar : MonoBehaviour
{
    [Header("UI")]
    [Tooltip("Optional: RectTransform of your crosshair. If empty and Auto Assign is enabled the script will try to find one by tag/name.")]
    public RectTransform crosshairRect;       // optional: use crosshair rect to aim
    public string crosshairTag = "Crosshair"; // optional tag lookup

    [Tooltip("Optional: camera used for screen-space conversions. If empty and Auto Assign is enabled the script will use Camera.main or the crosshair canvas camera.")]
    public Camera cursorCamera;               // optional, falls back to Camera.main

    [Header("Auto assignment")]
    [Tooltip("When enabled the script will try to automatically find the crosshair RectTransform and camera in the Editor / at runtime.")]
    public bool autoAssign = true;

    [Header("Display mode")]
    [Tooltip("If true the health UI is created as a small WorldSpace canvas attached to the enemy and always placed above the head. If false the UI is placed on a HUD (ScreenSpace) canvas.")]
    public bool useWorldSpace = true;
    [Tooltip("WorldSpace canvas local scale (small values).")]
    public float worldCanvasScale = 0.01f;
    [Tooltip("Show black background behind the bar (disable to remove outline).")]
    public bool showBackground = true;

    [Header("Bar layout")]
    [Tooltip("Overall width (pixels) of the health bar (green area width).")]
    public float barWidth = 160f;
    [Tooltip("Overall height (pixels) of the health bar before thinning.")]
    public float barHeight = 18f;
    [Tooltip("How thin the visible bar should be (0..1). 0.5 = half height.")]
    [Range(0.2f, 1f)]
    public float heightScale = 0.6f;
    [Tooltip("Thickness (pixels) of the black outline around the green bar.")]
    public float outlineThickness = 3f;

    public Vector3 worldOffset = new Vector3(0, 2.2f, 0); // world offset above enemy
    public float hideAfterSecondsNotLooked = 20f;

    // runtime
    EnemyHealth _health;
    int _prevHealth;
    int _startHealth;                 // store initial (max) health to compute fraction
    bool _recentlyDamaged;
    float _lastLookTime = -9999f;
    float _lastDamagedTime = -9999f;

    Canvas _uiCanvas;
    RectTransform _rootRect;    // rect for the actual UI element under canvas
    Image _bgImage;
    Image _fillImage;
    Text _valueText;

    void OnValidate()
    {
        if (!Application.isPlaying && autoAssign)
        {
            TryAutoAssignCrosshair();
            if (cursorCamera == null) cursorCamera = Camera.main;
        }
    }

    void Awake()
    {
        _health = GetComponent<EnemyHealth>();
        _startHealth = _health != null ? Mathf.Max(1, _health.health) : 1;
        _prevHealth = _startHealth;

        if (autoAssign) TryAutoAssignCrosshair();
        cursorCamera = cursorCamera ?? Camera.main;
    }

    void Start()
    {
        if (autoAssign) TryAutoAssignCrosshair();

        ResolveCrosshairRect();
        EnsureCanvasExists();
        CreateUI();
        SetVisible(false);
        // initialize bar visual to full
        UpdateBar();
    }

    void OnEnable()
    {
        if (_health != null) _health.OnDeath += OnDeath;
    }

    void OnDisable()
    {
        if (_health != null) _health.OnDeath -= OnDeath;
        if (_rootRect != null) Destroy(_rootRect.gameObject);
        if (_uiCanvas != null && useWorldSpace)
        {
            // remove per-enemy canvas when object destroyed
            Destroy(_uiCanvas.gameObject);
            _uiCanvas = null;
        }
    }

    void OnDeath(EnemyHealth eh)
    {
        if (_rootRect != null) Destroy(_rootRect.gameObject);
        if (_uiCanvas != null && useWorldSpace) Destroy(_uiCanvas.gameObject);
    }

    void Update()
    {
        cursorCamera = cursorCamera ?? Camera.main;
        if (cursorCamera == null) return;

        // detect damage: compare to previous frame health to set "recently damaged"
        if (_health != null && _health.health < _prevHealth) OnDamaged();
        _prevHealth = _health != null ? _health.health : _prevHealth;

        Vector2 crossScreen = GetCrosshairScreenPoint();
        Ray ray = cursorCamera.ScreenPointToRay(crossScreen);
        bool looking = RayHitsThisEnemy(ray);

        if (looking) _lastLookTime = Time.time;

        bool shouldShow = _recentlyDamaged && looking;

        if (_recentlyDamaged && Time.time - _lastLookTime >= hideAfterSecondsNotLooked)
        {
            _recentlyDamaged = false;
            shouldShow = false;
        }

        Vector3 worldPos = transform.position + worldOffset;
        Vector3 screenPos = cursorCamera.WorldToScreenPoint(worldPos);
        if (screenPos.z <= 0f) shouldShow = false;

        SetVisible(shouldShow);

        if (shouldShow)
        {
            if (useWorldSpace)
                UpdateUIPositionWorld(worldPos);
            else
                UpdateUIPosition(screenPos);

            UpdateBar();
        }
    }

    void OnDamaged()
    {
        _recentlyDamaged = true;
        _lastDamagedTime = Time.time;
        // update immediately so bar shows correct value
        UpdateBar();
    }

    Vector2 GetCrosshairScreenPoint()
    {
        if (crosshairRect != null)
        {
            var parentCanvas = crosshairRect.GetComponentInParent<Canvas>();
            Camera canvasCam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? parentCanvas.worldCamera : null;
            return RectTransformUtility.WorldToScreenPoint(canvasCam, crosshairRect.position);
        }

        if (crosshairRect == null && autoAssign && !string.IsNullOrEmpty(crosshairTag))
        {
            var tagged = GameObject.FindWithTag(crosshairTag);
            if (tagged != null)
            {
                var rt = tagged.GetComponent<RectTransform>() ?? tagged.GetComponentInChildren<RectTransform>();
                if (rt != null)
                {
                    crosshairRect = rt;
                    var pc = rt.GetComponentInParent<Canvas>();
                    Camera cc = (pc != null && pc.renderMode != RenderMode.ScreenSpaceOverlay) ? pc.worldCamera : null;
                    if (cursorCamera == null && cc != null) cursorCamera = cc;
                    return RectTransformUtility.WorldToScreenPoint(cc, rt.position);
                }
            }
        }

        var r = cursorCamera.pixelRect;
        return new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f);
    }

    bool RayHitsThisEnemy(Ray r)
    {
        if (Physics.Raycast(r, out RaycastHit hit, Mathf.Infinity, ~0, QueryTriggerInteraction.Ignore))
        {
            var hitRoot = hit.collider ? hit.collider.transform : null;
            if (hitRoot != null)
            {
                if (hitRoot == transform || hitRoot.IsChildOf(transform)) return true;
            }
        }
        return false;
    }

    void EnsureCanvasExists()
    {
        if (useWorldSpace)
        {
            // create per-enemy worldspace canvas (attached to enemy)
            if (_uiCanvas != null) return;
            var go = new GameObject($"EnemyHealthCanvas_{GetInstanceID()}", typeof(Canvas), typeof(RectTransform));
            go.transform.SetParent(transform, worldPositionStays: false);
            go.transform.localPosition = worldOffset;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * worldCanvasScale;

            _uiCanvas = go.GetComponent<Canvas>();
            _uiCanvas.renderMode = RenderMode.WorldSpace;
            _uiCanvas.worldCamera = cursorCamera ?? Camera.main;

            var crect = _uiCanvas.GetComponent<RectTransform>();
            crect.sizeDelta = new Vector2(barWidth + outlineThickness * 2f, barHeight * heightScale + outlineThickness * 2f);
        }
        else
        {
            if (_uiCanvas != null) return;
            var found = GameObject.Find("HUD_Canvas");
            if (found != null) _uiCanvas = found.GetComponent<Canvas>();
            if (_uiCanvas == null) _uiCanvas = FindObjectOfType<Canvas>();
            if (_uiCanvas == null)
            {
                var go = new GameObject("HUD_Canvas");
                _uiCanvas = go.AddComponent<Canvas>();
                _uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                go.AddComponent<CanvasScaler>();
                go.AddComponent<GraphicRaycaster>();
                DontDestroyOnLoad(go);
            }
        }
    }

    void CreateUI()
    {
        if (_uiCanvas == null) EnsureCanvasExists();

        // Create root UI under canvas
        var go = new GameObject($"EnemyHealthUI_{GetInstanceID()}", typeof(RectTransform));
        go.transform.SetParent(_uiCanvas.transform, worldPositionStays: false);
        _rootRect = go.GetComponent<RectTransform>();

        // root rect represents total outer area; background will be sized to include outline
        float innerHeight = Mathf.Max(1f, barHeight * heightScale);
        float bgWidth = barWidth + outlineThickness * 2f;
        float bgHeight = innerHeight + outlineThickness * 2f;
        _rootRect.sizeDelta = new Vector2(bgWidth, bgHeight);

        // make pivot centered so fill positioning is consistent in both canvas modes
        _rootRect.pivot = new Vector2(0.5f, 0.5f);

        if (useWorldSpace)
        {
            _rootRect.localPosition = Vector3.zero;
            _rootRect.localRotation = Quaternion.identity;
            _rootRect.localScale = Vector3.one;
        }
        else
        {
            _rootRect.anchorMin = _rootRect.anchorMax = new Vector2(0, 0);
            // keep pivot centered for consistent placement
        }

        // background (black outline background)
        var bgGO = new GameObject("BG", typeof(RectTransform));
        bgGO.transform.SetParent(_rootRect, false);
        _bgImage = bgGO.AddComponent<Image>();
        _bgImage.color = showBackground ? new Color(0f, 0f, 0f, 0.8f) : new Color(0f, 0f, 0f, 0f);
        _bgImage.raycastTarget = false;
        var bgRect = bgGO.GetComponent<RectTransform>();
        bgRect.pivot = new Vector2(0.5f, 0.5f);
        bgRect.sizeDelta = new Vector2(bgWidth, bgHeight);
        bgRect.anchoredPosition = Vector2.zero;

        // fill (green) - left-anchored so width shrinks inward and stays inside black bg
        var fillGO = new GameObject("Fill", typeof(RectTransform));
        fillGO.transform.SetParent(bgGO.transform, false);
        _fillImage = fillGO.AddComponent<Image>();
        _fillImage.color = Color.green;
        var fillRect = fillGO.GetComponent<RectTransform>();

        // anchor and pivot set to left-center so width changes anchor at left edge
        fillRect.anchorMin = new Vector2(0f, 0.5f);
        fillRect.anchorMax = new Vector2(0f, 0.5f);
        fillRect.pivot = new Vector2(0f, 0.5f);

        float innerWidth = barWidth;
        fillRect.sizeDelta = new Vector2(innerWidth, innerHeight);

        // left aligned inside bg: left edge = -bgWidth/2 + outlineThickness
        float anchoredLeftX = -bgWidth * 0.5f + outlineThickness;
        // position pivot (left + half width)
        fillRect.anchoredPosition = new Vector2(anchoredLeftX + innerWidth * 0.5f, 0f);

        // health text (placed above the bar)
        var textGO = new GameObject("Value", typeof(RectTransform));
        textGO.transform.SetParent(bgGO.transform, false);
        _valueText = textGO.AddComponent<Text>();
        _valueText.alignment = TextAnchor.MiddleCenter;
        // LegacyRuntime.ttf is the supported builtin font in newer Unity versions.
        try
        {
            _valueText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        catch
        {
            // Fallback: leave font null so editor/user can assign in inspector, or Unity will use default.
            _valueText.font = null;
        }
        _valueText.color = Color.white;
        _valueText.resizeTextForBestFit = true;
        var txtRect = textGO.GetComponent<RectTransform>();
        // place text above the bar so it reads above the green fill
        txtRect.anchorMin = new Vector2(0.5f, 1f);
        txtRect.anchorMax = new Vector2(0.5f, 1f);
        txtRect.pivot = new Vector2(0.5f, 0f);
        txtRect.sizeDelta = new Vector2(bgWidth, 16f);
        txtRect.anchoredPosition = new Vector2(0f, 4f);
    }

    // Screen-space update (HUD)
    void UpdateUIPosition(Vector3 screenPos)
    {
        if (_rootRect == null || _uiCanvas == null) return;
        Camera cam = (_uiCanvas.renderMode == RenderMode.ScreenSpaceOverlay) ? null : _uiCanvas.worldCamera ?? cursorCamera;
        RectTransform canvasRect = _uiCanvas.GetComponent<RectTransform>();
        Vector2 localPoint;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos, cam, out localPoint))
        {
            _rootRect.anchoredPosition = localPoint;
        }
        else
        {
            _rootRect.anchoredPosition = new Vector2(screenPos.x, screenPos.y);
        }
    }

    // World-space update (attached to enemy)
    void UpdateUIPositionWorld(Vector3 worldPos)
    {
        if (_rootRect == null || _uiCanvas == null) return;
        if (_uiCanvas.renderMode == RenderMode.WorldSpace)
        {
            _uiCanvas.transform.position = worldPos;
            var cam = cursorCamera ?? Camera.main;
            if (cam != null)
            {
                _uiCanvas.transform.rotation = Quaternion.LookRotation(_uiCanvas.transform.position - cam.transform.position);
            }
        }
        else
        {
            Vector3 screenPos = (cursorCamera ?? Camera.main).WorldToScreenPoint(worldPos);
            UpdateUIPosition(screenPos);
        }
    }

    void UpdateBar()
    {
        if (_health == null || _fillImage == null || _valueText == null) return;

        // use recorded startHealth (max) to compute fraction so green starts full and shrinks as health decreases
        float max = Mathf.Max(1, _startHealth);
        if (_valueText != null) _valueText.text = _health.health.ToString();

        float innerWidth = barWidth;
        float innerHeight = Mathf.Max(1f, barHeight * heightScale);
        float w = innerWidth * Mathf.Clamp01((float)_health.health / max);

        // clamp to ensure green never overflows the black outline
        w = Mathf.Clamp(w, 0f, innerWidth);

        var fillRect = _fillImage.rectTransform;
        fillRect.sizeDelta = new Vector2(w, innerHeight);

        // reposition fill left edge correctly:
        float bgWidth = barWidth + outlineThickness * 2f;
        float anchoredLeftX = -bgWidth * 0.5f + outlineThickness;
        fillRect.anchoredPosition = new Vector2(anchoredLeftX + w * 0.5f, 0f);
    }

    void SetVisible(bool visible)
    {
        if (_rootRect == null) return;
        _rootRect.gameObject.SetActive(visible);
    }

    void ResolveCrosshairRect()
    {
        if (crosshairRect != null) return;
        if (autoAssign && !string.IsNullOrEmpty(crosshairTag))
        {
            try
            {
                var tagged = GameObject.FindWithTag(crosshairTag);
                if (tagged != null)
                {
                    var rt = tagged.GetComponent<RectTransform>() ?? tagged.GetComponentInChildren<RectTransform>();
                    if (rt != null) { crosshairRect = rt; return; }
                }
            }
            catch { }
        }

        var byName = GameObject.Find("Crosshair");
        if (byName != null)
        {
            var rt = byName.GetComponent<RectTransform>() ?? byName.GetComponentInChildren<RectTransform>();
            if (rt != null) { crosshairRect = rt; return; }
        }
    }

    void TryAutoAssignCrosshair()
    {
        if (!autoAssign) return;
        if (crosshairRect == null && !string.IsNullOrEmpty(crosshairTag))
        {
            try
            {
                var tagged = GameObject.FindWithTag(crosshairTag);
                if (tagged != null)
                {
                    var rt = tagged.GetComponent<RectTransform>() ?? tagged.GetComponentInChildren<RectTransform>();
                    if (rt != null)
                    {
                        crosshairRect = rt;
                        var pc = rt.GetComponentInParent<Canvas>();
                        if (pc != null && pc.renderMode != RenderMode.ScreenSpaceOverlay)
                            cursorCamera = pc.worldCamera ?? cursorCamera;
                        return;
                    }
                }
            }
            catch { }
        }

        var byName = GameObject.Find("Crosshair") ?? GameObject.Find("crosshair");
        if (byName != null)
        {
            var rt = byName.GetComponent<RectTransform>() ?? byName.GetComponentInChildren<RectTransform>();
            if (rt != null)
            {
                crosshairRect = rt;
                var pc = rt.GetComponentInParent<Canvas>();
                if (pc != null && pc.renderMode != RenderMode.ScreenSpaceOverlay)
                    cursorCamera = pc.worldCamera ?? cursorCamera;
                return;
            }
        }

        cursorCamera = cursorCamera ?? Camera.main;
    }
}