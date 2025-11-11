using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(TreeGrower))]
public class treegrowerEditor : Editor
{
    SerializedProperty minProp;
    SerializedProperty maxProp;

    void OnEnable()
    {
        minProp = serializedObject.FindProperty("minHeightMeters");
        maxProp = serializedObject.FindProperty("maxHeightMeters");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        // Draw default fields above range
        DrawPropertiesExcluding(serializedObject, new string[] { "minHeightMeters", "maxHeightMeters" });

        EditorGUILayout.LabelField("Height Range (meters)", EditorStyles.boldLabel);

        // Numeric fields for precision
        float minVal = minProp.floatValue;
        float maxVal = maxProp.floatValue;

        EditorGUILayout.BeginHorizontal();
        minVal = EditorGUILayout.FloatField("Min", minVal);
        maxVal = EditorGUILayout.FloatField("Max", maxVal);
        EditorGUILayout.EndHorizontal();

        // MinMax slider with reasonable editor limits
        float sliderMin = Mathf.Min(minVal, maxVal, 0f);
        float sliderMax = Mathf.Max(maxVal, minVal, 100f);
        EditorGUILayout.MinMaxSlider(ref minVal, ref maxVal, sliderMin, sliderMax);

        // Ensure values stored correctly (clamp if needed)
        if (minVal > maxVal) minVal = maxVal;
        minProp.floatValue = minVal;
        maxProp.floatValue = maxVal;

        serializedObject.ApplyModifiedProperties();
    }
}