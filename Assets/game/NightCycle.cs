using UnityEngine;

[ExecuteAlways]
[AddComponentMenu("Environment/DayNight Cycle - Moon (Driven)")]
public class MoonCycle : MonoBehaviour
{
    [SerializeField] private Transform moonTransform;
    [SerializeField] private Light moonLight;

    private void OnValidate()
    {
        if (moonTransform == null) moonTransform = transform;
        if (moonLight == null && moonTransform != null)
            moonLight = moonTransform.GetComponent<Light>();
    }

    /// <summary>
    /// Apply rotation X/Y only
    /// </summary>
    public void ApplyRotation(float rotationX)
    {
        if (moonTransform != null)
            moonTransform.localEulerAngles = new Vector3(rotationX, 0f, 0f);
    }

    public Transform GetTransform() => moonTransform;
}
