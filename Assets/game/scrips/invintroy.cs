using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[AddComponentMenu("UI/Inventory UI - Keyboard Toggle Only")]
public class InventoryToggle : MonoBehaviour
{
    [Header("UI References (assign in Inspector)")]
    public GameObject inventoryPanel;    // The panel to toggle (Inventory UI)
    public Text timeText;                // optional: "Inventory: HH:MM:SS"
    public Text inventoryList;           // optional: item list text

    [Header("Keyboard Input")]
    public KeyCode toggleKey = KeyCode.I; // press I to toggle

    // optional inventory data
    private Dictionary<string, int> items = new Dictionary<string, int>();

    void Start()
    {
        if (Application.isPlaying && inventoryPanel != null)
        {
            // Hide at start
            inventoryPanel.SetActive(false);
        }
    }

    void Update()
    {
        // --- Show system time ---
        if (timeText != null)
        {
            string currentTime = DateTime.Now.ToString("HH:mm:ss");
            timeText.text = "Inventory: " + currentTime;
        }

        // --- Toggle with I key ---
        if (Application.isPlaying && Input.GetKeyDown(toggleKey))
        {
            TogglePanel();
        }
    }

    private void TogglePanel()
    {
        if (inventoryPanel == null) return;

        bool newState = !inventoryPanel.activeSelf;
        inventoryPanel.SetActive(newState);
        Debug.Log($"Inventory {(newState ? "OPENED" : "CLOSED")}");
    }

    // --- Example item system ---
    public void AddWood(int amount)
    {
        if (!items.ContainsKey("Wood"))
            items["Wood"] = 0;

        items["Wood"] += amount;
        RefreshInventoryUI();
    }

    void RefreshInventoryUI()
    {
        if (inventoryList == null) return;
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        foreach (var kvp in items)
            sb.AppendLine($"{kvp.Key}: {kvp.Value}");
        inventoryList.text = sb.ToString();
    }
}
