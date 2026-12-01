using UnityEngine;

public enum InventoryEquipment { None, Armor, Backpack, Weapon }

[CreateAssetMenu(menuName = "Loot for Loop/Inventory Item")]
public sealed class LootItemDefinition : ScriptableObject
{
    public string itemId;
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
    [Min(0)] public int restoreHealth;
    [Min(0)] public float restoreHunger;
    [Min(0)] public float restoreHydration;
    public bool IsConsumable => restoreHealth > 0 || restoreHunger > 0 || restoreHydration > 0;
    public int StackLimit => equipment == InventoryEquipment.None ? Mathf.Max(1, maxStack) : 1;
}
