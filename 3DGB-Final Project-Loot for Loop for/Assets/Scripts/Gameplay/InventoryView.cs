using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Storage addresses are independent from their visual order; a drag commits only on a valid drop.
public sealed class InventoryView : MonoBehaviour
{
    static readonly Color Background = new Color(.055f, .073f, .09f, .72f);
    static readonly Color PanelColor = new Color(.085f, .11f, .135f, .68f);
    static readonly Color Accent = new Color(.53f, .86f, .63f);
    static readonly Color Muted = new Color(.65f, .72f, .77f);
    PlayerInventory owner;
    GameObject modal, containerPanel, detailsPanel;
    Font font;
    readonly Dictionary<Text, string> localizedLabels = new Dictionary<Text, string>();
    int localeRevision = -1;
    string statusKey = "";
    object[] statusArguments = System.Array.Empty<object>();
    Text containerTitle, containerCount, bagCount, pocketCount, secureCount, status, prompt;
    Text detailName, detailDescription, detailQuantity, detailSymbol, ghostQuantity, ghostSymbol;
    Text weaponName, armorName, backpackName;
    Image weaponIcon, armorIcon, backpackIcon, detailIcon, ghostIcon;
    Text armorSymbol, backpackSymbol;
    RectTransform ghost, canvasRect, storageContent, bagGrid, secureSection, pocketHud;
    RectTransform personalPanel, pocketViewport, pocketContent, bagViewport, containerContent;
    Vector2 lastPanelSize;
    int lastPocketCapacity = -1;
    InventoryPortrait portrait;
    Button takeAll, transfer, split, use, equip;
    readonly List<Slot> lootSlots = new List<Slot>();
    readonly Slot[] pocketSlots = new Slot[10];
    readonly Slot[] secureSlots = new Slot[5];
    readonly Slot[] hudSlots = new Slot[10];
    readonly List<Slot> bagSlots = new List<Slot>();
    readonly Image[] barFills = new Image[3];
    readonly Text[] barLabels = new Text[3];
    int selectedSlot = -1;
    InventoryArea selectedArea;
    LootInventory dragInventory;
    LootStack dragStack;
    int dragSlot, dragQuantity, dragOriginalQuantity;
    public bool IsDragging => dragStack != null;

    sealed class Slot
    {
        public Button button;
        public Text quantity, symbol, key;
        public Image marker, icon;
        public InventoryGridSlot input;
    }

    public void Initialize(PlayerInventory inventory)
    {
        owner = inventory;
        var settings = Resources.Load<InventoryUiSettings>("InventoryUiSettings");
        font = settings && settings.font ? settings.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var canvasObject = new GameObject("InventoryCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        canvasRect = canvasObject.GetComponent<RectTransform>();
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        // Match the reference layout: side panels occupy about a quarter of a 16:9 screen.
        scaler.referenceResolution = new Vector2(1565, 870);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        if (!FindAnyObjectByType<EventSystem>())
        {
            var events = new GameObject("InventoryEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.transform.SetParent(transform, false);
            events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        var hint = Box(canvasRect, "InteractionHint", 0, 0, 560, 40, Background);
        Bottom(hint, 0, 156);
        hint.GetComponent<Image>().raycastTarget = false;
        prompt = Label(hint, "Prompt", "", 8, 0, 544, 40, 16, TextAnchor.MiddleCenter);

        var overlay = Box(canvasRect, "InventoryOverlay", 0, 0, 0, 0, new Color(0, 0, 0, .08f));
        Stretch(overlay); modal = overlay.gameObject;
        Label(overlay, "Title", "inventory.title", 35, 88, 380, 44, 24);

        var personal = Box(overlay, "PersonalInventory", 24, 64, 400, 0, PanelColor);
        personalPanel = personal;
        personal.anchorMin = new Vector2(0, 0); personal.anchorMax = new Vector2(0, 1);
        personal.offsetMin = new Vector2(35, 50); personal.offsetMax = new Vector2(435, -135);
        Box(personal, "Accent", 0, 0, 400, 3, Accent);
        BuildEquipment(personal);
        BuildStorage(personal);

        var container = Box(overlay, "ContainerPanel", 0, 135, 400, 0, PanelColor);
        container.anchorMin = new Vector2(1, 0); container.anchorMax = Vector2.one;
        container.offsetMin = new Vector2(-444, 82); container.offsetMax = new Vector2(-44, -135);
        containerPanel = container.gameObject;
        Box(container, "Accent", 0, 0, 400, 3, Accent);
        containerTitle = Label(container, "ContainerName", "", 18, 10, 210, 34, 16);
        containerCount = Label(container, "ContainerCount", "", 314, 10, 68, 34, 13, TextAnchor.MiddleRight);
        var containerViewport = MakeScrollViewport(container, "ContainerViewport", 364, out containerContent);
        containerViewport.anchorMin = Vector2.zero; containerViewport.anchorMax = Vector2.one;
        containerViewport.offsetMin = new Vector2(18, 72); containerViewport.offsetMax = new Vector2(-18, -60);
        takeAll = ActionButton(container, "TakeAll", "inventory.take_all", 0, 0, 364, 36, () => owner.TakeAll());
        Bottom(takeAll.GetComponent<RectTransform>(), 0, 18);
        BuildDetails(overlay);
        var feedback = Box(overlay, "Feedback", 0, 0, 420, 94, Background);
        Bottom(feedback, 0, 156);
        status = Label(feedback, "Status", "", 12, 6, 396, 82, 14, TextAnchor.MiddleCenter);
        status.color = Accent;

        // Above the modal in draw/raycast order, with a dedicated bottom band.
        BuildPocketHud();

        ghost = Box(canvasRect, "DraggedItem", 0, 0, 64, 64, new Color(.12f, .19f, .23f, .9f));
        ghost.anchorMin = ghost.anchorMax = ghost.pivot = new Vector2(.5f, .5f);
        ghost.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
        ghostIcon = Box(ghost, "Icon", 6, 6, 52, 52, Color.white).GetComponent<Image>(); ghostIcon.preserveAspect = true;
        ghostSymbol = Label(ghost, "Symbol", "", 4, 4, 56, 52, 20, TextAnchor.MiddleCenter);
        ghostQuantity = Label(ghost, "Quantity", "", 4, 40, 56, 22, 14, TextAnchor.MiddleRight);
        ghost.gameObject.SetActive(false); modal.SetActive(false);
        RefreshHud();
    }

    void BuildEquipment(RectTransform personal)
    {
        var frame = Box(personal, "CharacterPortraitFrame", 18, 20, 116, 174, new Color(.06f, .09f, .12f, .35f));
        var image = new GameObject("CharacterPortrait", typeof(RectTransform), typeof(RawImage));
        image.transform.SetParent(frame, false); Stretch(image.GetComponent<RectTransform>());
        portrait = gameObject.AddComponent<InventoryPortrait>(); portrait.Initialize(image.GetComponent<RawImage>());
        Label(personal, "WeaponLabel", "inventory.weapon", 150, 12, 64, 22, 14, TextAnchor.MiddleCenter);
        Label(personal, "ArmorLabel", "inventory.armor", 224, 12, 64, 22, 14, TextAnchor.MiddleCenter);
        Label(personal, "BackpackLabel", "inventory.backpack", 298, 12, 84, 22, 14, TextAnchor.MiddleCenter);
        var weaponButton = ActionButton(personal, "WeaponEquipment", "", 150, 38, 64, 64, () => owner.Unequip(InventoryEquipment.Weapon));
        var weapon = weaponButton.GetComponent<RectTransform>();
        weapon.gameObject.AddComponent<InventoryEquipmentSlot>().Initialize(this, InventoryEquipment.Weapon);
        weaponIcon = Box(weapon, "Icon", 4, 2, 56, 42, Color.white).GetComponent<Image>();
        weaponIcon.preserveAspect = true; weaponIcon.raycastTarget = false;
        weaponName = Label(weapon, "WeaponName", "", 2, 42, 60, 20, 11, TextAnchor.MiddleCenter);
        var armor = ActionButton(personal, "ArmorEquipment", "", 224, 38, 64, 64, () => owner.Unequip(InventoryEquipment.Armor));
        armorIcon = Box(armor.transform, "Icon", 8, 4, 48, 40, Color.white).GetComponent<Image>(); armorIcon.preserveAspect = true; armorIcon.raycastTarget = false;
        armorSymbol = Label(armor.transform, "Symbol", "", 4, 4, 56, 36, 20, TextAnchor.MiddleCenter);
        armorName = Label(armor.transform, "Name", "", 2, 40, 60, 22, 11, TextAnchor.MiddleCenter);
        var bag = ActionButton(personal, "BackpackEquipment", "", 308, 38, 64, 64, () => owner.Unequip(InventoryEquipment.Backpack));
        backpackIcon = Box(bag.transform, "Icon", 8, 4, 48, 40, Color.white).GetComponent<Image>(); backpackIcon.preserveAspect = true; backpackIcon.raycastTarget = false;
        backpackSymbol = Label(bag.transform, "Symbol", "", 4, 4, 56, 36, 20, TextAnchor.MiddleCenter);
        backpackName = Label(bag.transform, "Name", "", 2, 40, 60, 22, 11, TextAnchor.MiddleCenter);
        Color[] colors = { new Color(.82f, .22f, .25f), new Color(.65f, .40f, .24f), new Color(.17f, .60f, .88f) };
        for (int i = 0; i < 3; i++)
        {
            var bar = Box(personal, "VitalBar_" + i, 150, 118 + i * 28, 222, 20, Background);
            barFills[i] = Box(bar, "Fill", 0, 0, 222, 20, colors[i]).GetComponent<Image>();
            barLabels[i] = Label(bar, "Value", "", 4, 0, 214, 20, 12, TextAnchor.MiddleCenter);
        }
    }

    void BuildStorage(RectTransform personal)
    {
        pocketCount = Label(personal, "PocketCount", "", 18, 214, 364, 28, 17);
        pocketViewport = MakeScrollViewport(personal, "PocketViewport", 364, out pocketContent);
        pocketContent.sizeDelta = new Vector2(364, 144);
        for (int i = 0; i < 10; i++)
            pocketSlots[i] = MakeSlot(pocketContent, "PocketSlot_" + i, i % 5 * 72, i / 5 * 72, 64, InventoryArea.Pockets, i);
        bagCount = Label(personal, "BagCount", "", 18, 0, 364, 28, 17);
        bagViewport = MakeScrollViewport(personal, "StorageViewport", 364, out storageContent);
        bagGrid = Box(storageContent, "BackpackGrid", 0, 0, 364, 0, Color.clear);
        // Secure storage is a sibling of the scroll areas and never moves with their content.
        secureSection = Box(personal, "SecureSection", 0, 0, 364, 124, Color.clear);
        Bottom(secureSection, 0, 14);
        secureCount = Label(secureSection, "SecureCount", "", 0, 0, 364, 28, 17);
        for (int i = 0; i < 5; i++)
            secureSlots[i] = MakeSlot(secureSection, "SecureSlot_" + i, i * 72, 32, 64, InventoryArea.Secure, i);
        RebuildBag();
        LayoutStorage();
    }

    RectTransform MakeScrollViewport(Transform parent, string name, float width, out RectTransform content)
    {
        var viewport = Box(parent, name, 18, 0, width, 72, Color.clear);
        viewport.gameObject.AddComponent<RectMask2D>();
        content = Box(viewport, name + "Content", 0, 0, width, 0, Color.clear);
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport; scroll.content = content;
        scroll.horizontal = false; scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 36;
        var track = Box(viewport, "Scrollbar", 0, 0, 6, 0, new Color(.15f, .20f, .24f, .4f));
        track.anchorMin = new Vector2(1, 0); track.anchorMax = Vector2.one;
        track.offsetMin = new Vector2(-6, 0); track.offsetMax = Vector2.zero;
        var handle = Box(track, "Handle", 0, 0, 6, 32, new Color(.53f, .72f, .66f, .8f));
        var bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle; bar.targetGraphic = handle.GetComponent<Image>();
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.navigation = new Navigation { mode = Navigation.Mode.None };
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        return viewport;
    }

    void LayoutStorage()
    {
        if (!personalPanel || !bagViewport) return;
        lastPanelSize = personalPanel.rect.size; lastPocketCapacity = owner.Pockets.Capacity;
        float desiredPocketHeight = Mathf.CeilToInt(owner.Pockets.Capacity / 5f) * 72;
        pocketContent.sizeDelta = new Vector2(364, desiredPocketHeight);
        float pocketHeight = desiredPocketHeight;
        Place(pocketViewport, 18, 246, 364, pocketHeight);
        float bagTop = 246 + pocketHeight + 12;
        Place(bagCount.rectTransform, 18, bagTop, 364, 28);
        bagViewport.anchorMin = Vector2.zero; bagViewport.anchorMax = Vector2.one;
        bagViewport.offsetMin = new Vector2(18, 152); bagViewport.offsetMax = new Vector2(-18, -(bagTop + 32));
    }

    void RebuildBag()
    {
        if (bagSlots.Count != owner.Bag.Capacity)
        {
            // Capacity changes can relocate slots, so an in-flight drag must be cancelled.
            dragStack = null; dragInventory = null;
            if (ghost) ghost.gameObject.SetActive(false);
            foreach (var cell in bagSlots) { cell.button.gameObject.SetActive(false); Destroy(cell.button.gameObject); }
            bagSlots.Clear();
            for (int i = 0; i < owner.Bag.Capacity; i++)
                bagSlots.Add(MakeSlot(bagGrid, "BagSlot_" + i, i % 5 * 72, i / 5 * 72, 64, InventoryArea.Bag, i));
        }
        int height = Mathf.CeilToInt(owner.Bag.Capacity / 5f) * 72;
        bagGrid.sizeDelta = new Vector2(364, height);
        storageContent.sizeDelta = new Vector2(364, height);
    }

    void RebuildContainer(int capacity)
    {
        if (lootSlots.Count == capacity) return;
        dragStack = null; dragInventory = null;
        if (ghost) ghost.gameObject.SetActive(false);
        foreach (var cell in lootSlots) { cell.button.gameObject.SetActive(false); Destroy(cell.button.gameObject); }
        lootSlots.Clear();
        for (int i = 0; i < capacity; i++)
            lootSlots.Add(MakeSlot(containerContent, "LootSlot_" + i, i % 5 * 72, i / 5 * 72, 64, InventoryArea.Container, i));
        containerContent.sizeDelta = new Vector2(364, Mathf.CeilToInt(capacity / 5f) * 72);
    }

    void BuildDetails(RectTransform overlay)
    {
        var details = Box(overlay, "ItemDetails", 0, 0, 380, 266, PanelColor);
        Bottom(details, 0, 266); detailsPanel = details.gameObject;
        detailIcon = Box(details, "Icon", 14, 14, 48, 48, Color.white).GetComponent<Image>(); detailIcon.preserveAspect = true;
        detailSymbol = Label(details, "Symbol", "", 14, 14, 48, 48, 22, TextAnchor.MiddleCenter);
        detailName = Label(details, "Name", "", 76, 12, 290, 30, 20);
        detailQuantity = Label(details, "Quantity", "", 76, 42, 290, 24, 14);
        detailDescription = Label(details, "Description", "", 14, 76, 352, 100, 15);
        transfer = ActionButton(details, "TransferSelected", "inventory.transfer", 14, 182, 170, 32, () => Quick(selectedArea, selectedSlot));
        split = ActionButton(details, "SplitSelected", "inventory.split", 196, 182, 170, 32, () => Split(selectedArea, selectedSlot));
        use = ActionButton(details, "UseSelected", "inventory.use", 14, 224, 170, 28, () => owner.UsePocket(selectedSlot));
        equip = ActionButton(details, "EquipSelected", "inventory.equip", 196, 224, 170, 28, () => owner.Equip(selectedArea, selectedSlot));
    }

    void BuildPocketHud()
    {
        pocketHud = Box(canvasRect, "PocketHotbar", 0, 0, 242, 86, Background);
        Bottom(pocketHud, 0, 50);
        for (int i = 0; i < 10; i++)
        {
            int slot = i;
            var cell = MakeVisualSlot(pocketHud, "PocketHotkey_" + i, 8 + i * 78, 8, 70);
            cell.button.onClick.AddListener(() => owner.UsePocket(slot));
            cell.key.text = Hotkey(i);
            hudSlots[i] = cell;
        }
    }

    void Update()
    {
        if (!owner) return;
        if (localeRevision != GameplayLocalization.Revision)
        {
            localeRevision = GameplayLocalization.Revision;
            foreach (var pair in localizedLabels) pair.Key.text = GameplayLocalization.Text(pair.Value);
            Refresh(); RefreshStatus();
        }
        if (personalPanel.rect.size != lastPanelSize || owner.Pockets.Capacity != lastPocketCapacity) LayoutStorage();
        if (owner.IsOpen) UpdateVitals();
        RefreshHud();
    }
    void UpdateVitals()
    {
        var vitals = owner.Vitals;
        if (!vitals) return;
        float[] values = { vitals.Health, vitals.Hunger, vitals.Hydration };
        float[] maxima = { vitals.MaxHealth, 100, 100 };
        string[] names = { "inventory.health", "inventory.hunger", "inventory.hydration" };
        for (int i = 0; i < 3; i++)
        {
            barFills[i].rectTransform.sizeDelta = new Vector2(222 * Mathf.Clamp01(values[i] / Mathf.Max(1, maxima[i])), 20);
            barLabels[i].text = GameplayLocalization.Text("inventory.vital", GameplayLocalization.Text(names[i]), Mathf.CeilToInt(values[i]), maxima[i]);
        }
        var weapon = owner.Weapons && owner.Weapons.Current != null ? owner.Weapons.Current.Definition : null;
        weaponName.text = GameplayLocalization.WeaponName(weapon);
        weaponIcon.sprite = weapon ? weapon.icon : null;
        weaponIcon.enabled = weaponIcon.sprite;
        EquipmentVisual(owner.State.Armor, armorIcon, armorSymbol, armorName);
        EquipmentVisual(owner.State.Backpack, backpackIcon, backpackSymbol, backpackName);
    }
    static void EquipmentVisual(LootItemDefinition item, Image icon, Text symbol, Text name)
    {
        icon.sprite = item ? item.icon : null; icon.enabled = item && item.icon;
        symbol.text = item ? (item.icon ? "" : item.symbol) : "—";
        symbol.color = item ? item.color : Muted;
        name.text = GameplayLocalization.ItemName(item);
    }
    void RefreshHud()
    {
        if (!pocketHud) return;
        var dialogue = owner.GetComponent<HideoutDialogue>();
        bool canUse = owner.Vitals && owner.Vitals.Health > 0 && (!dialogue || !dialogue.IsBlocking) && !IsDragging;
        pocketHud.gameObject.SetActive(true);
        // Keep expanded hotkeys inside the central gap, even on narrower screens.
        float availableWidth = Mathf.Max(180, canvasRect.rect.width - 2 * 444 - 24);
        float slotSize = Mathf.Min(70, (availableWidth - 8) / owner.Pockets.Capacity - 8);
        pocketHud.sizeDelta = new Vector2(8 + owner.Pockets.Capacity * (slotSize + 8), slotSize + 16);
        for (int i = 0; i < 10; i++)
        {
            hudSlots[i].button.gameObject.SetActive(i < owner.Pockets.Capacity);
            if (i < owner.Pockets.Capacity)
            {
                var rect = hudSlots[i].button.GetComponent<RectTransform>();
                rect.localScale = Vector3.one * (slotSize / 70);
                rect.anchoredPosition = new Vector2(8 + i * (slotSize + 8), -8);
                Fill(hudSlots[i], owner.Pockets.At(i), true);
                hudSlots[i].button.interactable = canUse;
            }
        }
    }
    static string Hotkey(int slot) => ((slot + 1) % 10).ToString();
    public void Show()
    {
        selectedSlot = -1; CancelDrag(); modal.SetActive(true);
        prompt.transform.parent.gameObject.SetActive(false);
        storageContent.anchoredPosition = Vector2.zero;
        pocketContent.anchoredPosition = Vector2.zero;
        containerContent.anchoredPosition = Vector2.zero;
        SetStatus("");
        Refresh(); portrait.Show(owner.transform);
    }
    public void Hide() { CancelDrag(); modal.SetActive(false); portrait.Release(); }
    void OnDisable() { if (ghost) CancelDrag(); if (portrait) portrait.Release(); }
    public void SetStatus(string key, params object[] arguments)
    {
        statusKey = key; statusArguments = arguments; RefreshStatus();
    }
    void RefreshStatus()
    {
        if (!status) return;
        string message = string.IsNullOrEmpty(statusKey) ? "" : GameplayLocalization.Text(statusKey, statusArguments);
        status.text = message;
        status.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(message));
    }
    public void SetPrompt(LootContainer container, bool available)
    {
        prompt.transform.parent.gameObject.SetActive(false);
    }
    public void Refresh()
    {
        RebuildBag();
        var container = owner.OpenContainer;
        containerPanel.SetActive(container != null);
        var contents = container ? container.Contents : null;
        int count = contents == null ? 0 : contents.Stacks.Count;
        RebuildContainer(contents == null ? 0 : contents.Capacity);
        if (owner.Pockets.Capacity != lastPocketCapacity) LayoutStorage();
        containerTitle.text = container ? container.LocalizedLabel : "";
        containerCount.text = container ? GameplayLocalization.Text("inventory.stacks", count) : "";
        bagCount.text = GameplayLocalization.Text(owner.State.Backpack ? "inventory.bag_count" : "inventory.no_bag", owner.Bag.Stacks.Count, owner.Bag.Capacity);
        pocketCount.text = GameplayLocalization.Text("inventory.pockets", owner.Pockets.Capacity);
        secureCount.text = GameplayLocalization.Text("inventory.secure", owner.Secure.Capacity);
        for (int i = 0; i < lootSlots.Count; i++)
        {
            Fill(lootSlots[i], contents.At(i), true);
        }
        for (int i = 0; i < bagSlots.Count; i++) Fill(bagSlots[i], owner.Bag.At(i), true);
        for (int i = 0; i < 10; i++) Fill(pocketSlots[i], owner.Pockets.At(i), i < owner.Pockets.Capacity);
        for (int i = 0; i < 5; i++) Fill(secureSlots[i], owner.Secure.At(i), i < owner.Secure.Capacity);
        takeAll.interactable = count > 0 && !IsDragging;
        UpdateDetails(); UpdateVitals();
    }
    void Fill(Slot slot, LootStack stack, bool valid)
    {
        slot.button.gameObject.SetActive(valid);
        bool occupied = stack != null && stack.item;
        slot.button.interactable = valid;
        if (slot.input) slot.input.Available = valid;
        slot.quantity.text = occupied ? "x" + stack.quantity : "";
        slot.quantity.color = occupied ? Color.white : Muted;
        slot.symbol.text = occupied && !stack.item.icon ? stack.item.symbol : "";
        slot.symbol.color = occupied ? stack.item.color : Color.clear;
        slot.icon.sprite = occupied ? stack.item.icon : null;
        slot.icon.enabled = occupied && stack.item.icon;
        slot.marker.color = slot.input && selectedSlot == slot.input.SlotIndex && selectedArea == slot.input.Area ? Accent :
            valid ? new Color(.35f, .46f, .54f, .8f) : new Color(.2f, .24f, .28f, .35f);
    }
    public void Select(bool bag, int slot) => Select(bag ? InventoryArea.Bag : InventoryArea.Container, slot);
    public void Select(InventoryArea area, int slot)
    {
        if (IsDragging) return;
        selectedArea = area; selectedSlot = slot; Refresh();
    }
    void UpdateDetails()
    {
        var inventory = owner.InventoryFor(selectedArea);
        var stack = inventory?.At(selectedSlot);
        detailsPanel.SetActive(stack != null && !IsDragging);
        if (stack == null) return;
        detailName.text = GameplayLocalization.ItemName(stack.item);
        detailName.color = stack.item.RarityColor;
        detailDescription.text = GameplayLocalization.ItemDescription(stack.item);
        var weapon = stack.GetWeaponState(owner.Pockets);
        detailQuantity.text = weapon != null ? GameplayLocalization.Text("inventory.loaded", weapon.Loaded, weapon.Definition.Capacity) :
            GameplayLocalization.Text("inventory.quantity", stack.quantity, stack.item.StackLimit);
        detailQuantity.text = GameplayLocalization.Text("rarity." + stack.item.rarity) + " · " + detailQuantity.text;
        detailIcon.sprite = stack.item.icon; detailIcon.enabled = stack.item.icon;
        detailSymbol.text = stack.item.icon ? "" : stack.item.symbol; detailSymbol.color = stack.item.color;
        transfer.interactable = !IsDragging;
        split.interactable = stack.quantity > 1 && inventory.Stacks.Count < inventory.Capacity && !IsDragging;
        use.interactable = selectedArea == InventoryArea.Pockets && stack.item.IsConsumable && !IsDragging;
        equip.interactable = stack.item.equipment != InventoryEquipment.None && !IsDragging;
    }
    public void Quick(InventoryArea area, int slot)
    {
        if (IsDragging) return;
        int moved = owner.QuickTransfer(area, slot);
        SetStatus(moved > 0 ? "status.moved" : "status.no_space", moved);
    }
    public void Split(InventoryArea area, int slot)
    {
        if (IsDragging) return;
        int moved = owner.SplitSlot(area, slot);
        SetStatus(moved > 0 ? "status.split" : "status.cannot_split", moved);
    }
    public void BeginDrag(InventoryArea area, int slot, PointerEventData pointer)
    {
        CancelDrag();
        var inventory = owner.InventoryFor(area);
        var stack = inventory?.At(slot);
        if (stack == null || !owner.CanEdit(inventory)) return;
        dragInventory = inventory; dragStack = stack; dragSlot = slot; dragOriginalQuantity = stack.quantity;
        dragQuantity = Keyboard.current != null && Keyboard.current.ctrlKey.isPressed && stack.quantity > 1 ? stack.quantity / 2 : stack.quantity;
        ghostIcon.sprite = stack.item.icon; ghostIcon.enabled = stack.item.icon;
        ghostSymbol.text = stack.item.icon ? "" : stack.item.symbol; ghostSymbol.color = stack.item.color;
        ghostQuantity.text = "x" + dragQuantity; ghost.gameObject.SetActive(true);
        pointer.eligibleForClick = false; Drag(pointer); Refresh();
    }
    public void Drag(PointerEventData pointer)
    {
        if (!IsDragging) return;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, pointer.position, null, out var local)) ghost.anchoredPosition = local;
    }
    bool DragValid() => IsDragging && dragInventory.At(dragSlot) == dragStack && dragStack.quantity == dragOriginalQuantity;
    public void Hover(InventoryGridSlot target, bool enter)
    {
        Slot slot;
        switch (target.Area)
        {
            case InventoryArea.Pockets: slot = pocketSlots[target.SlotIndex]; break;
            case InventoryArea.Secure: slot = secureSlots[target.SlotIndex]; break;
            case InventoryArea.Bag:
                if (target.SlotIndex >= bagSlots.Count) return;
                slot = bagSlots[target.SlotIndex]; break;
            default:
                if (target.SlotIndex >= lootSlots.Count) return;
                slot = lootSlots[target.SlotIndex]; break;
        }
        if (!enter || !IsDragging) { Fill(slot, owner.InventoryFor(target.Area)?.At(target.SlotIndex), target.Available); return; }
        bool valid = target.Available && DragValid() && dragInventory.CanMove(dragSlot, owner.InventoryFor(target.Area), target.SlotIndex, dragQuantity);
        slot.marker.color = valid ? Accent : new Color(.95f, .3f, .25f);
    }
    public void Drop(InventoryArea area, int slot)
    {
        if (!IsDragging) return;
        var source = dragInventory; int sourceSlot = dragSlot, quantity = dragQuantity;
        bool valid = DragValid(); CancelDrag();
        int moved = valid ? owner.MoveSlot(source, sourceSlot, owner.InventoryFor(area), slot, quantity) : 0;
        if (moved > 0) { selectedArea = area; selectedSlot = slot; }
        SetStatus(moved > 0 ? "status.moved" : "status.cannot_move", moved);
        if (owner.IsOpen) Refresh();
    }
    public void CancelDrag()
    {
        dragStack = null; dragInventory = null;
        if (ghost) ghost.gameObject.SetActive(false);
        if (modal && modal.activeSelf && owner.IsOpen) Refresh();
    }
    public void DropEquipment(InventoryEquipment equipment)
    {
        if (!IsDragging) return;
        var source = dragInventory; int slot = dragSlot;
        bool valid = DragValid() && dragStack.item.equipment == equipment && dragQuantity == 1;
        CancelDrag();
        if (valid) owner.Equip(source, slot);
        else SetStatus("status.wrong_equipment");
    }
    Slot MakeSlot(Transform parent, string name, float x, float y, float size, InventoryArea area, int slot)
    {
        var cell = MakeVisualSlot(parent, name, x, y, size);
        var input = cell.button.gameObject.AddComponent<InventoryGridSlot>();
        input.Initialize(this, area, slot); cell.input = input;
        cell.button.onClick.AddListener(() => Select(input.Area, input.SlotIndex));
        if (area == InventoryArea.Pockets) cell.key.text = Hotkey(slot);
        return cell;
    }
    Slot MakeVisualSlot(Transform parent, string name, float x, float y, float size)
    {
        var button = ActionButton(parent, name, "", x, y, size, size, () => { });
        button.GetComponent<Image>().color = new Color(.13f, .17f, .21f, .32f);
        var marker = Box(button.transform, "Category", 0, 0, size, 2, Accent).GetComponent<Image>(); marker.raycastTarget = false;
        var icon = Box(button.transform, "Icon", 6, 6, size - 12, size - 12, Color.white).GetComponent<Image>();
        icon.preserveAspect = true; icon.raycastTarget = false;
        return new Slot {
            button = button, marker = marker, icon = icon,
            key = Label(button.transform, "Key", "", 3, 1, 20, 18, 12),
            symbol = Label(button.transform, "Symbol", "", 6, 6, size - 12, size - 16, 18, TextAnchor.MiddleCenter),
            quantity = Label(button.transform, "Quantity", "", 3, size - 22, size - 6, 20, 12, TextAnchor.MiddleRight)
        };
    }
    RectTransform Box(Transform parent, string name, float x, float y, float width, float height, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>(); Place(rect, x, y, width, height);
        go.GetComponent<Image>().color = color; return rect;
    }
    Text Label(Transform parent, string name, string text, float x, float y, float width, float height, int size, TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false); Place(go.GetComponent<RectTransform>(), x, y, width, height);
        var label = go.GetComponent<Text>(); label.font = font; label.fontSize = size; label.color = new Color(.91f, .94f, .95f);
        if (text.StartsWith("inventory.")) { localizedLabels[label] = text; text = GameplayLocalization.Text(text); }
        label.resizeTextForBestFit = true; label.resizeTextMinSize = Mathf.Min(size, size <= 12 ? 8 : 10); label.resizeTextMaxSize = size;
        label.text = text; label.alignment = alignment; label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
        return label;
    }
    Button ActionButton(Transform parent, string name, string text, float x, float y, float width, float height, UnityEngine.Events.UnityAction click)
    {
        var rect = Box(parent, name, x, y, width, height, new Color(.13f, .17f, .21f, .78f));
        var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = rect.GetComponent<Image>();
        var colors = button.colors; colors.highlightedColor = new Color(1.2f, 1.35f, 1.25f);
        colors.pressedColor = new Color(.7f, 1, .8f); colors.disabledColor = new Color(.65f, .65f, .65f, .7f);
        button.colors = colors; button.navigation = new Navigation { mode = Navigation.Mode.None }; button.onClick.AddListener(click);
        if (!string.IsNullOrEmpty(text)) Label(rect, "Label", text, 4, 0, width - 8, height, 14, TextAnchor.MiddleCenter);
        return button;
    }
    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
    static void Bottom(RectTransform rect, float x, float bottom)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0); rect.anchoredPosition = new Vector2(x, bottom);
    }
    static void AnchorRight(RectTransform rect, float margin, float top)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1); rect.anchoredPosition = new Vector2(-margin, -top);
    }
    static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height);
    }
}
