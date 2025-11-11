using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public class CrosshairUI : MonoBehaviour
{
    [Header("Crosshair")]
    public bool enabledAtStart = true;
    public float size = 12f;
    public Color color = Color.black;
    public bool followMouseWhenUnlocked = true;
    public Camera uiCamera; // optional: camera used for ScreenSpaceCamera

    [Header("Position Offsets")]
    [Tooltip("Horizontal offset (pixels). Positive moves right, negative moves left.")]
    public float offsetX = 0f;
    [Tooltip("Vertical offset (pixels). Positive moves up, negative moves down.")]
    public float offsetY = 0f;

    Canvas crosshairCanvas;
    RectTransform crosshairRect;

    // Expose the internal rect so other systems (CrosshairProvider, spawners, click handlers) can reuse it.
    public RectTransform CrosshairRect => crosshairRect;

    void Start()
    {
        if (!enabledAtStart) return;
        CreateCrosshair();
    }

    public void CreateCrosshair()
    {
        if (crosshairCanvas != null) return;

        var canvasGO = new GameObject("CrosshairCanvas");
        canvasGO.transform.SetParent(transform, worldPositionStays: false);
        crosshairCanvas = canvasGO.AddComponent<Canvas>();
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();

        if (uiCamera != null)
        {
            crosshairCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            crosshairCanvas.worldCamera = uiCamera;
            crosshairCanvas.planeDistance = 0.5f;
        }
        else
        {
            crosshairCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        var imgGO = new GameObject("Crosshair");
        imgGO.transform.SetParent(canvasGO.transform, false);
        var image = imgGO.AddComponent<Image>();
        Texture2D white = Texture2D.whiteTexture;
        image.sprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height), new Vector2(0.5f, 0.5f), 100f);
        image.color = color;

        crosshairRect = image.rectTransform;
        crosshairRect.anchorMin = crosshairRect.anchorMax = new Vector2(0.5f, 0.5f);
        crosshairRect.pivot = new Vector2(0.5f, 0.5f);
        crosshairRect.sizeDelta = new Vector2(size, size);
        crosshairRect.anchoredPosition = new Vector2(offsetX, offsetY);
    }

    void Update()
    {
        if (crosshairRect == null) return;
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        if (locked || !followMouseWhenUnlocked)
        {
            // center + configured offsets
            crosshairRect.anchoredPosition = new Vector2(offsetX, offsetY);
            return;
        }

        var canvasRT = (RectTransform)crosshairCanvas.transform;
        Vector2 local;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            canvasRT,
            Mouse.current.position.ReadValue(),
            crosshairCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : crosshairCanvas.worldCamera,
            out local
        );
        // apply the two offset variables (offsetX, offsetY)
        crosshairRect.anchoredPosition = local + new Vector2(offsetX, offsetY);
    }

    public void DestroyCrosshair()
    {
        if (crosshairCanvas != null) Destroy(crosshairCanvas.gameObject);
        crosshairCanvas = null;
        crosshairRect = null;
    }
}