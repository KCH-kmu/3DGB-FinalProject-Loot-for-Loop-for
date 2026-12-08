using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class InventorySaveValidation
{
    const string PhaseKey = "InventorySave.TestPhase", PathKey = "InventorySave.TestPath", ExpectedKey = "InventorySave.TestExpected", SceneKey = "InventorySave.TestScene";
    static double deadline;
    static InventorySaveValidation()
    {
        EditorApplication.playModeStateChanged += ModeChanged;
        if (SessionState.GetInt(PhaseKey, 0) > 0) { deadline = EditorApplication.timeSinceStartup + 90; EditorApplication.update += Tick; }
    }
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
    static string Root => Path.GetFullPath("../.utmp/InventorySave");
    static PlayerInventoryState Fixture()
    {
        var c = ItemCatalog.Load();
        var state = new PlayerInventoryState(c.Find("backpack_large"), c.Find("weapon_revolver"));
        state.ApplyNpcLevel(InventoryUpgrade.Pockets, 8);
        state.ApplyNpcLevel(InventoryUpgrade.Secure, 8, new[] { 2, 3, 4 });
        state.Bag.Add(c.Find("orange"), 4); state.Bag.Move(0, state.Bag, 7, 4);
        state.Pockets.Add(c.Find("bandage"), 2);
        state.Secure.Add(c.Find("gold_bar"), 1); state.Secure.Move(0, state.Secure, 3, 1);
        var source = new LootInventory(1); source.Add(c.Find("armor"), 1); state.EquipFrom(source, 0);
        var stored = new LootStack(c.Find("weapon_revolver"), 1); stored.GetWeaponState(state.Pockets, 2); state.Bag.AddSingle(stored);
        state.Weapon.GetWeaponState(state.Pockets).Tick(100, true, true, false);
        return state;
    }
    [MenuItem("Tools/Gameplay/Inventory/Save/Validate Save Files")]
    public static void ValidateFiles()
    {
        Check(!EditorApplication.isPlaying, "Use Edit mode"); Directory.CreateDirectory(Root);
        string path = Path.Combine(Root, "model-" + Guid.NewGuid().ToString("N") + ".json");
        var catalog = ItemCatalog.Load(); var state = Fixture(); var store = new InventorySaveStore(path);
        Check(store.Load(catalog) == null && !store.WritesBlocked, "Fresh installation");
        Check(store.Save(state, catalog), "First write"); var snapshot = InventorySaveStore.Capture(state);
        Check(InventorySaveStore.Capture(new InventorySaveStore(path).Load(catalog)) == snapshot, "File roundtrip, exact slots/equipment/magazines");
        var before = File.ReadAllBytes(path); Check(store.Save(state, catalog) && before.SequenceEqual(File.ReadAllBytes(path)), "No-op write");
        state.Pockets.Remove(0, 1); Check(store.Save(state, catalog), "Second write"); Check(File.Exists(path + ".bak"), "Backup creation");
        File.WriteAllText(path, "truncated"); var recovered = new InventorySaveStore(path); var loaded = recovered.Load(catalog);
        Check(loaded != null && InventorySaveStore.Capture(loaded) == snapshot, "Corruption recovery");
        Check(recovered.Save(loaded, catalog) && Directory.GetFiles(Root, Path.GetFileName(path) + ".rejected-*").Length == 1, "Quarantine and recovery save");
        var dead = new InventorySaveStore(path).Load(catalog); dead.LoseUnsecuredItems();
        Check(recovered.Save(dead, catalog), "Death saved"); dead = new InventorySaveStore(path).Load(catalog);
        Check(dead.Backpack == null && dead.Armor == null && dead.Weapon == null && dead.Bag.Stacks.Count == 0 && dead.Pockets.Stacks.Count == 0 && dead.Secure.At(3)?.item == catalog.Find("gold_bar") && dead.Pockets.Capacity == 10 && dead.Secure.Capacity == 5, "Death does not resurrect gear; secure/capacity retained");
        int rejected = 0;
        void Reject(Action<InventorySaveStore.SaveData> edit)
        {
            var data = JsonUtility.FromJson<InventorySaveStore.SaveData>(snapshot); edit(data);
            try { InventorySaveStore.Decode(JsonUtility.ToJson(data), catalog); } catch { rejected++; return; }
            throw new Exception("Invalid save accepted");
        }
        Reject(d => d.version = 999); Reject(d => d.bag[0].itemId = "missing_id"); Reject(d => d.bag[0].quantity = -1);
        Reject(d => d.bag[0].slot = 9999); Reject(d => d.pocketCapacity = 999); Reject(d => d.weapon.loaded = 999);
        Reject(d => d.bag[1].slot = d.bag[0].slot); Reject(d => d.armorId = "orange");
        File.WriteAllText(path, "broken"); File.WriteAllText(path + ".bak", "broken backup"); var blocked = new InventorySaveStore(path);
        Check(blocked.Load(catalog) == null && blocked.WritesBlocked && !blocked.Save(state, catalog) && File.ReadAllText(path) == "broken", "Unrecoverable file protected");
        File.WriteAllText(Path.Combine(Root, "file-tests.txt"), "PASS file roundtrip, exact slots, equipment, stored/equipped magazines, capacity upgrades, no-op writes, backup recovery, rejected-file preservation, death persistence; " + rejected + " invalid snapshots rejected.");
        Debug.Log("INVENTORY_SAVE_FILES: PASS (expected corruption errors were tested)");
    }
    [MenuItem("Tools/Gameplay/Inventory/Save/Run Play Restart Check")]
    public static void PlayRestart()
    {
        Check(!EditorApplication.isPlaying && !EditorSceneManager.GetActiveScene().isDirty, "Requires clean Edit scene");
        Directory.CreateDirectory(Root); var path = Path.Combine(Root, "restart-" + Guid.NewGuid().ToString("N") + ".json");
        var state = Fixture(); Check(new InventorySaveStore(path).Save(state, ItemCatalog.Load()), "Seed isolated save");
        SessionState.SetString(ExpectedKey, InventorySaveStore.Capture(state)); SessionState.SetString(PathKey, path);
        SessionState.SetString(SceneKey, EditorSceneManager.GetActiveScene().path); SessionState.SetInt(PhaseKey, 1);
        EditorSceneManager.OpenScene("Assets/Scenes/Game.unity"); EditorApplication.isPlaying = true;
        Debug.Log("SAVE_RESTART_BEGIN phase=" + SessionState.GetInt(PhaseKey, 0));
    }
    static void Tick()
    {
        int phase = SessionState.GetInt(PhaseKey, 0); if (phase != 1 && phase != 3) return;
        if (!EditorApplication.isPlaying)
        {
            if (phase == 3 && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorSceneManager.OpenScene("Assets/Scenes/Hideout_Bunker.unity");
                EditorApplication.isPlaying = true;
            }
            return;
        }
        EditorApplication.QueuePlayerLoopUpdate();
        try
        {
            Check(EditorApplication.timeSinceStartup < deadline, "Restart test timed out");
            var inventory = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>(); if (!inventory || !inventory.Vitals) return;
            var controller = inventory.GetComponent<PlayerWeaponController>();
            Check(controller && controller.ConsumesAmmunition == (phase == 1), "Game/Hideout ammunition policy");
            Check(InventorySaveStore.Capture(inventory.State) == SessionState.GetString(ExpectedKey, ""), "Runtime load differs from saved snapshot");
            if (phase == 1)
            {
                inventory.Pockets.Remove(0, 1);
                SessionState.SetString(ExpectedKey, InventorySaveStore.Capture(inventory.State)); SessionState.SetInt(PhaseKey, 2);
            }
            else { File.WriteAllText(Path.Combine(Root, "play-restart.txt"), "PASS two independent Play sessions (Game then Hideout): startup load, modified holdings saved on exit, full reload with exact slots/equipment/ammo; raid/hideout ammunition policy. Isolated test save; user saves untouched."); SessionState.SetInt(PhaseKey, 4); }
            EditorApplication.isPlaying = false;
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(Root, "play-restart.txt"), "FAIL " + ex); Debug.LogException(ex); SessionState.SetInt(PhaseKey, 4); EditorApplication.isPlaying = false; }
    }
    static void ModeChanged(PlayModeStateChange change)
    {
        if (SessionState.GetInt(PhaseKey, 0) > 0) Debug.Log("SAVE_RESTART_MODE " + change + " phase=" + SessionState.GetInt(PhaseKey, 0));
        if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetInt(PhaseKey, 0) > 0)
        {
            deadline = EditorApplication.timeSinceStartup + 90;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }
        if (change != PlayModeStateChange.EnteredEditMode) return;
        int phase = SessionState.GetInt(PhaseKey, 0);
        if (phase == 2) { SessionState.SetInt(PhaseKey, 3); EditorApplication.update -= Tick; EditorApplication.update += Tick; }
        else if (phase == 4)
        {
            SessionState.EraseString(PathKey); SessionState.SetInt(PhaseKey, 0); EditorApplication.update -= Tick;
            string scene = SessionState.GetString(SceneKey, ""); if (!string.IsNullOrEmpty(scene)) EditorSceneManager.OpenScene(scene);
            Debug.Log("INVENTORY_SAVE_RESTART: " + File.ReadAllText(Path.Combine(Root, "play-restart.txt")));
        }
    }

    [MenuItem("Tools/Gameplay/Inventory/Save/Inspect Restart Check")]
    public static void Inspect()
    {
        Debug.Log("SAVE_RESTART_STATUS phase=" + SessionState.GetInt(PhaseKey, 0) + " playing=" + EditorApplication.isPlaying + " path=" + SessionState.GetString(PathKey, ""));
    }
}
