using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[AddComponentMenu("Environment/Content/Content Manager (Runtime)")]
public class ContentManager : MonoBehaviour
{
    [Serializable]
    public class ContentCluster
    {
        public Vector2 center;
        public float radius = 2000f;
        public string label = "ContentHex";
        public bool isIsland = false;
    }

    [Tooltip("When true spawn exactly one content hex (no islands, no jagged noise)")]
    public bool spawnSingleContent = true;
    [Tooltip("Maximum radial offset (meters) from generation center for the single content")]
    public float singleContentMaxOffset = 1000f;
    [Tooltip("Radius (meters) for the single content hex")]
    public float singleContentRadiusMeters = 2000f;
    [Tooltip("Smooth falloff band fraction of radius (0..1)")]
    [Range(0f, 0.5f)] public float falloffFraction = 0.15f;

    [Header("Curved hex options (optional)")]
    [Range(-1f, 1f)] public float hexSideCurveFraction = 0f;
    [Range(1, 32)] public int hexEdgeSegments = 8;

    [NonSerialized] public List<ContentCluster> contentClusters = new List<ContentCluster>();

    // persistent origin/seed
    public Vector2 savedOrigin = Vector2.zero;
    public int savedSeed = 0;

    static ContentManager instance;
    public static ContentManager Instance => instance;

    void Awake() => instance = this;

    void Start()
    {
        if (savedSeed == 0) savedSeed = Environment.TickCount;
        if (savedOrigin == Vector2.zero && Camera.main != null)
            savedOrigin = new Vector2(Camera.main.transform.position.x, Camera.main.transform.position.z);

        if (spawnSingleContent && (contentClusters == null || contentClusters.Count == 0))
            SpawnSingleContent();
    }

    // Spawn a single content hex within singleContentMaxOffset of savedOrigin.
    public void SpawnSingleContent()
    {
        if (contentClusters == null) contentClusters = new List<ContentCluster>();
        contentClusters.Clear();
        var rng = new System.Random(savedSeed ^ unchecked((int)0x9E3779B9));
        double ang = rng.NextDouble() * Math.PI * 2.0;
        float r = (float)rng.NextDouble() * singleContentMaxOffset;
        Vector2 pos = new Vector2(savedOrigin.x + Mathf.Cos((float)ang) * r, savedOrigin.y + Mathf.Sin((float)ang) * r);

        contentClusters.Add(new ContentCluster()
        {
            center = pos,
            radius = singleContentRadiusMeters,
            label = "SingleContentHex",
            isIsland = false
        });
    }

    // Public API: evaluate content mask at world X,Z — 1.0 inside hex, smooth falloff outside, 0 outside band.
    public float GetContentMaskAtWorld(float wx, float wz)
    {
        if (contentClusters == null || contentClusters.Count == 0) return 0f;
        var c = contentClusters[0];
        if (Mathf.Approximately(hexSideCurveFraction, 0f))
        {
            float signed = HexSignedDistance(wx - c.center.x, wz - c.center.y, c.radius);
            if (signed <= 0f) return 1f;
            float band = Mathf.Max(1f, c.radius * falloffFraction);
            float t = Mathf.Clamp01(1f - (signed / band));
            return Mathf.SmoothStep(0f, 1f, t);
        }
        else
        {
            var poly = BuildCurvedHexPolyline(c.center, c.radius, hexSideCurveFraction, hexEdgeSegments);
            float signed = SignedDistanceToPolyline(new Vector2(wx, wz), poly);
            if (signed <= 0f) return 1f;
            float band = Mathf.Max(1f, c.radius * falloffFraction);
            float t = Mathf.Clamp01(1f - (signed / band));
            return Mathf.SmoothStep(0f, 1f, t);
        }
    }

    // Build a float[,] sampled content mask (center, meters, resolution)
    public float[,] BuildContentMaskGrid(Vector2 center, float meters, int px)
    {
        int clampedPx = Mathf.Clamp(px, 2, 2048);
        float[,] mask = new float[clampedPx, clampedPx];
        float half = Mathf.Max(1f, meters) * 0.5f;
        float step = (half * 2f) / (clampedPx - 1);
        float startX = center.x - half;
        float startZ = center.y - half;

        for (int z = 0; z < clampedPx; z++)
        {
            float wz = startZ + z * step;
            for (int x = 0; x < clampedPx; x++)
            {
                float wx = startX + x * step;
                mask[x, z] = Mathf.Clamp01(GetContentMaskAtWorld(wx, wz));
            }
        }
        return mask;
    }

    public Texture2D CreateMaskTexture(float[,] mask)
    {
        if (mask == null) return null;
        int w = mask.GetLength(0);
        int h = mask.GetLength(1);
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color[] cols = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                cols[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(mask[x, y]));

        tex.SetPixels(cols);
        tex.Apply();
        return tex;
    }

#if UNITY_EDITOR
    // Save mask PNG (editor helper)
    public void SaveMaskTextureToPNG(Texture2D tex, string relativePathUnderAssets)
    {
        if (tex == null) return;
        try
        {
            byte[] png = tex.EncodeToPNG();
            string full = Path.Combine(Application.dataPath, "..", relativePathUnderAssets).Replace("\\", "/");
            File.WriteAllBytes(full, png);
            UnityEditor.AssetDatabase.Refresh();
            Debug.Log($"Saved mask PNG to: {full}");
        }
        catch (Exception ex) { Debug.LogError($"Failed to save mask PNG: {ex}"); }
    }
#endif

    // --- helpers: hex / curved hex SDF and poly builders ---

    // Regular hex poly (verts per side = segmentsPerEdge default 1 -> 6 verts)
    public List<Vector2> BuildCurvedHexPolyline(Vector2 center, float radius, float sideCurveFrac, int segmentsPerEdge)
    {
        var pts = new List<Vector2>(6 * Mathf.Max(1, segmentsPerEdge));
        Vector2[] verts = new Vector2[6];
        for (int k = 0; k < 6; k++)
        {
            float a = (k / 6f) * Mathf.PI * 2f;
            verts[k] = new Vector2(center.x + Mathf.Cos(a) * radius, center.y + Mathf.Sin(a) * radius);
        }

        for (int e = 0; e < 6; e++)
        {
            Vector2 v0 = verts[e];
            Vector2 v1 = verts[(e + 1) % 6];
            Vector2 mid = 0.5f * (v0 + v1);
            Vector2 outDir = (mid - center);
            float len = outDir.magnitude;
            Vector2 normal = len > 1e-6f ? (outDir / len) : new Vector2(1f, 0f);
            float offset = sideCurveFrac * radius;
            Vector2 control = mid + normal * offset;

            int seg = Mathf.Max(1, segmentsPerEdge);
            for (int s = 0; s < seg; s++)
            {
                float t = s / (float)seg;
                float omt = 1f - t;
                Vector2 p = omt * omt * v0 + 2f * omt * t * control + t * t * v1;
                pts.Add(p);
            }
        }
        return pts;
    }

    static bool PointInPolygon(Vector2 p, List<Vector2> poly)
    {
        bool inside = false;
        int j = poly.Count - 1;
        for (int i = 0; i < poly.Count; j = i++)
        {
            Vector2 pi = poly[i], pj = poly[j];
            if (((pi.y > p.y) != (pj.y > p.y)) &&
                (p.x < (pj.x - pi.x) * (p.y - pi.y) / (pj.y - pi.y + 1e-12f) + pi.x))
                inside = !inside;
        }
        return inside;
    }

    static float DistancePointSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a, ap = p - a;
        float ab2 = Vector2.Dot(ab, ab);
        float t = ab2 > 1e-12f ? Mathf.Clamp01(Vector2.Dot(ap, ab) / ab2) : 0f;
        Vector2 proj = a + ab * t;
        return Vector2.Distance(p, proj);
    }

    static float SignedDistanceToPolyline(Vector2 p, List<Vector2> poly)
    {
        if (poly == null || poly.Count < 2) return float.MaxValue;
        float minD = float.MaxValue;
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
            float d = DistancePointSegment(p, a, b);
            if (d < minD) minD = d;
        }
        bool inside = PointInPolygon(p, poly);
        return inside ? -minD : minD;
    }

    // Hex SDF (negative inside, positive outside)
    static float HexSignedDistance(float x, float y, float radius)
    {
        float kx = -0.5f;
        float ky = 0.8660254037844386f; // sqrt(3)/2

        float px = Mathf.Abs(x);
        float py = Mathf.Abs(y);

        float dot = px * kx + py * ky;
        if (dot < 0.0f)
        {
            px -= 2f * dot * kx;
            py -= 2f * dot * ky;
            px = Mathf.Abs(px);
            py = Mathf.Abs(py);
        }

        float qx = Mathf.Clamp(px, -radius, radius);
        float qy = radius;

        float dx = px - qx;
        float dy = py - qy;
        float len = Mathf.Sqrt(dx * dx + dy * dy);
        return len * Mathf.Sign(py - qy);
    }

    // convenience static
    public static float GetContentMaskAtWorldStatic(float wx, float wz) => Instance == null ? 0f : Instance.GetContentMaskAtWorld(wx, wz);
}

#if UNITY_EDITOR
[ExecuteAlways]
[AddComponentMenu("Environment/Editor Gizmos/Content Mask Gizmo")]
public class ContentMaskGizmo : MonoBehaviour
{
    // The gizmo sits in the same file as ContentManager. It auto-finds the manager if unset.
    public ContentManager contentManager; // optional, auto-find
    public bool drawAlways = false;

    [Header("Visuals")]
    public bool showFill = true;
    public Color fillColor = new Color(0f, 1f, 0f, 0.45f);    // editable green fill
    public bool showOutline = true;
    public Color outlineColor = new Color(1f, 0f, 0f, 0.95f);  // editable outline (default red)
    public float outlineWidth = 2f;
    public bool showCenters = true;
    public Color centerColor = new Color(0f, 1f, 0f, 1f);       // editable center color
    public float visualY = 60f;                                // fixed Y for visuals

    void Reset()
    {
        if (contentManager == null) contentManager = FindObjectOfType<ContentManager>();
    }

    void OnEnable() => EditorApplication.update += EditorUpdate;
    void OnDisable() => EditorApplication.update -= EditorUpdate;
    void EditorUpdate() => SceneView.RepaintAll();

    void OnDrawGizmos()
    {
        if (!drawAlways && !Selection.Contains(gameObject)) return;
        DrawContentHexes();
    }

    void OnDrawGizmosSelected() => DrawContentHexes();

    // Draw regular hexagon masks at visualY using ContentManager.contentClusters
    void DrawContentHexes()
    {
        if (contentManager == null) contentManager = FindObjectOfType<ContentManager>();
        if (contentManager == null || contentManager.contentClusters == null) return;

        Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;

        foreach (var c in contentManager.contentClusters)
        {
            var poly = BuildHexPoly(c.center, c.radius, 6);

            var pts = new List<Vector3>(poly.Count);
            foreach (var p in poly) pts.Add(new Vector3(p.x, visualY, p.y));

            if (showFill && fillColor.a > 0f)
            {
                Handles.color = fillColor;
                Handles.DrawAAConvexPolygon(pts.ToArray());
            }

            if (showOutline && pts.Count > 1)
            {
                var outline = new List<Vector3>(pts);
                outline.Add(pts[0]); // close loop
                Handles.color = outlineColor;
                Handles.DrawAAPolyLine(outlineWidth, outline.ToArray());
            }

            if (showCenters)
            {
                Handles.color = centerColor;
                Handles.SphereHandleCap(0, new Vector3(c.center.x, visualY + 0.02f, c.center.y), Quaternion.identity, 0.5f, EventType.Repaint);
            }
        }
    }

    static List<Vector2> BuildHexPoly(Vector2 center, float radius, int verts = 6)
    {
        var outPts = new List<Vector2>(verts);
        for (int i = 0; i < verts; i++)
        {
            float a = (i / (float)verts) * Mathf.PI * 2f;
            outPts.Add(new Vector2(center.x + Mathf.Cos(a) * radius, center.y + Mathf.Sin(a) * radius));
        }
        return outPts;
    }
}
#endif