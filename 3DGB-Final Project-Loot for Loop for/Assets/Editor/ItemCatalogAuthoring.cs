using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ItemCatalogAuthoring
{
    [MenuItem("Tools/Gameplay/Inventory/Rebuild and Validate Item Catalog")]
    public static void Build()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Resources/ItemCatalog.asset");
        if (!catalog) throw new InvalidOperationException("ItemCatalog asset missing.");
        catalog.items = AssetDatabase.FindAssets("t:LootItemDefinition")
            .Select(g => AssetDatabase.LoadAssetAtPath<LootItemDefinition>(AssetDatabase.GUIDToAssetPath(g)))
            .OrderBy(i => i.itemId, StringComparer.Ordinal).ToArray();
        foreach (var item in catalog.items)
        {
            if (string.IsNullOrEmpty(item.category))
            {
                item.category = item.equipment != InventoryEquipment.None ? "Equipment" :
                    item.itemId.StartsWith("ammo_", StringComparison.Ordinal) ? "Ammunition" :
                    item.itemId == "medical" || item.itemId == "bandage" ? "Medicine" :
                    item.restoreHunger > 0 || item.restoreHydration > 0 ? "Food" : "Material";
                EditorUtility.SetDirty(item);
            }
        }
        GameplayLocalizationAuthoring.Build();
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        if (catalog.items.Any(i => !i || string.IsNullOrWhiteSpace(i.itemId))) throw new Exception("Missing item or ID.");
        if (catalog.items.Select(i => i.itemId).Distinct().Count() != catalog.items.Length) throw new Exception("Duplicate item IDs.");
        var icons = catalog.items.Where(i => i.icon).Select(i => AssetDatabase.GetAssetPath(i.icon)).ToArray();
        if (icons.Distinct().Count() != icons.Length) throw new Exception("An icon is assigned to multiple items.");
        if (catalog.items.Any(i => i.functionalityPending && i.IsConsumable)) throw new Exception("Pending item has an active consumption effect.");
        var allPaths = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/ThirdParty/SwisserMedical" });
        if (allPaths.Length != 16 || allPaths.Any(g => !AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(g))))
            throw new Exception("Medical sprite import failed.");
        var oldWithoutIcons = new[] { "armor", "backpack_small", "backpack_large", "backpack_starter", "water" };
        if (catalog.items.Any(i => !i.icon && !oldWithoutIcons.Contains(i.itemId))) throw new Exception("Unexpected missing icon.");
        foreach (var item in catalog.items)
            if (catalog.Find(item.itemId) != item) throw new Exception("Catalog lookup failed.");
        Directory.CreateDirectory("../.utmp/ItemCatalog");
        File.WriteAllText("../.utmp/ItemCatalog/validation.txt", "PASS\nTotal items: " + catalog.items.Length +
            "\nUnique assigned icons: " + icons.Length + "\nMedical sprites: 16\n" +
            string.Join("\n", catalog.items.Select(i => i.itemId + " | " + i.displayName + " | " + i.category +
                " | " + AssetDatabase.GetAssetPath(i.icon) + " | pending=" + i.functionalityPending)));
        Debug.Log("ITEM_CATALOG_VALIDATED: " + catalog.items.Length + " items, " + icons.Length + " unique icons.");
    }
}
