//using System;
//using UnityEngine;
//using UnityEngine.InputSystem;

//[RequireComponent(typeof(CharacterController))]
//// Uses generated InputSystem_Actions; implement the Player action map callbacks (IPlayerActions)
//public class PlayerController : MonoBehaviour, InputSystem_Actions.IPlayerActions
//{
//    public enum CameraMode { Orbit, CartesianTopDown }

//    [Header("Movement")]
//    public float speed = 5f;

//    [Header("Camera")]
//    public CameraMode cameraMode = CameraMode.CartesianTopDown;

//    [Header("Orbit Camera (when CameraMode == Orbit)")]
//    public Transform cameraTransform;
//    public float mouseSensitivity = 3f;
//    public float cameraDistance = 5f;
//    public float cameraHeight = 1.6f;
//    public float minPitch = -35f;
//    public float maxPitch = 70f;
//    public bool invertY = false;
//    public bool lockCursor = true;

//    [Header("Cartesian / Top-down Camera (when CameraMode == CartesianTopDown)")]
//    public float cartographicTilt = 60f; // tilt angle from horizontal (0 = forward, 90 = straight down)
//    public float cartographicDistance = 20f; // distance from player along tilted vector
//    public bool cartographicOrthographic = true;
//    public float cartographicOrthoSize = 10f;

//    [Header("Jumping")]
//    public float jumpForce = 5f;

//    [Header("Runtime / Options")]
//    [Tooltip("If true and no PlayerInput component is present (or not set to Invoke C# Interface), this component will create and enable the generated InputSystem_Actions asset at runtime.")]
//    public bool enableGeneratedFallback = true;

//    // runtime
//    CharacterController cc;
//    float yaw;
//    float pitch;
//    Vector2 moveInput;
//    Vector2 lookInput;
//    bool jumpRequested;
//    Vector3 velocity;

//    // fallback generated actions instance (only used when PlayerInput isn't configured to invoke the C# interface)
//    InputSystem_Actions inputActions;

//    void Awake()
//    {
//        cc = GetComponent<CharacterController>();
//        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
//        yaw = transform.eulerAngles.y;
//        pitch = 0f;
//    }

//    void OnEnable()
//    {
//        // Determine whether to use the fallback generated InputSystem_Actions.
//        // If a PlayerInput component exists and is configured to Invoke C# Interface we DON'T use fallback.
//        // Use reflection to check PlayerInput.behavior (works across Input System versions).
//        var pi = GetComponent<PlayerInput>();
//        bool useFallback = enableGeneratedFallback;

//        if (pi != null)
//        {
//            try
//            {
//                var prop = pi.GetType().GetProperty("behavior");
//                if (prop != null)
//                {
//                    var val = prop.GetValue(pi, null);
//                    // val.ToString() returns e.g. "InvokeCSharpInterface", "SendMessages", etc.
//                    if (val != null && val.ToString() == "InvokeCSharpInterface")
//                    {
//                        useFallback = false; // PlayerInput will call our interface methods
//                    }
//                    else
//                    {
//                        useFallback = enableGeneratedFallback; // PlayerInput present but not invoking interface -> use fallback
//                    }
//                }
//                else
//                {
//                    // property not present in this Input System version -> enable fallback to be safe
//                    useFallback = enableGeneratedFallback;
//                }
//            }
//            catch
//            {
//                // If anything goes wrong, enable fallback when requested so input still works.
//                useFallback = enableGeneratedFallback;
//            }
//        }

//        if (useFallback)
//        {
//            if (inputActions == null) inputActions = new InputSystem_Actions();
//            inputActions.Player.SetCallbacks(this);
//            inputActions.Player.Enable();
//        }
//    }

//    void OnDisable()
//    {
//        if (inputActions != null)
//        {
//            inputActions.Player.Disable();
//            inputActions.Player.SetCallbacks(null);
//            inputActions.Dispose();
//            inputActions = null;
//        }
//    }

//    void Start()
//    {
//        if (lockCursor)
//        {
//            Cursor.lockState = CursorLockMode.Locked;
//            Cursor.visible = false;
//        }
//    }

//    // Generated interface callbacks (Player map)
//    public void OnMove(InputAction.CallbackContext ctx) => moveInput = ctx.ReadValue<Vector2>();
//    public void OnLook(InputAction.CallbackContext ctx) => lookInput = ctx.ReadValue<Vector2>();
//    public void OnAttack(InputAction.CallbackContext ctx) { /* optional */ }
//    public void OnInteract(InputAction.CallbackContext ctx) { /* optional */ }
//    public void OnCrouch(InputAction.CallbackContext ctx) { /* optional */ }
//    public void OnJump(InputAction.CallbackContext ctx) { if (ctx.performed) jumpRequested = true; }
//    public void OnPrevious(InputAction.CallbackContext ctx) { /* optional */ }
//    public void OnNext(InputAction.CallbackContext ctx) { /* optional */ }
//    public void OnSprint(InputAction.CallbackContext ctx) { /* optional */ }

//    void Update()
//    {
//        // Always use Unity's Physics.gravity
//        Vector3 activeGravity = Physics.gravity;

//        // Apply look input to yaw/pitch depending on camera mode.
//        yaw += lookInput.x * mouseSensitivity;
//        if (cameraMode == CameraMode.Orbit)
//        {
//            pitch += (invertY ? lookInput.y : -lookInput.y) * mouseSensitivity;
//            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
//        }

//        HandleMovementAndGravity(Time.deltaTime, activeGravity);
//    }

//    void HandleMovementAndGravity(float dt, Vector3 activeGravity)
//    {
//        if (cc == null) return;

//        Vector3 forward, right;
//        if (cameraMode == CameraMode.Orbit && cameraTransform != null)
//        {
//            forward = cameraTransform.forward; forward.y = 0f; forward.Normalize();
//            right = cameraTransform.right; right.y = 0f; right.Normalize();
//        }
//        else
//        {
//            Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
//            forward = yawRot * Vector3.forward;
//            forward.y = 0f; forward.Normalize();
//            right = yawRot * Vector3.right;
//            right.y = 0f; right.Normalize();
//        }

//        Vector3 desired = forward * moveInput.y + right * moveInput.x;
//        if (desired.sqrMagnitude > 1f) desired.Normalize();
//        Vector3 horizontalVelocity = desired * speed;

//        if (cc.isGrounded)
//        {
//            if (velocity.y < 0f) velocity.y = -2f;
//            if (jumpRequested)
//            {
//                velocity.y = jumpForce;
//                jumpRequested = false;
//            }
//        }

//        velocity += activeGravity * dt;

//        Vector3 finalMove = horizontalVelocity + Vector3.up * velocity.y;
//        cc.Move(finalMove * dt);
//    }

//    void LateUpdate()
//    {
//        if (cameraTransform == null) return;

//        if (cameraMode == CameraMode.Orbit)
//        {
//            Vector3 targetPos = transform.position + Vector3.up * cameraHeight;
//            Vector3 camDir = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
//            cameraTransform.position = targetPos - camDir * cameraDistance;
//            cameraTransform.rotation = Quaternion.LookRotation(targetPos - cameraTransform.position, Vector3.up);

//            Camera camComp = cameraTransform.GetComponent<Camera>();
//            if (camComp != null && camComp.orthographic)
//                camComp.orthographic = false;
//        }
//        else
//        {
//            Camera camComp = cameraTransform.GetComponent<Camera>();
//            if (camComp != null)
//            {
//                camComp.orthographic = cartographicOrthographic;
//                if (cartographicOrthographic)
//                    camComp.orthographicSize = cartographicOrthoSize;
//            }

//            Quaternion tiltRot = Quaternion.Euler(cartographicTilt, yaw, 0f);
//            Vector3 dir = tiltRot * Vector3.forward;
//            cameraTransform.position = transform.position - dir * cartographicDistance;
//            cameraTransform.LookAt(transform.position, Vector3.up);
//        }
//    }
//}