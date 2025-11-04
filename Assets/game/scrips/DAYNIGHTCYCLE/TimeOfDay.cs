using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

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

    [Header("Editor / Play Mode")]
    [Tooltip("When true the time will advance while editing (Edit mode). When false time only advances during Play mode.")]
    public bool runInEditor = false;

    private int minutesOfDay = 720;
    private double minuteAccumulator = 0.0;

    // editor time tracking (used only when runInEditor == true)
#if UNITY_EDITOR
    private double editorPrevTime = 0.0;
#endif

    public int MinutesOfDay => minutesOfDay;
    public float SunAngle => (minutesOfDay / 1440f) * 360f - 90f; // -90 = sunrise

    private void OnValidate()
    {
        // keep inspector changes reflected while editing
        minutesOfDay = Mathf.Clamp(timeOfDay, 0, 1439);
        minuteAccumulator = 0.0;

#if UNITY_EDITOR
        // initialize editor timer so first delta isn't huge
        editorPrevTime = EditorApplication.timeSinceStartup;
#endif
    }

    private void Awake()
    {
        // ensure runtime state matches inspector when entering Play
        minutesOfDay = Mathf.Clamp(timeOfDay, 0, 1439);
        minuteAccumulator = 0.0;

#if UNITY_EDITOR
        editorPrevTime = EditorApplication.timeSinceStartup;
#endif
    }

    private void Update()
    {
        // decide whether we should advance time this frame
        bool shouldAdvance;
        if (Application.isPlaying)
            shouldAdvance = true;
        else
            shouldAdvance = runInEditor;

        if (!shouldAdvance)
        {
            // keep minutesOfDay synced to inspector value while paused/stopped
            minutesOfDay = Mathf.Clamp(timeOfDay, 0, 1439);
            return;
        }

        float dt;
        if (Application.isPlaying)
        {
            dt = Time.deltaTime;
        }
        else
        {
            // in editor mode use EditorApplication.timeSinceStartup for a reliable delta
#if UNITY_EDITOR
            dt = (float)(EditorApplication.timeSinceStartup - editorPrevTime);
            editorPrevTime = EditorApplication.timeSinceStartup;
#else
            dt = 0f;
#endif
        }

        if (!run)
        {
            minutesOfDay = Mathf.Clamp(timeOfDay, 0, 1439);
            return;
        }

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

    // Optional helper to set time at runtime or from editor scripts
    public void SetTimeMinutes(int minutes, bool updateInspector = true)
    {
        minutes = Mathf.Clamp(minutes, 0, 1439);
        minutesOfDay = minutes;
        minuteAccumulator = 0.0;
        if (updateInspector) timeOfDay = minutes;
    }
}