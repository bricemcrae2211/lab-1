using UnityEngine;

/// <summary>
/// TerrainMeshPlacement (core) — outward / unit-cube builder is enabled here.
/// Sloped/topless filler implementation remains in TerrainMeshPlacement.Sloped.cs.
/// </summary>
static partial class TerrainMeshPlacement
{
    // Cached outward cube meshes (unit cube centered at origin, size 1)
    static Mesh s_outwardCubeWithTop;
    static Mesh s_outwardCubeNoTop;

    public static Mesh GetOutwardCubeMesh() => GetOutwardCubeMesh(includeTop: true);

    // includeTop == true: classic cube with top at +0.5 / bottom at -0.5
    // includeTop == false: topless variant (top at 0.0, bottom at -1.0)
    public static Mesh GetOutwardCubeMesh(bool includeTop)
    {
        if (includeTop)
        {
            if (s_outwardCubeWithTop != null) return s_outwardCubeWithTop;
        }
        else
        {
            if (s_outwardCubeNoTop != null) return s_outwardCubeNoTop;
        }

        float topY, bottomY;
        bool drawTopFace;

        if (includeTop)
        {
            topY = +0.5f;
            bottomY = -0.5f;
            drawTopFace = true;
        }
        else
        {
            topY = 0.0f;
            bottomY = -1.0f;
            drawTopFace = false;
        }

        const float hx = 0.5f;
        const float hz = 0.5f;

        var v = new System.Collections.Generic.List<Vector3>();
        var n = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>();
        var t = new System.Collections.Generic.List<int>();

        void AddFace(Vector3 nrm, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int q = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            n.Add(nrm); n.Add(nrm); n.Add(nrm); n.Add(nrm);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
            t.Add(q + 0); t.Add(q + 1); t.Add(q + 2);
            t.Add(q + 0); t.Add(q + 2); t.Add(q + 3);
        }

        AddFace(Vector3.forward,
            new Vector3(-hx, bottomY, +hz),
            new Vector3(+hx, bottomY, +hz),
            new Vector3(+hx, topY, +hz),
            new Vector3(-hx, topY, +hz));

        AddFace(Vector3.back,
            new Vector3(+hx, bottomY, -hz),
            new Vector3(-hx, bottomY, -hz),
            new Vector3(-hx, topY, -hz),
            new Vector3(+hx, topY, -hz));

        AddFace(Vector3.left,
            new Vector3(-hx, bottomY, -hz),
            new Vector3(-hx, bottomY, +hz),
            new Vector3(-hx, topY, +hz),
            new Vector3(-hx, topY, -hz));

        AddFace(Vector3.right,
            new Vector3(+hx, bottomY, +hz),
            new Vector3(+hx, bottomY, -hz),
            new Vector3(+hx, topY, -hz),
            new Vector3(+hx, topY, +hz));

        if (drawTopFace)
        {
            AddFace(Vector3.up,
                new Vector3(-hx, topY, +hz),
                new Vector3(+hx, topY, +hz),
                new Vector3(+hx, topY, -hz),
                new Vector3(-hx, topY, -hz));
        }

        AddFace(Vector3.down,
            new Vector3(-hx, bottomY, -hz),
            new Vector3(+hx, bottomY, -hz),
            new Vector3(+hx, bottomY, +hz),
            new Vector3(-hx, bottomY, +hz));

        var mesh = new Mesh { name = includeTop ? "OutwardCube_WithTop" : "OutwardCube_NoTop" };
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();

        if (includeTop) s_outwardCubeWithTop = mesh;
        else s_outwardCubeNoTop = mesh;

        return mesh;
    }

    // Public helper
    public static Mesh GetUnitCube() => GetOutwardCubeMesh(true);
}