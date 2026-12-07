#if LFL_BUILD_QA
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

// Compiled only by the dedicated QA build. Normal players contain no test runner or save override.
public sealed class InventoryBuildProbe : MonoBehaviour
{
    public static string SaveOverride { get; private set; }
    string root;
    int stage;
    PlayerInventory inventory;
    PlayerWeaponController controller;
    readonly List<string> results = new List<string>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Boot()
    {
        var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-inventoryQaRoot");
        if (index < 0 || index + 1 >= args.Length) return;
        var go = new GameObject("Inventory build verification"); DontDestroyOnLoad(go);
        var probe = go.AddComponent<InventoryBuildProbe>(); probe.root = Path.GetFullPath(args[index + 1]);
        int phase = Array.IndexOf(args, "-inventoryQaStage"); probe.stage = phase >= 0 ? int.Parse(args[phase + 1]) : 1;
        Directory.CreateDirectory(probe.root); SaveOverride = Path.Combine(probe.root, "inventory.json");
        Application.runInBackground = true;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        probe.StartCoroutine(probe.Guarded(probe.Run()));
    }
    IEnumerator Guarded(IEnumerator routine)
    {
        var pending = new Stack<IEnumerator>(); pending.Push(routine);
        while (pending.Count > 0)
        {
            object yielded = null; bool more = false;
            try { more = pending.Peek().MoveNext(); if (more) yielded = pending.Peek().Current; }
            catch (Exception ex) { File.WriteAllText(Path.Combine(root, "stage" + stage + ".txt"), "FAIL " + ex); Debug.LogException(ex); Application.Quit(2); yield break; }
            if (!more) { pending.Pop(); continue; }
            if (yielded is IEnumerator nested) pending.Push(nested); else yield return yielded;
        }
    }
    void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        results.Add("PASS " + message); Debug.Log("BUILD_QA: " + message);
    }
    IEnumerator Scene(string name)
    {
        Input(false);
        yield return SceneManager.LoadSceneAsync(name);
        yield return null; yield return null;
        inventory = FindAnyObjectByType<PlayerInventory>(); controller = inventory.GetComponent<PlayerWeaponController>();
        foreach (var enemy in FindObjectsByType<RaidEncounter>()) if (!enemy.isCrate) enemy.enabled = false;
        inventory.Close(); inventory.GetComponent<HideoutDialogue>()?.Close();
        InputSystem.EnableDevice(Mouse.current); InputSystem.EnableDevice(Keyboard.current);
        Check(controller.CanControl, "Controller active in " + name);
    }
    void Input(bool fire, bool reload = false)
    {
        if (Mouse.current != null) InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(Screen.width * .7f, Screen.height * .7f), buttons = (ushort)(fire ? 1 : 0) });
        if (Keyboard.current != null) InputSystem.QueueStateEvent(Keyboard.current, reload ? new KeyboardState(Key.R) : new KeyboardState());
    }
    IEnumerator ShootAll(bool raid)
    {
        foreach (var item in ItemCatalog.Load().items.Where(i => i.equipment == InventoryEquipment.Weapon))
        {
            Input(false); yield return new WaitForSeconds(.2f);
            // Equip through the gameplay state API. Test items carry a known, partly filled magazine.
            var stack = new LootStack(item, 1); stack.GetWeaponState(inventory.Pockets, Math.Min(5, item.weapon.Capacity));
            var source = new LootInventory(1); source.AddSingle(stack);
            Check(inventory.State.EquipFrom(source, 0), "Equip " + item.itemId);
            yield return null;
            var weapon = controller.Current; int magazine = weapon.Loaded, reserve = weapon.Reserve, shots = weapon.TotalShots;
            Check(controller.ConsumesAmmunition == raid, "Scene ammunition policy " + item.itemId);
            Input(true); yield return new WaitForSeconds(.45f); Input(false); yield return new WaitForSeconds(.4f);
            int fired = weapon.TotalShots - shots;
            Check(fired > 0 && controller.LastPelletCount > 0, "Mouse input fired " + item.itemId + " shots=" + fired);
            Check(weapon.Loaded == (raid ? magazine - fired : magazine) && weapon.Reserve == reserve,
                (raid ? "Raid consumes" : "Hideout preserves") + " " + item.itemId + " magazine=" + magazine + "->" + weapon.Loaded + " reserve=" + reserve + "->" + weapon.Reserve);
            if (!raid)
            {
                Input(false, true); yield return new WaitForSeconds(.1f); Input(false); yield return new WaitForSeconds(2f);
                Check(weapon.Loaded == magazine && weapon.Reserve == reserve && !weapon.IsReloading, "Hideout reload preserves " + item.itemId);
            }
        }
        ScreenCapture.CaptureScreenshot(Path.Combine(root, raid ? "raid.png" : "hideout.png"));
        yield return new WaitForSeconds(.5f);
    }
    IEnumerator Run()
    {
        yield return null;
        if (stage == 1)
        {
            Check(!File.Exists(SaveOverride), "Isolated fresh save");
            yield return Scene("Hideout_Bunker");
            var c = ItemCatalog.Load(); var state = inventory.State;
            Check(HideoutProgression.SetLevel("qa.medic", InventoryUpgrade.Pockets, 8), "Persist NPC upgrade");
            Check(HideoutProgression.SetProgress("qa.medic", "quest.delivery.count", 4), "Persist NPC counter");
            Check(HideoutProgression.SetFlag("qa.trader", "intro.completed", true), "Persist NPC flag");
            state.ApplyNpcLevel(InventoryUpgrade.Pockets, 8); state.ApplyNpcLevel(InventoryUpgrade.Secure, 8, new[] { 2, 3, 4 });
            var equipment = new LootInventory(2); equipment.Add(c.Find("backpack_large"), 1); equipment.Add(c.Find("armor"), 1);
            Check(state.EquipFrom(equipment, 0) && state.EquipFrom(equipment, 1), "Equip bag and armor");
            state.Bag.Add(c.Find("orange"), 4); state.Bag.Move(0, state.Bag, 7, 4);
            state.Pockets.Add(c.Find("bandage"), 2); state.Secure.Add(c.Find("gold_bar"), 1); state.Secure.Move(0, state.Secure, 3, 1);
            foreach (var ammo in c.items.Where(i => i.category == "Ammunition")) state.Pockets.Add(ammo, 10);
            var stored = new LootStack(c.Find("weapon_revolver"), 1); stored.GetWeaponState(state.Pockets, 2); state.Bag.AddSingle(stored);
            yield return ShootAll(false);
            yield return Scene("Game"); yield return ShootAll(true);
            // Mutate immediately before quit: the exit callback must persist this final change.
            inventory.Pockets.Remove(0, 1);
            File.WriteAllText(Path.Combine(root, "expected.json"), InventorySaveStore.Capture(inventory.State));
            results.Add("READY normal Application.Quit; next process must compare exact snapshot");
        }
        else
        {
            Check(File.Exists(SaveOverride), "Save exists from previous process");
            yield return Scene("Hideout_Bunker");
            Check(HideoutProgression.Level("qa.medic") == 8 && HideoutProgression.UpgradeLevel(InventoryUpgrade.Pockets) == 8 &&
                HideoutProgression.GetProgress("qa.medic", "quest.delivery.count") == 4 && HideoutProgression.GetFlag("qa.trader", "intro.completed"),
                "NPC progress restored across independent processes: level, upgrade, counter, flag");
            Check(InventorySaveStore.Capture(inventory.State) == File.ReadAllText(Path.Combine(root, "expected.json")),
                "Exact restart restoration: items, quantities, slots, equipment, stored/equipped magazines and upgraded capacities");
            ScreenCapture.CaptureScreenshot(Path.Combine(root, "restart.png")); yield return new WaitForSeconds(.5f);
        }
        results.Add("Process=" + System.Diagnostics.Process.GetCurrentProcess().Id + " Save=" + SaveOverride);
        File.WriteAllLines(Path.Combine(root, "stage" + stage + ".txt"), results);
        Application.Quit(0);
    }
}
#endif
