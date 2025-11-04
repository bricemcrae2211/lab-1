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
    /// Receive rotation from DayNightSync only
    /// </summary>
    public void ApplyFromSync(Quaternion rotation)
    {
        if (moonTransform != null)
            moonTransform.rotation = rotation;
    }

    public Transform GetTransform() => moonTransform;
    public Light GetLight() => moonLight;
}
