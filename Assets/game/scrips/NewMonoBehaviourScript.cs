using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Rigidbody))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    public float speed = 5f;

    [Header("Camera Orbit (uses Input Manager: Mouse X / Mouse Y)")]
    public Transform cameraTransform;      // Drag your Main Camera here (or auto-finds)
    public float mouseSensitivity = 3f;    // Multiplies Input.GetAxis("Mouse X/Y")
    public float cameraDistance = 5f;
    public float cameraHeight = 1.6f;
    public float minPitch = -35f;
    public float maxPitch = 70f;
    public bool invertY = false;
    public bool lockCursor = true;

    [Header("UI Crosshair")]
    public bool showCrosshair = true;
    public float crosshairSize = 12f;
    public Color crosshairColor = Color.black;
    public bool crosshairFollowsMouseWhenUnlocked = true;

    [Header("Jumping")]
    public float jumpForce = 5f;
    public LayerMask groundLayers = ~0; // What is considered ground for jumping (default: everything)
    public float groundCheckDistance = 0.1f; // How far below the player to check for ground
    bool IsGrounded()
    {
        return Physics.Raycast(transform.position, Vector3.down, groundCheckDistance + 0.1f, groundLayers);
    }

    Rigidbody rb;
    float yaw;
    float pitch;
    float hInput;
    float vInput;

    // Crosshair runtime refs
    Canvas crosshairCanvas;
    RectTransform crosshairRect;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        if (lockCursor)
        {
            Cursor.lockState = CursorLockMode.Locked;
        }

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        yaw = transform.eulerAngles.y;

        if (cameraTransform != null)
        {
            Vector3 target = transform.position + Vector3.up * cameraHeight;
            Vector3 toCam = cameraTransform.position - target;
            if (toCam.sqrMagnitude > 0.0001f)
            {
                var look = Quaternion.LookRotation(-toCam, Vector3.up);
                yaw = look.eulerAngles.y;
                pitch = look.eulerAngles.x;
                if (pitch > 180f) pitch -= 360f;
            }
        }

        if (showCrosshair)
            CreateCrosshairUI();
    }

    void Update()
    {
        // Keyboard input
        hInput = Input.GetAxis("Horizontal");
        vInput = Input.GetAxis("Vertical");

        // Mouse input (Input Manager: "Mouse X" / "Mouse Y")
        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        // Jump
        if (Input.GetButtonDown("Jump") && IsGrounded())
        {
            rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
        }

        yaw += mouseX;
        pitch += invertY ? mouseY : -mouseY;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

        // Crosshair position: center when locked, follow mouse when unlocked (optional)
        if (crosshairRect != null)
        {
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (locked || !crosshairFollowsMouseWhenUnlocked)
            {
                crosshairRect.anchoredPosition = Vector2.zero; // center of the camera view
            }
            else
            {
                var canvasRT = (RectTransform)crosshairCanvas.transform;
                Vector2 local;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRT,
                    Input.mousePosition,
                    crosshairCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : crosshairCanvas.worldCamera,
                    out local
                );
                crosshairRect.anchoredPosition = local;
            }
        }
    }

    void LateUpdate()
    {
        // Orbit camera after all movement
        if (cameraTransform == null) return;

        Vector3 targetPos = transform.position + Vector3.up * cameraHeight;
        Vector3 camDir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;

        cameraTransform.position = targetPos - camDir * cameraDistance;
        cameraTransform.rotation = Quaternion.LookRotation(targetPos - cameraTransform.position, Vector3.up);
    }

    void FixedUpdate()
    {
        // Move relative to camera yaw
        Vector3 forward, right;
        if (cameraTransform != null)
        {
            forward = cameraTransform.forward; forward.y = 0f; forward.Normalize();
            right = cameraTransform.right; right.y = 0f; right.Normalize();
        }
        else
        {
            forward = transform.forward; forward.y = 0f; forward.Normalize();
            right = transform.right; right.y = 0f; right.Normalize();
        }

        Vector3 desired = forward * vInput + right * hInput;
        if (desired.sqrMagnitude > 1f) desired.Normalize();

        Vector3 move = desired * speed;
        rb.linearVelocity = new Vector3(move.x, rb.linearVelocity.y, move.z); // correct API
    }

    void CreateCrosshairUI()
    {
        // Canvas
        var canvasGO = new GameObject("CrosshairCanvas");
        crosshairCanvas = canvasGO.AddComponent<Canvas>();
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();

        // Prefer Screen Space - Camera so it’s tied to this camera’s view
        Camera cam = cameraTransform ? cameraTransform.GetComponent<Camera>() : Camera.main;
        if (cam != null)
        {
            crosshairCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            crosshairCanvas.worldCamera = cam;
            crosshairCanvas.planeDistance = 0.5f;
        }
        else
        {
            crosshairCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        // Crosshair square (UI Image with 1x1 white sprite tinted black)
        var imgGO = new GameObject("Crosshair");
        imgGO.transform.SetParent(canvasGO.transform, false);
        var image = imgGO.AddComponent<Image>();
        Texture2D white = Texture2D.whiteTexture;
        image.sprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height), new Vector2(0.5f, 0.5f), 100f);
        image.color = crosshairColor;

        crosshairRect = image.rectTransform;
        crosshairRect.anchorMin = crosshairRect.anchorMax = new Vector2(0.5f, 0.5f);
        crosshairRect.pivot = new Vector2(0.5f, 0.5f);
        crosshairRect.sizeDelta = new Vector2(crosshairSize, crosshairSize);
        crosshairRect.anchoredPosition = Vector2.zero;
    }
}