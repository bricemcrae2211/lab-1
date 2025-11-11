using UnityEngine;

[DisallowMultipleComponent]
public class PlayerClickDamage : MonoBehaviour
{
    [Header("Camera / Crosshair")]
    [Tooltip("Optional CrosshairProvider to reuse its camera/crosshair config. If missing or its crosshair is empty, clicks do nothing.")]
    public CrosshairProvider crosshairProvider;

    [Header("Raycast")]
    [Tooltip("Layers considered hittable by clicks.")]
    public LayerMask hitMask = ~0;
    [Tooltip("Maximum distance for click raycasts.")]
    public float maxClickDistance = 200f;

    [Header("Damage")]
    [Tooltip("Minimum click damage.")]
    public int minDamage = 10;
    [Tooltip("Maximum click damage.")]
    public int maxDamage = 20;

    void Update()
    {
        if (!Input.GetMouseButtonDown(0)) return;

        // Ensure we have a CrosshairProvider and a valid crosshair RectTransform.
        if (crosshairProvider == null)
            crosshairProvider = FindObjectOfType<CrosshairProvider>();
        if (crosshairProvider == null) return;

        var chRect = crosshairProvider.crosshairRect;
        if (chRect == null) return; // no crosshair -> no clicks allowed

        // Resolve camera from provider (returns Canvas.worldCamera when appropriate or Camera.main)
        Camera cam = crosshairProvider.ResolveCanvasCamera();
        if (cam == null)
        {
            Debug.LogWarning("PlayerClickDamage: no camera available for raycast.");
            return;
        }

        // Acquire screen point from the provider's crosshair rect (no center fallback)
        var parentCanvas = chRect.GetComponentInParent<Canvas>();
        Camera canvasCam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? parentCanvas.worldCamera : null;
        Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(canvasCam, chRect.position);

        Ray ray = cam.ScreenPointToRay(screenPoint);
        if (Physics.Raycast(ray, out RaycastHit hit, maxClickDistance, hitMask, QueryTriggerInteraction.Ignore))
        {
            var enemy = hit.collider.GetComponentInParent<EnemyHealth>();
            if (enemy != null)
            {
                int damage = Random.Range(minDamage, maxDamage + 1);
                enemy.ApplyDamage(damage);
            }
        }
    }
}