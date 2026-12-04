using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization.Tables;

public static class ItemRolesAuthoring
{
    const string Folder = "Assets/Gameplay/InventoryItems/";
    static readonly Dictionary<string, string[]> Translations = new Dictionary<string, string[]>();
    [MenuItem("Tools/Gameplay/Inventory/Apply Item Roles and Rarities")]
    public static void Apply()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Use Edit mode.");
        Translations.Clear();
        foreach (var path in Directory.GetFiles("Assets/ThirdParty/SwisserFood", "*.png"))
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
            importer.maxTextureSize = 256; importer.alphaIsTransparency = true; importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed; importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear; importer.SaveAndReimport();
        }
        AddFood("cookies", "cookies", "쿠키", "Cookies", "Biscuits", 20, 0);
        AddFood("chocolate_bar", "chocolate_bar", "초콜릿", "Chocolate", "Chocolat", 25, 0);
        AddFood("candy", "candy", "사탕", "Candy", "Bonbons", 10, 0);
        AddFood("chips", "chips_bag", "봉지과자", "Chips", "Chips", 20, 0);
        AddFood("donut", "donut", "도넛", "Donut", "Beignet", 25, 0);
        AddFood("cola_can", "kurkakola", "콜라 캔", "Canned cola", "Cola en canette", 5, 20);
        AddFood("soda_can", "sprunk", "탄산음료 캔", "Canned soda", "Soda en canette", 5, 20);
        AddFood("energy_drink", "energy_drink", "에너지 음료", "Energy drink", "Boisson énergisante", 10, 20);
        AddFood("soda_bottle", "soda_bottle", "페트병 탄산음료", "Bottled soda", "Soda en bouteille", 5, 30);
        AddFood("juice_carton", "juice_carton", "팩 주스", "Juice carton", "Brique de jus", 10, 20);
        AddFood("milk_carton", "milk_carton", "팩 우유", "Milk carton", "Brique de lait", 15, 15);
        var water = Item("water");
        water.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/ThirdParty/SwisserFood/water_bottle.png");
        water.category = "Drink"; EditorUtility.SetDirty(water);
        foreach (var id in new[] { "rations", "carrot", "beet", "turnip" })
        {
            var item = Item(id); item.category = "Ingredient";
            item.restoreHealth = 0; item.restoreHunger = item.restoreHydration = 0; item.maxStack = 10;
            item.description = "조리 재료입니다. 직접 섭취할 수 없습니다.";
            Set("item." + id + ".description", "Cooking ingredient; cannot be consumed directly.", item.description, "Ingrédient de cuisine, non consommable directement.");
            if (id == "rations")
            {
                item.displayName = "감자";
                Set("item.rations.name", "Potato", "감자", "Pomme de terre");
            }
            EditorUtility.SetDirty(item);
        }
        var all = AssetDatabase.FindAssets("t:LootItemDefinition").Select(g => AssetDatabase.LoadAssetAtPath<LootItemDefinition>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
        foreach (var item in all)
        {
            if (item.category == "Tool" || item.category == "Survival")
            {
                item.category = "SupplyMaterial"; item.functionalityPending = false; item.maxStack = 10;
                item.restoreHealth = 0; item.restoreHunger = item.restoreHydration = 0;
                item.description = "제작·납품·판매용 물품입니다. 별도의 사용 기능은 없습니다.";
                Set("item." + item.itemId + ".description", "Crafting, delivery and sale item. No special use function.", item.description,
                    "Objet de fabrication, livraison et vente. Aucune fonction spéciale.");
            }
            item.availableInLoot = item.itemId != "backpack_starter" && !item.functionalityPending;
            item.uses = item.equipment != InventoryEquipment.None ? ItemUses.Equip | ItemUses.Deliver | ItemUses.Sell :
                item.IsConsumable || item.functionalityPending ? ItemUses.Consume | ItemUses.Deliver | ItemUses.Sell :
                item.category == "Valuable" ? ItemUses.Deliver | ItemUses.Sell : ItemUses.Craft | ItemUses.Deliver | ItemUses.Sell;
            item.rarity = item.category == "Valuable" ? ItemRarity.Rare :
                new[] { "Electronics", "MedicalMaterial", "Medicine", "Collectible", "Trade", "Equipment" }.Contains(item.category) ? ItemRarity.Uncommon : ItemRarity.Common;
            if (new[] { "bandage", "gauze", "backpack_small", "backpack_starter", "floppy_disk", "optical_disk" }.Contains(item.itemId)) item.rarity = ItemRarity.Common;
            if (new[] { "medkit", "ifak", "backpack_large", "storage_drive", "catalytic_converter" }.Contains(item.itemId) ||
                item.equipment == InventoryEquipment.Weapon && item.itemId != "weapon_revolver") item.rarity = ItemRarity.Rare;
            item.minLootQuantity = item.category == "Ammunition" ? 6 : 1;
            item.maxLootQuantity = item.category == "Ammunition" ? 12 : item.equipment != InventoryEquipment.None || item.category == "Valuable" ? 1 : 3;
            if (item.functionalityPending)
            {
                item.description = "이번 버전에서는 사용 및 획득 대상에서 제외된 의료품입니다.";
                Set("item." + item.itemId + ".description", "Reserved medical item; not usable or obtainable in this version.", item.description,
                    "Objet médical réservé, non utilisable et exclu du butin dans cette version.");
            }
            EditorUtility.SetDirty(item);
        }
        var settings = AssetDatabase.LoadAssetAtPath<ItemLootSettings>("Assets/Resources/ItemLootSettings.asset");
        if (!settings) { settings = ScriptableObject.CreateInstance<ItemLootSettings>(); AssetDatabase.CreateAsset(settings, "Assets/Resources/ItemLootSettings.asset"); }
        settings.commonWeight = 57.5f; settings.uncommonWeight = 30f; settings.rareWeight = 12.5f; EditorUtility.SetDirty(settings);
        Set("rarity.Common", "Common", "일반", "Commun"); Set("rarity.Uncommon", "Uncommon", "고급", "Peu commun"); Set("rarity.Rare", "Rare", "희귀", "Rare");
        WriteTranslations(); AssetDatabase.SaveAssets(); ItemCatalogAuthoring.Build(); Validate();
    }
    static LootItemDefinition Item(string id) => AssetDatabase.LoadAssetAtPath<LootItemDefinition>(Folder + id + ".asset");
    static void AddFood(string id, string file, string ko, string en, string fr, int hunger, int hydration)
    {
        var item = Item(id);
        if (!item) { item = ScriptableObject.CreateInstance<LootItemDefinition>(); AssetDatabase.CreateAsset(item, Folder + id + ".asset"); }
        item.itemId = id; item.displayName = ko; item.category = hydration > 0 ? "Drink" : "Food";
        item.description = "섭취하면 허기 또는 수분을 회복합니다. 별도의 강화 효과는 없습니다.";
        item.restoreHealth = 0; item.restoreHunger = hunger; item.restoreHydration = hydration; item.maxStack = 5;
        item.equipment = InventoryEquipment.None; item.functionalityPending = false;
        item.icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/ThirdParty/SwisserFood/" + file + ".png");
        EditorUtility.SetDirty(item);
        Set("item." + id + ".name", en, ko, fr);
        Set("item." + id + ".description", "Restores hunger or hydration. Provides no additional buff.", item.description,
            "Restaure la satiété ou l'hydratation. Aucun bonus supplémentaire.");
    }
    static void Set(string key, string en, string ko, string fr) => Translations[key] = new[] { en, ko, fr };
    static void WriteTranslations()
    {
        var lines = File.ReadAllLines(GameplayLocalizationAuthoring.SeedPath).Where(l => string.IsNullOrWhiteSpace(l) || !Translations.ContainsKey(l.Split('\t')[0])).ToList();
        lines.AddRange(Translations.Select(p => p.Key + "\t" + string.Join("\t", p.Value)));
        File.WriteAllLines(GameplayLocalizationAuthoring.SeedPath, lines);
        var collection = LocalizationEditorSettings.GetStringTableCollection(GameplayLocalization.TableName);
        var locales = new[] { "en", "ko", "fr" };
        for (int i = 0; i < locales.Length; i++)
        {
            var table = (StringTable)collection.GetTable(locales[i]);
            foreach (var pair in Translations) table.AddEntry(pair.Key, pair.Value[i]);
            EditorUtility.SetDirty(table);
        }
        EditorUtility.SetDirty(collection.SharedData);
    }
    [MenuItem("Tools/Gameplay/Inventory/Validate Item Roles and Rarities")]
    public static void Validate()
    {
        var catalog = ItemCatalog.Load(); var settings = Resources.Load<ItemLootSettings>("ItemLootSettings");
        Require(catalog.items.Length == 106, "106 item definitions");
        Require(catalog.items.Count(i => i.IsConsumable) == 24, "24 active consumables");
        Require(catalog.items.Count(i => i.availableInLoot) == 101, "101 loot-eligible items");
        foreach (var item in catalog.items)
        {
            Require(!(item.functionalityPending && item.availableInLoot), "Pending item excluded: " + item.itemId);
            Require(item.category != "SupplyMaterial" || !item.IsConsumable && !item.functionalityPending && item.equipment == InventoryEquipment.None, "Supply role: " + item.itemId);
            Require(item.category != "Ingredient" || !item.IsConsumable, "Ingredient not edible: " + item.itemId);
        }
        var pool = settings.CreatePool(catalog); var random = new System.Random(20261204); var counts = new int[3];
        const int trials = 100000;
        for (int n = 0; n < trials; n++) { var item = pool.Pick(random); Require(item.availableInLoot && !item.functionalityPending, "Eligible roll"); counts[(int)item.rarity]++; }
        var expected = new[] { .575, .30, .125 };
        for (int i = 0; i < 3; i++) Require(Math.Abs((double)counts[i] / trials - expected[i]) < .01, "Rarity sample frequency");
        foreach (var stack in pool.Roll(1000, random)) Require(stack.quantity >= 1 && stack.quantity <= stack.item.StackLimit, "Rolled quantity within limit");
        Directory.CreateDirectory("../.utmp/ItemRoles");
        File.WriteAllText("../.utmp/ItemRoles/validation.txt", "PASS: 106 definitions; 24 consumables; 101 eligible drops; ingredient/supply roles; pending exclusions; 100000 rarity draws.\n" +
            string.Join("\n", counts.Select((c, i) => ((ItemRarity)i) + ": " + (100.0 * c / trials).ToString("F3", CultureInfo.InvariantCulture) + "%")) + "\n\n" +
            string.Join("\n", catalog.items.Select(i => i.itemId + " | " + i.displayName + " | " + i.category + " | " + i.rarity + " | " + i.uses + " | loot=" + i.availableInLoot)));
        Debug.Log("ITEM_ROLES_VALIDATED: 106 items, 24 consumables, 101 eligible drops.");
    }
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
}
