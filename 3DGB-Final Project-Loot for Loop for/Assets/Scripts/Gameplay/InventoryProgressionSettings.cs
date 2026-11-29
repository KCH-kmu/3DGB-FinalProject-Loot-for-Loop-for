using UnityEngine;

[CreateAssetMenu(menuName = "Loot for Loop/Inventory Progression")]
public sealed class InventoryProgressionSettings : ScriptableObject
{
    [Tooltip("Each distinct NPC level unlocks one secure slot, up to five total. Leave empty until levels are decided.")]
    public int[] secureUnlockLevels = System.Array.Empty<int>();
}
