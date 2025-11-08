using UnityEngine;

[DisallowMultipleComponent]
public class PlayerClickDamage : MonoBehaviour
{
    [Header("Camera / Crosshair")]
    [Tooltip("Optional explicit camera. If null Camera.main is used.")]
    public Camera raycastCamera;
    [Tooltip("Optional crosshair RectTransform to use (screen position). If null, screen center is used.")]
    public RectTransform crosshairRect;
    [Tooltip("Optional reference to Simplehighlight to reuse its camera/crosshair config.")]
    public Simplehighlight simpleHighlight;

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

    void Start()
    {
        if (raycastCamera == null) raycastCamera = Camera.main;
    }

    void Update()
    {
        if (!Input.GetMouseButtonDown(0)) return;

        // Determine camera & screen point using Simplehighlight if available, else use local settings.
        Camera cam = raycastCamera;
        RectTransform chRect = crosshairRect;

        if (simpleHighlight != null)
        {
            cam = simpleHighlight.cursorCamera ?? cam;
            if (simpleHighlight.crosshairRect != null) chRect = simpleHighlight.crosshairRect;
        }

        if (cam == null)
        {
            Debug.LogWarning("PlayerClickDamage: no camera available for raycast.");
            return;
        }

        Vector2 screenPoint;
        if (chRect != null)
        {
            var parentCanvas = chRect.GetComponentInParent<Canvas>();
            Camera canvasCam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? parentCanvas.worldCamera : null;
            screenPoint = RectTransformUtility.WorldToScreenPoint(canvasCam, chRect.position);
        }
        else
        {
            var r = cam.pixelRect;
            screenPoint = new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f);
        }

        Ray ray = cam.ScreenPointToRay(screenPoint);
        if (Physics.Raycast(ray, out RaycastHit hit, maxClickDistance, hitMask, QueryTriggerInteraction.Ignore))
        {
            // Try to find EnemyHealth on the hit object or a parent
            var enemy = hit.collider.GetComponentInParent<EnemyHealth>();
            if (enemy != null)
            {
                int damage = Random.Range(minDamage, maxDamage + 1);
                enemy.ApplyDamage(damage);
            }
        }
    }
}