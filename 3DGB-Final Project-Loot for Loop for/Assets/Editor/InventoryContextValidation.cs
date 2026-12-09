using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class InventoryContextValidation
{
    static double deadline;
    static void WaitForLocalization()
    {
        EditorApplication.QueuePlayerLoopUpdate();
        if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup > deadline)
        { EditorApplication.update -= WaitForLocalization; throw new Exception("Context preview localization timeout"); }
        if (!GameplayLocalization.Ready) return;
        EditorApplication.update -= WaitForLocalization;
        Run();
    }
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    [MenuItem("Tools/Gameplay/Inventory/Validate Context Menu In Preview")]
    public static void Run()
    {
        Require(EditorApplication.isPlaying && SessionState.GetString("InventorySave.TestPath", "").Contains("preview-"), "Use isolated icon preview session");
        if (!GameplayLocalization.Ready)
        {
            deadline = EditorApplication.timeSinceStartup + 30;
            EditorApplication.update -= WaitForLocalization;
            EditorApplication.update += WaitForLocalization;
            return;
        }
        var owner = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        var view = owner.GetComponent<InventoryView>();
        var catalog = ItemCatalog.Load();
        owner.Bag.Clear(); owner.Bag.Add(catalog.Find("bandage"), 5);
        owner.Open(null); Canvas.ForceUpdateCanvases();
        void Open(Vector2 point)
        {
            ExecuteEvents.Execute(GameObject.Find("BagSlot_0"), new PointerEventData(EventSystem.current) {
                button = PointerEventData.InputButton.Right, position = point
            }, ExecuteEvents.pointerClickHandler);
            Require(view.IsContextMenuOpen, "Right click opens menu");
            Canvas.ForceUpdateCanvases();
        }
        void Click(string name) => GameObject.Find(name).GetComponent<Button>().onClick.Invoke();
        Open(new Vector2(Screen.width - 1, 1));
        Require(owner.Bag.At(0).quantity == 5, "Opening must not split");
        var menu = GameObject.Find("ItemContextMenu").GetComponent<RectTransform>();
        var corners = new Vector3[4]; menu.GetWorldCorners(corners);
        foreach (var corner in corners) Require(corner.x >= -1 && corner.y >= -1 && corner.x <= Screen.width + 1 && corner.y <= Screen.height + 1, "Menu is inside screen");
        string[] labels = { "ContextInfo", "ContextUse", "ContextSplit" };
        Require(!GameObject.Find("ContextDiscard"), "Discard is excluded from this build");
        float y = float.PositiveInfinity;
        foreach (var label in labels) { float next = GameObject.Find(label).transform.position.y; Require(next < y, "Vertical action order"); y = next; }
        foreach (var label in labels)
        {
            var button = GameObject.Find(label);
            Require(!string.IsNullOrWhiteSpace(button.GetComponentInChildren<Text>().text), "Menu labels are localized");
        }
        Click("ContextInfo"); Require(!view.IsContextMenuOpen && GameObject.Find("ItemDetails"), "Information opens details");
        Click("CloseDetails"); Require(!GameObject.Find("ItemDetails"), "Close button hides details");
        for (int i = 0; i < 10; i++)
        {
            view.Inspect(InventoryArea.Bag, 0);
            Require(GameObject.Find("ItemDetails"), "Explicit inspect opens details");
            owner.Close(); owner.Open(null);
            Require(!GameObject.Find("ItemDetails") && !view.IsContextMenuOpen, "Reopening never restores stale details");
        }
        view.Inspect(InventoryArea.Bag, 0);
        view.enabled = false;
        Require(!GameObject.Find("ItemDetails") && !view.IsContextMenuOpen, "Disable cleans overlays");
        view.enabled = true; owner.Close(); owner.Open(null);
        Open(new Vector2(200, 300)); Click("ContextSplit");
        Require(owner.Bag.At(0).quantity == 3 && owner.Bag.At(1).quantity == 2, "Odd split preserves total");
        var raidHealth = owner.GetComponent<RaidHealth>();
        if (!raidHealth) raidHealth = owner.gameObject.AddComponent<RaidHealth>();
        raidHealth.health = raidHealth.maxHealth - 30;
        int health = owner.Vitals.Health;
        Open(new Vector2(200, 300)); Click("ContextUse");
        Require(owner.Bag.At(0).quantity == 2 && owner.Vitals.Health > health, "Use from bag heals and consumes one");
        owner.Bag.Remove(0, 2);
        owner.Bag.Add(catalog.Find("weapon_rifle"), 1);
        Open(new Vector2(200, 300));
        var wearAction = GameObject.Find("ContextUse");
        Require(wearAction.GetComponent<Button>().interactable && wearAction.GetComponentInChildren<Text>().text == GameplayLocalization.Text("inventory.context_equip") &&
            !GameObject.Find("ContextSplit").GetComponent<Button>().interactable, "Wearable items offer Equip; invalid split disabled");
        var staleButton = GameObject.Find("ContextInfo").GetComponent<Button>();
        owner.Bag.Remove(0, 1); owner.Bag.Add(catalog.Find("armor"), 1);
        staleButton.onClick.Invoke(); Require(owner.Bag.At(0).item.itemId == "armor" && !GameObject.Find("ItemDetails"), "Stale menu cannot inspect replacement");
        Open(new Vector2(200, 300));
        ExecuteEvents.Execute(GameObject.Find("ItemContextLayer"), new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
        Require(!view.IsContextMenuOpen && owner.IsOpen, "Outside click dismisses only menu");
        Open(new Vector2(200, 300)); owner.Close(); Require(!view.IsContextMenuOpen, "Inventory close dismisses menu");
        owner.Open(null); Open(new Vector2(Screen.width - 1, 1));
        File.WriteAllText("../.utmp/WeaponIcons/context-check.txt", "PASS right click, vertical order, screen bounds, info, use, split, no discard, disabled actions, stale target, outside click, close button, 10 reopen cycles, disable cleanup.");
        Debug.Log("INVENTORY_CONTEXT: PASS");
    }
}
