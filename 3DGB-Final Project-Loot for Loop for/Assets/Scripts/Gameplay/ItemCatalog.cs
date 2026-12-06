using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Loot for Loop/Item Catalog")]
public sealed class ItemCatalog : ScriptableObject
{
    public LootItemDefinition[] items = Array.Empty<LootItemDefinition>();
    public static ItemCatalog Load() => Resources.Load<ItemCatalog>("ItemCatalog");
    public LootItemDefinition Find(string itemId) => Array.Find(items, item => item && item.itemId == itemId);
}
