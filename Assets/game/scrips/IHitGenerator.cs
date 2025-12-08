using UnityEngine;

public interface IHitGenerator
{
    // reflection-visible caches / helpers
    float[,] lastHeights { get; }
    float[,] lastContentMask { get; }
    Vector2 lastSampleCenter { get; }

    // gizmo sampling helpers
    int gizmoSamplePx { get; }
    float gizmoSampleMeters { get; }

    // flags
    bool selectedBySpawner { get; set; }
    bool showGizmos { get; set; }

    // runtime methods
    float ComputeMetersAtWorld(float wx, float wz);
    void SampleArea(Vector2 center, int px, float meters);
}