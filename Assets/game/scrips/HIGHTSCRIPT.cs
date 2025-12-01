using System;
using System.Collections.Generic;
using UnityEngine;

[AddComponentMenu("Environment/Hit Generator/Selectable Height Script (Simple HIGHTSCRIPT)")]
public class HIGHTSCRIPT : MonoBehaviour, IHitGenerator
{
    [Header("Raise settings")]
    [Tooltip("Target absolute height (meters) for all terrain inside the content mask")]
    public float targetHeight = 60f;

    [Tooltip("Base slope angle in degrees used outside the mask (gentle decline).")]
    [Range(0f, 45f)]
    public float slopeAngleDeg = 1f;

    [Tooltip("Extra outer blend fraction (0..1) of cluster radius used to fade the raise outside the radius")]
    [Range(0f, 1f)]
    public float outerBlendFraction = 0.4f;

    // Reflection-visible fields used by the gizmo preview / spawner (kept as fields for reflection)
    [NonSerialized] public float[,] lastHeights;
    [NonSerialized] public float[,] lastContentMask;
    [NonSerialized] public Vector2 lastSampleCenter = Vector2.zero;

    // small gizmo defaults (used when spawner requests)
    public int gizmoSamplePx = 33;
    public float gizmoSampleMeters = 2000f;

    // state toggles (reflectable)
    public bool selectedBySpawner = false;
    public bool showGizmos = true;

    void Reset()
    {
        gizmoSamplePx = Mathf.Max(3, gizmoSamplePx);
        gizmoSampleMeters = Mathf.Max(1f, gizmoSampleMeters);
    }

    // Explicit interface property implementations (forward to fields) so HIGHTSCRIPT still exposes fields for reflection
    float[,] IHitGenerator.lastHeights => lastHeights;
    float[,] IHitGenerator.lastContentMask => lastContentMask;
    Vector2 IHitGenerator.lastSampleCenter => lastSampleCenter;
    int IHitGenerator.gizmoSamplePx => gizmoSamplePx;
    float IHitGenerator.gizmoSampleMeters => gizmoSampleMeters;
    bool IHitGenerator.selectedBySpawner { get => selectedBySpawner; set => selectedBySpawner = value; }
    bool IHitGenerator.showGizmos { get => showGizmos; set => showGizmos = value; }

    // Compute height from local cluster data only (no calls to worldTERINGEN.SampleHeightWorld or GetContentMaskAtWorldStatic).
    // This avoids recursion and lets us produce jagged, non-circular falloff and discrete slope bands that blend smoothly.
    public float ComputeMetersAtWorld(float wx, float wz)
    {
        var sp = worldTERINGEN.Instance;
        if (sp == null || sp.contentClusters == null || sp.contentClusters.Count == 0)
            return 0f;

        // Compute content mask (0..1) locally using same contribution model as worldTERINGEN (but without sampling terrain height).
        float maskSum = 0f;
        for (int i = 0; i < sp.contentClusters.Count; i++)
        {
            var c = sp.contentClusters[i];
            float dx = wx - c.center.x;
            float dz = wz - c.center.y;
            float d = Mathf.Sqrt(dx * dx + dz * dz);

            if (d > c.radius * 1.2f) continue;

            float nd = Mathf.Clamp01(d / c.radius);
            float baseFall = 1f - nd;
            float px = (wx + c.noiseOffset) * sp.contentNoiseScale;
            float pz = (wz + c.noiseOffset) * sp.contentNoiseScale;
            float noise = Mathf.PerlinNoise(px, pz) * 2f - 1f;
            float jagged = Mathf.Lerp(0.6f, 1.1f, (noise + 1f) * 0.5f);
            float contrib = baseFall * jagged;
            contrib *= Mathf.SmoothStep(0f, 1f, 1f - nd);

            maskSum += contrib;
            if (maskSum >= 1f) { maskSum = 1f; break; }
        }

        // Any non-zero mask -> treat as content interior and force to targetHeight
        if (maskSum > 0f)
            return targetHeight;

        // Outside content: compute contributions from clusters with jagged local radius and distance-dependent slope bands
        float bestHeight = float.MinValue;

        // parameters for slope banding and far-field max
        const float MAX_SLOPE_DEG = 60f;     // maximum steepness far away
        const float MAX_DISTANCE_MULT = 6f;  // distance multiplier of radius to reach far-field

        // band thresholds (normalized beyond radius) and corresponding angle steps
        float[] bandThresholds = new float[] { 0.05f, 0.15f, 0.3f, 0.5f, 0.8f, 1.2f, 1.8f, 2.5f };
        float[] bandAngles = new float[] { 1f, 2f, 3f, 10f, 20f, 30f, 40f, 50f, MAX_SLOPE_DEG };

        for (int i = 0; i < sp.contentClusters.Count; i++)
        {
            var c = sp.contentClusters[i];
            float dx = wx - c.center.x;
            float dz = wz - c.center.y;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            float r = c.radius;

            // derive jagged local radius using same noise used for mask outline
            float nx = (c.center.x + Mathf.Cos(Mathf.Atan2(dz, dx)) * r + c.noiseOffset) * sp.contentNoiseScale; // direction-dependent but safe
            float nz = (c.center.y + Mathf.Sin(Mathf.Atan2(dz, dx)) * r + c.noiseOffset) * sp.contentNoiseScale;
            // fallback: simple noise sample at point to keep shape jagged
            float noiseSample = Mathf.PerlinNoise((wx + c.noiseOffset) * sp.contentNoiseScale, (wz + c.noiseOffset) * sp.contentNoiseScale);
            float radiusMul = Mathf.Lerp(0.65f, 1.25f, noiseSample);
            float rLocal = r * radiusMul;

            // if point inside jagged local radius, it would have been caught by maskSum above, but keep check
            if (d <= rLocal)
            {
                bestHeight = Mathf.Max(bestHeight, targetHeight);
                continue;
            }

            float distanceBeyond = d - rLocal;

            // outer blend band (soften near edge)
            if (outerBlendFraction > 0f)
            {
                float blendBand = rLocal * outerBlendFraction;
                if (distanceBeyond < blendBand && blendBand > 0f)
                {
                    // reduce effective distanceBeyond near the edge
                    distanceBeyond *= (distanceBeyond / blendBand);
                }
            }

            // normalized beyond for band selection
            float normBeyond = Mathf.Clamp01(distanceBeyond / (rLocal * MAX_DISTANCE_MULT));

            // pick interpolated angle from bandAngles using bandThresholds
            float angleDeg = bandAngles[bandAngles.Length - 1]; // default max
            float prevThresh = 0f;
            float prevAngle = bandAngles[0];
            for (int b = 0; b < bandThresholds.Length; b++)
            {
                float thresh = bandThresholds[b];
                float nextAngle = bandAngles[b + 1];
                if (normBeyond <= thresh)
                {
                    // smooth interp between prevAngle and nextAngle over [prevThresh..thresh]
                    float t = Mathf.InverseLerp(prevThresh, thresh, normBeyond);
                    angleDeg = Mathf.Lerp(prevAngle, nextAngle, Mathf.SmoothStep(0f, 1f, t));
                    break;
                }
                prevThresh = thresh;
                prevAngle = nextAngle;
            }
            // If normBeyond is greater than last threshold, angleDeg remains max.

            float angleRad = Mathf.Deg2Rad * Mathf.Max(0f, angleDeg);
            float slopeFactor = Mathf.Tan(angleRad);

            float drop = distanceBeyond * slopeFactor;
            float h = targetHeight - drop;

            // blend towards ocean baseline smoothly (don't go below zero)
            h = Mathf.Max(0f, h);

            bestHeight = Mathf.Max(bestHeight, h);
        }

        if (bestHeight == float.MinValue)
            return 0f;

        // final clamp
        return Mathf.Clamp(bestHeight, 0f, targetHeight);
    }

    // Fill sample arrays for the gizmo preview. center in world-space, px = resolution, meters = area size.
    public void SampleArea(Vector2 center, int px, float meters)
    {
        px = Mathf.Max(3, px);
        lastSampleCenter = center;
        lastHeights = new float[px, px];
        lastContentMask = new float[px, px];

        float half = meters * 0.5f;
        float step = meters / (px - 1);
        float startX = center.x - half;
        float startZ = center.y - half;

        var sp = worldTERINGEN.Instance;

        for (int z = 0; z < px; z++)
        {
            float wz = startZ + z * step;
            for (int x = 0; x < px; x++)
            {
                float wx = startX + x * step;

                // compute content mask locally
                float mask = 0f;
                if (sp != null && sp.contentClusters != null)
                {
                    for (int i = 0; i < sp.contentClusters.Count; i++)
                    {
                        var c = sp.contentClusters[i];
                        float dx = wx - c.center.x;
                        float dz = wz - c.center.y;
                        float d = Mathf.Sqrt(dx * dx + dz * dz);
                        if (d > c.radius * 1.2f) continue;
                        float nd = Mathf.Clamp01(d / c.radius);
                        float baseFall = 1f - nd;
                        float pxn = (wx + c.noiseOffset) * sp.contentNoiseScale;
                        float pzn = (wz + c.noiseOffset) * sp.contentNoiseScale;
                        float noise = Mathf.PerlinNoise(pxn, pzn) * 2f - 1f;
                        float jagged = Mathf.Lerp(0.6f, 1.1f, (noise + 1f) * 0.5f);
                        float contrib = baseFall * jagged;
                        contrib *= Mathf.SmoothStep(0f, 1f, 1f - nd);
                        mask += contrib;
                        if (mask >= 1f) { mask = 1f; break; }
                    }
                    mask = Mathf.Clamp01(mask);
                }

                lastContentMask[x, z] = mask;
                lastHeights[x, z] = ComputeMetersAtWorld(wx, wz);
            }
        }
    }
}