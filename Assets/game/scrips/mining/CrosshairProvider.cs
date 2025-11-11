using UnityEngine;

/// <summary>
/// Small helper component to centralize crosshair RectTransform lookup and camera resolution.
/// Attach once (e.g. on your UI root) and other systems can reference it.
/// This version only finds an already-created crosshair (by CrosshairUI, tag/name or Canvas child).
/// It never creates UI automatically — if none exists crosshairRect stays null.
/// </summary>
[DisallowMultipleComponent]
public class CrosshairProvider : MonoBehaviour
{
    [Tooltip("Optional RectTransform for crosshair. If empty the provider will try to find an existing one but will NOT create one.")]
    public RectTransform crosshairRect;

    void OnValidate() => TryAutoAssign();
    void Awake() => TryAutoAssign();
    void Update()
    {
        // keep resolving if not assigned (no UI generation)
        if (crosshairRect == null) TryAutoAssign();
    }

    void TryAutoAssign()
    {
        if (crosshairRect != null) return;

        // 1) Prefer CrosshairUI instance if present (exposes CrosshairRect)
        var crosshairUi = FindObjectOfType<CrosshairUI>();
        if (crosshairUi != null)
        {
            var rt = crosshairUi.CrosshairRect;
            if (rt != null) { crosshairRect = rt; return; }
        }

        // 2) Try by tag (safe: wrap in try in case tag does not exist)
        try
        {
            var tagged = GameObject.FindWithTag("Crosshair");
            if (tagged != null)
            {
                var rt = tagged.GetComponent<RectTransform>() ?? tagged.GetComponentInChildren<RectTransform>();
                if (rt != null) { crosshairRect = rt; return; }
            }
        }
        catch { /* ignore missing tag */ }

        // 3) Try by name(s)
        var byName = GameObject.Find("Crosshair") ?? GameObject.Find("crosshair");
        if (byName != null)
        {
            var rt = byName.GetComponent<RectTransform>() ?? byName.GetComponentInChildren<RectTransform>();
            if (rt != null) { crosshairRect = rt; return; }
        }

        // 4) Search any Canvas children for a "Crosshair" element (non-creating)
        var canvases = GameObject.FindObjectsOfType<Canvas>();
        foreach (var c in canvases)
        {
            var existing = c.transform.Find("Crosshair") ?? c.transform.Find("crosshair");
            if (existing != null)
            {
                var rt = existing.GetComponent<RectTransform>() ?? existing.GetComponentInChildren<RectTransform>();
                if (rt != null) { crosshairRect = rt; return; }
            }
        }

        // If none found, leave crosshairRect null — provider will not generate UI.
    }

    /// <summary>
    /// Resolve a camera suitable for converting crosshair world position -> screen point.
    /// If the crosshair sits under a Canvas in ScreenSpaceCamera mode this returns that Canvas.worldCamera.
    /// Otherwise returns Camera.main.
    /// </summary>
    public Camera ResolveCanvasCamera()
    {
        if (crosshairRect != null)
        {
            var pc = crosshairRect.GetComponentInParent<Canvas>();
            if (pc != null && pc.renderMode != RenderMode.ScreenSpaceOverlay)
                return pc.worldCamera ?? Camera.main;
        }
        return Camera.main;
    }
}