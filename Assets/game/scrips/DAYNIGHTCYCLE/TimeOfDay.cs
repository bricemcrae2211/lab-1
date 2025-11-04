using UnityEngine;

[ExecuteAlways]
[AddComponentMenu("Environment/DayNight Cycle - Time Of Day")]
public class TimeOfDay : MonoBehaviour
{
    [Header("Time Settings")]
    [Range(0, 1439)]
    public int timeOfDay = 720; // default noon

    [Header("Day Speed")]
    public bool run = true;
    public float minutesPerSecond = 1f;

    [Header("Day Length")]
    [Range(0.1f, 10f)]
    public float dayLengthMultiplier = 1f;

    private int minutesOfDay = 720;
    private double minuteAccumulator = 0.0;

    public int MinutesOfDay => minutesOfDay;
    public float SunAngle => (minutesOfDay / 1440f) * 360f - 90f; // -90 = sunrise

    private void OnValidate()
    {
        minutesOfDay = Mathf.Clamp(timeOfDay, 0, 1439);
        minuteAccumulator = 0.0;
    }

    private void Update()
    {
        if (!run)
        {
            minutesOfDay = Mathf.Clamp(timeOfDay, 0, 1439);
            return;
        }

        double dt = Application.isPlaying ? Time.deltaTime : Time.unscaledDeltaTime;
        double advance = (minutesPerSecond / Mathf.Max(0.0001f, dayLengthMultiplier)) * dt;

        minuteAccumulator += advance;
        int delta = (int)minuteAccumulator;
        if (delta != 0)
        {
            minuteAccumulator -= delta;
            minutesOfDay = (minutesOfDay + delta) % 1440;
            if (minutesOfDay < 0) minutesOfDay += 1440;
            timeOfDay = minutesOfDay;
        }
    }
}
