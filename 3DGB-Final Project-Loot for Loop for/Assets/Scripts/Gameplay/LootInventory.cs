using System;
using System.Collections.Generic;

[Serializable]
public sealed class LootStack
{
    public LootItemDefinition item;
    public int quantity;
    // Runtime grid address; authored container entries only serialize item and quantity.
    public int Slot { get; internal set; } = -1;
    [NonSerialized] WeaponState weaponState;
    public LootStack(LootItemDefinition item, int quantity) { this.item = item; this.quantity = quantity; }

    // Magazine state belongs to this physical item, including while stored in a container.
    public WeaponState GetWeaponState(LootInventory pockets, int initialLoaded = 0)
    {
        if (!item || item.equipment != InventoryEquipment.Weapon || !item.weapon) return null;
        if (weaponState == null) weaponState = new WeaponState(item.weapon, pockets, initialLoaded, true);
        else weaponState.BindPockets(pockets);
        return weaponState;
    }
}

public sealed class LootInventory
{
    readonly List<LootStack> stacks = new List<LootStack>();
    public IReadOnlyList<LootStack> Stacks => stacks;
    public int Capacity { get; private set; }
    public event Action Changed;

    public LootInventory(int capacity)
    {
        if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        Capacity = capacity;
    }

    public LootStack At(int slot) => Valid(slot) ? stacks.Find(s => s.Slot == slot) : null;

    // Persistence restores exact grid positions without merging physical weapon instances.
    internal void RestoreStack(LootStack stack, int slot)
    {
        if (stack == null || !stack.item || stack.quantity < 1 || stack.quantity > stack.item.StackLimit || !Valid(slot) || At(slot) != null)
            throw new ArgumentException("Invalid saved inventory stack.");
        stack.Slot = slot; stacks.Add(stack);
    }

    public int Count(LootItemDefinition item)
    {
        if (!item) return 0;
        int count = 0;
        foreach (var stack in stacks) if (stack.item == item) count += stack.quantity;
        return count;
    }

    // Consume matching stacks in hotkey order and notify only after the complete change.
    public int RemoveItem(LootItemDefinition item, int quantity)
    {
        if (!item || quantity <= 0) return 0;
        int remaining = quantity;
        for (int slot = 0; slot < Capacity && remaining > 0; slot++)
        {
            var stack = At(slot);
            if (stack == null || stack.item != item) continue;
            int removed = Math.Min(remaining, stack.quantity);
            Reduce(stack, removed); remaining -= removed;
        }
        if (remaining != quantity) Changed?.Invoke();
        return quantity - remaining;
    }
    public bool TryResize(int capacity)
    {
        if (capacity < 0 || stacks.Count > capacity) return false;
        if (capacity == Capacity) return true;
        Capacity = capacity;
        // Only relocate slots that no longer fit; never discard their contents.
        foreach (var stack in stacks)
            if (stack.Slot >= capacity) stack.Slot = FirstFree();
        Changed?.Invoke();
        return true;
    }

    public int Remove(int slot, int quantity)
    {
        var stack = At(slot);
        if (stack == null || quantity <= 0) return 0;
        int removed = Math.Min(quantity, stack.quantity);
        Reduce(stack, removed);
        Changed?.Invoke();
        return removed;
    }

    public bool AddSingle(LootStack stack)
    {
        if (stack == null || !stack.item || stack.quantity != 1 || stack.Slot != -1 || stacks.Contains(stack)) return false;
        int slot = FirstFree();
        if (slot < 0) return false;
        stack.Slot = slot; stacks.Add(stack); Changed?.Invoke(); return true;
    }

    public bool ExchangeSingle(int slot, LootStack replacement)
    {
        var old = At(slot);
        if (old == null || old.quantity != 1 || (replacement != null &&
            (!replacement.item || replacement.quantity != 1 || replacement.Slot != -1))) return false;
        stacks.Remove(old); old.Slot = -1;
        if (replacement != null) { replacement.Slot = slot; stacks.Add(replacement); }
        Changed?.Invoke(); return true;
    }

    public void Clear()
    {
        foreach (var stack in stacks) stack.Slot = -1;
        stacks.Clear(); Changed?.Invoke();
    }

    // Equipment is always a single item; exchanging it reuses its original storage slot.
    public bool ReplaceSingle(int slot, LootItemDefinition replacement)
    {
        var stack = At(slot);
        if (stack == null || stack.quantity != 1) return false;
        if (replacement) stack.item = replacement;
        else { stacks.Remove(stack); stack.Slot = -1; }
        Changed?.Invoke(); return true;
    }
    bool Valid(int slot) => slot >= 0 && slot < Capacity;
    int FirstFree()
    {
        for (int i = 0; i < Capacity; i++) if (At(i) == null) return i;
        return -1;
    }

    // Keep original stack references so rollback preserves physical weapons and slots.
    Action CaptureRollback()
    {
        var original = stacks.ToArray();
        var quantities = new int[original.Length];
        var slots = new int[original.Length];
        for (int i = 0; i < original.Length; i++)
        { quantities[i] = original[i].quantity; slots[i] = original[i].Slot; }
        return () => {
            foreach (var stack in stacks) stack.Slot = -1;
            stacks.Clear();
            for (int i = 0; i < original.Length; i++)
            { original[i].quantity = quantities[i]; original[i].Slot = slots[i]; stacks.Add(original[i]); }
        };
    }

    // Stage trades without notifying observers until the owning save is committed.
    internal bool TryTradeExchange(LootItemDefinition item, int quantity, int sellSlot, out Action rollback)
    {
        rollback = null;
        if (!item || quantity <= 0) return false;
        var sold = sellSlot >= 0 ? At(sellSlot) : null;
        if (sellSlot >= 0 ? sold == null || sold.item != item || sold.quantity < quantity : AvailableSpace(item) < quantity)
            return false;
        var restore = CaptureRollback();
        if (sellSlot >= 0) Reduce(sold, quantity);
        else if (AddInternal(item, quantity) != quantity) { restore(); return false; }
        rollback = restore;
        return true;
    }

    internal bool TryQuestExchange(QuestDefinition quest, out Action rollback)
    {
        rollback = null;
        if (!quest || !quest.IsValid) return false;
        var restore = CaptureRollback();
        foreach (var entry in quest.requiredItems ?? System.Array.Empty<QuestItemAmount>())
            if (Count(entry.item) < entry.quantity) return false;
        foreach (var entry in quest.requiredItems ?? System.Array.Empty<QuestItemAmount>())
        {
            int remaining = entry.quantity;
            for (int slot = 0; slot < Capacity && remaining > 0; slot++)
            {
                var stack = At(slot);
                if (stack == null || stack.item != entry.item) continue;
                int removed = Math.Min(remaining, stack.quantity);
                Reduce(stack, removed); remaining -= removed;
            }
        }
        if (quest.rewardItems != null)
            foreach (var entry in quest.rewardItems)
                if (AvailableSpace(entry.item) < entry.quantity || AddInternal(entry.item, entry.quantity) != entry.quantity)
                { restore(); return false; }
        rollback = restore;
        return true;
    }

    internal void NotifyExchange() => Changed?.Invoke();

    public int AvailableSpace(LootItemDefinition item)
    {
        if (!item) return 0;
        long space = (long)(Capacity - stacks.Count) * item.StackLimit;
        foreach (var stack in stacks)
            if (stack.item == item) space += Math.Max(0, item.StackLimit - stack.quantity);
        return (int)Math.Min(int.MaxValue, space);
    }

    public bool TryAddExact(LootItemDefinition item, int quantity)
    {
        if (quantity <= 0 || AvailableSpace(item) < quantity) return false;
        AddInternal(item, quantity);
        Changed?.Invoke();
        return true;
    }

    public int Add(LootItemDefinition item, int quantity)
    {
        int added = AddInternal(item, quantity);
        if (added > 0) Changed?.Invoke();
        return added;
    }

    int AddInternal(LootItemDefinition item, int quantity)
    {
        if (!item || quantity <= 0) return 0;
        int remaining = quantity;
        foreach (var stack in stacks)
        {
            if (stack.item != item) continue;
            int moved = Math.Min(remaining, Math.Max(0, item.StackLimit - stack.quantity));
            stack.quantity += moved; remaining -= moved;
            if (remaining == 0) break;
        }
        while (remaining > 0 && stacks.Count < Capacity)
        {
            int moved = Math.Min(remaining, item.StackLimit);
            stacks.Add(new LootStack(item, moved) { Slot = FirstFree() }); remaining -= moved;
        }
        return quantity - remaining;
    }

    public int FreeSlot => FirstFree();

    // Fill only stacks of the same item that already exist here.
    public int TopUpExisting(LootItemDefinition item, int quantity)
    {
        if (!item || quantity <= 0 || item.StackLimit <= 1) return 0;
        int remaining = quantity;
        for (int slot = 0; slot < Capacity && remaining > 0; slot++)
        {
            var stack = At(slot);
            if (stack == null || stack.item != item) continue;
            int moved = Math.Min(remaining, Math.Max(0, item.StackLimit - stack.quantity));
            stack.quantity += moved; remaining -= moved;
        }
        if (remaining != quantity) Changed?.Invoke();
        return quantity - remaining;
    }

    // Start new stacks in empty slots only, never merging into existing ones.
    public int AddToEmpty(LootItemDefinition item, int quantity)
    {
        if (!item || quantity <= 0) return 0;
        int remaining = quantity;
        while (remaining > 0 && stacks.Count < Capacity)
        {
            int moved = Math.Min(remaining, item.StackLimit);
            stacks.Add(new LootStack(item, moved) { Slot = FirstFree() }); remaining -= moved;
        }
        if (remaining != quantity) Changed?.Invoke();
        return quantity - remaining;
    }

    // Retain the compact list-index API for existing callers.
    public int TransferTo(int index, LootInventory destination)
        => index >= 0 && index < stacks.Count ? TransferSlotTo(stacks[index].Slot, destination) : 0;

    public int TransferSlotTo(int slot, LootInventory destination, int quantity = int.MaxValue)
    {
        var source = At(slot);
        if (source == null || destination == null || destination == this || quantity <= 0) return 0;
        if (source.item.equipment == InventoryEquipment.Weapon)
        {
            int empty = destination.FirstFree();
            return empty < 0 ? 0 : Move(slot, destination, empty, 1);
        }
        int moved = destination.AddInternal(source.item, Math.Min(quantity, source.quantity));
        if (moved == 0) return 0;
        Reduce(source, moved); Notify(destination);
        return moved;
    }

    public bool CanMove(int sourceSlot, LootInventory destination, int targetSlot, int quantity)
    {
        var source = At(sourceSlot);
        if (source == null || destination == null || !destination.Valid(targetSlot) || quantity <= 0 || quantity > source.quantity ||
            (destination == this && sourceSlot == targetSlot)) return false;
        var target = destination.At(targetSlot);
        if (target == null) return true;
        if (target.item == source.item && source.item.equipment != InventoryEquipment.Weapon) return target.quantity < source.item.StackLimit;
        return quantity == source.quantity;
    }

    // Atomic drop: observers see both inventories after the transfer completes.
    public int Move(int sourceSlot, LootInventory destination, int targetSlot, int quantity)
    {
        if (!CanMove(sourceSlot, destination, targetSlot, quantity)) return 0;
        var source = At(sourceSlot);
        var target = destination.At(targetSlot);
        int moved = quantity;
        if (target != null && (target.item != source.item || source.item.equipment == InventoryEquipment.Weapon))
        {
            if (destination != this)
            {
                stacks.Remove(source); destination.stacks.Remove(target);
                stacks.Add(target); destination.stacks.Add(source);
            }
            source.Slot = targetSlot; target.Slot = sourceSlot;
        }
        else if (target != null)
        {
            moved = Math.Min(quantity, source.item.StackLimit - target.quantity);
            target.quantity += moved; Reduce(source, moved);
        }
        else if (quantity == source.quantity)
        {
            if (destination != this) { stacks.Remove(source); destination.stacks.Add(source); }
            source.Slot = targetSlot;
        }
        else
        {
            source.quantity -= quantity;
            destination.stacks.Add(new LootStack(source.item, quantity) { Slot = targetSlot });
        }
        Notify(destination); return moved;
    }

    public int Split(int slot)
    {
        var source = At(slot); int empty = FirstFree();
        if (source == null || source.quantity < 2 || empty < 0) return 0;
        return Move(slot, this, empty, source.quantity / 2);
    }

    void Reduce(LootStack stack, int quantity)
    {
        stack.quantity -= quantity;
        if (stack.quantity == 0) { stacks.Remove(stack); stack.Slot = -1; }
    }
    void Notify(LootInventory destination)
    {
        Changed?.Invoke();
        if (destination != this) destination.Changed?.Invoke();
    }

    public int TransferAllTo(LootInventory destination)
    {
        int moved = 0;
        for (int i = stacks.Count - 1; i >= 0; i--) moved += TransferTo(i, destination);
        return moved;
    }
}
