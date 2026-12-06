using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Isolates inventory lifetime from GPU rendering during scene transitions.
[InitializeOnLoad]
public static class ItemSceneTransitionValidation
{
    const string Key = "ItemSceneTransitionValidation.Running";
    const string Output = "../.utmp/ItemPlayQA-20261204/scene-transition-headless.txt";
    static double deadline;
    static int step;
    static AsyncOperation travel;
    static PlayerInventoryState original;
    static ItemSceneTransitionValidation()
    {
        if (SessionState.GetBool(Key, false))
        {
            deadline = EditorApplication.timeSinceStartup + 100;
            EditorApplication.update += Tick;
        }
    }
    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run in a separate headless batch editor.");
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        File.WriteAllText(Output, "RUNNING");
        EditorSceneManager.OpenScene("Assets/Scenes/Game.unity");
        SessionState.SetBool(Key, true);
        step = 0; deadline = EditorApplication.timeSinceStartup + 100;
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }
    public static void RestoreEditor()
    {
        if (EditorApplication.isPlaying || EditorSceneManager.GetActiveScene().isDirty)
            throw new InvalidOperationException("Restore requires a clean Edit-mode editor.");
        EditorSceneManager.OpenScene("Assets/Scenes/Title.unity");
        Debug.Log("ITEM_QA_EDITOR_RESTORED: Title scene, Edit mode.");
    }
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Scene transition timeout");
            EditorApplication.QueuePlayerLoopUpdate();
            if (travel != null && !travel.isDone) return;
            var inv = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
            if (!inv || !inv.Vitals) return;
            foreach (var enemy in UnityEngine.Object.FindObjectsByType<RaidEncounter>()) if (!enemy.isCrate) enemy.enabled = false;
            var catalog = ItemCatalog.Load();
            if (step == 0)
            {
                original = inv.State;
                inv.Bag.Add(catalog.Find("medkit"), 3); inv.Bag.Add(catalog.Find("gold_bar"), 2);
                inv.Pockets.Add(catalog.Find("orange"), 2); inv.Secure.Add(catalog.Find("herbs"), 2);
                travel = SceneManager.LoadSceneAsync("Hideout_Bunker"); step++; return;
            }
            Require(ReferenceEquals(inv.State, original), "Session state identity survives scene load");
            Require(inv.Bag.Count(catalog.Find("medkit")) == 3 && inv.Bag.Count(catalog.Find("gold_bar")) == 2 &&
                inv.Pockets.Count(catalog.Find("orange")) == 2 && inv.Secure.Count(catalog.Find("herbs")) == 2,
                "All four new items retain their quantities and storage areas");
            if (step == 1)
            {
                Require(SceneManager.GetActiveScene().name == "Hideout_Bunker", "Reached hideout");
                travel = SceneManager.LoadSceneAsync("Game"); step++; return;
            }
            Require(SceneManager.GetActiveScene().name == "Game", "Returned to raid");
            var spawner = UnityEngine.Object.FindAnyObjectByType<RaidLootSpawner>();
            var route = UnityEngine.Object.FindAnyObjectByType<RaidRouteDirector>();
            Require(route.EntrySupply && UnityEngine.Object.FindObjectsByType<LootContainer>().Length == spawner.ActiveCount + 1,
                "New raid has random quota plus one entry supply container");
            inv.HandleDeath();
            Require(inv.Bag.Stacks.Count == 0 && inv.Pockets.Stacks.Count == 0 && inv.Secure.Count(catalog.Find("herbs")) == 2 &&
                !inv.State.Backpack && !inv.State.Armor && inv.State.Weapon == null, "Death preserves secure items only");
            Finish("PASS headless Play mode: Game -> Hideout_Bunker -> Game preserves state identity, new item quantities and storage areas; new raid spawn quota plus entry supply; death keeps secure items and removes other storage/equipment.", 0);
        }
        catch (Exception ex) { Finish("FAIL step " + step + "\n" + ex, 1); }
    }
    static void Finish(string message, int code)
    {
        File.WriteAllText(Output, message);
        Debug.Log(message);
        SessionState.SetBool(Key, false); EditorApplication.update -= Tick;
        EditorApplication.Exit(code);
    }
}
