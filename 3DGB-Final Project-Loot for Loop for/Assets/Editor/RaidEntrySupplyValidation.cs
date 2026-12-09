using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class RaidEntrySupplyValidation
{
    const string Running = "RaidEntrySupplyValidation.Running";
    const string Output = "../.utmp/EntrySupply";
    static double deadline;
    static int phase, rounds;
    static AsyncOperation loading;
    static LootStack retained;
    static RaidEntrySupplyValidation()
    {
        if (SessionState.GetBool(Running, false)) BeginTicks();
    }
    static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
    static LootItemDefinition Item(string name) => AssetDatabase.LoadAssetAtPath<LootItemDefinition>("Assets/Gameplay/InventoryItems/" + name + ".asset");

    public static void ConfigureAndCheck()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Game.unity");
        var director = Object.FindAnyObjectByType<RaidRouteDirector>();
        var go = RaidExampleLayout.Loot(null, "Crate", 0, 0, .9f, 0, "시작 보급 상자", "리볼버 x1 / 리볼버 탄약 x24 / 소형 가방 x1");
        go.name = "RaidEntrySupply";
        go.transform.position = Vector3.zero;
        var container = go.AddComponent<LootContainer>();
        container.Configure(new[] { new LootStack(Item("weapon_revolver"), 1), new LootStack(Item("ammo_revolver"), 24), new LootStack(Item("backpack_small"), 1) });
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, "Assets/Gameplay/RaidEntrySupply.prefab");
        Object.DestroyImmediate(go);
        var serialized = new SerializedObject(director);
        serialized.FindProperty("entrySupplyPrefab").objectReferenceValue = prefab.GetComponent<LootContainer>();
        serialized.ApplyModifiedPropertiesWithoutUndo();
        foreach (var point in director.Points)
        {
            Require(RaidRouteDirector.TryGetSupplyPosition(point, out var position), "No clear supply position: " + point.pointLabel);
            point.entrySupplyLocalPosition = point.transform.InverseTransformPoint(position);
            EditorUtility.SetDirty(point);
        }
        EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
        EditorSceneManager.SaveScene(director.gameObject.scene);
        AssetDatabase.SaveAssets();
        InventoryLoadoutValidation.Model();
        SessionState.SetBool(Running, true);
        BeginTicks();
        EditorApplication.isPlaying = true;
    }

    static void BeginTicks()
    {
        phase = rounds = 0;
        deadline = EditorApplication.timeSinceStartup + 120;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        try
        {
            Require(EditorApplication.timeSinceStartup < deadline, "Validation timed out");
            EditorApplication.QueuePlayerLoopUpdate();
            if (loading != null && !loading.isDone) return;
            var inventory = Object.FindAnyObjectByType<PlayerInventory>();
            if (!inventory || !inventory.GetComponent<InventoryView>()) return;
            foreach (var enemy in Object.FindObjectsByType<RaidEncounter>()) enemy.enabled = false;
            var director = Object.FindAnyObjectByType<RaidRouteDirector>();
            if (phase == 0)
            {
                Require(director && director.EntrySupply, "Selected entry has a supply crate");
                Require(director.EntrySupply.transform.parent == director.SpawnPoint.transform, "Supply belongs to actual entry");
                Require(Object.FindObjectsByType<LootContainer>().Count(c => c.name == "RaidEntrySupply") == 1, "Exactly one entry crate");
                foreach (var point in director.Points)
                    Require(point.GetComponentsInChildren<LootContainer>().Length == (point == director.SpawnPoint ? 1 : 0), "No supply at unused point");
                Require(director.EntrySupply.CanOpen(inventory.GetComponent<TopDownPlayer>()), "Supply reachable from actual arrival");
                Require(inventory.NearestContainer() == director.EntrySupply && inventory.Open(director.EntrySupply), "Entry supply discovered and opens normally");
                var contents = director.EntrySupply.Contents;
                Require(contents.Count(Item("weapon_revolver")) == 1 && contents.Count(Item("ammo_revolver")) == 24 && contents.Count(Item("backpack_small")) == 1 && contents.Stacks.Count == 3, "One pistol, 24 matching rounds and a small backpack");
                inventory.Close();
                inventory.State.Unequip(InventoryEquipment.Weapon);
                Require(inventory.State.EquipFrom(contents, contents.Stacks.First(s => s.item == Item("weapon_revolver")).Slot), "Equip pistol directly from crate");
                inventory.Pockets.Clear();
                contents.TransferAllTo(inventory.Pockets);
                var gun = inventory.Weapons.Current;
                Require(gun.StartReload(Time.time), "Supply ammo can reload pistol");
                gun.Tick(Time.time + 30, false, false, false);
                Require(gun.Loaded == 6 && inventory.Pockets.Count(Item("ammo_revolver")) == 18, "Supply uses real pocket ammunition");
                inventory.Pockets.Add(Item("armor"), 1);
                var armor = inventory.Pockets.Stacks.First(s => s.item == Item("armor"));
                Require(inventory.State.EquipFrom(inventory.Pockets, armor.Slot), "Equip armor before death");
                inventory.Secure.Clear(); inventory.Secure.Add(Item("weapon_smg"), 1);
                retained = inventory.Secure.At(0);
                retained.GetWeaponState(inventory.Pockets, 7);
                inventory.GetComponent<RaidHealth>().Damage(1000);
                Require(inventory.State.Weapon == null && !inventory.State.Armor && !inventory.State.Backpack && inventory.Bag.Capacity == 0, "Death loses every equipped item");
                Require(inventory.Bag.Stacks.Count == 0 && inventory.Pockets.Stacks.Count == 0 && inventory.Secure.At(0) == retained, "Only secure items survive");
                loading = SceneManager.LoadSceneAsync("Hideout_Bunker"); phase = 1;
            }
            else if (phase == 1)
            {
                Require(inventory.State.Weapon == null && !inventory.State.Backpack && !inventory.State.Armor && inventory.Bag.Capacity == 0, "Hideout does not restore lost equipment");
                Require(inventory.Secure.At(0) == retained && retained.GetWeaponState(inventory.Pockets).Loaded == 7, "Secure physical weapon and magazine survive");
                Require(!Object.FindObjectsByType<LootContainer>().Any(c => c.name == "RaidEntrySupply"), "No raid supply leaks into hideout");
                if (++rounds == 3)
                {
                    Directory.CreateDirectory(Output);
                    File.WriteAllText(Output + "/checks.txt", "PASS all eight entry positions clear; three raid/death/hideout cycles; exactly one entry-only crate; opening, equipping and reloading its pistol with 24 rounds; equipped gear lost; secure weapon/magazine retained; no automatic gear restoration.");
                    Finish(0); return;
                }
                loading = SceneManager.LoadSceneAsync("Game"); phase = 0;
            }
        }
        catch (Exception ex)
        {
            Directory.CreateDirectory(Output); File.WriteAllText(Output + "/checks.txt", "FAIL " + ex);
            Debug.LogException(ex); Finish(1);
        }
    }
    static void Finish(int code)
    {
        SessionState.SetBool(Running, false);
        EditorApplication.update -= Tick;
        EditorApplication.Exit(code);
    }
}
