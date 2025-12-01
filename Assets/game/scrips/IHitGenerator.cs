using UnityEngine;

/// <summary>
/// Interface for optional height generators used by worldTERINGEN and gizmo code.
/// Implement this if you want strong-typing; HIGHTSCRIPT keeps its public fields for reflection compatibility.
/// </summary>
public interface IHitGenerator
{
    float ComputeMetersAtWorld(float wx, float wz);
    void SampleArea(Vector2 center, int px, float meters);

    // Reflection-friendly backing fields are kept in HIGHTSCRIPT, but expose read access here:
    float[,] lastHeights { get; }
    float[,] lastContentMask { get; }
    Vector2 lastSampleCenter { get; }

    int gizmoSamplePx { get; }
    float gizmoSampleMeters { get; }

    bool selectedBySpawner { get; set; }
    bool showGizmos { get; set; }
}