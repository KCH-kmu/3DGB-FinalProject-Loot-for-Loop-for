using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-150)]
[RequireComponent(typeof(TopDownPlayer))]
public sealed class PlayerInventory : MonoBehaviour
{
    static PlayerInventoryState session;
    static InventorySaveStore saveStore;
    public static string SavePath
    {
        get
        {
#if LFL_BUILD_QA
            if (!string.IsNullOrEmpty(InventoryBuildProbe.SaveOverride)) return InventoryBuildProbe.SaveOverride;
#endif
#if UNITY_EDITOR
            string testPath = UnityEditor.SessionState.GetString("InventorySave.TestPath", "");
            if (!string.IsNullOrEmpty(testPath)) return testPath;
#endif
            return System.IO.Path.Combine(Application.persistentDataPath, Application.isEditor ? "inventory-editor.json" : "inventory.json");
        }
    }
    public PlayerInventoryState State
    {
        get
        {
            if (session != null) return session;
            saveStore = new InventorySaveStore(SavePath);
            session = saveStore.Load(ItemCatalog.Load()) ?? new PlayerInventoryState(
                Resources.Load<LootItemDefinition>("StarterBackpack"), Resources.Load<WeaponCatalog>("WeaponCatalog")?.startingWeapon);
            return session;
        }
    }
    public LootInventory Bag => State.Bag;
    public LootInventory Pockets => State.Pockets;
    public LootInventory Secure => State.Secure;
    public PlayerVitals Vitals { get; private set; }
    public PlayerWeaponController Weapons => GetComponent<PlayerWeaponController>();
    public LootContainer OpenContainer { get; private set; }
    public HideoutNpc ActiveShop { get; private set; } //현재 거래중인 NPC를 저장하는 변수
    public bool IsShopOpen => ActiveShop != null && IsOpen;
    public bool IsOpen { get; private set; }
    public bool IsBlocking => IsOpen || closedFrame == Time.frameCount;
    TopDownPlayer player;
    InventoryView view;
    LootContainer[] containers;
    bool previousCursorVisible;
    CursorLockMode previousCursorLock;
    int closedFrame = -1;
    bool viewingContainer;
    HideoutDialogue dialogue;
    bool handledDeath;
    float nextSave;
    static readonly Key[] pocketKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
        Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0 };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession() { session = null; saveStore = null; }

    // LateUpdate runs after inventory transfers, equipment exchanges and weapon reload ticks.
    void LateUpdate()
    {
        if (Time.unscaledTime < nextSave) return;
        nextSave = Time.unscaledTime + 1f;
        SaveNow();
    }
    public bool SaveNow() => session != null && saveStore != null && saveStore.Save(session, ItemCatalog.Load());
    void OnApplicationPause(bool paused) { if (paused) SaveNow(); }
    void OnApplicationQuit() => SaveNow();

    void Start()
    {
        player = GetComponent<TopDownPlayer>();
        dialogue = GetComponent<HideoutDialogue>();
        Vitals = GetComponent<PlayerVitals>();
        if (!Vitals) Vitals = gameObject.AddComponent<PlayerVitals>();
        ApplyUpgrade(InventoryUpgrade.Pockets, HideoutProgression.UpgradeLevel(InventoryUpgrade.Pockets));
        ApplyUpgrade(InventoryUpgrade.Secure, HideoutProgression.UpgradeLevel(InventoryUpgrade.Secure));
        containers = FindObjectsByType<LootContainer>();
        view = gameObject.AddComponent<InventoryView>();
        view.Initialize(this);
        Bag.Changed += Refresh;
        Pockets.Changed += Refresh;
        Secure.Changed += Refresh;
        State.EquipmentChanged += Refresh;
        HideoutProgression.Changed += ApplyUpgrade;
    }

    void Update()
    {
        if (!view) return;
        if (dialogue && dialogue.IsBlocking) { view.SetPrompt(null, false); return; }
        var keyboard = Keyboard.current;
        var health = GetComponent<RaidHealth>();
        bool alive = !health || health.health > 0;
        if (!alive) HandleDeath();
        if (IsOpen)
        {
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && view.IsContextMenuOpen)
            { view.CloseContextMenu(); return; }
            if (!alive || !player.InputEnabled || (viewingContainer && (!OpenContainer || !OpenContainer.CanOpen(player))) ||
                (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame ||
                 keyboard.tabKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame))) Close();
            return;
        }
        var nearest = alive && player.InputEnabled ? NearestContainer() : null;
        view.SetPrompt(nearest, alive && player.InputEnabled && (!dialogue || !dialogue.NearbyNpc));
        if (!alive || !player.InputEnabled || keyboard == null || closedFrame == Time.frameCount) return;
        if (keyboard.tabKey.wasPressedThisFrame) Open(null);
        else if (keyboard.eKey.wasPressedThisFrame && nearest) Open(nearest);
        else if (!keyboard.altKey.isPressed && !keyboard.ctrlKey.isPressed)
            for (int i = 0; i < Pockets.Capacity; i++)
                if (keyboard[pocketKeys[i]].wasPressedThisFrame) { UsePocket(i); break; }
    }

    public LootContainer NearestContainer()
    {
        LootContainer nearest = null;
        float best = LootContainer.InteractionRange * LootContainer.InteractionRange;
        if (containers == null) return null;
        foreach (var container in containers)
        {
            if (!container || !container.CanOpen(player)) continue;
            float distance = (container.transform.position - player.transform.position).sqrMagnitude;
            if (distance < best) { best = distance; nearest = container; }
        }
        return nearest;
    }

    public bool Open(LootContainer container)
    {
        if (IsOpen || !view || !player.InputEnabled || (dialogue && dialogue.IsBlocking && !ActiveShop)) return false;
        var health = GetComponent<RaidHealth>();
        if (health && health.health <= 0) return false;
        if (container && !container.CanOpen(player)) return false;
        OpenContainer = container;
        viewingContainer = container;
        if (container) { container.MarkOpened(); container.Contents.Changed += Refresh; }
        previousCursorVisible = Cursor.visible;
        previousCursorLock = Cursor.lockState;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        IsOpen = true;
        view.Show();
        return true;
    }

    //shop open
    public bool OpenShop(HideoutNpc npc)
    {
        if (!npc || !npc.hasShop || IsOpen)
            return false;

        if (dialogue && dialogue.IsOpen)
            return false;

        if (!npc.CanTalk(player))
            return false;

        ActiveShop = npc;

        if (!Open(null))
        {
            ActiveShop = null;
            return false;
        }

        return true;
    }
    public bool TryBuyItem( LootItemDefinition item, out string message)
    {
        // 상점 이용 가능 여부
        if (!IsShopOpen || !item)
        {
            message = "현재 구매할 수 없습니다.";
            return false;
        }

        // 실제 판매 상품인지 확인
        if (ActiveShop.shopItems == null ||
            System.Array.IndexOf(
                ActiveShop.shopItems, item) < 0)
        {
            message = "판매하지 않는 상품입니다.";
            return false;
        }

        int price = item.buyPrice;

        // 잘못된 가격 확인
        if (price <= 0)
        {
            message = "잘못된 상품 가격입니다.";
            return false;
        }

        // 소지금 확인
        if (State.Money < price)
        {
            message = "소지금이 부족합니다.";
            return false;
        }

        // 소지금 차감
        if (!State.TrySpendMoney(price))
        {
            message = "결제에 실패했습니다.";
            return false;
        }

        // 가방에 아이템 추가
        int added = Bag.Add(item, 1);

        // 가방 공간 부족 시 환불
        if (added != 1)
        {
            State.AddMoney(price);

            Refresh();

            message = "가방 공간이 부족합니다.";
            return false;
        }

        // 인벤토리 UI 갱신
        Refresh();

        message =
            $"{item.displayName} 구매 완료 (-{price:N0} G)";

        return true;
    }
    public bool TrySellItem( InventoryArea area, int slot, out string message)
    {
        // 상점 이용 여부 확인
        if (!IsShopOpen)
        {
            message = "상점 이용 중에만 판매할 수 있습니다.";
            return false;
        }

        // 가방에 있는 아이템만 판매 가능
        if (area != InventoryArea.Bag)
        {
            message = "가방에 있는 아이템만 판매할 수 있습니다.";
            return false;
        }

        // 선택한 슬롯의 아이템 확인
        LootStack stack = Bag.At(slot);

        if (stack == null || !stack.item || stack.quantity <= 0)
        {
            message = "판매할 아이템이 없습니다.";
            return false;
        }

        LootItemDefinition item = stack.item;

        int price = item.sellPrice;

        // 판매 가능 여부 확인
        if (price <= 0)
        {
            message = "판매할 수 없는 아이템입니다.";
            return false;
        }

        // 소지금 범위 초과 방지
        if (State.Money > int.MaxValue - price)
        {
            message = "소지금 한도를 초과합니다.";
            return false;
        }

        // 선택한 슬롯에서 아이템 1개 제거
        int removed = Bag.Remove(slot, 1);

        if (removed != 1)
        {
            message = "아이템 판매에 실패했습니다.";
            return false;
        }

        // 판매 금액 지급
        State.AddMoney(price);

        // 인벤토리 갱신
        Refresh();

        message =
            $"{item.displayName} 판매 완료 (+{price:N0} G)";

        return true;
    }

    public void Close()
    {
        if (!IsOpen) return;
        if (OpenContainer) OpenContainer.Contents.Changed -= Refresh;
        OpenContainer = null;
        ActiveShop = null;
        viewingContainer = false;
        IsOpen = false;
        closedFrame = Time.frameCount;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
        if (view) view.Hide();
    }

    public int Take(int index)
    {
        if (!CanTransfer()) return 0;
        int moved = OpenContainer.Contents.TransferTo(index, Bag);
        view.SetStatus(moved > 0 ? "status.taken" : "status.bag_full", moved);
        return moved;
    }

    public int TakeAll()
    {
        if (!CanTransfer()) return 0;
        int moved = OpenContainer.Contents.TransferAllTo(Bag);
        view.SetStatus(OpenContainer.Contents.Stacks.Count == 0 ? "status.taken_all" : "status.taken_partial", moved);
        return moved;
    }

    public LootInventory InventoryFor(bool bag) => InventoryFor(bag ? InventoryArea.Bag : InventoryArea.Container);
    public LootInventory InventoryFor(InventoryArea area)
    {
        switch (area)
        {
            case InventoryArea.Bag: return Bag;
            case InventoryArea.Pockets: return Pockets;
            case InventoryArea.Secure: return Secure;
            default: return OpenContainer ? OpenContainer.Contents : null;
        }
    }

    public bool CanEdit(LootInventory inventory)
    {
        var health = GetComponent<RaidHealth>();
        if (!IsOpen || !player.InputEnabled || (health && health.health <= 0) || (dialogue && dialogue.IsBlocking) ||
            (viewingContainer && (!OpenContainer || !OpenContainer.CanOpen(player)))) { Close(); return false; }
        return inventory != null && (inventory == Bag || inventory == Pockets || inventory == Secure ||
            (OpenContainer && inventory == OpenContainer.Contents));
    }

    public int MoveSlot(LootInventory source, int sourceSlot, LootInventory destination, int targetSlot, int quantity)
        => CanEdit(source) && CanEdit(destination) ? source.Move(sourceSlot, destination, targetSlot, quantity) : 0;

    public int SplitSlot(bool bag, int slot) => SplitSlot(bag ? InventoryArea.Bag : InventoryArea.Container, slot);
    public int SplitSlot(InventoryArea area, int slot)
    {
        var inventory = InventoryFor(area);
        return CanEdit(inventory) ? inventory.Split(slot) : 0;
    }

    public int QuickTransfer(bool bag, int slot) => QuickTransfer(bag ? InventoryArea.Bag : InventoryArea.Container, slot);
    public int QuickTransfer(InventoryArea area, int slot)
    {
        var source = InventoryFor(area);
        var destination = area == InventoryArea.Container ? Bag :
            OpenContainer ? OpenContainer.Contents : area == InventoryArea.Bag ? Pockets : Bag;
        return CanEdit(source) && CanEdit(destination) ? source.TransferSlotTo(slot, destination) : 0;
    }

    public bool Equip(InventoryArea area, int slot)
        => Equip(InventoryFor(area), slot);

    public bool Equip(LootInventory source, int slot)
    {
        bool equipped = CanEdit(source) && State.EquipFrom(source, slot);
        view.SetStatus(equipped ? "status.equipped" : "status.cannot_equip");
        return equipped;
    }

    public void Unequip(InventoryEquipment equipment)
    {
        bool removed = CanEdit(Bag) && State.Unequip(equipment);
        view.SetStatus(removed ? "status.unequipped" : "status.cannot_unequip");
    }

    public bool UsePocket(int slot)
    {
        var health = GetComponent<RaidHealth>();
        if (!player || !player.InputEnabled || (health && health.health <= 0) || (dialogue && dialogue.IsBlocking) ||
            (!IsOpen && IsBlocking)) return false;
        return Consume(Pockets, slot);
    }

    public bool UseSlot(InventoryArea area, int slot)
    {
        var source = InventoryFor(area);
        return CanEdit(source) && Consume(source, slot);
    }

    public int DiscardSlot(InventoryArea area, int slot)
    {
        var source = InventoryFor(area);
        if (!CanEdit(source)) return 0;
        var stack = source.At(slot);
        if (stack == null) return 0;
        int quantity = stack.quantity;
        var item = stack.item;
        source.Remove(slot, quantity);
        view.SetStatus("status.discarded", item, quantity);
        return quantity;
    }

    bool Consume(LootInventory source, int slot)
    {
        var stack = source.At(slot);
        if (stack == null || !Vitals || !Vitals.TryConsume(stack.item))
        {
            if (view) view.SetStatus("status.cannot_use");
            return false;
        }
        var usedItem = stack.item;
        source.Remove(slot, 1);
        if (view) view.SetStatus("status.used", usedItem);
        return true;
    }

    public void HandleDeath()
    {
        if (handledDeath) return;
        handledDeath = true;
        Close();
        State.LoseUnsecuredItems();
        SaveNow();
    }

    void ApplyUpgrade(InventoryUpgrade upgrade, int level)
    {
        var settings = Resources.Load<InventoryProgressionSettings>("InventoryProgressionSettings");
        State.ApplyNpcLevel(upgrade, level, settings ? settings.secureUnlockLevels : null);
    }

    bool CanTransfer()
    {
        return OpenContainer && CanEdit(Bag) && CanEdit(OpenContainer.Contents);
    }

    void Refresh() { if (view && IsOpen) view.Refresh(); }
    void OnDisable() { Close(); SaveNow(); }
    void OnDestroy()
    {
        Close(); HideoutProgression.Changed -= ApplyUpgrade;
        if (session == null) return;
        session.Bag.Changed -= Refresh;
        session.Pockets.Changed -= Refresh;
        session.Secure.Changed -= Refresh;
        session.EquipmentChanged -= Refresh;
    }
}
