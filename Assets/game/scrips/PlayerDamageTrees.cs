using UnityEngine;

/// <summary>
/// Player left-click damage for trees. Uses CrosshairProvider's crosshair RectTransform and canvas camera.
/// If CrosshairProvider is missing or its crosshairRect is null, clicks do nothing.
/// Applies fixed damagePerHit to the first TreeHealth found under the hit collider (searches parents).
/// </summary>
[DisallowMultipleComponent]
public class PlayerDamageTrees : MonoBehaviour
{
    [Tooltip("Damage applied to a tree per click.")]
    public int damagePerHit = 10;

    [Tooltip("Maximum raycast distance for clicking trees.")]
    public float maxClickDistance = 200f;

    [Tooltip("Optional layer mask for trees. Default = everything.")]
    public LayerMask hitMask = ~0;

    CrosshairProvider _provider;

    void Update()
    {
        if (!Input.GetMouseButtonDown(0)) return;

        if (_provider == null)
            _provider = FindObjectOfType<CrosshairProvider>();

        if (_provider == null) return;

        var chRect = _provider.crosshairRect;
        if (chRect == null) return; // no crosshair -> disallow damage

        Camera cam = _provider.ResolveCanvasCamera();
        if (cam == null) return;

        var parentCanvas = chRect.GetComponentInParent<Canvas>();
        Camera canvasCam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? parentCanvas.worldCamera : null;
        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(canvasCam, chRect.position);

        Ray ray = cam.ScreenPointToRay(screenPoint);

        if (Physics.Raycast(ray, out RaycastHit hit, maxClickDistance, hitMask, QueryTriggerInteraction.Ignore))
        {
            var tree = hit.collider.GetComponentInParent<TreeHealth>();
            if (tree != null)
            {
                tree.ApplyDamage(damagePerHit);
            }
        }
    }
}