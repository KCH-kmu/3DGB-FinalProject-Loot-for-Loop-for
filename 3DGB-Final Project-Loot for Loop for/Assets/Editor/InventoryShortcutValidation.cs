using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class InventoryShortcutValidation
{
    static PlayerInventory owner;
    static int phase;
    static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    [MenuItem("Tools/Gameplay/Inventory/Validate Shortcuts In Preview")]
    public static void Run()
    {
        Require(EditorApplication.isPlaying && SessionState.GetString("InventorySave.TestPath", "").Contains("preview-"), "Use isolated preview");
        owner = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        owner.Bag.Clear(); owner.Pockets.Clear();
        owner.Bag.Add(ItemCatalog.Load().Find("bandage"), 4);
        owner.Bag.Add(ItemCatalog.Load().Find("weapon_rifle"), 1);
        owner.Close(); owner.Open(null);
        phase = 0;
        InputSystem.onBeforeUpdate -= Prepare; InputSystem.onBeforeUpdate += Prepare;
        InputSystem.onAfterUpdate -= Tick; InputSystem.onAfterUpdate += Tick;
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.LeftCtrl));
    }
    static void Prepare()
    {
        if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
        InputSystem.QueueStateEvent(Keyboard.current, phase == 0 ? new KeyboardState(Key.LeftCtrl) :
            phase == 1 ? new KeyboardState(Key.LeftAlt) : new KeyboardState());
    }
    static void Click(string name, int count = 1)
    {
        ExecuteEvents.Execute(GameObject.Find(name), new PointerEventData(EventSystem.current) {
            button = PointerEventData.InputButton.Left, clickCount = count
        }, ExecuteEvents.pointerClickHandler);
    }
    static void Tick()
    {
        if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
        try
        {
            if (phase == 0)
            {
                if (!Keyboard.current.ctrlKey.isPressed) return;
                Click("BagSlot_0");
                Require(owner.Bag.At(0) == null && owner.Pockets.At(0).quantity == 4, "Ctrl click transfers whole stack");
                Click("PocketSlot_0");
                Require(owner.Bag.At(0).quantity == 4 && owner.Pockets.At(0) == null, "Ctrl click returns stack");
                phase++; InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.LeftAlt));
            }
            else if (phase == 1)
            {
                if (!Keyboard.current.altKey.isPressed || Keyboard.current.ctrlKey.isPressed) return;
                Click("BagSlot_1");
                Require(owner.State.Weapon.item.itemId == "weapon_rifle", "Alt click equips weapon");
                phase++; InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            }
            else
            {
                if (Keyboard.current.altKey.isPressed) return;
                Click("BagSlot_0", 2);
                Require(owner.Bag.At(0).quantity == 4 && owner.Pockets.Stacks.Count == 0, "Double click does not transfer");
                Require(GameObject.Find("ItemDetails"), "Double click opens information");
                owner.GetComponent<InventoryView>().Select(InventoryArea.Bag, 0);
                Require(!GameObject.Find("ItemDetails") && !GameObject.Find("Feedback"), "Ordinary selection shows no information window or action message");
                owner.GetComponent<InventoryView>().Inspect(InventoryArea.Bag, 0);
                Require(GameObject.Find("ItemDetails") && GameObject.Find("Stats") && GameObject.Find("Shortcuts"), "Structured information panel");
                Require(!GameObject.Find("TransferSelected") && !GameObject.Find("EquipSelected"), "No duplicate action buttons");
                InputSystem.onAfterUpdate -= Tick; InputSystem.onBeforeUpdate -= Prepare;
                File.WriteAllText("../.utmp/WeaponIcons/shortcut-check.txt", "PASS Ctrl click full-stack roundtrip, Alt click equip, double-click no transfer, structured details without duplicate buttons.");
                Debug.Log("INVENTORY_SHORTCUTS: PASS");
            }
        }
        catch (Exception ex)
        {
            InputSystem.onAfterUpdate -= Tick; InputSystem.onBeforeUpdate -= Prepare;
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            Debug.LogException(ex);
        }
    }
}
