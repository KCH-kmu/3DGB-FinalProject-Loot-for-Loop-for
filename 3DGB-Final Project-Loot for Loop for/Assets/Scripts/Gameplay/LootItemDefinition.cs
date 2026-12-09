using UnityEngine;

public enum InventoryEquipment { None, Armor, Backpack, Weapon }
public enum ItemRarity { Common, Uncommon, Rare }
[System.Flags]
public enum ItemUses { None = 0, Consume = 1, Craft = 2, Deliver = 4, Sell = 8, Equip = 16 }

[CreateAssetMenu(menuName = "Loot for Loop/Inventory Item")]
public sealed class LootItemDefinition : ScriptableObject
{
    public string itemId;
    public string category;
    public bool functionalityPending;
    public ItemRarity rarity;
    public ItemUses uses;
    public bool availableInLoot = true;
    [Min(1)] public int minLootQuantity = 1;
    [Min(1)] public int maxLootQuantity = 3;
    public string displayName;
    [TextArea] public string description;
    public string symbol;
    public Color color = Color.white;
    public Sprite icon;
    [Header("Trade Settings")]

    [Min(0)]
    public int buyPrice = 100;

    [Min(0)]
    public int sellPrice = 50;
    [Min(1)] public int maxStack = 10;
    public InventoryEquipment equipment;
    public WeaponDefinition weapon;
    [Min(1)] public int backpackSlots = 16;
    [Tooltip("Armor only: share of incoming damage removed, e.g. 0.3 = 30%.")]
    [Range(0f, .9f)] public float damageReduction;
    [Min(0)] public int restoreHealth;
    [Min(0)] public float restoreHunger;
    [Min(0)] public float restoreHydration;
    public bool IsConsumable => restoreHealth > 0 || restoreHunger > 0 || restoreHydration > 0;
    public int StackLimit => equipment == InventoryEquipment.None ? Mathf.Max(1, maxStack) : 1;
    public Color RarityColor => rarity == ItemRarity.Rare ? new Color(.80f, .60f, 1f) :
        rarity == ItemRarity.Uncommon ? new Color(.45f, .78f, 1f) : Color.white;
}
