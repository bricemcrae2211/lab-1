using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Single convenient component + editor menu to toggle all tree growth on/off.
/// - Add this to a GameObject in your scene (e.g. GameManager) to control the master flag from the Inspector.
/// - Press the configured key at runtime to toggle.
/// - Use Tools > Tree Growth menu to enable/disable/toggle in the Editor.
/// Requires the existing MasterGrower static class.
/// </summary>
[ExecuteAlways]
public class TreeGrowthToggle : MonoBehaviour
{
    [Header("Inspector / Runtime")]
    [Tooltip("When changed in Inspector this writes to the global MasterGrower flag.")]
    public bool masterEnabled = true;

    [Tooltip("Key to toggle master growth at runtime (Play mode).")]
    public KeyCode toggleKey = KeyCode.G;

    void OnValidate()
    {
        // Propagate inspector changes into the static controller immediately (editor & play)
        if (MasterGrower.Enabled != masterEnabled)
            MasterGrower.SetEnabled(masterEnabled);
    }

    void Start()
    {
        // Ensure runtime starts with Inspector value
        MasterGrower.SetEnabled(masterEnabled);
    }

    void OnEnable()
    {
        MasterGrower.OnChanged += OnMasterChanged;
    }

    void OnDisable()
    {
        MasterGrower.OnChanged -= OnMasterChanged;
    }

    void Update()
    {
        // Toggle via key in Play mode (also works in Editor when Game view focused)
        if (Application.isPlaying && Input.GetKeyDown(toggleKey))
        {
            MasterGrower.SetEnabled(!MasterGrower.Enabled);
        }

        // Keep inspector checkbox in sync while editing in editor
#if UNITY_EDITOR
        if (!Application.isPlaying && MasterGrower.Enabled != masterEnabled)
            masterEnabled = MasterGrower.Enabled;
#endif
    }

    void OnMasterChanged(bool enabled)
    {
        // update inspector-visible state
        masterEnabled = enabled;
    }

    // Public API for other scripts / UI
    public void SetMasterEnabled(bool enabled) => MasterGrower.SetEnabled(enabled);
    public void ToggleMaster() => MasterGrower.SetEnabled(!MasterGrower.Enabled);

#if UNITY_EDITOR
    // Editor menu convenience
    [MenuItem("Tools/Tree Growth/Enable Master Growth")]
    static void EditorEnable() => MasterGrower.SetEnabled(true);

    [MenuItem("Tools/Tree Growth/Disable Master Growth")]
    static void EditorDisable() => MasterGrower.SetEnabled(false);

    [MenuItem("Tools/Tree Growth/Toggle Master Growth")]
    static void EditorToggle() => MasterGrower.SetEnabled(!MasterGrower.Enabled);

    [MenuItem("Tools/Tree Growth/Enable Master Growth", true)]
    static bool EditorEnableValidate() => !MasterGrower.Enabled;

    [MenuItem("Tools/Tree Growth/Disable Master Growth", true)]
    static bool EditorDisableValidate() => MasterGrower.Enabled;
#endif
}