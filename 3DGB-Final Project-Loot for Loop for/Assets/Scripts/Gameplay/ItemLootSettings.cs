using System;
using System.Linq;
using UnityEngine;

[CreateAssetMenu(menuName = "Loot for Loop/Item Loot Settings")]
public sealed class ItemLootSettings : ScriptableObject
{
    [Min(0)] public float commonWeight = 57.5f;
    [Min(0)] public float uncommonWeight = 30f;
    [Min(0)] public float rareWeight = 12.5f;

    public Pool CreatePool(ItemCatalog catalog, LootContainerKind kind = LootContainerKind.Mixed) =>
        new Pool(catalog, new[] { commonWeight, uncommonWeight, rareWeight }, kind);

    public static bool Allows(LootContainerKind kind, LootItemDefinition item)
    {
        if (!item || !item.availableInLoot || item.functionalityPending) return false;
        return kind switch
        {
            LootContainerKind.Medical => item.category == "Medicine" || item.category == "MedicalMaterial",
            LootContainerKind.Food => item.category == "Food" || item.category == "Drink" || item.category == "Ingredient",
            LootContainerKind.Military => item.category == "Ammunition" ||
                item.equipment == InventoryEquipment.Weapon || item.equipment == InventoryEquipment.Armor,
            LootContainerKind.Salvage => item.category == "Material" || item.category == "Electronics" ||
                item.category == "SupplyMaterial" || item.category == "Trade",
            LootContainerKind.FixedSupply => false,
            _ => true
        };
    }

    // Choose rarity first, then an item within that rarity. Pool size cannot distort rarity odds.
    public sealed class Pool
    {
        readonly LootItemDefinition[][] tiers;
        readonly double[] weights;
        readonly double total;
        public Pool(ItemCatalog catalog, float[] configuredWeights, LootContainerKind kind = LootContainerKind.Mixed)
        {
            if (!catalog) throw new ArgumentNullException(nameof(catalog));
            tiers = new LootItemDefinition[3][]; weights = new double[3];
            for (int i = 0; i < 3; i++)
            {
                tiers[i] = catalog.items.Where(item => Allows(kind, item) && (int)item.rarity == i).ToArray();
                float weight = configuredWeights[i];
                if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0) throw new ArgumentException("Invalid rarity weight.");
                // Empty tiers cannot leak unrelated items into a themed container.
                weights[i] = tiers[i].Length == 0 ? 0 : weight; total += weights[i];
            }
            if (total <= 0) throw new InvalidOperationException("Loot weights must have a positive sum.");
        }
        public LootItemDefinition Pick(System.Random random)
        {
            double value = random.NextDouble() * total;
            for (int tier = 0; tier < 3; tier++)
            {
                if (value < weights[tier]) return tiers[tier][random.Next(tiers[tier].Length)];
                value -= weights[tier];
            }
            throw new InvalidOperationException("Invalid rarity selection.");
        }
        public LootStack[] Roll(int count, System.Random random)
        {
            var result = new LootStack[count];
            for (int i = 0; i < count; i++)
            {
                var item = Pick(random);
                int minimum = Mathf.Clamp(item.minLootQuantity, 1, item.StackLimit);
                int maximum = Mathf.Clamp(item.maxLootQuantity, minimum, item.StackLimit);
                result[i] = new LootStack(item, random.Next(minimum, maximum + 1));
            }
            return result;
        }
    }
}
