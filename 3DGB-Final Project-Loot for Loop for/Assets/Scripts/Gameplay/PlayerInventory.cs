using System.Collections.Generic;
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
    // 보관소 창고: the stash fills the container panel while it is open.
    public HideoutNpc ActiveStash { get; private set; }
    public bool IsStashOpen => ActiveStash != null && IsOpen;
    public LootInventory Stash => State.Stash;
    // 판매 탭: the shop's sell box fills the container panel while the sell tab is selected.
    public bool SellTabOpen { get; private set; }
    public LootInventory SellBox => State.SellBox;
    public LootInventory ContainerInventory => OpenContainer ? OpenContainer.Contents : ActiveStash ? Stash :
        IsShopOpen && SellTabOpen ? SellBox : null;
    bool StashOutOfReach => ActiveStash && !ActiveStash.CanTalk(player);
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
    // New Game: drop the loaded inventory so the next access starts from the starter kit.
    public static void ForgetSession() => ResetSession();

    // LateUpdate runs after inventory transfers, equipment exchanges and weapon reload ticks.
    void LateUpdate()
    {
        if (Time.unscaledTime < nextSave) return;
        nextSave = Time.unscaledTime + 1f;
        SaveNow();
    }
    public bool SaveNow()
    {
        bool npcSaved = HideoutProgression.SaveNow();
        return SaveInventoryNow() && npcSaved;
    }
    // Quests and trades live entirely in this file; unrelated NPC save failures must
    // never roll back an inventory transaction that has already reached disk.
    public bool SaveInventoryNow() => session != null && saveStore != null && saveStore.Save(session, ItemCatalog.Load());
    void OnApplicationPause(bool paused) { if (paused) SaveNow(); }
    void OnApplicationQuit() => SaveNow();

    void Start()
    {
        player = GetComponent<TopDownPlayer>();
        dialogue = GetComponent<HideoutDialogue>();
        if (!GetComponent<RaidHealth>()) gameObject.AddComponent<RaidHealth>();
        Vitals = GetComponent<PlayerVitals>();
        if (!Vitals) Vitals = gameObject.AddComponent<PlayerVitals>();
        ApplyUpgrade(InventoryUpgrade.Pockets, HideoutProgression.UpgradeLevel(InventoryUpgrade.Pockets));
        ApplyUpgrade(InventoryUpgrade.Secure, HideoutProgression.UpgradeLevel(InventoryUpgrade.Secure));
        ApplyUpgrade(InventoryUpgrade.Storage, HideoutProgression.UpgradeLevel(InventoryUpgrade.Storage));
        ApplyUpgrade(InventoryUpgrade.Store, HideoutProgression.UpgradeLevel(InventoryUpgrade.Store));
        ApplyUpgrade(InventoryUpgrade.Tailor, HideoutProgression.UpgradeLevel(InventoryUpgrade.Tailor));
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
        UpdateItemUse();
        if (dialogue && dialogue.IsBlocking) { view.SetPrompt(null, false); return; }
        var keyboard = Keyboard.current;
        var health = GetComponent<RaidHealth>();
        bool alive = !health || health.health > 0;
        if (!alive) HandleDeath();
        if (IsOpen)
        {
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && view.IsTradeQuantityOpen)
            { view.CloseTradeQuantity(); return; }
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && view.IsContextMenuOpen)
            { view.CloseContextMenu(); return; }
            if (!alive || !player.InputEnabled || (viewingContainer && (!OpenContainer || !OpenContainer.CanOpen(player))) || StashOutOfReach ||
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

    // Containers created after Start (fallen guards) join the interaction list here.
    public void RegisterContainer(LootContainer container)
    {
        if (!container || (containers != null && System.Array.IndexOf(containers, container) >= 0)) return;
        var list = new List<LootContainer>(containers ?? System.Array.Empty<LootContainer>()) { container };
        containers = list.ToArray();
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
        if (IsOpen || !view || !player.InputEnabled || (dialogue && dialogue.IsBlocking && !ActiveShop && !ActiveStash)) return false;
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
        GameAudio.Play(container ? Sfx.ContainerOpen : Sfx.UiOpen);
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
        SellTabOpen = false;

        if (!Open(null))
        {
            ActiveShop = null;
            return false;
        }

        SellBox.Changed += Refresh;
        return true;
    }

    public void SetSellTab(bool open)
    {
        if (!IsShopOpen || SellTabOpen == open || view.IsDragging) return;
        SellTabOpen = open;
        view.ShowShopTab();
    }

    // What the sell box is worth at this shop; items the shop won't buy are counted in rejected.
    public long SellBoxValue(out int rejected)
    {
        long total = 0; rejected = 0;
        foreach (var stack in SellBox.Stacks)
        {
            int price = SellPrice(stack.item);
            if (price > 0) total += (long)price * stack.quantity; else rejected += stack.quantity;
        }
        return total;
    }

    // Sells every accepted item in the sell box as one trade; refused items stay in the box.
    public bool TrySellBox(out string message)
    {
        if (!IsShopOpen || !SellTabOpen) { message = GameplayLocalization.Text("shop.cannotSell"); return false; }
        long total = SellBoxValue(out _);
        var sold = new List<LootStack>();
        foreach (var stack in SellBox.Stacks) if (SellPrice(stack.item) > 0) sold.Add(stack);
        if (sold.Count == 0)
        { message = SellBox.Stacks.Count == 0 ? GameplayLocalization.Text("shop.deposit") : GameplayLocalization.Text("shop.refused"); return false; }
        if (total > int.MaxValue - State.Money) { message = GameplayLocalization.Text("shop.overLimit"); return false; }
        System.Action restore = null;
        int count = 0;
        foreach (var stack in sold)
        {
            int quantity = stack.quantity;
            if (!SellBox.TryTradeExchange(stack.item, quantity, stack.Slot, out var rollback))
            { restore?.Invoke(); message = GameplayLocalization.Text("shop.changed"); return false; }
            restore ??= rollback; // The first snapshot holds the box as it was before any sale.
            count += quantity;
        }
        if (!CommitTrade((int)total, SellBox, restore, null))
        { message = GameplayLocalization.Text("shop.saleFailed"); return false; }
        message = GameplayLocalization.Text("shop.soldCount", count, total);
        GameAudio.Play(Sfx.CoinSell);
        return true;
    }

    // Unsold items go back to the player when the shop closes; anything that doesn't fit goes to the stash.
    void ReturnSellBox()
    {
        for (int slot = SellBox.Capacity - 1; slot >= 0; slot--)
            if (SellBox.At(slot) != null) LootSlot(SellBox, slot);
        for (int slot = SellBox.Capacity - 1; slot >= 0; slot--)
            if (SellBox.At(slot) != null) SellBox.TransferSlotTo(slot, Stash);
        SaveInventoryNow();
    }

    // 보관소: opens the inventory with the stash in the container panel.
    public bool OpenStash(HideoutNpc npc)
    {
        if (!npc || npc.service != NpcService.Stash || IsOpen || (dialogue && dialogue.IsOpen) || !npc.CanTalk(player))
            return false;
        ActiveStash = npc;
        if (!Open(null)) { ActiveStash = null; return false; }
        Stash.Changed += Refresh;
        Refresh();
        return true;
    }

    public int MaxBuyQuantity(LootItemDefinition item)
    {
        if (!IsShopOpen || !item || NpcLevelRewards.BuyPrice(item) <= 0 || ActiveShop.shopItems == null ||
            System.Array.IndexOf(ActiveShop.shopItems, item) < 0) return 0;
        return Mathf.Min(State.Money / NpcLevelRewards.BuyPrice(item), Bag.AvailableSpace(item), ShopStockState.Available(ActiveShop, item));
    }

    public int MaxSellQuantity(InventoryArea area, int slot)
    {
        if (!IsShopOpen || area != InventoryArea.Bag) return 0;
        var stack = Bag.At(slot);
        int price = stack == null ? 0 : SellPrice(stack.item);
        if (price <= 0) return 0;
        return Mathf.Min(stack.quantity, (int.MaxValue - State.Money) / price);
    }

    // What the open shop pays per item (specialty shops pay full price, the general store less).
    public int SellPrice(LootItemDefinition item) => IsShopOpen && ActiveShop ? ActiveShop.BuybackPrice(item) : 0;

    public bool TryBuyItem(LootItemDefinition item, out string message)
        => TryBuyItem(item, 1, out message);

    public bool TryBuyItem(LootItemDefinition item, int quantity, out string message)
    {
        if (IsShopOpen && item && quantity > ShopStockState.Available(ActiveShop, item))
        { message = GameplayLocalization.Text("shop.short"); return false; }
        if (quantity <= 0 || quantity > MaxBuyQuantity(item))
        { message = GameplayLocalization.Text("shop.check"); return false; }
        int total = NpcLevelRewards.BuyPrice(item) * quantity;
        var npc = ActiveShop;
        if (!ShopStockState.TryTake(npc, item, quantity, out var restoreStock))
        { message = GameplayLocalization.Text("shop.short"); return false; }
        if (!Bag.TryTradeExchange(item, quantity, -1, out var restoreBag))
        { restoreStock(); message = GameplayLocalization.Text("shop.full"); return false; }
        if (!CommitTrade(-total, Bag, restoreBag, restoreStock))
        { message = GameplayLocalization.Text("shop.buyFailed"); return false; }
        message = GameplayLocalization.Text("shop.bought", GameplayLocalization.ItemName(item), quantity, total);
        GameAudio.Play(Sfx.CoinBuy);
        return true;
    }

    public bool TrySellItem(InventoryArea area, int slot, out string message)
        => TrySellItem(area, slot, 1, out message);

    public bool TrySellItem(InventoryArea area, int slot, int quantity, out string message)
    {
        if (IsShopOpen && area == InventoryArea.Bag && Bag.At(slot) != null &&
            !ActiveShop.AcceptsItem(Bag.At(slot).item))
        { message = GameplayLocalization.Text("shop.refused"); return false; }
        if (quantity <= 0 || quantity > MaxSellQuantity(area, slot))
        { message = GameplayLocalization.Text("shop.price"); return false; }
        var item = Bag.At(slot).item;
        int total = SellPrice(item) * quantity;
        if (!Bag.TryTradeExchange(item, quantity, slot, out var restoreBag))
        { message = GameplayLocalization.Text("shop.changed"); return false; }
        if (!CommitTrade(total, Bag, restoreBag, null))
        { message = GameplayLocalization.Text("shop.saleFailed"); return false; }
        message = GameplayLocalization.Text("shop.sold", GameplayLocalization.ItemName(item), quantity, total);
        GameAudio.Play(Sfx.CoinSell);
        return true;
    }

    bool CommitTrade(int moneyDelta, LootInventory changed, System.Action restoreItems, System.Action restoreStock)
    {
        int oldMoney = State.Money;
        State.RestoreMoney(oldMoney + moneyDelta);
        bool saved;
        try { saved = SaveInventoryNow(); }
        catch (System.Exception ex) { Debug.LogException(ex); saved = false; }
        if (!saved)
        {
            restoreItems(); restoreStock?.Invoke(); State.RestoreMoney(oldMoney);
            Refresh(); return false;
        }
        changed.NotifyExchange();
        State.NotifyMoneyChanged();
        Refresh(); return true;
    }

    public void Close()
    {
        if (!IsOpen) return;
        if (OpenContainer) OpenContainer.Contents.Changed -= Refresh;
        OpenContainer = null;
        bool hadShop = ActiveShop;
        ActiveShop = null;
        SellTabOpen = false;
        if (ActiveStash) Stash.Changed -= Refresh;
        ActiveStash = null;
        viewingContainer = false;
        IsOpen = false;
        if (hadShop) { SellBox.Changed -= Refresh; ReturnSellBox(); }
        closedFrame = Time.frameCount;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
        if (view) view.Hide();
        GameAudio.Play(Sfx.UiClose);
    }

    public int Take(int index)
    {
        if (!CanTransfer()) return 0;
        var stacks = ContainerInventory.Stacks;
        int moved = index >= 0 && index < stacks.Count ? LootSlot(ContainerInventory, stacks[index].Slot) : 0;
        view.SetStatus(moved > 0 ? "status.taken" : "status.bag_full", moved);
        GameAudio.Play(moved > 0 ? Sfx.ItemTake : Sfx.UiError);
        return moved;
    }

    public int TakeAll()
    {
        if (!CanTransfer()) return 0;
        int moved = 0;
        var container = ContainerInventory;
        for (int i = container.Stacks.Count - 1; i >= 0; i--)
            if (i < container.Stacks.Count) moved += LootSlot(container, container.Stacks[i].Slot);
        view.SetStatus(ContainerInventory.Stacks.Count == 0 ? "status.taken_all" : "status.taken_partial", moved);
        GameAudio.Play(moved > 0 ? Sfx.ItemTake : Sfx.UiError);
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
            default: return ContainerInventory;
        }
    }

    public bool CanEdit(LootInventory inventory)
    {
        var health = GetComponent<RaidHealth>();
        if (!IsOpen || !player.InputEnabled || (health && health.health <= 0) || (dialogue && dialogue.IsBlocking) ||
            (viewingContainer && (!OpenContainer || !OpenContainer.CanOpen(player))) || StashOutOfReach) { Close(); return false; }
        return inventory != null && (inventory == Bag || inventory == Pockets || inventory == Secure ||
            inventory == ContainerInventory);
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
        if (area == InventoryArea.Container) return CanEdit(source) ? LootSlot(source, slot) : 0;
        var destination = ContainerInventory ?? (area == InventoryArea.Bag ? Pockets : Bag);
        return CanEdit(source) && CanEdit(destination) ? source.TransferSlotTo(slot, destination) : 0;
    }

    // Looting order from a container:
    // 1. top up matching stacks already carried (pockets, bag, secure);
    // 2. the rest goes to empty slots where that item already is;
    // 4. a new item goes to pockets if usable or ammunition (reloads draw from pockets), otherwise to the bag;
    // 3/5. when that area is full: pockets or bag (whichever is left), then secure.
    int LootSlot(LootInventory source, int slot)
    {
        var stack = source?.At(slot);
        if (stack == null) return 0;
        var item = stack.item;
        var carried = new[] { Pockets, Bag, Secure };

        LootInventory home = null;
        foreach (var area in carried)
            if (area.Count(item) > 0) { home = area; break; }
        bool pocketItem = item.IsConsumable || item.category == "Ammunition";
        var order = new List<LootInventory>();
        foreach (var area in new[] { home, pocketItem ? Pockets : Bag, pocketItem ? Bag : Pockets, Secure })
            if (area != null && !order.Contains(area)) order.Add(area);

        // A weapon is a physical instance with its own magazine: move it, never copy it.
        if (item.equipment == InventoryEquipment.Weapon)
        {
            foreach (var area in order)
                if (area.FreeSlot >= 0) return source.Move(slot, area, area.FreeSlot, 1);
            return 0;
        }

        int remaining = stack.quantity;
        foreach (var area in carried) remaining -= area.TopUpExisting(item, remaining);
        foreach (var area in order)
        {
            if (remaining == 0) break;
            remaining -= area.AddToEmpty(item, remaining);
        }
        int moved = stack.quantity - remaining;
        if (moved > 0) source.Remove(slot, moved);
        return moved;
    }

    public bool Equip(InventoryArea area, int slot)
        => Equip(InventoryFor(area), slot);

    public bool Equip(LootInventory source, int slot)
    {
        bool equipped = CanEdit(source) && State.EquipFrom(source, slot);
        view.SetStatus(equipped ? "status.equipped" : "status.cannot_equip");
        GameAudio.Play(equipped ? Sfx.Equip : Sfx.UiError);
        return equipped;
    }

    public void Unequip(InventoryEquipment equipment)
    {
        bool removed = CanEdit(Bag) && State.Unequip(equipment);
        view.SetStatus(removed ? "status.unequipped" : "status.cannot_unequip");
    }

    public bool UsePocket(int slot) => UseItem(InventoryArea.Pockets, slot);

    public bool UseItem(InventoryArea area, int slot)
    {
        var source = area == InventoryArea.Pockets ? Pockets : area == InventoryArea.Bag ? Bag : null;
        var health = GetComponent<RaidHealth>();
        if (source == null || (area == InventoryArea.Bag && !IsOpen) ||
            !player || !player.InputEnabled || (health && health.health <= 0) || (dialogue && dialogue.IsBlocking) ||
            (!IsOpen && IsBlocking)) return false;
        return Consume(source, slot);
    }

    public bool UseSlot(InventoryArea area, int slot)
    {
        var source = InventoryFor(area);
        return CanEdit(source) && Consume(source, slot);
    }

    // Timed use of food, drink and medicine (ItemUseTiming): the item stays in its slot while the timer runs,
    // and is used up only when the timer ends. Weapons cannot fire or reload meanwhile.
    sealed class PendingUse { public LootInventory source; public int slot; public LootItemDefinition item; public float start, end; }
    PendingUse pendingUse;
    public bool IsUsingItem => pendingUse != null;
    public LootItemDefinition UsingItem => pendingUse?.item;
    public float ItemUseProgress => pendingUse == null ? 0 : Mathf.InverseLerp(pendingUse.start, pendingUse.end, Time.time);
    public void CancelItemUse() => pendingUse = null;

    // Play checks: end the running timer now. True when the item was used.
    public bool FinishItemUseNow()
    {
        if (pendingUse == null) return false;
        var item = pendingUse.item; var source = pendingUse.source; int before = source.Count(item);
        pendingUse.end = Time.time; UpdateItemUse();
        return source.Count(item) < before;
    }

    // Starts using the item. Using the same item again stops it; another item replaces it.
    bool Consume(LootInventory source, int slot)
    {
        var stack = source.At(slot);
        if (pendingUse != null)
        {
            bool same = stack != null && stack.item == pendingUse.item && source == pendingUse.source;
            pendingUse = null;
            if (same) return false;
        }
        var weapon = Weapons ? Weapons.Current : null;
        if (stack == null || !Vitals || !Vitals.CanConsume(stack.item) || (weapon != null && weapon.IsReloading))
        {
            if (view) view.SetStatus("status.cannot_use");
            GameAudio.Play(Sfx.UiError);
            return false;
        }
        float now = Time.time;
        pendingUse = new PendingUse { source = source, slot = slot, item = stack.item, start = now, end = now + ItemUseTiming.Seconds(stack.item) };
        return true;
    }

    void UpdateItemUse()
    {
        if (pendingUse == null) return;
        var health = GetComponent<RaidHealth>();
        if ((health && health.health <= 0) || !player || !player.InputEnabled || (dialogue && dialogue.IsBlocking))
        { pendingUse = null; return; }
        if (Time.time < pendingUse.end) return;
        var use = pendingUse; pendingUse = null;
        // The stack may have been moved within its area while the timer ran.
        int slot = use.source.At(use.slot)?.item == use.item ? use.slot : -1;
        if (slot < 0)
            foreach (var stack in use.source.Stacks)
                if (stack.item == use.item) { slot = stack.Slot; break; }
        if (slot < 0 || !Vitals || !Vitals.TryConsume(use.item)) { GameAudio.Play(Sfx.UiError); return; }
        use.source.Remove(slot, 1);
        GameAudio.Play(Sfx.ItemUse);
        if (view) view.SetStatus("status.used", use.item);
    }

    public void HandleDeath()
    {
        if (handledDeath) return;
        handledDeath = true;
        Close();
        // 보관소 at max level keeps the equipped gear.
        State.LoseUnsecuredItems(HideoutProgression.UpgradeLevel(InventoryUpgrade.Storage) >= HideoutNpc.MaxLevel);
        SaveNow();
    }

    void ApplyUpgrade(InventoryUpgrade upgrade, int level)
    {
        var settings = Resources.Load<InventoryProgressionSettings>("InventoryProgressionSettings");
        State.ApplyNpcLevel(upgrade, level, settings ? settings.secureUnlockLevels : null);
    }

    bool CanTransfer()
    {
        return ContainerInventory != null && CanEdit(Bag) && CanEdit(ContainerInventory);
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
