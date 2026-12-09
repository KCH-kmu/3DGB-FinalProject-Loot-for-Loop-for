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
    static float shellCycleStart;
    static float baseBagHeight;
    static Quaternion blockedFacing;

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
        Require(!state.Backpack && !state.Armor && state.Weapon == null && state.Bag.Capacity == 0, "Death removes equipment and bag capacity");

        // Use time grows with the restored amount (health + hunger + hydration).
        Require(Mathf.Approximately(ItemUseTiming.BaseSeconds(Item("medkit")), 5.6f) && Mathf.Approximately(ItemUseTiming.BaseSeconds(Item("water")), 2.4f) &&
            Mathf.Approximately(ItemUseTiming.BaseSeconds(Item("gauze")), .8f) && ItemUseTiming.BaseSeconds(Item("cloth")) == 0, "Item use seconds");
        Require(NpcLevelRewards.Milestones(2) == 0 && NpcLevelRewards.Milestones(3) == 1 && NpcLevelRewards.Milestones(8) == 2 &&
            NpcLevelRewards.Milestones(10) == 3, "Level 3/6/9 milestones");
        state = new PlayerInventoryState(starter);
        state.ApplyNpcLevel(InventoryUpgrade.Store, 9);
        Require(state.SellBox.Capacity == PlayerInventoryState.SellBoxCapacity, "Store below max keeps the sell box");
        state.ApplyNpcLevel(InventoryUpgrade.Store, HideoutNpc.MaxLevel);
        Require(state.SellBox.Capacity == PlayerInventoryState.SellBoxCapacity + NpcLevelRewards.SellBoxBonus, "Store max enlarges the sell box");

        // 보관소 (Storage): one hotkey per level up to 10 (level 8), one secure slot at levels 3/6/9.
        var storageMilestones = new[] { 3, 6, 9 };
        state = new PlayerInventoryState(starter);
        state.ApplyNpcLevel(InventoryUpgrade.Storage, 2, storageMilestones);
        Require(state.Pockets.Capacity == 4 && state.Secure.Capacity == 2, "Storage level 2");
        state.ApplyNpcLevel(InventoryUpgrade.Storage, 3, storageMilestones);
        Require(state.Pockets.Capacity == 5 && state.Secure.Capacity == 3, "Storage level 3");
        state.ApplyNpcLevel(InventoryUpgrade.Storage, 8, storageMilestones);
        Require(state.Pockets.Capacity == 10 && state.Secure.Capacity == 4, "Storage level 8");
        state.ApplyNpcLevel(InventoryUpgrade.Storage, HideoutNpc.MaxLevel, storageMilestones);
        Require(state.Pockets.Capacity == 10 && state.Secure.Capacity == 5, "Storage max level caps");
        state.Pockets.Add(Item("armor"), 1);
        Require(state.EquipFrom(state.Pockets, state.Pockets.Stacks.First(s => s.item == Item("armor")).Slot), "Equip armor for death check");
        state.Bag.Add(Item("medical"), 2);
        state.LoseUnsecuredItems(true);
        Require(state.Backpack == starter && state.Armor == Item("armor") && state.Bag.Capacity == 16 && state.Bag.Stacks.Count == 0,
            "Storage max level keeps equipment but not bag contents");

        state = new PlayerInventoryState(starter);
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
    [MenuItem("Tools/Gameplay/Inventory/Run Loadout Play Checks")]
    public static void Batch()
    {
        Model();
        AmmunitionValidation.Model();
        WeaponItemValidation.Model();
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
        // Batch editors may have no native input devices attached.
        if (Application.isBatchMode)
        {
            if (Keyboard.current == null) InputSystem.AddDevice<Keyboard>();
            if (Mouse.current == null) InputSystem.AddDevice<Mouse>();
        }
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
                    WeaponItemValidation.EquipForCheck(inventory, WeaponKind.Rifle);
                    inventory.Bag.Clear();
                    inventory.Pockets.Add(Item("medical"), 2);
                    Require(inventory.UsePocket(0) && inventory.FinishItemUseNow() && health.health == 85 && inventory.Pockets.At(0).quantity == 1, "Pocket consumes exactly one and heals");
                    Require(inventory.UsePocket(0) && inventory.FinishItemUseNow() && health.health == 100, "Healing clamps to max");
                    inventory.Pockets.Add(Item("medical"), 2);
                    Require(!inventory.UsePocket(0) && inventory.Pockets.At(0).quantity == 2, "Full health does not waste a consumable");
                    inventory.Bag.Add(Item("cloth"), 4); inventory.Bag.Add(Item("backpack_large"), 1);
                    inventory.Bag.Add(Item("armor"), 1); inventory.Secure.Add(Item("parts"), 2);
                    inventory.Pockets.Add(Item("rations"), 2); inventory.Pockets.Add(Item("water"), 2);
                    var box = new GameObject("LoadoutPreviewCrate"); box.transform.position = inventory.transform.position + Vector3.right;
                    var crateData = box.AddComponent<LootCrate>(); crateData.crateLabel = "보급 상자";
                    crate = box.AddComponent<LootContainer>(); crate.Contents.TryResize(60);
                    crate.Contents.Add(Item("ammo_revolver"), 30); crate.Contents.Add(Item("medical"), 2);
                    crate.Contents.Move(1, crate.Contents, 59, 2);
                    Require(inventory.Open(crate), "Open both inventories");
                    break;
                case 1:
                    Require(GameObject.Find("CharacterPortrait").GetComponent<RawImage>().texture != null, "Character portrait texture exists");
                    Require(GameObject.Find("PocketSlot_2").GetComponent<InventoryGridSlot>().Available && GameObject.Find("PocketSlot_3") == null, "Only unlocked pockets are visible");
                    Require(GameObject.Find("SecureSlot_1") != null && GameObject.Find("SecureSlot_2") == null, "Only unlocked secure slots are visible");
                    Require(GameObject.Find("PocketViewport").GetComponent<ScrollRect>().content.rect.height == 72, "Locked pocket row occupies no scroll space");
                    Require(GameObject.Find("PocketHotbar") == null, "Hotbar is hidden while the inventory is open");
                    var securePosition = GameObject.Find("SecureSection").transform.position;
                    Canvas.ForceUpdateCanvases();
                    baseBagHeight = GameObject.Find("StorageViewport").GetComponent<RectTransform>().rect.height;
                    Require(GameObject.Find("PocketViewport").GetComponent<RectTransform>().rect.height == 72, "Unlocked pocket row is fully visible");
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
                    Require(GameObject.Find("PocketSlot_9") != null && GameObject.Find("SecureSlot_4") != null, "Newly unlocked slots become visible");
                    Canvas.ForceUpdateCanvases();
                    Require(GameObject.Find("PocketViewport").GetComponent<RectTransform>().rect.height == 144, "Both pocket rows are fully visible");
                    Require(Mathf.Abs(GameObject.Find("StorageViewport").GetComponent<RectTransform>().rect.height - (baseBagHeight - 72)) < .1f, "Second pocket row takes height from bag viewport");
                    var secureBeforeBagScroll = GameObject.Find("SecureSection").transform.position;
                    CheckWheel("StorageViewport", "BagSlot_0");
                    GameObject.Find("StorageViewport").GetComponent<ScrollRect>().verticalNormalizedPosition = 0;
                    GameObject.Find("ContainerViewport").GetComponent<ScrollRect>().verticalNormalizedPosition = 0;
                    Canvas.ForceUpdateCanvases();
                    Require(GameObject.Find("SecureSection").transform.position == secureBeforeBagScroll, "Secure storage stays fixed after bag expansion and scrolling");
                    // The hotbar itself is hidden while the inventory is open; its ten hotkeys must still be enabled.
                    Require(GameObject.Find("InventoryCanvas").transform.Find("PocketHotbar/PocketHotkey_9").gameObject.activeSelf, "All ten hotkeys are enabled after expansion");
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
                    Require(inventory.State.Weapon == null && !inventory.State.Armor && !inventory.State.Backpack && inventory.Bag.Capacity == 0, "Lost equipment does not respawn in hideout");
                    inventory.Pockets.Add(Resources.Load<LootItemDefinition>("StarterBackpack"), 1);
                    Require(inventory.State.EquipFrom(inventory.Pockets, 0), "Equip replacement backpack for reload fixtures");
                    WeaponItemValidation.EquipForCheck(inventory, WeaponKind.Revolver);
                    inventory.Bag.Clear();
                    Require(inventory.Weapons.Current.Tick(Time.time, true, true, false), "Spend one chambered round");
                    inventory.Pockets.Add(Item("ammo_smg"), 12);
                    inventory.Bag.Add(Item("ammo_revolver"), 20);
                    inventory.Secure.Add(Item("ammo_revolver"), 7);
                    InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(Screen.width / 2, Screen.height / 2) });
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.R));
                    break;
                case 10:
                    Require(inventory.Weapons.Current.Loaded == 5 && !inventory.Weapons.Current.IsReloading && inventory.Weapons.AmmunitionDisplay == "5 / 0", "R and HUD ignore wrong pocket ammo plus matching bag/secure ammo");
                    inventory.Bag.TransferSlotTo(0, inventory.Pockets, 5);
                    Require(inventory.Weapons.AmmunitionDisplay == "5 / 5", "HUD immediately reflects pocket transfer");
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    break;
                case 11:
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.R));
                    next = EditorApplication.timeSinceStartup + .5;
                    break;
                case 12:
                    Require(inventory.Weapons.Current.IsReloading && inventory.Pockets.Count(Item("ammo_revolver")) == 5, "R starts delayed reload without prepayment");
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    Require(inventory.Open(null), "Open inventory to interrupt reload");
                    next = EditorApplication.timeSinceStartup + 2.5;
                    break;
                case 13:
                    Require(!inventory.Weapons.Current.IsReloading && inventory.Weapons.AmmunitionDisplay == "5 / 5", "Opening inventory cancels R reload without ammo loss");
                    inventory.Close();
                    break;
                case 14:
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.R));
                    next = EditorApplication.timeSinceStartup + 2.5;
                    break;
                case 15:
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    Require(inventory.Weapons.AmmunitionDisplay == "6 / 4", "HUD displays loaded / pocket ammunition after real R reload");
                    Require(inventory.Pockets.Count(Item("ammo_smg")) == 12 && inventory.Bag.Count(Item("ammo_revolver")) == 15 && inventory.Secure.Count(Item("ammo_revolver")) == 7, "Reload spends only matching pocket ammunition");
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "/pocket-ammunition-hud.png"));
                    next = EditorApplication.timeSinceStartup + 2;
                    break;
                case 16:
                    inventory.Pockets.TransferSlotTo(1, inventory.Bag);
                    Require(inventory.Weapons.AmmunitionDisplay == "6 / 0", "Moving ammunition out of hotkeys immediately removes reserve");
                    Require(inventory.Open(null), "Open weapon equipment UI");
                    inventory.Bag.Add(Item("weapon_smg"), 1);
                    var smgSlot = inventory.Bag.Stacks.First(s => s.item == Item("weapon_smg")).Slot;
                    var pointer = new PointerEventData(EventSystem.current) { position = new Vector2(Screen.width / 2, Screen.height / 2) };
                    inventory.GetComponent<InventoryView>().BeginDrag(InventoryArea.Bag, smgSlot, pointer);
                    ExecuteEvents.Execute(GameObject.Find("WeaponEquipment"), pointer, ExecuteEvents.dropHandler);
                    Require(inventory.Weapons.SelectedKind == WeaponKind.SubmachineGun && inventory.Weapons.Current.Loaded == 0, "Dropping item on weapon slot equips empty SMG");
                    Require(inventory.Bag.At(smgSlot).item == Item("weapon_revolver") && inventory.Bag.At(smgSlot).GetWeaponState(inventory.Pockets).Loaded == 6, "Drag exchange stores loaded old revolver in same bag slot");
                    inventory.GetComponent<InventoryView>().BeginDrag(InventoryArea.Bag, 0, pointer);
                    ExecuteEvents.Execute(GameObject.Find("WeaponEquipment"), pointer, ExecuteEvents.dropHandler);
                    Require(inventory.Bag.At(0).item == Item("ammo_revolver") && inventory.Weapons.SelectedKind == WeaponKind.SubmachineGun, "Equipment drop rejects ammunition without loss");
                    break;
                case 17:
                    Require(GameObject.Find("WeaponEquipment").transform.Find("Icon").GetComponent<Image>().sprite == inventory.Weapons.Current.Definition.icon, "Equipped slot updates to current weapon icon");
                    GameObject.Find("WeaponEquipment").GetComponent<Button>().onClick.Invoke();
                    Require(inventory.Weapons.Current == null && inventory.State.Weapon == null, "Clicking weapon slot unequips and disables gun");
                    break;
                case 18:
                    var storedSmg = inventory.Bag.Stacks.First(s => s.item == Item("weapon_smg"));
                    inventory.GetComponent<InventoryView>().Select(InventoryArea.Bag, storedSmg.Slot);
                    inventory.GetComponent<InventoryView>().QuickEquip(InventoryArea.Bag, storedSmg.Slot);
                    Require(inventory.Weapons.SelectedKind == WeaponKind.SubmachineGun && inventory.Weapons.Current.Loaded == 0, "Quick equip equips same empty weapon instance");
                    inventory.Close();
                    break;
                case 19:
                    Require(!inventory.Weapons.SelectWeapon(WeaponKind.Rifle), "Cannot select a weapon not owned in inventory");
                    AimPointer(false);
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.R));
                    next = EditorApplication.timeSinceStartup + .4;
                    break;
                case 20:
                    var timer = inventory.GetComponent<ReloadProgressView>();
                    Require(inventory.Weapons.Current.IsReloading && timer.IsVisible && timer.FillAmount > 0 && timer.FillAmount < 1, "Circular timer is visible during R reload");
                    // Editor.update may observe new input before the player's LateUpdate.
                    timer.SendMessage("LateUpdate");
                    var timerScreenPoint = RectTransformUtility.WorldToScreenPoint(null, GameObject.Find("ReloadTimer").transform.position);
                    Require(Vector2.Distance(timerScreenPoint, Mouse.current.position.ReadValue()) < 1, "Timer follows current mouse pointer: " + timerScreenPoint + " / " + Mouse.current.position.ReadValue());
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "/reload-timer-smg.png"));
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    AimPointer(true);
                    next = EditorApplication.timeSinceStartup + .3;
                    break;
                case 21:
                    Require(inventory.Weapons.Current.Loaded == 0 && inventory.Weapons.Current.TotalShots == 0 && inventory.Weapons.Current.IsReloading, "Actual mouse firing is blocked during SMG reload");
                    AimPointer(false);
                    next = EditorApplication.timeSinceStartup + 2;
                    break;
                case 22:
                    Require(inventory.Weapons.Current.Loaded == 12 && !inventory.GetComponent<ReloadProgressView>().IsVisible, "SMG uses pocket rounds and timer hides after completion");
                    Require(inventory.Open(null), "Open inventory for shotgun exchange");
                    inventory.Bag.Add(Item("weapon_shotgun"), 1);
                    var shotgunSlot = inventory.Bag.Stacks.First(s => s.item == Item("weapon_shotgun")).Slot;
                    Require(inventory.Equip(InventoryArea.Bag, shotgunSlot) && inventory.Weapons.Current.Loaded == 0, "Equip empty shotgun from inventory");
                    inventory.Pockets.Add(Item("ammo_shotgun"), 4);
                    inventory.Close();
                    break;
                case 23:
                    AimPointer(false);
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.R));
                    next = EditorApplication.timeSinceStartup + .4;
                    break;
                case 24:
                    Require(inventory.Weapons.Current.IsReloading && inventory.GetComponent<ReloadProgressView>().IsVisible && inventory.Weapons.Current.Loaded == 0, "Shotgun first-shell timer appears");
                    ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "/reload-timer-shotgun.png"));
                    shellCycleStart = inventory.Weapons.Current.ReloadStartedAt;
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    next = EditorApplication.timeSinceStartup + inventory.Weapons.Current.ReloadRemaining(Time.time) + .08;
                    break;
                case 25:
                    Require(inventory.Weapons.Current.Loaded == 1 && inventory.Weapons.Current.ReloadStartedAt > shellCycleStart && inventory.GetComponent<ReloadProgressView>().FillAmount < .5f, "Shotgun ring restarts after one shell insertion");
                    AimPointer(true);
                    next = EditorApplication.timeSinceStartup + .2;
                    break;
                case 26:
                    Require(inventory.Weapons.Current.Loaded == 0 && !inventory.Weapons.Current.IsReloading && inventory.Weapons.Current.TotalPellets == 12 && inventory.Weapons.Current.Reserve == 3, "Shotgun fires loaded shell and interrupts next insertion");
                    Require(!inventory.GetComponent<ReloadProgressView>().IsVisible, "Shotgun interruption hides timer");
                    AimPointer(false);
                    Require(inventory.Weapons.Current.StartReload(Time.time), "Start reload before equipment switch");
                    var oldShotgun = inventory.Weapons.Current;
                    Require(inventory.Open(null), "Open equipment while reloading");
                    var revolverSlot = inventory.Bag.Stacks.First(s => s.item == Item("weapon_revolver")).Slot;
                    Require(inventory.Equip(InventoryArea.Bag, revolverSlot) && inventory.Weapons.Current.Loaded == 6 && !oldShotgun.IsReloading, "Switching items cancels reload and restores stored magazine");
                    break;
                case 27:
                    Require(!inventory.GetComponent<ReloadProgressView>().IsVisible, "Equipment change hides reload ring");
                    inventory.Close();
                    InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(Screen.width * .75f, Screen.height * .75f) });
                    break;
                case 28:
                    CheckPointerFacing("Idle character faces pointer without firing");
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.S, Key.LeftShift));
                    break;
                case 29:
                    CheckPointerFacing("Sprinting movement does not override pointer facing");
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    Require(inventory.State.Unequip(InventoryEquipment.Weapon), "Unequip weapon for facing check");
                    InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(Screen.width * .25f, Screen.height * .65f) });
                    break;
                case 30:
                    CheckPointerFacing("Unarmed character follows a new pointer direction");
                    Require(inventory.Open(null), "Open UI for rotation blocking check");
                    blockedFacing = inventory.transform.rotation;
                    InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(Screen.width * .8f, Screen.height * .25f) });
                    break;
                case 31:
                    Require(Quaternion.Angle(blockedFacing, inventory.transform.rotation) < .1f, "Inventory interaction does not rotate character");
                    File.WriteAllText(Output + "/play-checks.txt", "PASS inventory scrolling/progression/death; pocket-only R reload and HUD; weapon-slot equip/unequip; physical magazines; reload ring and shotgun interruption; pointer facing while idle, sprinting and unarmed; UI blocks rotation.");
                    Finish(0); return;
            }
            step++;
        }
        catch (Exception ex) { Debug.LogException(ex); File.WriteAllText(Output + "/play-checks.txt", "FAIL " + ex); Finish(1); }
    }
    static void AimPointer(bool fire)
    {
        InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(Screen.width * .62f, Screen.height * .55f) }.WithButton(MouseButton.Left, fire));
    }
    static void CheckPointerFacing(string message)
    {
        var expected = Vector3.ProjectOnPlane(inventory.Weapons.AimDirection, Vector3.up).normalized;
        Require(expected.sqrMagnitude > .9f && Vector3.Dot(inventory.transform.forward, expected) > .99f, message);
    }
    static void Finish(int code)
    {
        SessionState.SetBool(Running, false); EditorApplication.update -= Tick;
        if (Application.isBatchMode) EditorApplication.Exit(code);
        else EditorApplication.isPlaying = false;
    }
}
