using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class InventoryLoadoutValidation
{
    const string Running = "InventoryLoadoutValidation.Running";
    const string Output = "../.utmp/InventoryLoadout";
    static int step;
    static double next, deadline;
    static PlayerInventory inventory;
    static LootContainer crate;
    static EditorWindow gameView;

    static InventoryLoadoutValidation()
    {
        if (SessionState.GetBool(Running, false))
        {
            deadline = EditorApplication.timeSinceStartup + 120;
            EditorApplication.update += Tick;
        }
    }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    static LootItemDefinition Item(string id) => AssetDatabase.LoadAssetAtPath<LootItemDefinition>("Assets/Gameplay/InventoryItems/" + id + ".asset");

    static void CheckWheel(string viewportName, string slotName)
    {
        Canvas.ForceUpdateCanvases();
        var scroll = GameObject.Find(viewportName).GetComponent<ScrollRect>();
        scroll.verticalNormalizedPosition = 1;
        Canvas.ForceUpdateCanvases();
        float before = scroll.content.anchoredPosition.y;
        var wheel = new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0, -3) };
        ExecuteEvents.ExecuteHierarchy(GameObject.Find(slotName), wheel, ExecuteEvents.scrollHandler);
        Canvas.ForceUpdateCanvases();
        Require(scroll.content.anchoredPosition.y > before, viewportName + " wheel over a slot moves content");
    }

    [MenuItem("Tools/Gameplay/Inventory/Validate Loadout")]
    public static void Model()
    {
        var starter = Resources.Load<LootItemDefinition>("StarterBackpack");
        Require(starter && starter.backpackSlots == 16, "Starter backpack asset");
        var state = new PlayerInventoryState(starter);
        Require(state.Bag.Capacity == 16 && state.Pockets.Capacity == 3 && state.Secure.Capacity == 2, "Default capacities");
        state.ApplyNpcLevel(InventoryUpgrade.Pockets, 2);
        Require(state.Pockets.Capacity == 4, "One pocket per NPC level");
        state.ApplyNpcLevel(InventoryUpgrade.Pockets, int.MaxValue);
        Require(state.Pockets.Capacity == 10, "Pocket cap");
        state.ApplyNpcLevel(InventoryUpgrade.Secure, 100);
        Require(state.Secure.Capacity == 2, "Unconfigured secure milestones do not unlock");
        state.ApplyNpcLevel(InventoryUpgrade.Secure, 4, new[] { 3, 6, 9 });
        Require(state.Secure.Capacity == 3, "Only reached secure milestone unlocks");
        state.ApplyNpcLevel(InventoryUpgrade.Secure, 100, new[] { 3, 3, 6, 9, 12 });
        Require(state.Secure.Capacity == 5, "Unique milestones and secure cap");
        state.ApplyNpcLevel(InventoryUpgrade.Pockets, 1);
        Require(state.Pockets.Capacity == 10, "Scene initialization cannot downgrade earned slots");

        state.Bag.Add(Item("medical"), 3);
        Require(state.Bag.Move(0, state.Pockets, 0, 1) == 1, "Move to pocket");
        Require(state.Bag.Move(0, state.Secure, 0, 1) == 1, "Move to secure");
        state.LoseUnsecuredItems();
        Require(state.Bag.Stacks.Count == 0 && state.Pockets.Stacks.Count == 0 && state.Secure.At(0).quantity == 1, "Death preserves only secure carried items");

        state.Pockets.Add(Item("backpack_large"), 1);
        Require(state.EquipFrom(state.Pockets, 0) && state.Bag.Capacity == 28 && state.Pockets.At(0).item == starter, "Equip and return previous backpack");
        state.Bag.Add(Item("medical"), 27);
        state.Pockets.Add(Item("backpack_small"), 1);
        var small = state.Pockets.Stacks.First(s => s.item == Item("backpack_small"));
        Require(!state.EquipFrom(state.Pockets, small.Slot) && state.Bag.Capacity == 28 && state.Bag.Stacks.Sum(s => s.quantity) == 27, "Reject undersized bag without loss");
        state.Bag.Clear(); state.Bag.Add(Item("medical"), 2);
        state.Bag.Move(0, state.Bag, 27, 2);
        Require(state.EquipFrom(state.Pockets, small.Slot) && state.Bag.Capacity == 8 && state.Bag.At(0).quantity == 2, "Shrink safely relocates high slot");
        Require(!state.Unequip(InventoryEquipment.Backpack), "Cannot remove a loaded backpack");
        state.Bag.Clear();
        Require(state.Unequip(InventoryEquipment.Backpack) && state.Bag.Capacity == 0, "Empty backpack removal");
        Require(state.Bag.Add(Item("medical"), 1) == 0, "No bag has no storage");
        GridInventoryValidation.Model();
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "/model-checks.txt", "PASS capacities, NPC levels/milestones, storage transfers, secure death retention, backpack exchanges, shrink rejection, slot relocation, unequip, existing grid regression checks.");
        Debug.Log("INVENTORY_LOADOUT_MODEL: PASS");
    }

    // Invoked in a separate editor process; never saves scene changes or test inventory data.
    public static void Batch()
    {
        Model();
        EditorSceneManager.OpenScene("Assets/Scenes/Hideout_Bunker.unity");
        SessionState.SetBool(Running, true);
        step = 0; next = 0; deadline = EditorApplication.timeSinceStartup + 120;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Loadout play validation timeout");
            EditorApplication.QueuePlayerLoopUpdate();
            if (gameView) gameView.Repaint();
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 1;
            switch (step)
            {
                case 0:
                    inventory = Object.FindAnyObjectByType<PlayerInventory>();
                    if (!inventory || !inventory.Vitals || !inventory.GetComponent<InventoryView>()) return;
                    var viewType = typeof(Editor).Assembly.GetType("UnityEditor.GameView");
                    gameView = EditorWindow.GetWindow(viewType);
                    gameView.position = new Rect(0, 0, 1280, 800); gameView.Show(); gameView.Focus();
                    Application.runInBackground = true;
                    InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                    InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                    var health = inventory.GetComponent<RaidHealth>();
                    if (!health) health = inventory.gameObject.AddComponent<RaidHealth>();
                    health.health = 50;
                    Require(inventory.Weapons.SelectWeapon(WeaponKind.Rifle), "Set initial weapon for hotkey isolation check");
                    inventory.Pockets.Add(Item("medical"), 2);
                    Require(inventory.UsePocket(0) && health.health == 85 && inventory.Pockets.At(0).quantity == 1, "Pocket consumes exactly one and heals");
                    Require(inventory.UsePocket(0) && health.health == 100, "Healing clamps to max");
                    inventory.Pockets.Add(Item("medical"), 2);
                    Require(!inventory.UsePocket(0) && inventory.Pockets.At(0).quantity == 2, "Full health does not waste a consumable");
                    inventory.Bag.Add(Item("cloth"), 4); inventory.Bag.Add(Item("backpack_large"), 1);
                    inventory.Bag.Add(Item("armor"), 1); inventory.Secure.Add(Item("parts"), 2);
                    inventory.Pockets.Add(Item("rations"), 2); inventory.Pockets.Add(Item("water"), 2);
                    var box = new GameObject("LoadoutPreviewCrate"); box.transform.position = inventory.transform.position + Vector3.right;
                    var encounter = box.AddComponent<RaidEncounter>(); encounter.isCrate = true; encounter.crateLabel = "보급 상자";
                    crate = box.AddComponent<LootContainer>(); crate.Contents.TryResize(60);
                    crate.Contents.Add(Item("ammo"), 30); crate.Contents.Add(Item("medical"), 2);
                    crate.Contents.Move(1, crate.Contents, 59, 2);
                    Require(inventory.Open(crate), "Open both inventories");
                    break;
                case 1:
                    Require(GameObject.Find("CharacterPortrait").GetComponent<RawImage>().texture != null, "Character portrait texture exists");
                    Require(GameObject.Find("PocketSlot_2").GetComponent<InventoryGridSlot>().Available && !GameObject.Find("PocketSlot_3").GetComponent<InventoryGridSlot>().Available, "Locked pockets reject input");
                    Require(!GameObject.Find("SecureSlot_2").GetComponent<InventoryGridSlot>().Available, "Locked secure slots reject input");
                    Require(GameObject.Find("PocketHotbar").activeInHierarchy, "Hotbar remains visible with inventory open");
                    Require(GameObject.Find("PocketHotbar").transform.GetSiblingIndex() > GameObject.Find("InventoryOverlay").transform.GetSiblingIndex(), "Hotbar renders above the modal");
                    var securePosition = GameObject.Find("SecureSection").transform.position;
                    CheckWheel("PocketViewport", "PocketSlot_0");
                    CheckWheel("ContainerViewport", "LootSlot_0");
                    Require(GameObject.Find("SecureSection").transform.position == securePosition, "Secure storage stays fixed while other sections scroll");
                    Require(GameObject.Find("LootSlot_59").GetComponent<InventoryGridSlot>().SlotIndex == 59, "Container exposes every slot without pagination");
                    GameObject.Find("PocketViewport").GetComponent<ScrollRect>().verticalNormalizedPosition = 1;
                    GameObject.Find("ContainerViewport").GetComponent<ScrollRect>().verticalNormalizedPosition = 1;
                    next = EditorApplication.timeSinceStartup + 3;
                    break;
                case 2:
                    var portraitTexture = (RenderTexture)GameObject.Find("CharacterPortrait").GetComponent<RawImage>().texture;
                    var previousTexture = RenderTexture.active;
                    var portraitCapture = new Texture2D(portraitTexture.width, portraitTexture.height, TextureFormat.RGBA32, false);
                    try
                    {
                        RenderTexture.active = portraitTexture;
                        portraitCapture.ReadPixels(new Rect(0, 0, portraitTexture.width, portraitTexture.height), 0, 0);
                        portraitCapture.Apply();
                        File.WriteAllBytes(Output + "/character-portrait.png", portraitCapture.EncodeToPNG());
                    }
                    finally { RenderTexture.active = previousTexture; Object.DestroyImmediate(portraitCapture); }
                    var originalHead = inventory.GetComponentsInChildren<MeshRenderer>().First(r => r.name == "Head");
                    var originalHeadMesh = originalHead.GetComponent<MeshFilter>().sharedMesh;
                    var portraitHead = GameObject.Find("InventoryPortraitStage").GetComponentsInChildren<MeshRenderer>()
                        .First(r => r.GetComponent<MeshFilter>().sharedMesh == originalHeadMesh);
                    Require(portraitHead.sharedMaterials.SequenceEqual(originalHead.sharedMaterials), "Portrait preserves original face/helmet mesh and materials");
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "/inventory-base.png"));
                    next = EditorApplication.timeSinceStartup + 3;
                    break;
                case 3:
                    Require(inventory.Equip(InventoryArea.Bag, 1) && inventory.Bag.Capacity == 28, "Equip large backpack through controller");
                    Require(inventory.Equip(InventoryArea.Bag, 2), "Equip armor through controller");
                    HideoutProgression.SetLevel("validation_pockets", InventoryUpgrade.Pockets, 8);
                    Require(inventory.Pockets.Capacity == 10, "Live NPC progression updates inventory");
                    inventory.State.ApplyNpcLevel(InventoryUpgrade.Secure, 9, new[] { 3, 6, 9 });
                    Require(inventory.Secure.Capacity == 5, "Secure thresholds expand live UI");
                    break;
                case 4:
                    var secureBeforeBagScroll = GameObject.Find("SecureSection").transform.position;
                    CheckWheel("StorageViewport", "BagSlot_0");
                    GameObject.Find("StorageViewport").GetComponent<ScrollRect>().verticalNormalizedPosition = 0;
                    GameObject.Find("ContainerViewport").GetComponent<ScrollRect>().verticalNormalizedPosition = 0;
                    Canvas.ForceUpdateCanvases();
                    Require(GameObject.Find("SecureSection").transform.position == secureBeforeBagScroll, "Secure storage stays fixed after bag expansion and scrolling");
                    Require(GameObject.Find("PocketHotkey_9").activeInHierarchy, "All ten hotkeys remain visible after expansion");
                    break;
                case 5:
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "/inventory-expanded.png"));
                    next = EditorApplication.timeSinceStartup + 3;
                    break;
                case 6:
                    inventory.Close();
                    inventory.GetComponent<RaidHealth>().health = 50;
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.Digit1));
                    break;
                case 7:
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    Require(inventory.GetComponent<RaidHealth>().health == 85 && inventory.Pockets.At(0).quantity == 1, "1 hotkey uses first pocket once");
                    Require(inventory.Weapons.SelectedKind == WeaponKind.Rifle, "Pocket hotkey does not switch weapons");
                    inventory.Pockets.Move(0, inventory.Pockets, 9, 1);
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.Digit0));
                    break;
                case 8:
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    Require(inventory.GetComponent<RaidHealth>().health == 100 && inventory.Pockets.At(9) == null, "0 hotkey uses tenth pocket");
                    inventory.GetComponent<RaidHealth>().Damage(1000);
                    Require(!inventory.IsOpen && inventory.Bag.Stacks.Count == 0 && inventory.Pockets.Stacks.Count == 0 && inventory.Secure.At(0).quantity == 2, "Death closes UI and retains secure contents");
                    inventory.GetComponent<RaidHealth>().ReturnToHideout();
                    break;
                case 9:
                    inventory = Object.FindAnyObjectByType<PlayerInventory>();
                    if (!inventory || !inventory.Vitals || !inventory.GetComponent<TopDownPlayer>().InputEnabled) return;
                    Require(inventory.Secure.At(0).quantity == 2 && inventory.Pockets.Capacity == 10 && inventory.Secure.Capacity == 5, "Return to hideout preserves secure contents and progression");
                    File.WriteAllText(Output + "/play-checks.txt", "PASS persistent hotbar above modal, independent wheel scrolling over pocket/bag/container slots, fixed secure storage, 60-slot container without pagination, equipment resizing, NPC expansion, 1/0 hotkeys, death and hideout retention.");
                    Finish(0); return;
            }
            step++;
        }
        catch (Exception ex) { Debug.LogException(ex); File.WriteAllText(Output + "/play-checks.txt", "FAIL " + ex); Finish(1); }
    }
    static void Finish(int code)
    {
        SessionState.SetBool(Running, false); EditorApplication.update -= Tick;
        EditorApplication.Exit(code);
    }
}
