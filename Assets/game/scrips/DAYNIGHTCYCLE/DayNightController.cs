using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
[AddComponentMenu("Environment/DayNight Cycle - Master Sync Controller")]
public class DayNightSync : MonoBehaviour
{
    public enum MoonRotationMode { SetXY }

    [Header("Time Reference")]
    public TimeOfDay timeOfDay;

    [Header("Sun Settings")]
    public SunCycle sunCycle;
    [Range(0f, 180f)] public float sunTiltDegrees = 90f;
    [Range(0f, 360f)] public float sunAzimuthDegrees = 0f;
    public float sunMinLux = 1000f;
    public float sunMaxLux = 100000f;
    [Tooltip("Minimum sun lux when fully set (midnight).")]
    public float sunFullSetMinLux = 2000f;

    [Header("Moon Settings")]
    public MoonCycle moonCycle;
    [Range(0f, 180f)]
    [Tooltip("Base tilt of the moon orbit (degrees). Will be adjusted per completed orbit.")]
    public float moonBaseTilt = 90f;
    [Range(0f, 360f)]
    [Tooltip("Azimuth used when building moon rotation (degrees).")]
    public float moonAzimuthDegrees = 0f;
    [Tooltip("Orbits per in-game day (1 = one full 360° orbit per day, 2 = two orbits per day = 0.5 day per orbit).")]
    public float moonOrbitsPerDay = 1f;

    [Header("Moon Tilt Orbit Adjustment")]
    public int cyclesBeforeReset = 0;
    public float avoidRange = 4f;
    [Tooltip("Clamp tilt between these bounds.")]
    public float moonMinTilt = 65f;
    public float moonMaxTilt = 115f;
    [Tooltip("Increment step (degrees) applied each completed orbit. Use 7 for requested behavior.")]
    public int tiltStepDegrees = 7;
    [Range(0f, 1f)]
    [Tooltip("Chance on each orbit to set tilt exactly to 90° (0 = never, 1 = always).")]
    public float chanceToSetTo90 = 0.0f;

    [Header("Rotation Modes")]
    public MoonRotationMode moonRotationMode = MoonRotationMode.SetXY;

    [Header("Eclipse Settings")]
    public bool enableEclipseByXY = true;
    public float eclipseAngleThreshold = 5f;
    public float eclipseSunMinLux = 100f;
    public float eclipseMoonMaxIntensity = 5f;

    [Header("Master Toggles")]
    public bool onlyEclipseMode = false;

    // -----------------------------
    // Internal state
    // -----------------------------
    private int tiltDirection = 1;
    private float baseMoonIntensity = 1f;

    // persistent rotation storage (keeps inspector in sync / scene save)
    [SerializeField, HideInInspector] private Vector3 savedMoonEuler = Vector3.zero;
    // optional persisted phase offset (degrees) you can adjust at runtime
    [SerializeField, HideInInspector] private double savedOrbitOffsetDegrees = 0.0;

    // orbit completion tracking
    private int lastCompletedRotations = 0;

#if UNITY_EDITOR
    private double editorPrevTime = 0.0;
#endif

    private void Start()
    {
        // restore saved local rotation if present
        if (moonCycle != null)
        {
            Transform mt = moonCycle.GetTransform();
            if (mt != null)
            {
                mt.localEulerAngles = savedMoonEuler;
                moonCycle.ApplyFromSync(mt.rotation);
            }

            var ml = moonCycle.GetLight();
            if (ml != null) baseMoonIntensity = ml.intensity;
        }

#if UNITY_EDITOR
        // initialize editor timer so UpdateMoon produces motion in Edit mode
        editorPrevTime = EditorApplication.timeSinceStartup;
#endif
    }

    private void Update()
    {
        if (sunCycle == null || moonCycle == null) return;

        // Only eclipse mode
        if (onlyEclipseMode)
        {
            if (enableEclipseByXY) ApplyEclipseXY();
            return;
        }

        UpdateSun();
        UpdateMoon();
        if (enableEclipseByXY) ApplyEclipseXY();
    }

    private void UpdateSun()
    {
        if (timeOfDay == null || sunCycle == null) return;

        float dayFrac = timeOfDay.MinutesOfDay / 1440f;
        float sunAngle = dayFrac * 360f - 90f;
        Quaternion sunRotation = CalculateRotation(sunTiltDegrees, sunAzimuthDegrees, sunAngle);

        float sunElevation = Mathf.Sin(Mathf.Deg2Rad * sunAngle);
        float sunLux = Mathf.Lerp(sunMinLux, sunMaxLux, Mathf.Clamp01((sunElevation + 1f) * 0.5f));
        if (sunElevation <= -0.999f) sunLux = sunFullSetMinLux;

        sunCycle.ApplyFromSync(sunRotation, sunLux);
    }

    private void UpdateMoon()
    {
        Transform mt = moonCycle.GetTransform();
        if (mt == null) return;

        // Drive moon by TIME ADVANCE (speed), not by absolute minute-of-day.
        // This accumulates a persisted phase (savedOrbitOffsetDegrees) so the moon
        // always moves forward and never "jumps back" when MinutesOfDay is changed.
        if (timeOfDay != null)
        {
            // decide whether TimeOfDay is actually advancing this frame
            bool timeAdvancing;
            if (Application.isPlaying)
                timeAdvancing = timeOfDay.run;
            else
                timeAdvancing = timeOfDay.run && timeOfDay.runInEditor;

            // compute reliable delta time
            float dt;
            if (Application.isPlaying)
            {
                dt = Time.deltaTime;
            }
            else
            {
#if UNITY_EDITOR
                double now = EditorApplication.timeSinceStartup;
                dt = (float)(now - editorPrevTime);
                editorPrevTime = now;
#else
                dt = 0f;
#endif
            }

            if (timeAdvancing && dt > 0f)
            {
                // minutes advanced this frame (matches TimeOfDay.advance logic)
                double advanceMinutes = (timeOfDay.minutesPerSecond / Mathf.Max(0.0001f, timeOfDay.dayLengthMultiplier)) * dt;

                // degrees per minute: 360° * orbitsPerDay / 1440 minutes
                double degreesPerMinute = (360.0 * (double)moonOrbitsPerDay) / 1440.0;

                // accumulate persisted phase (never auto-reset unless cyclesBeforeReset logic used)
                savedOrbitOffsetDegrees += advanceMinutes * degreesPerMinute;
            }

            // detect completed rotations and apply tilt changes per completed orbit
            int completed = (int)System.Math.Floor(savedOrbitOffsetDegrees / 360.0);
            if (completed != lastCompletedRotations)
            {
                int newlyCompleted = completed - lastCompletedRotations;
                if (newlyCompleted > 0)
                {
                    for (int i = 0; i < newlyCompleted; ++i)
                        ApplyIncrementalMoonTilt();
                }
                lastCompletedRotations = completed;

                // Optional reset of accumulator after N cycles (if configured)
                if (cyclesBeforeReset > 0 && completed >= cyclesBeforeReset)
                {
                    // subtract whole cyclesBeforeReset rotations from accumulator and reset counter
                    savedOrbitOffsetDegrees -= cyclesBeforeReset * 360.0;
                    lastCompletedRotations = 0;
                }
            }

            // apply current orbit angle (mod 360 for quaternion stability)
            float orbitAngleMod = (float)(savedOrbitOffsetDegrees % 360.0);
            Quaternion moonRotation = CalculateRotation(moonBaseTilt, moonAzimuthDegrees, orbitAngleMod);
            moonCycle.ApplyFromSync(moonRotation);

            Transform t = moonCycle.GetTransform();
            if (t != null) savedMoonEuler = t.localEulerAngles;
        }
        else
        {
            // fallback incremental rotation if no TimeOfDay assigned
            float dt;
            if (Application.isPlaying)
            {
                dt = Time.deltaTime;
            }
            else
            {
#if UNITY_EDITOR
                double now = EditorApplication.timeSinceStartup;
                dt = (float)(now - editorPrevTime);
                editorPrevTime = now;
#else
                dt = 0f;
#endif
            }

            mt.Rotate(1f * dt, 0f, 0f, Space.Self);
            moonCycle.ApplyFromSync(mt.rotation);
            savedMoonEuler = mt.localEulerAngles;
        }
    }

    // Increment (or decrement) moonBaseTilt by tiltStepDegrees each orbit.
    // Bounce at min/max bounds. Small chance to set exactly to 90°.
    private void ApplyIncrementalMoonTilt()
    {
        // chance to set to exactly 90°
        if (Random.value < chanceToSetTo90)
        {
            moonBaseTilt = 90f;
            // randomize next direction to keep variation
            tiltDirection = (Random.value < 0.5f) ? -1 : 1;
            return;
        }

        // compute next target
        float target = moonBaseTilt + tiltDirection * Mathf.Abs(tiltStepDegrees);

        // if target would cross 90 and within avoidRange, nudge past 90 by avoidRange+1
        if (Mathf.Abs(target - 90f) <= avoidRange)
        {
            float sign = Mathf.Sign(target - 90f);
            if (Mathf.Approximately(sign, 0f)) sign = tiltDirection;
            target = 90f + sign * (avoidRange + 1f);
        }

        // clamp target to allowed min/max
        target = Mathf.Clamp(target, moonMinTilt, moonMaxTilt);

        // If clamping prevented movement (we hit a bound), reverse direction for next time
        if (Mathf.Approximately(target, moonBaseTilt))
        {
            // reverse direction and try one step in the other direction
            tiltDirection = -tiltDirection;
            target = moonBaseTilt + tiltDirection * Mathf.Abs(tiltStepDegrees);
            target = Mathf.Clamp(target, moonMinTilt, moonMaxTilt);

            // if still no movement, just keep current tilt
            if (Mathf.Approximately(target, moonBaseTilt))
                return;
        }

        moonBaseTilt = target;
    }

    // Adjust persisted phase (degrees) if you need to shift starting phase; persisted with scene
    public void AddOrbitOffsetDegrees(double degrees)
    {
        savedOrbitOffsetDegrees += degrees;
    }

    private void ApplyEclipseXY()
    {
        Transform sT = sunCycle.GetTransform();
        Transform mT = moonCycle.GetTransform();
        if (sT == null || mT == null) return;

        float dx = Mathf.DeltaAngle(sT.eulerAngles.x, mT.eulerAngles.x);
        float dy = Mathf.DeltaAngle(sT.eulerAngles.y, mT.eulerAngles.y);
        float dist = Mathf.Sqrt(dx * dx + dy * dy);
        float overlapFraction = Mathf.Clamp01(1f - (dist / Mathf.Max(0.0001f, eclipseAngleThreshold)));

        var sunLight = sunCycle.GetLight();
        var moonLight = moonCycle.GetLight();

        if (overlapFraction > 0f)
        {
            if (sunLight != null) sunLight.intensity = Mathf.Lerp(sunLight.intensity, eclipseSunMinLux, overlapFraction);
            if (moonLight != null) moonLight.intensity = Mathf.Lerp(baseMoonIntensity, eclipseMoonMaxIntensity, overlapFraction);
        }
        else
        {
            if (moonLight != null) moonLight.intensity = baseMoonIntensity;
        }
    }

    private Quaternion CalculateRotation(float tiltDegrees, float azimuthDegrees, float angle)
    {
        float tiltRad = tiltDegrees * Mathf.Deg2Rad;
        float azimRad = azimuthDegrees * Mathf.Deg2Rad;

        Vector3 axis = new Vector3(
            Mathf.Sin(tiltRad) * Mathf.Cos(azimRad),
            Mathf.Cos(tiltRad),
            Mathf.Sin(tiltRad) * Mathf.Sin(azimRad)
        ).normalized;

        return Quaternion.AngleAxis(angle, axis);
    }
}