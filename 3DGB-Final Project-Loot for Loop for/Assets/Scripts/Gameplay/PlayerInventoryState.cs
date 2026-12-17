using System;
using System.Collections.Generic;
using UnityEngine;

public enum InventoryArea { Bag, Container, Pockets, Secure }
// The kind of level reward an NPC gives (see NpcLevelRewards). Storage (보관소) levels grant both pocket (hotkey)
// and secure slots and keep equipment on death at max level; Store (잡화점), Mission (임무소), Weapon (무기점) and
// Guide (안내소) change trades, jobs, weapons and raid awareness.
public enum InventoryUpgrade { None, Pockets, Secure, Storage, Store, Mission, Weapon, Guide, Tailor, Workshop, Medical }

// Owned by the play session, independent of scene objects and UI.
public sealed class PlayerInventoryState
{
    public const int BasePockets = 3, MaxPockets = 10, BaseSecure = 2, MaxSecure = 5;
    public LootInventory Bag { get; }
    public LootInventory Pockets { get; } = new LootInventory(BasePockets);
    public LootInventory Secure { get; } = new LootInventory(BaseSecure);
    // Hideout storage (보관소). Never carried into a raid, so it survives death.
    public const int StashCapacity = 30;
    public LootInventory Stash { get; } = new LootInventory(StashCapacity);
    // Shop sell box (판매 탭): items wait here until sold. Saved, so nothing is lost if the game stops mid-trade.
    public const int SellBoxCapacity = 30;
    public LootInventory SellBox { get; } = new LootInventory(SellBoxCapacity);
    public LootItemDefinition Backpack { get; private set; }
    public LootItemDefinition Armor { get; private set; }
    public LootStack Weapon { get; private set; }
    public event Action EquipmentChanged;
    // 플레이어 소지금
    public int Money { get; private set; } = 1000;

    public event Action<int> MoneyChanged;
    public QuestProgressState Quests { get; } = new QuestProgressState();
    public int QuestItemCount(LootItemDefinition item) => Bag.Count(item) + Stash.Count(item);
    internal void RestoreMoney(int amount) => Money = amount;
    internal void NotifyMoneyChanged() => MoneyChanged?.Invoke(Money);

    // rewardMoney: the money actually paid (level rewards can raise it); defaults to the quest's own reward.
    internal bool TryFinishQuest(QuestDefinition quest, Func<bool> save, out string message, int rewardMoney = -1)
    {
        if (!Quests.CanSubmit(quest, this) || save == null)
        { message = GameplayLocalization.Text("quest.unmet"); return false; }
        if (rewardMoney < 0) rewardMoney = quest.rewardMoney;
        if (rewardMoney > int.MaxValue - Money)
        { message = GameplayLocalization.Text("shop.maxFunds"); return false; }
        if (!Bag.TryQuestExchange(quest, Stash, out Action rollback))
        { message = GameplayLocalization.Text("quest.noSpace"); return false; }
        int oldMoney = Money;
        if (!Quests.TryComplete(quest, out Action undoCompletion))
        { rollback(); message = GameplayLocalization.Text("quest.failed"); return false; }
        Money += rewardMoney;
        bool saved;
        try { saved = save(); }
        catch (Exception ex) { Debug.LogException(ex); saved = false; }
        if (!saved)
        {
            rollback(); Money = oldMoney; undoCompletion();
            message = GameplayLocalization.Text("quest.restored"); return false;
        }
        Bag.NotifyExchange();
        Stash.NotifyExchange();
        if (Money != oldMoney) MoneyChanged?.Invoke(Money);
        message = quest.repeatable ? GameplayLocalization.Text("quest.next") : GameplayLocalization.Text("quest.success");
        return true;
    }

    // 소지금 증가
    public void AddMoney(int amount)
    {
        if (amount <= 0) return;

        Money += amount;
        MoneyChanged?.Invoke(Money);
    }

    // 소지금 사용
    public bool TrySpendMoney(int amount)
    {
        if (amount <= 0 || Money < amount)
            return false;

        Money -= amount;
        MoneyChanged?.Invoke(Money);

        return true;
    }


    internal static PlayerInventoryState Restore(LootItemDefinition backpack, LootItemDefinition armor, LootStack weapon, int pockets, int secure)
    {
        var result = new PlayerInventoryState(backpack) { Armor = armor, Weapon = weapon };
        result.Pockets.TryResize(pockets); result.Secure.TryResize(secure);
        return result;
    }

    public PlayerInventoryState(LootItemDefinition starterBackpack, LootItemDefinition starterWeapon = null)
    {
        Backpack = starterBackpack && starterBackpack.equipment == InventoryEquipment.Backpack ? starterBackpack : null;
        Bag = new LootInventory(NpcLevelRewards.BagCapacity(Backpack));
        if (starterWeapon && starterWeapon.equipment == InventoryEquipment.Weapon && starterWeapon.weapon)
        {
            Weapon = new LootStack(starterWeapon, 1);
            Weapon.GetWeaponState(Pockets, -1); // a full magazine (bigger at 무기점 max level)
        }
    }

    public void ApplyNpcLevel(InventoryUpgrade upgrade, int level, IReadOnlyList<int> secureUnlockLevels = null)
    {
        // Level 1 grants the base size. Earned slots never disappear on a later scene load.
        if (upgrade == InventoryUpgrade.Tailor)
        {
            // 의류점 max level: the equipped backpack holds 4 more items.
            if (Backpack) Bag.TryResize(Math.Max(Bag.Capacity, NpcLevelRewards.BagCapacity(Backpack, level)));
        }
        else if (upgrade == InventoryUpgrade.Store)
        {
            // 잡화점 max level: a bigger sell box.
            if (level >= HideoutNpc.MaxLevel) SellBox.TryResize(Math.Max(SellBox.Capacity, SellBoxCapacity + NpcLevelRewards.SellBoxBonus));
        }
        else if (upgrade == InventoryUpgrade.Storage)
        {
            ApplyNpcLevel(InventoryUpgrade.Pockets, level);
            ApplyNpcLevel(InventoryUpgrade.Secure, level, secureUnlockLevels);
        }
        else if (upgrade == InventoryUpgrade.Pockets)
            Pockets.TryResize(Math.Max(Pockets.Capacity, Math.Clamp(BasePockets + Math.Clamp(level, 1, 8) - 1, BasePockets, MaxPockets)));
        else if (upgrade == InventoryUpgrade.Secure)
        {
            var reached = new HashSet<int>();
            if (secureUnlockLevels != null)
                foreach (int threshold in secureUnlockLevels)
                    if (threshold > 1 && level >= threshold) reached.Add(threshold);
            Secure.TryResize(Math.Max(Secure.Capacity, Math.Min(MaxSecure, BaseSecure + reached.Count)));
        }
    }

    public bool EquipFrom(LootInventory source, int slot)
    {
        var stack = source?.At(slot);
        if (stack == null || stack.quantity != 1 || stack.item.equipment == InventoryEquipment.None) return false;
        var item = stack.item;
        if (item.equipment == InventoryEquipment.Weapon)
        {
            if (!item.weapon) return false;
            var oldWeapon = Weapon;
            Weapon = stack;
            if (!source.ExchangeSingle(slot, oldWeapon)) { Weapon = oldWeapon; return false; }
            Weapon.GetWeaponState(Pockets);
            EquipmentChanged?.Invoke();
            return true;
        }
        var old = item.equipment == InventoryEquipment.Backpack ? Backpack : Armor;
        int capacity = item.equipment == InventoryEquipment.Backpack ? NpcLevelRewards.BagCapacity(item) : Bag.Capacity;
        int countAfterExchange = Bag.Stacks.Count - (source == Bag && !old ? 1 : 0);
        if (countAfterExchange > capacity) return false;
        if (item.equipment == InventoryEquipment.Backpack) Backpack = item; else Armor = item;
        source.ReplaceSingle(slot, old);
        Bag.TryResize(capacity);
        EquipmentChanged?.Invoke();
        return true;
    }

    public bool Unequip(InventoryEquipment equipment)
    {
        if (equipment == InventoryEquipment.Weapon)
        {
            if (Weapon == null) return false;
            var storage = Bag.Stacks.Count < Bag.Capacity ? Bag : Pockets.Stacks.Count < Pockets.Capacity ? Pockets :
                Secure.Stacks.Count < Secure.Capacity ? Secure : null;
            if (storage == null) return false;
            var removed = Weapon; Weapon = null;
            if (!storage.AddSingle(removed)) { Weapon = removed; return false; }
            EquipmentChanged?.Invoke();
            return true;
        }
        var item = equipment == InventoryEquipment.Backpack ? Backpack : equipment == InventoryEquipment.Armor ? Armor : null;
        if (!item || (equipment == InventoryEquipment.Backpack && Bag.Stacks.Count > 0)) return false;
        // A removed backpack must fit outside itself.
        var destination = Pockets.Stacks.Count < Pockets.Capacity ? Pockets :
            Secure.Stacks.Count < Secure.Capacity ? Secure :
            equipment == InventoryEquipment.Armor && Bag.Stacks.Count < Bag.Capacity ? Bag : null;
        if (destination == null) return false;
        if (equipment == InventoryEquipment.Backpack) { Backpack = null; Bag.TryResize(0); }
        else Armor = null;
        destination.Add(item, 1);
        EquipmentChanged?.Invoke();
        return true;
    }

    // keepEquipment (보관소 max level): the equipped weapon, armor and backpack survive; the backpack still loses its contents.
    public void LoseUnsecuredItems(bool keepEquipment = false)
    {
        Weapon?.GetWeaponState(Pockets)?.CancelActions(Time.time);
        if (!keepEquipment)
        {
            Weapon = null;
            Armor = null;
            Backpack = null;
        }
        Bag.Clear();
        if (!Backpack) Bag.TryResize(0);
        Pockets.Clear();
        // Only secure contents and earned pocket/secure capacity survive death.
        EquipmentChanged?.Invoke();
    }
}
