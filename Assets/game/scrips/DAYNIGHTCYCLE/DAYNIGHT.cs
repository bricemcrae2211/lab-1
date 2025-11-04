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
    /// Receive rotation and intensity from DayNightSync only
    /// </summary>
    public void ApplyFromSync(Quaternion rotation, float intensity)
    {
        if (sunTransform != null)
            sunTransform.rotation = rotation;

        if (sunLight != null)
            sunLight.intensity = intensity;
    }

    public Transform GetTransform() => sunTransform;
    public Light GetLight() => sunLight;
}
