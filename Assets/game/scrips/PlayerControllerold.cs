using UnityEngine;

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

    [Header("Rotation")]
    public float rotationSpeed = 10f; // how quickly the model turns to face the camera direction

    [Header("Jumping")]
    public float jumpForce = 5f;
    public LayerMask groundLayers = ~0; // What is considered ground for jumping (default: everything)
    public float groundCheckDistance = 0.1f; // How far below the player to check for ground
    bool IsGrounded()
    {
        return Physics.Raycast(transform.position, Vector3.down, groundCheckDistance + 0.1f, groundLayers);
    }

    [Header("Runtime")]
    [Tooltip("When false this component ignores input and will not move or rotate the camera. Useful for UI/menus.")]
    public bool inputEnabled = true;

    Rigidbody rb;
    float yaw;
    float pitch;
    float hInput;
    float vInput;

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
    }

    void Update()
    {
        if (!inputEnabled) return;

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
    }

    void LateUpdate()
    {
        if (!inputEnabled) return;

        // Orbit camera after all movement
        if (cameraTransform == null) return;

        Vector3 targetPos = transform.position + Vector3.up * cameraHeight;
        Vector3 camDir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;

        cameraTransform.position = targetPos - camDir * cameraDistance;
        cameraTransform.rotation = Quaternion.LookRotation(targetPos - cameraTransform.position, Vector3.up);
    }

    void FixedUpdate()
    {
        if (!inputEnabled) return;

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
        rb.linearVelocity = new Vector3(move.x, rb.linearVelocity.y, move.z);

        // Rotate the model to face the direction the camera is looking (projected on XZ plane).
        // If there's no camera assigned, fall back to facing movement direction when moving.
        Vector3 lookDir = Vector3.zero;
        if (cameraTransform != null)
        {
            lookDir = cameraTransform.forward;
            lookDir.y = 0f;
        }
        else if (desired.sqrMagnitude > 0.0001f)
        {
            lookDir = desired;
            lookDir.y = 0f;
        }

        if (lookDir.sqrMagnitude > 0.0001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
            // Use Rigidbody.MoveRotation for physics-friendly rotation (smooth with Slerp)
            Quaternion smoothed = Quaternion.Slerp(rb.rotation, targetRot, rotationSpeed * Time.fixedDeltaTime);
            rb.MoveRotation(smoothed);
        }
    }
}