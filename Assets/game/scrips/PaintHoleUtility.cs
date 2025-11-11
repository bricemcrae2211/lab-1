
//using System;
//using UnityEngine;

///// <summary>
///// Utility to paint / erase a single terrain hole cell safely.
///// Use ToggleHole to flip/paint/erase or SetHole to explicitly set hole state.
///// </summary>
//public static class PaintHoleUtility
//{
//    /// <summary>
//    /// Toggle a single hole at (cx,cz) on the given terrain. If shiftToErase is true the hole will be erased.
//    /// </summary>
//    public static void ToggleHole(Terrain terrain, int cx, int cz, bool shiftToErase = false, bool debugLogs = false)
//    {
//        if (terrain == null || terrain.terrainData == null) return;
//        var td = terrain.terrainData;
//        int holes = td.holesResolution;
//        if (holes <= 0) return;

//        int x = Mathf.Clamp(cx, 0, holes - 1);
//        int z = Mathf.Clamp(cz, 0, holes - 1);

//        bool[,] current;
//        try { current = td.GetHoles(x, z, 1, 1); }
//        catch { current = new bool[1, 1] { { false } }; }

//        bool isHole = current[0, 0];
//        bool erase = shiftToErase || isHole;
//        bool[,] outHoles = new bool[1, 1];
//        outHoles[0, 0] = !erase;

//        try
//        {
//            td.SetHoles(x, z, outHoles);
//            if (debugLogs) Debug.Log($"PaintHoleUtility: SetHoles({x},{z}) -> {outHoles[0, 0]}");
//        }
//        catch (Exception e)
//        {
//            Debug.LogWarning($"PaintHoleUtility: SetHoles failed: {e.Message}");
//        }
//    }

//    /// <summary>
//    /// Explicitly set hole state at (cx,cz) on the given terrain.
//    /// setHole == true will paint a hole; false will erase a hole.
//    /// </summary>
//    public static void SetHole(Terrain terrain, int cx, int cz, bool setHole, bool debugLogs = false)
//    {
//        if (terrain == null || terrain.terrainData == null) return;
//        var td = terrain.terrainData;
//        int holes = td.holesResolution;
//        if (holes <= 0) return;

//        int x = Mathf.Clamp(cx, 0, holes - 1);
//        int z = Mathf.Clamp(cz, 0, holes - 1);

//        bool[,] outHoles = new bool[1, 1];
//        outHoles[0, 0] = setHole;

//        try
//        {
//            td.SetHoles(x, z, outHoles);
//            if (debugLogs) Debug.Log($"PaintHoleUtility: SetHoles({x},{z}) -> {outHoles[0, 0]}");
//        }
//        catch (Exception e)
//        {
//            Debug.LogWarning($"PaintHoleUtility: SetHoles failed: {e.Message}");
//        }
//    }
//}