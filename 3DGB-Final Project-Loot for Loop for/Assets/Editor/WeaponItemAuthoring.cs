using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class WeaponItemAuthoring
{
    public const string Folder = "Assets/Gameplay/InventoryItems";
    public static readonly string[] Ids = { "revolver", "rifle", "smg", "shotgun" };
    public static LootItemDefinition Item(WeaponKind kind) => AssetDatabase.LoadAssetAtPath<LootItemDefinition>(Folder + "/weapon_" + Ids[(int)kind] + ".asset");

    public static void Batch()
    {
        try
        {
            CreateItems();
            EditorSceneManager.OpenScene("Assets/Scenes/Game.unity");
            AddRaidWeapons();
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
    [MenuItem("Tools/Gameplay/Weapons/Create Inventory Items")]
    public static void CreateItems()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Use Edit mode.");
        var catalog = Resources.Load<WeaponCatalog>("WeaponCatalog");
        foreach (var weapon in catalog.weapons)
        {
            var item = Item(weapon.kind);
            if (!item)
            {
                item = ScriptableObject.CreateInstance<LootItemDefinition>();
                AssetDatabase.CreateAsset(item, Folder + "/weapon_" + Ids[(int)weapon.kind] + ".asset");
            }
            item.itemId = "weapon_" + Ids[(int)weapon.kind];
            item.displayName = weapon.displayName;
            item.description = "무기 칸에 드래그하거나 장비 착용을 눌러 장착합니다. " + weapon.ammunition.displayName + "을(를) 주머니에 넣어 재장전하세요.";
            item.equipment = InventoryEquipment.Weapon; item.weapon = weapon;
            item.maxStack = 1; item.icon = weapon.icon; item.symbol = "W";
            EditorUtility.SetDirty(item);
        }
        catalog.startingWeapon = Item(WeaponKind.Revolver);
        EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssets();
        Debug.Log("WEAPON_ITEMS: four item definitions and starter revolver configured.");
    }
    [MenuItem("Tools/Gameplay/Weapons/Add Weapons To Raid Containers")]
    public static void AddRaidWeapons()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (Application.isPlaying || scene.name != "Game") throw new InvalidOperationException("Open Game in Edit mode.");
        var containers = UnityEngine.Object.FindObjectsByType<LootContainer>(FindObjectsInactive.Include).OrderBy(c => c.name, StringComparer.Ordinal).ToArray();
        foreach (WeaponKind kind in Enum.GetValues(typeof(WeaponKind)))
        {
            var item = Item(kind);
            if (!item) throw new InvalidOperationException("Create weapon items first.");
            if (containers.Any(c => c.Contents.Stacks.Any(s => s.item == item))) continue;
            var container = containers.First(c => c.Contents.Stacks.Any(s => s.item == item.weapon.ammunition));
            Undo.RecordObject(container, "Add weapon loot");
            container.Configure(container.Contents.Stacks.Select(s => new LootStack(s.item, s.quantity)).Concat(new[] { new LootStack(item, 1) }).ToArray());
            EditorUtility.SetDirty(container);
        }
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        Debug.Log("WEAPON_ITEMS: each weapon family is obtainable in a raid container.");
    }
}
