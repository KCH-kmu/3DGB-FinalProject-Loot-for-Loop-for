using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class ShopStockOverride
{
    public LootItemDefinition item;
    [Min(0)] public int maxStock = 10;
    public bool unlimited;
}

// Session-only stock, independent of scene objects. NPC IDs must be unique.
public static class ShopStockState
{
    sealed class Shop
    {
        public double nextRestock;
        public readonly Dictionary<LootItemDefinition, int> remaining = new Dictionary<LootItemDefinition, int>();
    }
    static readonly Dictionary<string, Shop> shops = new Dictionary<string, Shop>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void Reset() => shops.Clear();

    static Shop Get(HideoutNpc npc)
    {
        string key = npc.npcId;
        if (string.IsNullOrWhiteSpace(key)) key = npc.gameObject.scene.name + "/" + npc.gameObject.name;
        double now = Time.realtimeSinceStartupAsDouble;
        double period = Math.Max(1, npc.inventoryUpgrade == InventoryUpgrade.Store ? NpcLevelRewards.StoreRestockSeconds(npc.restockSeconds) : npc.restockSeconds);
        if (!shops.TryGetValue(key, out var shop))
        {
            shop = new Shop { nextRestock = now + period };
            shops.Add(key, shop);
        }
        if (now >= shop.nextRestock)
        {
            shop.remaining.Clear();
            shop.nextRestock += (Math.Floor((now - shop.nextRestock) / period) + 1) * period;
        }
        return shop;
    }

    public static void Initialize(HideoutNpc npc) { if (npc) Get(npc); }

    public static int Available(HideoutNpc npc, LootItemDefinition item)
    {
        if (!npc || !npc.hasShop || !item || npc.shopItems == null || Array.IndexOf(npc.shopItems, item) < 0) return 0;
        var shop = Get(npc);
        int limit = npc.StockLimit(item);
        if (limit < 0) return int.MaxValue;
        return shop.remaining.TryGetValue(item, out int value) ? Mathf.Clamp(value, 0, limit) : limit;
    }

    public static bool TryTake(HideoutNpc npc, LootItemDefinition item, int quantity)
        => TryTake(npc, item, quantity, out _);

    internal static bool TryTake(HideoutNpc npc, LootItemDefinition item, int quantity, out Action rollback)
    {
        rollback = null;
        int available = Available(npc, item);
        if (quantity <= 0 || quantity > available) return false;
        var shop = Get(npc);
        // Get may cross a restock boundary: read the current stock from this same shop.
        int limit = npc.StockLimit(item);
        bool hadEntry = shop.remaining.TryGetValue(item, out int previous);
        available = limit < 0 ? int.MaxValue : hadEntry ? Mathf.Clamp(previous, 0, limit) : limit;
        if (quantity > available) return false;
        rollback = () => { if (hadEntry) shop.remaining[item] = previous; else shop.remaining.Remove(item); };
        if (limit >= 0) shop.remaining[item] = available - quantity;
        return true;
    }

    public static void Return(HideoutNpc npc, LootItemDefinition item, int quantity)
    {
        if (!npc || !item || quantity <= 0) return;
        int limit = npc.StockLimit(item);
        if (limit >= 0) Get(npc).remaining[item] = (int)Math.Min(limit, (long)Available(npc, item) + quantity);
    }

    public static int SecondsRemaining(HideoutNpc npc)
    {
        if (!npc) return 0;
        return (int)Math.Min(int.MaxValue, Math.Max(0, Math.Ceiling(Get(npc).nextRestock - Time.realtimeSinceStartupAsDouble)));
    }
}
