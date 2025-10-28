using UnityEngine;

static partial class TerrainMeshPlacement
{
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

        // Bottom face (close mesh underneath) -> normal down
        AddQuad(Vector3.down,
            new Vector3(minX, bottomLocalY, minZ),
            new Vector3(maxX, bottomLocalY, minZ),
            new Vector3(maxX, bottomLocalY, maxZ),
            new Vector3(minX, bottomLocalY, maxZ));

        // NOTE: top face is intentionally omitted so mesh is open at top.

        var mesh = new Mesh { name = $"SlopedFiller_{halfX}_{halfZ}" };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateNormals(); // normals are approximate but fine

        return mesh;
    }

    // Build mesh from explicit world-space bounds (min/max) and centerY pivot.
    // This overload uses distinct local variable names to avoid any shadowing.
    public static Mesh BuildSlopedFillerMeshConformToTerrain(Terrain terrain, float minX, float maxX, float minZ, float maxZ, float centerY, float bottomLocalY)
    {
        // if no terrain, fallback to a flat topless filler sized to the bounds
        float computedHalfX = (maxX - minX) * 0.5f;
        float computedHalfZ = (maxZ - minZ) * 0.5f;
        if (terrain == null || terrain.terrainData == null)
        {
            return BuildSlopedFillerMesh(computedHalfX, computedHalfZ, null, bottomLocalY);
        }

        // sample terrain heights at the exact corners (world Y)
        float surface00 = terrain.SampleHeight(new Vector3(minX, 0f, minZ)) + terrain.transform.position.y; // minX, minZ
        float surface10 = terrain.SampleHeight(new Vector3(maxX, 0f, minZ)) + terrain.transform.position.y; // maxX, minZ
        float surface11 = terrain.SampleHeight(new Vector3(maxX, 0f, maxZ)) + terrain.transform.position.y; // maxX, maxZ
        float surface01 = terrain.SampleHeight(new Vector3(minX, 0f, maxZ)) + terrain.transform.position.y; // minX, maxZ

        // compute mesh half extents (local X/Z) using distinct locals
        float localHalfX = computedHalfX;
        float localHalfZ = computedHalfZ;
        if (localHalfX <= 0f) localHalfX = 0.5f;
        if (localHalfZ <= 0f) localHalfZ = 0.5f;

        // compute topLocal relative to provided centerY pivot
        float topLocal00 = surface00 - centerY;
        float topLocal10 = surface10 - centerY;
        float topLocal11 = surface11 - centerY;
        float topLocal01 = surface01 - centerY;

        // Prevent inverted geometry: ensure each top vertex is at least slightly above bottom
        float minTop = bottomLocalY + 0.00001f;
        topLocal00 = Mathf.Max(topLocal00, minTop);
        topLocal10 = Mathf.Max(topLocal10, minTop);
        topLocal11 = Mathf.Max(topLocal11, minTop);
        topLocal01 = Mathf.Max(topLocal01, minTop);

        float[] topLocal = new float[4] { topLocal00, topLocal10, topLocal11, topLocal01 };

        return BuildSlopedFillerMesh(localHalfX, localHalfZ, topLocal, bottomLocalY);
    }

    // Legacy overload (center + half extents) forwards to exact-bounds overload.
    public static Mesh BuildSlopedFillerMeshConformToTerrain(Terrain terrain, Vector3 centerWorldPos, float halfX, float halfZ, float bottomLocalY)
    {
        float minX = centerWorldPos.x - halfX;
        float maxX = centerWorldPos.x + halfX;
        float minZ = centerWorldPos.z - halfZ;
        float maxZ = centerWorldPos.z + halfZ;
        return BuildSlopedFillerMeshConformToTerrain(terrain, minX, maxX, minZ, maxZ, centerWorldPos.y, bottomLocalY);
    }
}