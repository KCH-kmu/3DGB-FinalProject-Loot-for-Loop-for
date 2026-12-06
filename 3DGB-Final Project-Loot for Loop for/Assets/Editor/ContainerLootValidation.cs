using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class ContainerLootValidation
{
    const string Output = "../.utmp/ContainerLoot";
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
    [MenuItem("Tools/Gameplay/Inventory/Validate Container Loot Pools")]
    public static void Model()
    {
        var catalog = ItemCatalog.Load(); var settings = Resources.Load<ItemLootSettings>("ItemLootSettings");
        var kinds = new[] { LootContainerKind.Mixed, LootContainerKind.Medical, LootContainerKind.Food, LootContainerKind.Military, LootContainerKind.Salvage };
        var sizes = new[] { 101, 10, 29, 9, 40 };
        var report = new StringBuilder("PASS themed pools and 100000 draws per kind\n");
        Require(LootContainer.KindForLabel("Medical case") == LootContainerKind.Medical &&
            LootContainer.KindForLabel("Field medical case") == LootContainerKind.Medical &&
            LootContainer.KindForLabel("Food supplies") == LootContainerKind.Food &&
            LootContainer.KindForLabel("Military supplies") == LootContainerKind.Military &&
            LootContainer.KindForLabel("Salvage bin") == LootContainerKind.Salvage &&
            LootContainer.KindForLabel("Supply parcels") == LootContainerKind.Mixed &&
            LootContainer.KindForLabel("Abandoned parcels") == LootContainerKind.Mixed &&
            LootContainer.KindForLabel("시작 보급 상자") == LootContainerKind.FixedSupply, "Authored label routing");
        Require(ItemLootSettings.Allows(LootContainerKind.Medical, catalog.Find("medkit")) &&
            !ItemLootSettings.Allows(LootContainerKind.Medical, catalog.Find("orange")) &&
            !ItemLootSettings.Allows(LootContainerKind.Medical, catalog.Find("morphine")), "Medical inclusions/exclusions");
        Require(ItemLootSettings.Allows(LootContainerKind.Food, catalog.Find("rations")) &&
            ItemLootSettings.Allows(LootContainerKind.Food, catalog.Find("water")) &&
            !ItemLootSettings.Allows(LootContainerKind.Food, catalog.Find("medkit")), "Food inclusions/exclusions");
        Require(ItemLootSettings.Allows(LootContainerKind.Military, catalog.Find("weapon_rifle")) &&
            ItemLootSettings.Allows(LootContainerKind.Military, catalog.Find("armor")) &&
            !ItemLootSettings.Allows(LootContainerKind.Military, catalog.Find("backpack_large")), "Military inclusions/exclusions");
        Require(ItemLootSettings.Allows(LootContainerKind.Salvage, catalog.Find("processor")) &&
            ItemLootSettings.Allows(LootContainerKind.Salvage, catalog.Find("bow")) &&
            !ItemLootSettings.Allows(LootContainerKind.Salvage, catalog.Find("gold_bar")), "Salvage inclusions/exclusions");
        for (int k = 0; k < kinds.Length; k++)
        {
            var kind = kinds[k]; var pool = settings.CreatePool(catalog, kind);
            Require(catalog.items.Count(item => ItemLootSettings.Allows(kind, item)) == sizes[k], "Pool size: " + kind);
            var random = new System.Random(20261204); var count = new int[3];
            for (int n = 0; n < 100000; n++)
            {
                var item = pool.Pick(random);
                Require(ItemLootSettings.Allows(kind, item), "Cross-category leakage: " + kind + "/" + item.itemId);
                count[(int)item.rarity]++;
            }
            var expected = kind == LootContainerKind.Food ? new[] { 1.0, 0, 0 } : new[] { .575, .30, .125 };
            for (int i = 0; i < 3; i++) Require(Math.Abs((double)count[i] / 100000 - expected[i]) < .01, "Rarity probability: " + kind);
            var a = pool.Roll(200, new System.Random(42)); var b = pool.Roll(200, new System.Random(42));
            Require(a.Select(s => s.item.itemId + ":" + s.quantity).SequenceEqual(b.Select(s => s.item.itemId + ":" + s.quantity)), "Seeded rolls repeat: " + kind);
            Require(a.All(s => s.quantity >= 1 && s.quantity <= s.item.StackLimit), "Stack bounds: " + kind);
            report.AppendLine(kind + ": " + sizes[k] + " items; common/uncommon/rare counts=" + string.Join("/", count));
        }
        bool rejected = false;
        try { settings.CreatePool(catalog, LootContainerKind.FixedSupply); } catch (InvalidOperationException) { rejected = true; }
        Require(rejected, "Fixed supply cannot get randomized loot");
        Directory.CreateDirectory(Output); File.WriteAllText(Output + "/pool-checks.txt", report.ToString());
        Debug.Log(report.ToString());
    }
    // Called before looting in each raid, including the return raid in the integration check.
    public static void ActiveRaid()
    {
        Require(Application.isPlaying, "Requires Play mode");
        var spawner = UnityEngine.Object.FindAnyObjectByType<RaidLootSpawner>();
        var active = spawner.Candidates.Where(c => c && c.gameObject.activeInHierarchy).Select(c => c.GetComponent<LootContainer>()).ToArray();
        foreach (var container in active)
        {
            Require(container && container.Contents.Stacks.Count > 0, "Spawned container has items");
            Require(container.Contents.Stacks.All(s => ItemLootSettings.Allows(container.LootKind, s.item)), "Wrong spawned loot: " + container.Label);
            Require(ReferenceEquals(container.Contents, container.Contents), "Reading does not reroll");
        }
        var entry = UnityEngine.Object.FindAnyObjectByType<RaidRouteDirector>().EntrySupply;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Gameplay/RaidEntrySupply.prefab").GetComponent<LootContainer>();
        Require(entry.LootKind == LootContainerKind.FixedSupply, "Entry supply type");
        Require(entry.Contents.Stacks.Select(s => s.item.itemId + ":" + s.quantity).SequenceEqual(
            prefab.Contents.Stacks.Select(s => s.item.itemId + ":" + s.quantity)), "Entry supply matches fixed prefab contents");
        Directory.CreateDirectory(Output);
        File.AppendAllText(Output + "/active-raid-checks.txt", "PASS " + DateTime.Now.ToString("s") + ": " + active.Length +
            " live containers obey their themed pools; entry supply unchanged. " + string.Join(", ", active.GroupBy(c => c.LootKind).Select(g => g.Key + "=" + g.Count())) + "\n");
    }
}
