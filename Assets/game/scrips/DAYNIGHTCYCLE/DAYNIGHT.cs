using UnityEngine;

[ExecuteAlways]
[AddComponentMenu("Environment/DayNight Cycle - Sun (Driven)")]
public class SunCycle : MonoBehaviour
{
    [SerializeField] private Transform sunTransform;
    [SerializeField] private Light sunLight;

    private void OnValidate()
    {
        if (sunTransform == null) sunTransform = transform;
        if (sunLight == null && sunTransform != null)
            sunLight = sunTransform.GetComponent<Light>();
    }

    /// <summary>
    /// Apply rotation like the Moon (X/Y rotation only)
    /// </summary>
    public void ApplyRotation(float rotationX)
    {
        if (sunTransform != null)
        {
            // Keep Y/Z 0, X = rotation
            sunTransform.localEulerAngles = new Vector3(rotationX, 0f, 0f);
        }
    }

    public void SetIntensity(float intensity)
    {
        if (sunLight != null)
            sunLight.intensity = intensity;
    }

    public Transform GetTransform() => sunTransform;
    public Light GetLight() => sunLight;
}
