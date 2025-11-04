using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor.SceneManagement;

#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
public class invintroy : MonoBehaviour
{
    private const string UiName = "InventoryUI (generated)";

    [Header("Layout")]
    [SerializeField] private float sideWidth = 240f;    // pixels
    [SerializeField] private float sidePadding = 8f;    // pixels

    [Header("Periodic")]
    [Tooltip("Seconds between periodic ticks.")]
    [SerializeField] private float tickInterval = 1f;
    [Tooltip("Allow ticks while in Edit mode (not playing).")]
    [SerializeField] private bool runInEditMode = true;

    [Header("Toggle")]
    [Tooltip("Key used to toggle the inventory (works in Play mode).")]
    [SerializeField] private KeyCode toggleKey = KeyCode.I;

    // internal
    private double lastTickTime = -9999;
    private GameObject createdUI;
    private bool created;
    private bool isOpen;

    // PlayerController integration: when inventory open, disable input on the player controller.
    // We cache the previous inputEnabled value so it can be restored when closed.
    private PlayerController cachedPlayerController;
    private bool prevPlayerInputEnabled = true;

    // Simple in-memory inventory (string -> amount)
    private readonly Dictionary<string, int> resources = new Dictionary<string, int>();

    /// <summary>
    /// Creates (or reuses) a simple left-side inventory Canvas -> Panel -> Text.
    /// If an existing UI named InventoryUI (generated) exists it will be reused (and optionally reparented to the current selection).
    /// The created UI GameObject is initially deactivated.
    /// </summary>
    public void CreateInventoryUI()
    {
        if (created) return;

        // If an instance already exists in the scene, reuse it and avoid creating another.
        var existing = GameObject.Find(UiName);
        if (existing != null)
        {
            createdUI = existing;
            created = true;

            // If user has a selection in the Editor, reparent existing UI under it (keeps single instance).
#if UNITY_EDITOR
            if (Selection.activeGameObject != null)
            {
                var sel = Selection.activeGameObject;
                if (existing.transform.parent != sel.transform)
                {
                    existing.transform.SetParent(sel.transform, false);
                    // mark scene dirty so change is saved
                    if (!Application.isPlaying)
                        EditorSceneManager.MarkSceneDirty(existing.scene);
                }
            }
#endif
            UpdateInventoryText();
            return;
        }

        GameObject parent = null;

        // Prefer the currently selected object in the Editor when available
#if UNITY_EDITOR
        if (Selection.activeGameObject != null)
            parent = Selection.activeGameObject;
#endif

        // Fallback to a GameObject with the "Player" tag
        if (parent == null)
            parent = GameObject.FindWithTag("Player");

        if (parent == null)
        {
            Debug.LogWarning("[invintroy] No parent found (Selection or tag 'Player'). Cannot create inventory UI.");
            return;
        }

        // Root Canvas (parented to chosen object so it appears under it in Hierarchy)
        var canvasGO = new GameObject(UiName);
        canvasGO.transform.SetParent(parent.transform, false);

        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; // keeps UI visible on screen
        canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();

        // Panel (left-side bar)
        var panelGO = new GameObject("Panel");
        panelGO.transform.SetParent(canvasGO.transform, false);
        var img = panelGO.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0.6f);

        var rt = panelGO.GetComponent<RectTransform>();
        // Anchor to left edge, stretch vertically
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(sideWidth, 0f); // fixed width, full height
        rt.anchoredPosition = new Vector2(sidePadding, 0f);

        // Title / body text inside the panel
        var textGO = new GameObject("InventoryText");
        textGO.transform.SetParent(panelGO.transform, false);
        var txt = textGO.AddComponent<Text>();
        txt.text = "INVENTORY\n\n(Press " + toggleKey.ToString() + " to toggle)";
        txt.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        txt.alignment = TextAnchor.UpperLeft;
        txt.color = Color.white;
        txt.fontSize = 20;

        var tr = textGO.GetComponent<RectTransform>();
        tr.anchorMin = new Vector2(0f, 0f);
        tr.anchorMax = new Vector2(1f, 1f);
        tr.offsetMin = new Vector2(10f, 10f);
        tr.offsetMax = new Vector2(-10f, -10f);

        // Keep UI deactivated initially
        canvasGO.SetActive(false);

        createdUI = canvasGO;
        created = true;
        isOpen = false;

        UpdateInventoryText();
    }

    // Update runs in Play mode and also in Edit mode because of [ExecuteAlways].
    void Update()
    {
        // If we're in edit mode and user disabled edit ticks, skip.
        if (!Application.isPlaying && !runInEditMode) return;

        double now;

#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            // Editor time is the safe choice for edit-mode timing
            now = EditorApplication.timeSinceStartup;
        }
        else
#endif
        {
            // In play mode use realtime to be independent of timeScale
            now = Time.realtimeSinceStartup;
        }

        if (lastTickTime < -1000) lastTickTime = now; // initialize

        if (now - lastTickTime >= tickInterval)
        {
            lastTickTime = now;
            OnPeriodicTick();
        }

        // Toggle input: works in Play mode. Also expose public/context menu toggle for Editor use.
        if (Application.isPlaying)
        {
            if (Input.GetKeyDown(toggleKey))
                ToggleInventory();
        }
    }

    // Called every tickInterval seconds both in Play mode and (optionally) Edit mode.
    void OnPeriodicTick()
    {
        // Ensure UI exists (do not create unexpectedly in edit mode if parent missing)
        if (!created)
        {
            GameObject parent = null;
#if UNITY_EDITOR
            if (Selection.activeGameObject != null)
                parent = Selection.activeGameObject;
#endif
            if (parent == null)
                parent = GameObject.FindWithTag("Player");

            if (parent != null)
                CreateInventoryUI();
            else
                return; // parent not present, nothing to do
        }

        if (createdUI == null)
            createdUI = GameObject.Find(UiName);

        if (createdUI == null) return;

        // Update inventory UI (header now shows current time next to INVENTORY)
        UpdateInventoryText();

        // Place additional per-second logic here (refresh items, check conditions, etc.)
        // Keep this logic safe for Edit mode: avoid runtime-only APIs that throw in the Editor.
    }

    /// <summary>
    /// Toggle inventory visibility. Can be called from code or via Context Menu in the Inspector.
    /// Ensures only the single existing UI is used.
    /// When running in Play mode this method also disables/enables the PlayerController.inputEnabled flag.
    /// </summary>
    [ContextMenu("Toggle Inventory")]
    public void ToggleInventory()
    {
        // ensure we reuse any existing instance
        if (!created)
        {
            var existing = GameObject.Find(UiName);
            if (existing != null)
            {
                createdUI = existing;
                created = true;
            }
        }

        if (!created)
            CreateInventoryUI();

        if (createdUI == null)
            createdUI = GameObject.Find(UiName);

        if (createdUI == null) return;

        // flip and apply active state
        isOpen = !createdUI.activeSelf;
        createdUI.SetActive(isOpen);

        // Only modify player input in Play mode (avoid changing runtime components in the Editor)
        if (Application.isPlaying)
        {
            // cache player controller if we don't have it yet or it was destroyed
            if (cachedPlayerController == null)
                cachedPlayerController = FindObjectOfType<PlayerController>();

            if (cachedPlayerController != null)
            {
                if (isOpen)
                {
                    // store previous state and disable input
                    prevPlayerInputEnabled = cachedPlayerController.inputEnabled;
                    cachedPlayerController.inputEnabled = false;
                }
                else
                {
                    // restore previous state
                    cachedPlayerController.inputEnabled = prevPlayerInputEnabled;
                }
            }
        }
    }

    // Public API: add resource by id and amount. Creates UI if needed (Play mode).
    public void AddResource(string id, int amount)
    {
        if (string.IsNullOrEmpty(id) || amount == 0) return;

        if (!resources.ContainsKey(id))
            resources[id] = 0;

        resources[id] += amount;

        // ensure UI exists and update its text (only create UI automatically in Play mode)
        if (!created && Application.isPlaying)
            CreateInventoryUI();

        UpdateInventoryText();
    }

    // Convenience for wood
    public void AddWood(int amount) => AddResource("Wood", amount);

    // Rebuild the inventory text content (header includes current time to the right)
    private string BuildInventoryText()
    {
        string time = System.DateTime.Now.ToLongTimeString();
        var sb = new System.Text.StringBuilder();

        // Header: INVENTORY — time
        sb.Append("INVENTORY");
        sb.Append("  —  ");
        sb.Append(time);
        sb.AppendLine();
        sb.AppendLine();

        if (resources.Count == 0)
        {
            // intentionally leave item list empty when there are no resources
        }
        else
        {
            foreach (var kv in resources)
                sb.AppendLine($"{kv.Key}: {kv.Value}");
        }

        return sb.ToString().TrimEnd();
    }

    private void UpdateInventoryText()
    {
        if (createdUI == null)
            createdUI = GameObject.Find(UiName);

        if (createdUI == null) return;

        var txt = createdUI.GetComponentInChildren<Text>();
        if (txt != null)
        {
            var content = BuildInventoryText();

            // If empty, show only header + instruction; otherwise show list + instruction.
            content += "\n\n(Press " + toggleKey + " to close)";

            txt.text = content;
        }
    }
}