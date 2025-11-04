using UnityEngine;

[ExecuteAlways]
[AddComponentMenu("Environment/DayNight Cycle - Master Sync Controller")]
public class DayNightSync : MonoBehaviour
{
    [Header("Core References")]
    public TimeOfDay timeOfDay;
    public SunCycle sunCycle;
    public MoonCycle moonCycle;

    [Header("Speeds")]
    public float sunSpeedMultiplier = 2f;   // Sun rotates faster
    public float moonSpeedMultiplier = 1f;  // Moon rotates like Earth orbit

    [Header("Sun Lux Settings")]
    public float sunMinLux = 1000f;    // sunset/sunrise
    public float sunMaxLux = 100000f;  // noon

    [Header("Eclipse Settings")]
    public float sunAngularRadiusDeg = 0.25f;
    public float moonAngularRadiusDeg = 0.25f;
    public float eclipseMinSunIntensity = 5f;
    public bool darkenAmbientDuringEclipse = true;
    [Range(0f, 1f)] public float ambientDarkenFraction = 0.85f;

    private float baseAmbientIntensity = 1f;

    private void Start()
    {
        baseAmbientIntensity = RenderSettings.ambientIntensity;
    }

    private void Update()
    {
        if (timeOfDay == null || sunCycle == null || moonCycle == null)
            return;

        float dayFrac = timeOfDay.MinutesOfDay / 1440f; // 0..1

        // Moon rotation
        float moonAngle = dayFrac * 360f * moonSpeedMultiplier;
        moonCycle.ApplyRotation(moonAngle);

        // Sun rotation
        float sunAngle = dayFrac * 360f * sunSpeedMultiplier;
        sunCycle.ApplyRotation(sunAngle);

        // Sun intensity based on Sun elevation
        float sunElevation = Mathf.Sin(Mathf.Deg2Rad * sunAngle); // -1 at midnight, 1 at noon
        float sunLux = Mathf.Lerp(sunMinLux, sunMaxLux, Mathf.Clamp01((sunElevation + 1f) * 0.5f));

        // Compute eclipse
        Vector3 sunDir = sunCycle.GetTransform().forward;
        Vector3 moonDir = moonCycle.GetTransform().forward;
        float separationDeg = Vector3.Angle(sunDir, moonDir);
        float rSum = sunAngularRadiusDeg + moonAngularRadiusDeg;
        float overlapFraction = separationDeg < rSum ? Mathf.Clamp01((rSum - separationDeg) / rSum) : 0f;

        // Apply eclipse dimming
        sunLux = Mathf.Lerp(sunLux, eclipseMinSunIntensity, overlapFraction);
        sunCycle.SetIntensity(sunLux);

        // Optionally darken ambient
        if (darkenAmbientDuringEclipse)
        {
            RenderSettings.ambientIntensity = Mathf.Lerp(baseAmbientIntensity, baseAmbientIntensity * (1f - ambientDarkenFraction), overlapFraction);
        }
    }
}
