using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

// Storage addresses are independent from their visual order; a drag commits only on a valid drop.
public sealed class InventoryView : MonoBehaviour
{
    bool isHideout;
    QuestView journal;
    Color Background => new Color(.055f, .073f, .09f, isHideout ? .98f : .72f);
    Color PanelColor => new Color(.085f, .11f, .135f, isHideout ? .96f : .68f);
    static readonly Color Accent = new Color(.53f, .86f, .63f);
    static readonly Color Muted = new Color(.65f, .72f, .77f);
    PlayerInventory owner;
    GameObject modal, containerPanel, detailsPanel;
    GameObject shopPanel;
    Font font;
    readonly Dictionary<Text, string> localizedLabels = new Dictionary<Text, string>();
    int localeRevision = -1;
    Text containerTitle, containerCount, bagCount, pocketCount, secureCount, prompt;
    Text detailName, detailDescription, detailQuantity, detailSymbol, detailStats, ghostQuantity, ghostSymbol;
    Text weaponName, armorName, backpackName;
    Text moneyText;
    Image weaponIcon, armorIcon, backpackIcon, detailIcon, ghostIcon;
    Text armorSymbol, backpackSymbol;
    Text shopTitle, shopStatus, restockText;
    readonly List<ShopRow> shopRows = new List<ShopRow>();
    sealed class ShopRow
    {
        public LootItemDefinition item;
        public Text stock, buttonText;
        public Button button;
    }
    // 구매/판매 탭 and the sell box controls shown in the container panel.
    GameObject shopTabs;
    Button buyTab, sellTab, sellBoxButton;
    Text sellBoxTotal, sellBoxStatus;
    RectTransform containerViewport;
    static readonly Color TabSelected = new Color(.25f, .42f, .32f, 1f);
    static readonly Color TabIdle = new Color(.13f, .17f, .21f, .78f);
    RectTransform ghost, canvasRect, storageContent, bagGrid, secureSection, pocketHud;
    RectTransform personalPanel, pocketViewport, pocketContent, bagViewport, containerContent;
    const int ShopRowStep = 84, ShopRowHeight = 80;
    RectTransform shopContent, shopViewport;
    Vector2 lastPanelSize;
    int lastPocketCapacity = -1;
    InventoryPortrait portrait;
    Button takeAll, use;
    readonly List<Slot> lootSlots = new List<Slot>();
    readonly Slot[] pocketSlots = new Slot[10];
    readonly Slot[] secureSlots = new Slot[5];
    readonly Slot[] hudSlots = new Slot[10];
    readonly List<Slot> bagSlots = new List<Slot>();
    readonly Image[] barFills = new Image[3];
    readonly Text[] barLabels = new Text[3];
    int selectedSlot = -1;
    LootStack inspectedStack;
    InventoryArea selectedArea;
    LootInventory dragInventory;
    LootStack dragStack;
    int dragSlot, dragQuantity, dragOriginalQuantity;
    public bool IsDragging => dragStack != null;
    RectTransform contextMenu;
    GameObject contextLayer;
    Button contextUse, contextSplit;
    Text contextUseLabel;
    LootInventory contextInventory;
    LootStack contextStack;
    InventoryArea contextArea;
    int contextSlot, contextQuantity;
    public bool IsContextMenuOpen => contextLayer && contextLayer.activeSelf;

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
        isHideout = SceneManager.GetActiveScene().name == "Hideout_Bunker";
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

        var overlay = Box(canvasRect, "InventoryOverlay", 0, 0, 0, 0, new Color(0, 0, 0, isHideout ? .65f : .08f));
        Stretch(overlay); modal = overlay.gameObject;
        Label(overlay, "Title", "inventory.title", 35, 88, 230, 44, 24);
        var tab = ActionButton(overlay, "QuestTab", "quest.title", 287, 92, 148, 36, () =>
        {
            CloseDetails();
            CloseContextMenu();
            journal.ToggleJournal();
        });
        tab.GetComponentInChildren<Text>().resizeTextMaxSize = 18;
        tab.GetComponentInChildren<Text>().fontSize = 18;
        //money
        moneyText = Label(overlay, "MoneyText", "", 455, 88, 400, 44, 22); moneyText.color = new Color(1f, .85f, .35f);
        moneyText.gameObject.SetActive(isHideout);

        var close = ActionButton(overlay, "CloseInventory", "ui.closeEsc", 0, 16, 140, 36, owner.Close);
        AnchorRight(close.GetComponent<RectTransform>(), 44, 92);

        var personal = Box(overlay, "PersonalInventory", 24, 64, 400, 0, PanelColor);
        personalPanel = personal;
        personal.anchorMin = new Vector2(0, 0); personal.anchorMax = new Vector2(0, 1);
        personal.offsetMin = new Vector2(35, isHideout ? 420 : 50); personal.offsetMax = new Vector2(435, -135);
        Box(personal, "Accent", 0, 0, 400, 3, Accent);
        BuildEquipment(personal);

        if (isHideout)
        {
            var storagePanel = Box(
                overlay, "PersonalStorage",
                0, 0, 400, 0, PanelColor
            );

            storagePanel.anchorMin = new Vector2(0, 0);
            storagePanel.anchorMax = new Vector2(0, 1);

            storagePanel.offsetMin = new Vector2(455, 50);
            storagePanel.offsetMax = new Vector2(855, -135);

            Box(storagePanel, "Accent", 0, 0, 400, 3, Accent);

            personalPanel = storagePanel;

            BuildStorage(storagePanel);
        }
        else
        {
            BuildStorage(personal);
        }

        var container = Box(overlay, "ContainerPanel", 0, 135, 400, 0, PanelColor);
        container.anchorMin = new Vector2(1, 0); container.anchorMax = Vector2.one;
        container.offsetMin = new Vector2(-444, 82); container.offsetMax = new Vector2(-44, -135);
        containerPanel = container.gameObject;
        Box(container, "Accent", 0, 0, 400, 3, Accent);
        containerTitle = Label(container, "ContainerName", "", 18, 10, 210, 34, 16);
        containerCount = Label(container, "ContainerCount", "", 314, 10, 68, 34, 13, TextAnchor.MiddleRight);
        containerViewport = MakeScrollViewport(container, "ContainerViewport", 364, out containerContent);
        containerViewport.anchorMin = Vector2.zero; containerViewport.anchorMax = Vector2.one;
        containerViewport.offsetMin = new Vector2(18, 72); containerViewport.offsetMax = new Vector2(-18, -60);
        takeAll = ActionButton(container, "TakeAll", "inventory.take_all", 0, 0, 364, 36, () => owner.TakeAll());
        Bottom(takeAll.GetComponent<RectTransform>(), 0, 18);
        BuildSellBox(container);
        BuildShop(overlay);
        BuildShopTabs(overlay);
        journal = gameObject.AddComponent<QuestView>();
        journal.InitializeJournal(overlay, owner, settings, font, isHideout);
        BuildDetails(overlay);

        // Above the modal in draw/raycast order, with a dedicated bottom band.
        BuildPocketHud();
        BuildContextMenu();
        BuildTradeQuantity();

        ghost = Box(canvasRect, "DraggedItem", 0, 0, 64, 64, new Color(.12f, .19f, .23f, .9f));
        ghost.anchorMin = ghost.anchorMax = ghost.pivot = new Vector2(.5f, .5f);
        ghost.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
        ghostIcon = Box(ghost, "Icon", 6, 6, 52, 52, Color.white).GetComponent<Image>(); ghostIcon.preserveAspect = true;
        ghostSymbol = Label(ghost, "Symbol", "", 4, 4, 56, 52, 20, TextAnchor.MiddleCenter);
        ghostQuantity = Label(ghost, "Quantity", "", 4, 40, 56, 22, 14, TextAnchor.MiddleRight);
        ghost.gameObject.SetActive(false); modal.SetActive(false);
        RefreshHud();
    }

    // Buy/sell tabs sit above the shop panel, left of the close button.
    void BuildShopTabs(RectTransform overlay)
    {
        var tabs = Box(overlay, "ShopTabs", 0, 0, 0, 0, Color.clear);
        Stretch(tabs); tabs.GetComponent<Image>().raycastTarget = false;
        shopTabs = tabs.gameObject;
        buyTab = ActionButton(tabs, "BuyTab", "shop.buy", 0, 0, 120, 36, () => owner.SetSellTab(false));
        AnchorRight(buyTab.GetComponent<RectTransform>(), 324, 92);
        sellTab = ActionButton(tabs, "SellTab", "shop.sell", 0, 0, 120, 36, () => owner.SetSellTab(true));
        AnchorRight(sellTab.GetComponent<RectTransform>(), 196, 92);
        shopTabs.SetActive(false);
    }

    void BuildSellBox(RectTransform container)
    {
        sellBoxTotal = Label(container, "SellBoxTotal", "", 0, 0, 364, 24, 15, TextAnchor.MiddleCenter);
        Bottom(sellBoxTotal.rectTransform, 0, 84);
        sellBoxTotal.color = new Color(1f, .85f, .35f);
        sellBoxStatus = Label(container, "SellBoxStatus", "", 0, 0, 364, 22, 13, TextAnchor.MiddleCenter);
        Bottom(sellBoxStatus.rectTransform, 0, 60);
        sellBoxButton = ActionButton(container, "SellBoxButton", "shop.sellAll", 0, 0, 364, 36, () =>
        {
            if (IsDragging) return;
            bool success = owner.TrySellBox(out string message);
            SetSellBoxStatus(message, success);
        });
        sellBoxButton.GetComponent<Image>().color = TabSelected;
        Bottom(sellBoxButton.GetComponent<RectTransform>(), 0, 18);
        SetSellBoxStatus(GameplayLocalization.Text("shop.hint"), true);
        sellBoxTotal.gameObject.SetActive(false);
        sellBoxStatus.gameObject.SetActive(false);
        sellBoxButton.gameObject.SetActive(false);
    }

    void SetSellBoxStatus(string message, bool success)
    {
        sellBoxStatus.text = message;
        sellBoxStatus.color = success ? Accent : new Color(1, .35f, .35f);
    }

    // Switching tabs keeps the window open and drops any half-finished action.
    public void ShowShopTab()
    {
        CloseTradeQuantity(); CloseDetails(); CloseContextMenu(); CancelDrag();
        containerContent.anchoredPosition = Vector2.zero;
        SetSellBoxStatus(GameplayLocalization.Text("shop.hint"), true);
        Refresh(); RefreshShop();
    }

    void BuildShop(RectTransform overlay)
    {
        var panel = Box(
            overlay,
            "ShopPanel",
            0, 0, 400, 0,
            PanelColor
        );

        panel.anchorMin = new Vector2(1, 0);
        panel.anchorMax = Vector2.one;

        panel.offsetMin = new Vector2(-444, 82);
        panel.offsetMax = new Vector2(-44, -135);

        shopPanel = panel.gameObject;

        Box(panel, "Accent", 0, 0, 400, 3, Accent);

        shopTitle = Label(
            panel, "ShopTitle",
            GameplayLocalization.Text("shop.title"), 18, 10, 364, 34, 20
        );

        var viewport = MakeScrollViewport(
            panel,
            "ShopViewport",
            364,
            out shopContent
        );

        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;

        shopViewport = viewport;
        LayoutShopViewport();

        shopStatus = Label(
            panel,
            "ShopStatus",
            GameplayLocalization.Text("shop.choose"),
            0, 0, 364, 40, 14,
            TextAnchor.MiddleCenter
        );

        Bottom(shopStatus.rectTransform, 0, 18);

        shopStatus.color = Accent;
        restockText = Label(panel, "RestockTime", "", 0, 0, 364, 24, 14, TextAnchor.MiddleCenter);
        Bottom(restockText.rectTransform, 0, 62);

        shopPanel.SetActive(false);
    }
    // Fit complete rows between the header and restock timer at either scroll limit.
    void LayoutShopViewport()
    {
        if (!shopViewport) return;
        float available = ((RectTransform)shopPanel.transform).rect.height - 60 - 92;
        int rows = Mathf.Max(1, Mathf.FloorToInt((available + ShopRowStep - ShopRowHeight) / ShopRowStep));
        float margin = Mathf.Max(0, available - ShopRowsHeight(rows)) * .5f;
        shopViewport.offsetMin = new Vector2(18, 92 + margin);
        shopViewport.offsetMax = new Vector2(-18, -60 - margin);
    }

    static int ShopRowsHeight(int count) => count == 0 ? 0 : (count - 1) * ShopRowStep + ShopRowHeight;

    void RefreshShop()
    {
        if (!shopPanel)
            return;

        HideoutNpc npc = owner.ActiveShop;

        shopPanel.SetActive(npc != null && !owner.SellTabOpen);

        if (!npc || owner.SellTabOpen)
            return;

        shopTitle.text = GameplayLocalization.Text("npc." + npc.npcId + ".role");

        shopRows.Clear();
        foreach (Transform child in shopContent)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }

        int row = 0;

        if (npc.shopItems != null)
        {
            foreach (var item in npc.shopItems)
            {
                if (!item)
                    continue;

                LootItemDefinition product = item;

                var itemRow = Box(
                    shopContent,
                    "ShopItem_" + row,
                    0, row * ShopRowStep, 356, ShopRowHeight,
                    Background
                );

                var icon = Box(
                    itemRow,
                    "ItemIcon",
                    8, 8, 64, 64,
                    Color.white
                ).GetComponent<Image>();

                icon.sprite = product.icon;
                icon.preserveAspect = true;
                icon.enabled = product.icon != null;
                icon.raycastTarget = false;

                if (!product.icon)
                {
                    Label(
                        itemRow,
                        "Symbol",
                        product.symbol,
                        8, 8, 64, 64, 24,
                        TextAnchor.MiddleCenter
                    ).color = product.color;
                }

                Label(
                    itemRow,
                    "ItemName",
                    GameplayLocalization.ItemName(product),
                    84, 8, 180, 30, 16
                );

                Label(
                    itemRow,
                    "ItemPrice",
                    $"{NpcLevelRewards.BuyPrice(product):N0} G",
                    84, 34, 170, 22, 15
                ).color = new Color(1f, .85f, .35f);

                var stockLabel = Label(itemRow, "Stock", "", 84, 56, 180, 20, 13);
                var buyButton = ActionButton(
                    itemRow,
                    "BuyButton",
                    GameplayLocalization.Text("shop.buy"),
                    270, 22, 76, 36,
                    () =>
                    {
                        OpenTradeQuantity(product);
                    }
                );

                shopRows.Add(new ShopRow { item = product, stock = stockLabel, button = buyButton, buttonText = buyButton.GetComponentInChildren<Text>() });
                row++;
            }
        }

        shopContent.sizeDelta =
            new Vector2(364, ShopRowsHeight(row));
        shopViewport.GetComponent<ScrollRect>().StopMovement();

        shopContent.anchoredPosition = Vector2.zero;

        shopStatus.text = row == 0
            ? GameplayLocalization.Text("shop.empty")
            : GameplayLocalization.Text("shop.choose");
        UpdateShopStock();
    }

    void UpdateShopStock()
    {
        if (!owner.IsShopOpen || !shopPanel.activeSelf) return;
        var npc = owner.ActiveShop;
        foreach (var row in shopRows)
        {
            int limit = npc.StockLimit(row.item);
            int available = ShopStockState.Available(npc, row.item);
            row.stock.text = limit < 0 ? GameplayLocalization.Text("shop.unlimited") : GameplayLocalization.Text("shop.stock", available, limit);
            row.stock.color = available == 0 ? new Color(1, .35f, .35f) : Muted;
            row.button.interactable = available > 0 && row.item.buyPrice > 0;
            row.buttonText.text = available == 0 ? GameplayLocalization.Text("shop.out") : GameplayLocalization.Text("shop.buy");
        }
        int seconds = ShopStockState.SecondsRemaining(npc);
        restockText.text = GameplayLocalization.Text("shop.restock", seconds / 60, seconds % 60);
    }

    GameObject tradeLayer;
    Text tradeTitle, tradeCount, tradeTotal, tradeBalance, tradeLimit;
    Button tradeConfirm;
    // Purchase quantity dialog; selling goes through the sell tab's sell box.
    LootItemDefinition tradeItem;
    HideoutNpc tradeNpc;
    int tradeQuantity;
    public bool IsTradeQuantityOpen => tradeLayer && tradeLayer.activeSelf;

    void BuildTradeQuantity()
    {
        var layer = Box(canvasRect, "TradeQuantityLayer", 0, 0, 0, 0, new Color(0, 0, 0, .65f));
        Stretch(layer); tradeLayer = layer.gameObject;
        var panel = Box(layer, "TradeQuantityPanel", 0, 0, 440, 330, new Color(.055f, .073f, .09f, 1));
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
        panel.anchoredPosition = Vector2.zero;
        tradeTitle = Label(panel, "Title", "", 16, 12, 408, 42, 22, TextAnchor.MiddleCenter);
        tradeLimit = Label(panel, "Limit", "", 16, 58, 408, 32, 16, TextAnchor.MiddleCenter);
        ActionButton(panel, "Min", "shop.min", 16, 104, 70, 42, () => SetTradeQuantity(1));
        ActionButton(panel, "Minus", "-", 94, 104, 64, 42, () => SetTradeQuantity(tradeQuantity - 1));
        tradeCount = Label(panel, "Count", "", 164, 104, 112, 42, 24, TextAnchor.MiddleCenter);
        ActionButton(panel, "Plus", "+", 282, 104, 64, 42, () => SetTradeQuantity(tradeQuantity < int.MaxValue ? tradeQuantity + 1 : tradeQuantity));
        ActionButton(panel, "Max", "shop.max", 354, 104, 70, 42, () => SetTradeQuantity(TradeMaximum()));
        tradeTotal = Label(panel, "Total", "", 20, 162, 400, 40, 20);
        tradeBalance = Label(panel, "Balance", "", 20, 206, 400, 36, 17);
        tradeConfirm = ActionButton(panel, "Confirm", "shop.confirm", 16, 266, 200, 44, ConfirmTrade);
        ActionButton(panel, "Cancel", "shop.cancel", 224, 266, 200, 44, CloseTradeQuantity);
        tradeLayer.SetActive(false);
    }

    void OpenTradeQuantity(LootItemDefinition item)
    {
        if (!owner.IsShopOpen || IsDragging || !item) return;
        CloseContextMenu();
        tradeItem = item; tradeNpc = owner.ActiveShop;
        tradeQuantity = 1;
        tradeLayer.SetActive(true); tradeLayer.transform.SetAsLastSibling();
        UpdateTradeQuantity();
    }

    int TradeMaximum()
    {
        if (!owner.IsShopOpen || owner.ActiveShop != tradeNpc || !tradeItem) return 0;
        return owner.MaxBuyQuantity(tradeItem);
    }

    void SetTradeQuantity(int quantity)
    {
        tradeQuantity = quantity; UpdateTradeQuantity();
    }

    void UpdateTradeQuantity()
    {
        int max = TradeMaximum();
        tradeQuantity = max == 0 ? 0 : Mathf.Clamp(tradeQuantity, 1, max);
        int price = NpcLevelRewards.BuyPrice(tradeItem);
        long total = (long)price * tradeQuantity;
        tradeTitle.text = GameplayLocalization.Text("shop.purchase", tradeItem);
        tradeLimit.text = GameplayLocalization.Text("shop.limit", price, max);
        tradeCount.text = tradeQuantity.ToString("N0");
        tradeTotal.text = GameplayLocalization.Text("shop.total", total);
        tradeBalance.text = GameplayLocalization.Text("shop.balance", owner.State.Money - total);
        tradeConfirm.interactable = tradeQuantity > 0 && tradeQuantity <= max;
    }

    public void CloseTradeQuantity()
    {
        if (tradeLayer) tradeLayer.SetActive(false);
        tradeItem = null; tradeNpc = null;
    }

    void ConfirmTrade()
    {
        if (!IsTradeQuantityOpen || tradeQuantity <= 0 || tradeQuantity > TradeMaximum()) return;
        bool success = owner.TryBuyItem(tradeItem, tradeQuantity, out string message);
        shopStatus.text = message;
        shopStatus.color = success ? Accent : new Color(1, .35f, .35f);
        if (success) CloseTradeQuantity(); else UpdateTradeQuantity();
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
        armor.gameObject.AddComponent<InventoryEquipmentSlot>().Initialize(this, InventoryEquipment.Armor);
        armorIcon = Box(armor.transform, "Icon", 8, 4, 48, 40, Color.white).GetComponent<Image>(); armorIcon.preserveAspect = true; armorIcon.raycastTarget = false;
        armorSymbol = Label(armor.transform, "Symbol", "", 4, 4, 56, 36, 20, TextAnchor.MiddleCenter);
        armorName = Label(armor.transform, "Name", "", 2, 40, 60, 22, 11, TextAnchor.MiddleCenter);
        var bag = ActionButton(personal, "BackpackEquipment", "", 308, 38, 64, 64, () => owner.Unequip(InventoryEquipment.Backpack));
        bag.gameObject.AddComponent<InventoryEquipmentSlot>().Initialize(this, InventoryEquipment.Backpack);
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

    void BuildContextMenu()
    {
        var layer = Box(canvasRect, "ItemContextLayer", 0, 0, 0, 0, Color.clear);
        Stretch(layer); contextLayer = layer.gameObject;
        var dismiss = contextLayer.AddComponent<EventTrigger>();
        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
        entry.callback.AddListener(_ => CloseContextMenu()); dismiss.triggers.Add(entry);
        string[] keys = { "inventory.info", "inventory.context_use", "inventory.context_split" };
        string[] names = { "ContextInfo", "ContextUse", "ContextSplit" };
        contextMenu = Box(layer, "ItemContextMenu", 0, 0, 180, 8 + keys.Length * 38, new Color(.055f, .073f, .09f, .98f));
        for (int i = 0; i < keys.Length; i++)
        {
            int action = i;
            var button = ActionButton(contextMenu, names[i], keys[i], 4, 4 + i * 38, 172, 38, () => ContextAction(action));
            var label = button.GetComponentInChildren<Text>();
            label.alignment = TextAnchor.MiddleLeft;
            label.rectTransform.offsetMin += new Vector2(10, 0);
            if (i == 1) { contextUse = button; contextUseLabel = label; }
            if (i == 2) contextSplit = button;
        }
        contextLayer.SetActive(false);
    }

    public void OpenContextMenu(InventoryArea area, int slot, Vector2 screenPosition)
    {
        CloseContextMenu();
        if (IsDragging) return;
        var source = owner.InventoryFor(area);
        if (!owner.CanEdit(source)) return;
        var stack = source.At(slot);
        if (stack == null) return;
        Select(area, slot);
        detailsPanel.SetActive(false);
        contextInventory = source; contextStack = stack; contextArea = area;
        contextSlot = slot; contextQuantity = stack.quantity;
        // Wearable items show "Equip" in the use slot instead of "Use".
        bool wearable = stack.item.equipment != InventoryEquipment.None;
        string useKey = wearable ? "inventory.context_equip" : "inventory.context_use";
        localizedLabels[contextUseLabel] = useKey;
        contextUseLabel.text = GameplayLocalization.Text(useKey);
        contextUse.interactable = wearable ? stack.quantity == 1 : stack.item.IsConsumable;
        contextSplit.interactable = stack.quantity > 1 && source.Stacks.Count < source.Capacity;
        contextLayer.SetActive(true); contextLayer.transform.SetAsLastSibling();
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPosition, null, out var point);
        var bounds = canvasRect.rect;
        contextMenu.anchoredPosition = new Vector2(
            Mathf.Clamp(point.x - bounds.xMin, 0, Mathf.Max(0, bounds.width - contextMenu.rect.width)),
            -Mathf.Clamp(bounds.yMax - point.y, 0, Mathf.Max(0, bounds.height - contextMenu.rect.height)));
    }

    public void CloseContextMenu()
    {
        if (contextLayer) contextLayer.SetActive(false);
        contextInventory = null; contextStack = null;
    }

    void ContextAction(int action)
    {
        // Capture and validate the exact stack: a stale menu must never affect a replacement item.
        var source = contextInventory; var stack = contextStack;
        var area = contextArea; int slot = contextSlot;
        bool valid = IsContextMenuOpen && stack != null && owner.InventoryFor(area) == source &&
            source.At(slot) == stack && stack.quantity == contextQuantity;
        CloseContextMenu();
        if (!valid || !owner.CanEdit(source)) return;
        switch (action)
        {
            case 0: Inspect(area, slot); break;
            case 1:
                if (stack.item.equipment != InventoryEquipment.None) owner.Equip(area, slot);
                else owner.UseSlot(area, slot);
                break;
            case 2: Split(area, slot); break;
        }
    }

    void BuildStorage(RectTransform personal)
    {
        pocketCount = Label(personal, "PocketCount", "", 18, isHideout ? 20 : 214, 364, 28, 17);
        pocketViewport = MakeScrollViewport(personal, "PocketViewport", 364, out pocketContent);
        pocketContent.sizeDelta = new Vector2(364, 144);
        for (int i = 0; i < 10; i++)
            pocketSlots[i] = MakeSlot(pocketContent, "PocketSlot_" + i, i % 5 * 72, i / 5 * 72, 64, InventoryArea.Pockets, i);
        bagCount = Label(personal, "BagCount", "", 18, 0, 364, 28, 17);
        bagViewport = MakeScrollViewport(personal, "StorageViewport", 364, out storageContent);
        bagGrid = Box(storageContent, "BackpackGrid", 0, 0, 364, 0, Color.clear);
        // Secure storage is a sibling of the scroll areas and never moves with their content.
        secureSection = Box(personal, "SecureSection", 0, 0, 364, 124, Color.clear);
        Bottom(secureSection, 0, isHideout ? 90 : 14);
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

        lastPanelSize = personalPanel.rect.size;
        LayoutShopViewport();
        lastPocketCapacity = owner.Pockets.Capacity;

        float desiredPocketHeight =
            Mathf.CeilToInt(owner.Pockets.Capacity / 5f) * 72;

        pocketContent.sizeDelta =
            new Vector2(364, desiredPocketHeight);

        float pocketHeight = desiredPocketHeight;

        float pocketTop = isHideout ? 52 : 246;
        Place(pocketViewport, 18, pocketTop, 364, pocketHeight);

        float bagTop = pocketTop + pocketHeight + 12;

        Place(bagCount.rectTransform, 18, bagTop, 364, 28);

        bagViewport.anchorMin = Vector2.zero;
        bagViewport.anchorMax = Vector2.one;

        bagViewport.offsetMin = new Vector2(18, isHideout ? 228 : 152);
        bagViewport.offsetMax = new Vector2(-18, -(bagTop + 32));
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
        var details = Box(overlay, "ItemDetails", 0, 0, 380, 390, new Color(.055f, .073f, .09f, .97f));
        details.anchorMin = details.anchorMax = details.pivot = new Vector2(.5f, .5f);
        details.anchoredPosition = Vector2.zero; detailsPanel = details.gameObject;
        Box(details, "Header", 0, 0, 380, 46, new Color(.12f, .16f, .19f, 1));
        detailName = Label(details, "Name", "", 16, 8, 312, 30, 20);
        ActionButton(details, "CloseDetails", "×", 340, 7, 32, 32, CloseDetails);
        var preview = Box(details, "ItemPreview", 16, 62, 104, 104, new Color(.13f, .17f, .21f, 1));
        detailIcon = Box(preview, "Icon", 8, 8, 88, 88, Color.white).GetComponent<Image>();
        detailIcon.preserveAspect = true; detailIcon.raycastTarget = false;
        detailSymbol = Label(preview, "Symbol", "", 8, 8, 88, 88, 24, TextAnchor.MiddleCenter);
        detailQuantity = Label(details, "Quantity", "", 136, 62, 228, 48, 15);
        detailStats = Label(details, "Stats", "", 136, 116, 228, 50, 14);
        detailStats.color = Accent;
        Box(details, "Divider", 16, 180, 348, 1, new Color(.3f, .37f, .42f, 1));
        Label(details, "DescriptionHeading", "inventory.description", 16, 190, 348, 22, 13);
        detailDescription = Label(details, "Description", "", 16, 218, 348, 62, 15, TextAnchor.UpperLeft);
        Box(details, "Footer", 0, 294, 380, 48, new Color(.10f, .13f, .16f, 1));
        Label(details, "Shortcuts", "inventory.shortcuts", 16, 300, 348, 36, 12);
        use = ActionButton(details, "UseSelected", "inventory.use", 14, 348, 352, 36,
            () => owner.UseItem(selectedArea, selectedSlot));
        use.gameObject.SetActive(false);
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
            foreach (var pair in localizedLabels) if (pair.Key) pair.Key.text = GameplayLocalization.Text(pair.Value);
            Refresh();
            if (owner.IsShopOpen) RefreshShop();
        }
        if (personalPanel.rect.size != lastPanelSize || owner.Pockets.Capacity != lastPocketCapacity) LayoutStorage();
        if (owner.IsOpen) UpdateVitals();
        if (owner.IsShopOpen) UpdateShopStock();
        if (IsTradeQuantityOpen) UpdateTradeQuantity();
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
        // Hide the background hotbar whenever the inventory (including shop and containers) or an NPC dialogue is open.
        bool interacting = owner.IsOpen || (dialogue && dialogue.IsOpen);
        pocketHud.gameObject.SetActive(!interacting);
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
        journal.Hide();
        selectedSlot = -1; inspectedStack = null; CancelDrag(); modal.SetActive(true);
        prompt.transform.parent.gameObject.SetActive(false);
        storageContent.anchoredPosition = Vector2.zero;
        pocketContent.anchoredPosition = Vector2.zero;
        containerContent.anchoredPosition = Vector2.zero;
        SetStatus("");
        SetSellBoxStatus(GameplayLocalization.Text("shop.hint"), true);
        Refresh(); portrait.Show(owner.transform);
        RefreshShop();
    }
    public void CloseDetails() { inspectedStack = null; selectedSlot = -1; if (detailsPanel) detailsPanel.SetActive(false); }
    public void Hide() { CloseTradeQuantity(); CloseDetails(); CloseContextMenu(); CancelDrag(); modal.SetActive(false); portrait.Release(); }
    void OnDisable() { CloseTradeQuantity(); CloseDetails(); CloseContextMenu(); if (ghost) CancelDrag(); if (modal) modal.SetActive(false); if (portrait) portrait.Release(); }
    public void SetStatus(string key, params object[] arguments)
    {
        // Inventory actions are reflected by their slots; no on-screen action notifications.
    }
    public void SetPrompt(LootContainer container, bool available)
    {
        prompt.transform.parent.gameObject.SetActive(false);
    }
    public void Refresh()
    {
        if (moneyText != null && owner != null)
        {
            moneyText.text = GameplayLocalization.Text("shop.money", owner.State.Money);
        }
        CloseContextMenu();
        RebuildBag();
        var container = owner.OpenContainer;
        var contents = owner.ContainerInventory;
        containerPanel.SetActive(contents != null);
        int count = contents == null ? 0 : contents.Stacks.Count;
        RebuildContainer(contents == null ? 0 : contents.Capacity);
        if (owner.Pockets.Capacity != lastPocketCapacity) LayoutStorage();
        bool selling = owner.IsShopOpen && owner.SellTabOpen;
        containerTitle.text = container ? container.LocalizedLabel : owner.IsStashOpen ? GameplayLocalization.Text("shop.stash") : selling ? GameplayLocalization.Text("shop.box") : "";
        containerCount.text = container ? GameplayLocalization.Text("inventory.stacks", count)
            : owner.IsStashOpen || selling ? $"{count} / {contents.Capacity}" : "";
        shopTabs.SetActive(owner.IsShopOpen);
        buyTab.GetComponent<Image>().color = selling ? TabIdle : TabSelected;
        sellTab.GetComponent<Image>().color = selling ? TabSelected : TabIdle;
        takeAll.gameObject.SetActive(!selling);
        sellBoxTotal.gameObject.SetActive(selling);
        sellBoxStatus.gameObject.SetActive(selling);
        sellBoxButton.gameObject.SetActive(selling);
        containerViewport.offsetMin = new Vector2(18, selling ? 116 : 72);
        if (selling)
        {
            long value = owner.SellBoxValue(out int rejected);
            sellBoxTotal.text = rejected > 0 ? GameplayLocalization.Text("shop.excluded", value, rejected) : GameplayLocalization.Text("shop.sale", value);
            sellBoxButton.interactable = value > 0 && !IsDragging;
        }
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
        inspectedStack = null;
        selectedArea = area; selectedSlot = slot;
        Refresh();
    }
    public void Inspect(InventoryArea area, int slot)
    {
        if (IsDragging || !owner.CanEdit(owner.InventoryFor(area))) return;
        selectedArea = area; selectedSlot = slot;
        inspectedStack = owner.InventoryFor(area)?.At(slot);
        Refresh();
    }
    void UpdateDetails()
    {
        var inventory = owner.InventoryFor(selectedArea);
        var stack = inventory?.At(selectedSlot);
        bool visible = stack != null && stack == inspectedStack && !IsDragging;
        detailsPanel.SetActive(visible);
        if (!visible) return;
        detailName.text = GameplayLocalization.ItemName(stack.item);
        detailName.color = stack.item.RarityColor;
        detailDescription.text = GameplayLocalization.ItemDescription(stack.item);
        var weapon = stack.GetWeaponState(owner.Pockets);
        detailQuantity.text = weapon != null ? GameplayLocalization.Text("inventory.loaded", weapon.Loaded, weapon.Capacity) :
            GameplayLocalization.Text("inventory.quantity", stack.quantity, stack.item.StackLimit);
        detailQuantity.text = GameplayLocalization.Text("rarity." + stack.item.rarity) + "\n" + detailQuantity.text;
        var item = stack.item;
        var stats = new List<string>();
        if (item.restoreHealth > 0) stats.Add(GameplayLocalization.Text("inventory.health") + " +" + item.restoreHealth);
        if (item.restoreHunger > 0) stats.Add(GameplayLocalization.Text("inventory.hunger") + " +" + item.restoreHunger);
        if (item.restoreHydration > 0) stats.Add(GameplayLocalization.Text("inventory.hydration") + " +" + item.restoreHydration);
        if (item.equipment == InventoryEquipment.Backpack) stats.Add(GameplayLocalization.Text("inventory.capacity", NpcLevelRewards.BagCapacity(item)));
        if (item.equipment == InventoryEquipment.Armor && item.damageReduction > 0f)
            stats.Add(GameplayLocalization.Text("inventory.armor_reduction", Mathf.RoundToInt(item.damageReduction * 100f)));
        if (weapon != null) stats.Add(GameplayLocalization.WeaponName(weapon.Definition));
        detailStats.text = string.Join("\n", stats);
        detailIcon.sprite = stack.item.icon; detailIcon.enabled = stack.item.icon;
        detailSymbol.text = stack.item.icon ? "" : stack.item.symbol; detailSymbol.color = stack.item.color;
        bool showUse = (selectedArea == InventoryArea.Pockets || selectedArea == InventoryArea.Bag) &&
            stack.item.IsConsumable;
        use.gameObject.SetActive(showUse);
        use.interactable = showUse && !IsDragging;
    }
    public void QuickEquip(InventoryArea area, int slot)
    {
        if (IsDragging) return;
        CloseContextMenu();
        owner.Equip(area, slot);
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
        inspectedStack = null;
        CloseContextMenu();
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
        cell.button.onClick.AddListener(() => {
            var keyboard = Keyboard.current;
            if (keyboard == null || (!keyboard.ctrlKey.isPressed && !keyboard.altKey.isPressed)) Select(input.Area, input.SlotIndex);
        });
        if (area == InventoryArea.Pockets) cell.key.text = Hotkey(slot);
        return cell;
    }
    Slot MakeVisualSlot(Transform parent, string name, float x, float y, float size)
    {
        var button = ActionButton(parent, name, "", x, y, size, size, () => { });
        button.GetComponent<Image>().color = new Color(.13f, .17f, .21f, isHideout ? .95f : .32f);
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
        if (text.StartsWith("inventory.") || text.StartsWith("shop.") || text == "quest.title" || text == "ui.closeEsc") { localizedLabels[label] = text; text = GameplayLocalization.Text(text); }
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
