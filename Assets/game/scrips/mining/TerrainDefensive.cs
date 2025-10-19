//using System.Collections.Generic;
//using UnityEngine;

//public partial class SimpleTerrainDig
//{
//    // Public entry point you can call anywhere
//    public void ReconcileDefensive()
//    {
//        if (s_chunks == null || s_chunks.Count == 0) return;
//        s_chunks.RemoveAll(c => c == null);

//        var changed = new HashSet<HoleFillInfo>();

//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var c = s_chunks[i];
//            if (c == null || c.terrain == null) continue;

//            // Remove any internal caps between vertically stacked chunks
//            var above = FindStackNeighborAboveSameFootprint(c);
//            if (above != null)
//            {
//                if (c.hasTop) { c.hasTop = false; changed.Add(c); }
//                if (above.hasBottom) { above.hasBottom = false; changed.Add(above); }
//            }

//            // Bottom: keep only if nothing stacked below
//            var below = FindStackNeighborBelowSameFootprint(c);
//            bool wantBottom = (below == null);
//            if (c.hasBottom != wantBottom) { c.hasBottom = wantBottom; changed.Add(c); }

//            // Side walls: NEVER keep a wall between adjacent chunks. Keep only on outer edges.
//            var nL = FindNeighborLeft(c.xStart, c.zStart, c.width, c.height, c.terrain);
//            bool wantLeft = (nL == null);
//            if (c.left != wantLeft) { c.left = wantLeft; changed.Add(c); }
//            if (nL != null && nL.right) { nL.right = false; changed.Add(nL); }

//            var nR = FindNeighborRight(c.xStart, c.zStart, c.width, c.height, c.terrain);
//            bool wantRight = (nR == null);
//            if (c.right != wantRight) { c.right = wantRight; changed.Add(c); }
//            if (nR != null && nR.left) { nR.left = false; changed.Add(nR); }

//            var nB = FindNeighborBack(c.xStart, c.zStart, c.width, c.height, c.terrain);
//            bool wantBack = (nB == null);
//            if (c.back != wantBack) { c.back = wantBack; changed.Add(c); }
//            if (nB != null && nB.front) { nB.front = false; changed.Add(nB); }

//            var nF = FindNeighborFront(c.xStart, c.zStart, c.width, c.height, c.terrain);
//            bool wantFront = (nF == null);
//            if (c.front != wantFront) { c.front = wantFront; changed.Add(c); }
//            if (nF != null && nF.back) { nF.back = false; changed.Add(nF); }
//        }

//        foreach (var info in changed)
//            RebuildChunkMesh(info);
//    }

//    // Helpers

//    static bool SameYRange(HoleFillInfo a, HoleFillInfo b, float eps)
//    {
//        if (a == null || b == null) return false;
//        return Mathf.Abs(a.bottomY - b.bottomY) <= eps && Mathf.Abs(a.topBaselineY - b.topBaselineY) <= eps;
//    }

//    HoleFillInfo FindStackNeighborAboveSameFootprint(HoleFillInfo c)
//    {
//        if (c == null || s_chunks == null) return null;
//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var n = s_chunks[i];
//            if (n == null || n.terrain != c.terrain) continue;
//            if (n.xStart == c.xStart && n.zStart == c.zStart && n.width == c.width && n.height == c.height)
//            {
//                if (Mathf.Abs(n.bottomY - c.topBaselineY) <= EPS) return n;
//            }
//        }
//        return null;
//    }

//    HoleFillInfo FindStackNeighborBelowSameFootprint(HoleFillInfo c)
//    {
//        if (c == null || s_chunks == null) return null;
//        for (int i = 0; i < s_chunks.Count; i++)
//        {
//            var n = s_chunks[i];
//            if (n == null || n.terrain != c.terrain) continue;
//            if (n.xStart == c.xStart && n.zStart == c.zStart && n.width == c.width && n.height == c.height)
//            {
//                if (Mathf.Abs(n.topBaselineY - c.bottomY) <= EPS) return n;
//            }
//        }
//        return null;
//    }
//}