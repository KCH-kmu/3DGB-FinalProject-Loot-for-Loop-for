using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

[InitializeOnLoad]
public static class ItemCandidatePlayValidation
{
    const string Key = "ItemCandidateQA.";
    const string Output = "../.utmp/ItemPlayQA-20261204";
    static PlayerInventory inventory;
    static LootContainer crate;
    static LootItemDefinition[] items;
    static int step, index;
    static double next, deadline;
    static string result;
    static ItemCandidatePlayValidation()
    {
        if (SessionState.GetBool(Key + "Running", false))
        {
            deadline = EditorApplication.timeSinceStartup + 100;
            EditorApplication.update += Tick;
        }
    }

    [MenuItem("Tools/Gameplay/Inventory/Run Candidate Play Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlaying || EditorSceneManager.GetActiveScene().isDirty)
            throw new InvalidOperationException("Start in Edit mode with a clean scene.");
        Directory.CreateDirectory(Output);
        SessionState.SetString(Key + "Scene", EditorSceneManager.GetActiveScene().path);
        SessionState.SetBool(Key + "Background", Application.runInBackground);
        SessionState.SetInt(Key + "InputBackground", (int)InputSystem.settings.backgroundBehavior);
        SessionState.SetInt(Key + "InputEditor", (int)InputSystem.settings.editorInputBehaviorInPlayMode);
        SessionState.SetString(Key + "Locale", LocalizationSettings.SelectedLocale ? LocalizationSettings.SelectedLocale.Identifier.Code : "en");
        InventoryValidation.ValidateTransfers();
        GridInventoryValidation.Model();
        InventoryLoadoutValidation.Model();
        WeaponItemValidation.Model();
        File.WriteAllText(Output + "/candidate-checks.txt", "RUNNING");
        EditorSceneManager.OpenScene("Assets/Scenes/Hideout_Bunker.unity");
        SessionState.SetBool(Key + "Running", true);
        step = index = 0; next = 0; result = null;
        deadline = EditorApplication.timeSinceStartup + 100;
        EditorApplication.update -= Tick; EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
    [MenuItem("Tools/Gameplay/Inventory/Restore QA Input Settings")]
    public static void RestoreInputSettings()
    {
        Application.runInBackground = SessionState.GetBool(Key + "Background", false);
        InputSystem.settings.backgroundBehavior = (InputSettings.BackgroundBehavior)SessionState.GetInt(Key + "InputBackground", 0);
        InputSystem.settings.editorInputBehaviorInPlayMode = (InputSettings.EditorInputBehaviorInPlayMode)SessionState.GetInt(Key + "InputEditor", 0);
    }
    static void Tick()
    {
        if (!EditorApplication.isPlaying) return;
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Candidate play checks timed out");
            EditorApplication.QueuePlayerLoopUpdate();
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + .08;
            if (step == 0)
            {
                inventory = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
                if (!inventory || !inventory.Vitals || !GameplayLocalization.Ready) return;
                Application.runInBackground = true;
                var locale = LocalizationSettings.AvailableLocales.Locales.First(l => l.Identifier.Code == "ko");
                LocalizationSettings.SelectedLocale = locale;
                step++; next += 2; return;
            }
            if (step == 1)
            {
                var catalog = ItemCatalog.Load();
                Require(catalog && catalog.items.Length == 106, "106-item catalog loads in Play mode");
                items = catalog.items;
                foreach (var item in items)
                {
                    var source = new LootInventory(3); var target = new LootInventory(3);
                    int count = item.StackLimit + 1;
                    Require(source.Add(item, count) == count, "Add and split by stack limit: " + item.itemId);
                    Require(source.Stacks.All(s => s.quantity <= item.StackLimit), "Stack limit: " + item.itemId);
                    Require(source.TransferAllTo(target) == count && source.Stacks.Count == 0 && target.Count(item) == count,
                        "Transfer conserves quantity: " + item.itemId);
                    Require(source.TransferAllTo(target) == 0, "No duplicated transfer: " + item.itemId);
                }
                var go = new GameObject("Candidate QA Container");
                go.transform.position = inventory.transform.position + Vector3.right;
                var encounter = go.AddComponent<RaidEncounter>(); encounter.isCrate = true; encounter.enabled = false;
                crate = go.AddComponent<LootContainer>(); crate.Contents.TryResize(110);
                foreach (var item in items) Require(crate.Contents.Add(item, 1) == 1, "Fixture item: " + item.itemId);
                Require(inventory.Open(crate), "Open real inventory UI");
                step++; return;
            }
            if (step == 2)
            {
                if (index == items.Length) { step++; index = 0; return; }
                var item = items[index];
                inventory.GetComponent<InventoryView>().Select(InventoryArea.Container, index);
                Canvas.ForceUpdateCanvases();
                var panel = GameObject.Find("ItemDetails").transform;
                var name = panel.Find("Name").GetComponent<Text>().text;
                var description = panel.Find("Description").GetComponent<Text>().text;
                Require(!string.IsNullOrWhiteSpace(name) && !name.StartsWith("["), "Localized name: " + item.itemId);
                Require(!string.IsNullOrWhiteSpace(description) && !description.StartsWith("["), "Localized description: " + item.itemId);
                var icon = panel.Find("Icon").GetComponent<Image>();
                Require(icon.sprite == item.icon && icon.enabled == (item.icon != null), "Detail sprite binding: " + item.itemId);
                Require(GameObject.Find("LootSlot_" + index), "Scrollable grid contains item: " + item.itemId);
                index++; return;
            }
            if (step == 3)
            {
                var health = inventory.GetComponent<RaidHealth>();
                if (!health) health = inventory.gameObject.AddComponent<RaidHealth>();
                var hunger = typeof(PlayerVitals).GetField("hunger", BindingFlags.NonPublic | BindingFlags.Static);
                var hydration = typeof(PlayerVitals).GetField("hydration", BindingFlags.NonPublic | BindingFlags.Static);
                int consumed = 0, blocked = 0;
                foreach (var item in items)
                {
                    inventory.Pockets.Clear(); inventory.Pockets.Add(item, 1);
                    health.health = 10; hunger.SetValue(null, 0f); hydration.SetValue(null, 0f);
                    bool used = inventory.UsePocket(0);
                    Require(used == item.IsConsumable, "Use eligibility: " + item.itemId);
                    Require(inventory.Pockets.Count(item) == (used ? 0 : 1), "Consumption quantity: " + item.itemId);
                    if (!used) { blocked++; continue; }
                    consumed++;
                    Require(health.health == Math.Min(health.maxHealth, 10 + item.restoreHealth), "Health gain: " + item.itemId);
                    Require(Mathf.Approximately(inventory.Vitals.Hunger, Mathf.Min(100, item.restoreHunger)), "Hunger gain: " + item.itemId);
                    Require(Mathf.Approximately(inventory.Vitals.Hydration, Mathf.Min(100, item.restoreHydration)), "Hydration gain: " + item.itemId);
                    health.health = health.maxHealth; hunger.SetValue(null, 100f); hydration.SetValue(null, 100f);
                    inventory.Pockets.Add(item, 1);
                    Require(!inventory.UsePocket(0) && inventory.Pockets.Count(item) == 1, "No waste at full vitals: " + item.itemId);
                }
                inventory.Pockets.Clear(); inventory.Bag.Clear();
                var preview = new[] { "medkit", "firstaid", "ifak", "gauze", "tourniquet", "splint", "morphine", "adrenaline_shot",
                    "orange", "coconut", "raspberry", "cherry", "herbs", "gold_bar", "processor", "fishing_rod" };
                foreach (var id in preview) inventory.Bag.Add(ItemCatalog.Load().Find(id), 1);
                inventory.GetComponent<InventoryView>().Select(InventoryArea.Bag, 0);
                result = "PASS 106 catalog items: stack limits, transfer conservation, repeated transfer rejection, Korean names/descriptions, UI sprite bindings and use eligibility.\n" +
                    "Consumables verified: " + consumed + "; non-consumables rejected: " + blocked + ".\n" +
                    "Every consumable: correct health/hunger/hydration gain, exactly one consumed, full-vitals rejection without loss.\n";
                step++; next += 1; return;
            }
            if (step == 4)
            {
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "/01-candidates-medkit.png"));
                step++; next += 1; return;
            }
            if (step == 5)
            {
                inventory.GetComponent<InventoryView>().Select(InventoryArea.Bag, 4);
                step++; next += 1; return;
            }
            if (step == 6)
            {
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "/02-pending-tourniquet.png"));
                step++; next += 1; return;
            }
            if (step == 7) Finish(result);
        }
        catch (Exception ex) { Finish("FAIL step " + step + " index " + index + "\n" + ex); }
    }
    static void Finish(string report)
    {
        File.WriteAllText(Output + "/candidate-checks.txt", report);
        if (report.StartsWith("PASS")) Debug.Log(report); else Debug.LogError(report);
        EditorApplication.update -= Tick;
        SessionState.SetBool(Key + "Running", false);
        var locale = LocalizationSettings.AvailableLocales.Locales.FirstOrDefault(l => l.Identifier.Code == SessionState.GetString(Key + "Locale", "en"));
        if (locale) LocalizationSettings.SelectedLocale = locale;
        Application.runInBackground = SessionState.GetBool(Key + "Background", false);
        InputSystem.settings.backgroundBehavior = (InputSettings.BackgroundBehavior)SessionState.GetInt(Key + "InputBackground", 0);
        InputSystem.settings.editorInputBehaviorInPlayMode = (InputSettings.EditorInputBehaviorInPlayMode)SessionState.GetInt(Key + "InputEditor", 0);
        EditorApplication.isPlaying = false;
    }
}
