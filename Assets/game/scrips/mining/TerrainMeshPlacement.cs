using UnityEngine;

static class TerrainMeshPlacement
{
    // Cached outward cube meshes (unit cube centered at origin, size 1)
    static Mesh s_outwardCubeWithTop;
    static Mesh s_outwardCubeNoTop;

    public static Mesh GetOutwardCubeMesh() => GetOutwardCubeMesh(includeTop: true);

    // includeTop == true: classic cube with top at +0.5 / bottom at -0.5
    // includeTop == false: topless variant (top at 0.0, bottom at -1.0) — kept for compatibility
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

        // parameters for the two variants
        float topY, bottomY;
        bool drawTopFace;

        if (includeTop)
        {
            // classic centered cube [-0.5, +0.5]
            topY = +0.5f;
            bottomY = -0.5f;
            drawTopFace = true;
        }
        else
        {
            // topless variant: top at 0, bottom at -1
            topY = 0.0f;
            bottomY = -1.0f;
            drawTopFace = false;
        }

        // x/z extents remain +/-0.5 to preserve scaling behavior via transform.localScale.x/z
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

        // front face (z = +hz)
        AddFace(Vector3.forward,
            new Vector3(-hx, bottomY, +hz),
            new Vector3(+hx, bottomY, +hz),
            new Vector3(+hx, topY, +hz),
            new Vector3(-hx, topY, +hz));

        // back face (z = -hz)
        AddFace(Vector3.back,
            new Vector3(+hx, bottomY, -hz),
            new Vector3(-hx, bottomY, -hz),
            new Vector3(-hx, topY, -hz),
            new Vector3(+hx, topY, -hz));

        // left face (x = -hx)
        AddFace(Vector3.left,
            new Vector3(-hx, bottomY, -hz),
            new Vector3(-hx, bottomY, +hz),
            new Vector3(-hx, topY, +hz),
            new Vector3(-hx, topY, -hz));

        // right face (x = +hx)
        AddFace(Vector3.right,
            new Vector3(+hx, bottomY, +hz),
            new Vector3(+hx, bottomY, -hz),
            new Vector3(+hx, topY, -hz),
            new Vector3(+hx, topY, +hz));

        // top face (optional)
        if (drawTopFace)
        {
            AddFace(Vector3.up,
                new Vector3(-hx, topY, +hz),
                new Vector3(+hx, topY, +hz),
                new Vector3(+hx, topY, -hz),
                new Vector3(-hx, topY, -hz));
        }

        // bottom face (always)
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

    // Build a sloped / conforming filler mesh that has NO top face and whose top edge vertices
    // are placed to match the supplied per-corner top heights (in local space).
    //
    // halfX / halfZ: horizontal half extents (use 0.5 and scale with transform.localScale if needed).
    // topLocalY: array[4] with per-corner top Y in local space relative to the mesh pivot (ordering:
    //   0 = minX/minZ (minX, minZ)  (bottom-left),
    //   1 = maxX/minZ (maxX, minZ)  (bottom-right),
    //   2 = maxX/maxZ (maxX, maxZ)  (top-right),
    //   3 = minX/maxZ (minX, maxZ)  (top-left) )
    // bottomLocalY: the bottom Y in local space (same pivot).
    public static Mesh BuildSlopedFillerMesh(float halfX, float halfZ, float[] topLocalY, float bottomLocalY)
    {
        if (topLocalY == null || topLocalY.Length != 4)
            topLocalY = new float[4] { 0f, 0f, 0f, 0f };

        var verts = new System.Collections.Generic.List<Vector3>();
        var norms = new System.Collections.Generic.List<Vector3>();
        var uv = new System.Collections.Generic.List<Vector2>();
        var tris = new System.Collections.Generic.List<int>();

        void AddQuad(Vector3 nrm, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int baseIndex = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            for (int i = 0; i < 4; i++) norms.Add(nrm);
            uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
            tris.Add(baseIndex + 0); tris.Add(baseIndex + 1); tris.Add(baseIndex + 2);
            tris.Add(baseIndex + 0); tris.Add(baseIndex + 2); tris.Add(baseIndex + 3);
        }

        // Corner local positions (x,z)
        float minX = -halfX;
        float maxX = +halfX;
        float minZ = -halfZ;
        float maxZ = +halfZ;

        // Top heights per corner (local Y)
        float y00 = topLocalY[0]; // minX, minZ
        float y10 = topLocalY[1]; // maxX, minZ
        float y11 = topLocalY[2]; // maxX, maxZ
        float y01 = topLocalY[3]; // minX, maxZ

        // Side faces (no top)
        // Front face (z = +maxZ) uses corners (minX,maxZ) and (maxX,maxZ) -> y01, y11
        AddQuad(Vector3.forward,
            new Vector3(minX, bottomLocalY, maxZ),
            new Vector3(maxX, bottomLocalY, maxZ),
            new Vector3(maxX, y11, maxZ),
            new Vector3(minX, y01, maxZ));

        // Back face (z = minZ) uses y00, y10 (note winding to keep outward normal)
        AddQuad(Vector3.back,
            new Vector3(maxX, bottomLocalY, minZ),
            new Vector3(minX, bottomLocalY, minZ),
            new Vector3(minX, y00, minZ),
            new Vector3(maxX, y10, minZ));

        // Left face (x = minX) uses y00, y01
        AddQuad(Vector3.left,
            new Vector3(minX, bottomLocalY, minZ),
            new Vector3(minX, bottomLocalY, maxZ),
            new Vector3(minX, y01, maxZ),
            new Vector3(minX, y00, minZ));

        // Right face (x = maxX) uses y10, y11
        AddQuad(Vector3.right,
            new Vector3(maxX, bottomLocalY, maxZ),
            new Vector3(maxX, bottomLocalY, minZ),
            new Vector3(maxX, y10, minZ),
            new Vector3(maxX, y11, maxZ));

        // Bottom face (flat) — keep bottom to close mesh
        AddQuad(Vector3.down,
            new Vector3(minX, bottomLocalY, minZ),
            new Vector3(maxX, bottomLocalY, minZ),
            new Vector3(maxX, bottomLocalY, maxZ),
            new Vector3(minX, bottomLocalY, maxZ));

        var mesh = new Mesh { name = $"SlopedFiller_{halfX}_{halfZ}" };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateNormals(); // normals are approximate but fine

        return mesh;
    }

    // New helper: sample terrain corner heights and build a sloped/topless filler
    // where the top edge vertices are lifted to the terrain surface (in world space).
    // centerWorldPos is the desired world-space center of the filler (same pivot convention
    // as used throughout the project).
    public static Mesh BuildSlopedFillerMeshConformToTerrain(Terrain terrain, Vector3 centerWorldPos, float halfX, float halfZ, float bottomLocalY)
    {
        if (terrain == null || terrain.terrainData == null)
        {
            // fallback to flat top at center if no terrain provided
            return BuildSlopedFillerMesh(halfX, halfZ, null, bottomLocalY);
        }

        float minX = centerWorldPos.x - halfX;
        float maxX = centerWorldPos.x + halfX;
        float minZ = centerWorldPos.z - halfZ;
        float maxZ = centerWorldPos.z + halfZ;

        // sample terrain heights at corners (world Y)
        float surface00 = terrain.SampleHeight(new Vector3(minX, 0f, minZ)) + terrain.transform.position.y; // minX, minZ
        float surface10 = terrain.SampleHeight(new Vector3(maxX, 0f, minZ)) + terrain.transform.position.y; // maxX, minZ
        float surface11 = terrain.SampleHeight(new Vector3(maxX, 0f, maxZ)) + terrain.transform.position.y; // maxX, maxZ
        float surface01 = terrain.SampleHeight(new Vector3(minX, 0f, maxZ)) + terrain.transform.position.y; // minX, maxZ

        // convert to local (mesh) Y relative to centerWorldPos.y
        float topLocal00 = surface00 - centerWorldPos.y;
        float topLocal10 = surface10 - centerWorldPos.y;
        float topLocal11 = surface11 - centerWorldPos.y;
        float topLocal01 = surface01 - centerWorldPos.y;

        // Prevent inverted geometry: ensure each top vertex is at least slightly above bottom
        float minTop = bottomLocalY + 0.0001f;
        topLocal00 = Mathf.Max(topLocal00, minTop);
        topLocal10 = Mathf.Max(topLocal10, minTop);
        topLocal11 = Mathf.Max(topLocal11, minTop);
        topLocal01 = Mathf.Max(topLocal01, minTop);

        float[] topLocal = new float[4] { topLocal00, topLocal10, topLocal11, topLocal01 };

        return BuildSlopedFillerMesh(halfX, halfZ, topLocal, bottomLocalY);
    }

    // Small helper to create a simple preview cube (same geometry reused)
    public static Mesh GetUnitCube() => GetOutwardCubeMesh(true);
}