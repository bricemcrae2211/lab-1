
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

    [Header("Sun timing / overrides")]
    [Tooltip("Lux used at night (before sunriseStartHour and at/after sunsetHour).")]
    public float nightLux = 200f;
    [Tooltip("Morning max lux value used at sunriseStartHour.")]
    public float morningMaxLux = 600f;
    [Tooltip("Daytime maximum lux used for day interpolation. If <= 0, morningMaxLux is used.")]
    public float sunDayMaxLux = 600f;
    [Tooltip("Sunrise start hour (inclusive)")]
    public int sunriseStartHour = 6;
    [Tooltip("Sunrise end hour (exclusive)")]
    public int sunriseEndHour = 9;
    [Tooltip("Sunset hour (start of night)")]
    public int sunsetHour = 21;

    [Header("Eclipse smoothing / caps")]
    [Tooltip("When moon/sun overlap starts, cap sun intensity to this value (small overlap).")]
    public float eclipseCapAtOverlap = 200f;
    [Tooltip("Sun intensity at perfect alignment (minimum).")]
    public float eclipseMinAtAlignment = 20f;
    [Tooltip("Smoothing speed (lux per second) used to avoid flicker when changing intensity.")]
    public float eclipseSmoothSpeed = 500f;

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

    // pending tilt increments will be applied only when moon is "facing up"
    private int _pendingTiltIncrements = 0;

    // last computed sun lux before eclipse modification
    private float _lastComputedSunLux = 0f;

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

        // fraction of day
        float dayFrac = timeOfDay.MinutesOfDay / 1440f;
        float sunAngle = dayFrac * 360f - 90f;

        // rotation calculation
        Quaternion sunRotation = CalculateRotation(sunTiltDegrees, sunAzimuthDegrees, sunAngle);

        // get current hour in 0-24 range (fractional)
        float hour = timeOfDay.MinutesOfDay / 60f;

        float sunLux;

        // Night: before sunriseStartHour OR at/after sunsetHour
        if (hour < sunriseStartHour || hour >= sunsetHour)
        {
            sunLux = nightLux;
        }
        // Sunrise window: transition from morningMaxLux at sunriseStartHour to nightLux at sunriseEndHour
        else if (hour >= sunriseStartHour && hour < sunriseEndHour)
        {
            float t = Mathf.InverseLerp(sunriseStartHour, sunriseEndHour, hour); // 0 at start, 1 at end
            // morningMaxLux at sunriseStartHour -> nightLux at sunriseEndHour
            sunLux = Mathf.Lerp(morningMaxLux, nightLux, t);
        }
        // Daytime: sunriseEndHour .. sunsetHour
        else
        {
            float dayMax = (sunDayMaxLux > 0f) ? sunDayMaxLux : morningMaxLux;
            float sunElevation = Mathf.Sin(Mathf.Deg2Rad * sunAngle);
            sunLux = Mathf.Lerp(sunMinLux, dayMax, Mathf.Clamp01((sunElevation + 1f) * 0.5f));
        }

        // store computed normal sun lux for potential eclipse adjustments
        _lastComputedSunLux = sunLux;

        // apply rotation + base intensity (may be smoothed later by ApplyEclipseXY)
        sunCycle.ApplyFromSync(sunRotation, _lastComputedSunLux);
    }

    private void UpdateMoon()
    {
        Transform mt = moonCycle.GetTransform();
        if (mt == null) return;

        // Drive moon by TIME ADVANCE (speed), not by absolute minute-of-day.
        if (timeOfDay != null)
        {
            bool timeAdvancing;
            if (Application.isPlaying)
                timeAdvancing = timeOfDay.run;
            else
                timeAdvancing = timeOfDay.run && timeOfDay.runInEditor;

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
                double advanceMinutes = (timeOfDay.minutesPerSecond / Mathf.Max(0.0001f, timeOfDay.dayLengthMultiplier)) * dt;
                double degreesPerMinute = (360.0 * (double)moonOrbitsPerDay) / 1440.0;
                savedOrbitOffsetDegrees += advanceMinutes * degreesPerMinute;
            }

            int completed = (int)System.Math.Floor(savedOrbitOffsetDegrees / 360.0);
            if (completed != lastCompletedRotations)
            {
                int newlyCompleted = completed - lastCompletedRotations;
                if (newlyCompleted > 0)
                {
                    _pendingTiltIncrements += newlyCompleted;
                }
                lastCompletedRotations = completed;

                if (cyclesBeforeReset > 0 && completed >= cyclesBeforeReset)
                {
                    savedOrbitOffsetDegrees -= cyclesBeforeReset * 360.0;
                    lastCompletedRotations = 0;
                }
            }

            float orbitAngleMod = (float)(savedOrbitOffsetDegrees % 360.0);
            Quaternion moonRotation = CalculateRotation(moonBaseTilt, moonAzimuthDegrees, orbitAngleMod);
            moonCycle.ApplyFromSync(moonRotation);

            // apply any pending tilt increments only when moon is above horizon (facing up)
            if (_pendingTiltIncrements > 0)
            {
                if (mt.position.y > 0f)
                {
                    for (int i = 0; i < _pendingTiltIncrements; ++i)
                        ApplyIncrementalMoonTilt();
                    _pendingTiltIncrements = 0;
                }
            }

            Transform t = moonCycle.GetTransform();
            if (t != null) savedMoonEuler = t.localEulerAngles;
        }
        else
        {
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
    private void ApplyIncrementalMoonTilt()
    {
        if (Random.value < chanceToSetTo90)
        {
            moonBaseTilt = 90f;
            tiltDirection = (Random.value < 0.5f) ? -1 : 1;
            return;
        }

        float target = moonBaseTilt + tiltDirection * Mathf.Abs(tiltStepDegrees);

        if (Mathf.Abs(target - 90f) <= avoidRange)
        {
            float sign = Mathf.Sign(target - 90f);
            if (Mathf.Approximately(sign, 0f)) sign = tiltDirection;
            target = 90f + sign * (avoidRange + 1f);
        }

        target = Mathf.Clamp(target, moonMinTilt, moonMaxTilt);

        if (Mathf.Approximately(target, moonBaseTilt))
        {
            tiltDirection = -tiltDirection;
            target = moonBaseTilt + tiltDirection * Mathf.Abs(tiltStepDegrees);
            target = Mathf.Clamp(target, moonMinTilt, moonMaxTilt);

            if (Mathf.Approximately(target, moonBaseTilt))
                return;
        }

        moonBaseTilt = target;
    }

    // Adjust persisted phase (degrees)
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

        // overlap fraction 0..1 (1 = perfect alignment)
        float overlapFraction = Mathf.Clamp01(1f - (dist / Mathf.Max(0.0001f, eclipseAngleThreshold)));

        var sunLight = sunCycle.GetLight();
        var moonLight = moonCycle.GetLight();

        // compute cap: small overlap -> eclipseCapAtOverlap (e.g. 200), perfect -> eclipseMinAtAlignment (e.g. 20)
        float cap = Mathf.Lerp(eclipseCapAtOverlap, eclipseMinAtAlignment, overlapFraction);

        // target sun lux is original computed value but capped by 'cap'
        float targetSunLux = Mathf.Min(_lastComputedSunLux, cap);

        // smoothing delta time (handle editor mode safely)
        float dt;
#if UNITY_EDITOR
        dt = Application.isPlaying ? Time.deltaTime : (float)(EditorApplication.timeSinceStartup - editorPrevTime);
#else
        dt = Time.deltaTime;
#endif
        dt = Mathf.Max(0f, dt);

        if (sunLight != null)
        {
            // move current intensity smoothly toward target to avoid flicker
            sunLight.intensity = Mathf.MoveTowards(sunLight.intensity, targetSunLux, eclipseSmoothSpeed * dt);
        }

        if (moonLight != null)
        {
            // keep moon intensity behavior similar to previous implementation: reduce if overlap
            float targetMoon = Mathf.Lerp(baseMoonIntensity, eclipseMoonMaxIntensity, overlapFraction);
            moonLight.intensity = Mathf.MoveTowards(moonLight.intensity, targetMoon, eclipseSmoothSpeed * dt);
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