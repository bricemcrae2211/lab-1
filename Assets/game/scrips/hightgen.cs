
using System;
using UnityEngine;

// Lightweight height generator compatible with worldTERINGEN OptionalH reflection wrapper.
// Provides ComputeMetersAtWorld(float, float), SampleArea(Vector2, int, float) and a few fields
// (lastHeights, lastSampleCenter) used by gizmo caching in your editor code.
[AddComponentMenu("Environment/Height Generator (HIGHTSCRIPT)")]
public class HIGHTSCRIPT : MonoBehaviour
{
    [Header("Generator settings")]
    public int seed = 1337;
    public float verticalScale = 60f;
    public float noiseScale = 0.0015f;

    [Header("Gizmo helpers (OptionalH expects these fields)")]
    public int gizmoSamplePx = 33;
    public float gizmoSampleMeters = 2000f;
    public bool showGizmos = true;

    // cache exported for editor gizmo use
    public float[,] lastHeights;
    public float[,] lastContentMask;
    public Vector2 lastSampleCenter;

    // flag touched by worldTERINGEN via OptionalH
    public bool selectedBySpawner = false;

    // Deterministic perlin-based height in meters
    public float ComputeMetersAtWorld(float wx, float wz)
    {
        float nx = (wx + seed) * noiseScale;
        float nz = (wz + seed) * noiseScale;
        float n = Mathf.PerlinNoise(nx, nz);
        // add a second octave for variety
        float n2 = Mathf.PerlinNoise(nx * 2.3f + 17.1f, nz * 2.3f + 99.3f) * 0.5f;
        float height = (n * 0.75f + n2 * 0.25f) * verticalScale;
        return height;
    }

    // Fill a cached height grid centered at 'center' with px x px samples over 'meters' span.
    // OptionalH.SampleArea will call this via reflection; worldgen gizmo will read lastHeights.
    public void SampleArea(Vector2 center, int px, float meters)
    {
        if (px <= 0) return;
        lastSampleCenter = center;
        lastHeights = new float[px, px];
        float half = meters * 0.5f;
        float step = meters / (px - 1);
        float startX = center.x - half;
        float startZ = center.y - half;
        for (int z = 0; z < px; z++)
        {
            float wz = startZ + z * step;
            for (int x = 0; x < px; x++)
            {
                float wx = startX + x * step;
                lastHeights[x, z] = ComputeMetersAtWorld(wx, wz);
            }
        }
        // lastContentMask left null (not used by this simple generator)
    }

    // Called by worldTERINGEN OptionalH when the spawner becomes active/inactive
    public void SetSelectedBySpawner(bool on)
    {
        selectedBySpawner = on;
    }
}