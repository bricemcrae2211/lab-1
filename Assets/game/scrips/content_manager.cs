//#if UNITY_EDITOR
//using UnityEditor;
//#endif
//using UnityEngine;

//[AddComponentMenu("Environment/ReadOnly/GreenMaskVisualizer")]
//public class GreenMaskVisualizer : MonoBehaviour
//{
//    [Header("Reference MaskSpawner GameObject")]
//    public HexMaskSpawner maskSpawnerObject;

//    [Header("Mask Visuals")]
//    public float gizmoY = 60f;
//    public Color fillColor = new Color(0f, 1f, 0f, 0.25f); // semi-transparent green

//    void OnDrawGizmos()
//    {
//#if UNITY_EDITOR
//        if (maskSpawnerObject == null || maskSpawnerObject.Clusters == null) return;

//        foreach (var cluster in maskSpawnerObject.Clusters)
//        {
//            if (cluster.hexes == null) continue;

//            foreach (var hex in cluster.hexes)
//            {
//                // Build hex vertices in 3D
//                Vector3[] verts3 = new Vector3[6];
//                float radius = maskSpawnerObject.visualHexRadius;
//                for (int i = 0; i < 6; i++)
//                {
//                    float ang = Mathf.Deg2Rad * (30f + 60f * i);
//                    float x = hex.center.x + Mathf.Cos(ang) * radius;
//                    float z = hex.center.y + Mathf.Sin(ang) * radius;
//                    verts3[i] = new Vector3(x, gizmoY, z);
//                }

//                // Fill hex with green
//                Handles.color = fillColor;
//                Handles.DrawAAConvexPolygon(verts3);
//            }
//        }
//#endif
//    }
//}
