using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Utility helpers used by gizmo + hit generator code.
public static class GeometryUtils
{
    // Convex hull (monotone chain) over 2D points - returns vertices in CCW order.
    public static List<Vector2> ConvexHull(List<Vector2> pts)
    {
        if (pts == null || pts.Count < 3) return new List<Vector2>();
        var a = new List<Vector2>(pts);
        a.Sort((u, v) => { int c = u.x.CompareTo(v.x); return c != 0 ? c : u.y.CompareTo(v.y); });

        var lower = new List<Vector2>();
        foreach (var p in a)
        {
            while (lower.Count >= 2)
            {
                var q = lower[lower.Count - 2];
                var r = lower[lower.Count - 1];
                float cross = (r.x - q.x) * (p.y - q.y) - (r.y - q.y) * (p.x - q.x);
                if (cross <= 0f) lower.RemoveAt(lower.Count - 1);
                else break;
            }
            lower.Add(p);
        }

        var upper = new List<Vector2>();
        for (int i = a.Count - 1; i >= 0; i--)
        {
            var p = a[i];
            while (upper.Count >= 2)
            {
                var q = upper[upper.Count - 2];
                var r = upper[upper.Count - 1];
                float cross = (r.x - q.x) * (p.y - q.y) - (r.y - q.y) * (p.x - q.x);
                if (cross <= 0f) upper.RemoveAt(upper.Count - 1);
                else break;
            }
            upper.Add(p);
        }

        if (lower.Count == 0) return new List<Vector2>();
        lower.RemoveAt(lower.Count - 1);
        upper.RemoveAt(upper.Count - 1);
        lower.AddRange(upper);
        return lower;
    }

    // Draw a simple segmented circle at world-space center (y included)
    // Usage: GeometryUtils.DrawCircle(center, radius, segments);
    public static void DrawCircle(Vector3 center3, float radius, int segments)
    {
        if (segments < 4) segments = 4;
        Vector3 prev = new Vector3(center3.x + Mathf.Cos(0f) * radius, center3.y, center3.z + Mathf.Sin(0f) * radius);
        for (int i = 1; i <= segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            Vector3 cur = new Vector3(center3.x + Mathf.Cos(a) * radius, center3.y, center3.z + Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, cur);
            prev = cur;
        }
    }

    // Point-in-polygon using ray crossing. Accepts any IList (Vector2 elements).
    // Returns true if point is inside poly (non-zero winding / odd crossings).
    public static bool PointInPolygon(Vector2 p, IList poly)
    {
        if (poly == null || poly.Count < 3) return false;
        bool inside = false;
        int j = poly.Count - 1;
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 pi = (Vector2)poly[i];
            Vector2 pj = (Vector2)poly[j];
            // test edge (pj -> pi) against horizontal ray at p.y
            if (((pi.y > p.y) != (pj.y > p.y)))
            {
                float xInt = (pj.x - pi.x) * (p.y - pi.y) / (pj.y - pi.y + 0f) + pi.x;
                if (p.x < xInt) inside = !inside;
            }
            j = i;
        }
        return inside;
    }
}