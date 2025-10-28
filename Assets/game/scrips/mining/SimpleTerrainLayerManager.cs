//using System.Collections.Generic;
//using UnityEngine;

///// <summary>
///// Helper that centralizes logic for deleting top / L1 filler children and cleaning up runtime meshes.
///// Call from SimpleTerrainDig to remove the inlined deletion logic you no longer want to touch.
///// </summary>
//public static class SimpleTerrainLayerManager
//{
//    /// <summary>
//    /// Remove top / L1 filler GameObjects named "HoleBlock_{i}_{j}" and "HoleBlock_{i}_{j}_L1" if present,
//    /// detach and destroy any runtime meshes tracked in runtimeMeshes.
//    /// </summary>
//    public static void RemoveTopAndL1IfNonHole(Transform root, int i, int j, HashSet<Mesh> runtimeMeshes)
//    {
//        if (root == null) return;

//        // Top
//        string topName = $"HoleBlock_{i}_{j}";
//        var existingTop = root.Find(topName);
//        if (existingTop != null)
//        {
//            var mfTop = existingTop.GetComponent<MeshFilter>();
//            Mesh meshToDestroy = mfTop != null ? mfTop.sharedMesh : null;
//            if (mfTop != null) mfTop.sharedMesh = null;

//            if (meshToDestroy != null && meshToDestroy.name != null && meshToDestroy.name.StartsWith("SlopedFiller_"))
//            {
//                if (runtimeMeshes != null && runtimeMeshes.Contains(meshToDestroy)) runtimeMeshes.Remove(meshToDestroy);
//                if (Application.isPlaying) Object.Destroy(meshToDestroy);
//                else Object.DestroyImmediate(meshToDestroy);
//            }

//            if (Application.isPlaying) Object.Destroy(existingTop.gameObject);
//            else Object.DestroyImmediate(existingTop.gameObject);
//        }

//        // L1
//        string l1Name = $"HoleBlock_{i}_{j}_L1";
//        var existingL1 = root.Find(l1Name);
//        if (existingL1 != null)
//        {
//            var mfL1 = existingL1.GetComponent<MeshFilter>();
//            Mesh meshToDestroyL1 = mfL1 != null ? mfL1.sharedMesh : null;
//            if (mfL1 != null) mfL1.sharedMesh = null;

//            if (meshToDestroyL1 != null && meshToDestroyL1.name != null && meshToDestroyL1.name.StartsWith("SlopedFiller_"))
//            {
//                if (runtimeMeshes != null && runtimeMeshes.Contains(meshToDestroyL1)) runtimeMeshes.Remove(meshToDestroyL1);
//                if (Application.isPlaying) Object.Destroy(meshToDestroyL1);
//                else Object.DestroyImmediate(meshToDestroyL1);
//            }

//            if (Application.isPlaying) Object.Destroy(existingL1.gameObject);
//            else Object.DestroyImmediate(existingL1.gameObject);
//        }
//    }
//}