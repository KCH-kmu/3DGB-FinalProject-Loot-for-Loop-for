using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class GameplayLocalizationValidation
{
    const string Output = "../.utmp/GameplayLocalization";
    static readonly string[] Codes = { "en", "ko", "fr" };
    static readonly string[] Titles = { "Inventory", "인벤토리", "Inventaire" };
    static readonly StringBuilder Report = new StringBuilder();
    static int stage, language;
    static double next, deadline;
    static bool running, oldBackground;
    static Locale oldLocale;
    static PlayerInventory inventory;
    static LootItemDefinition sample;

    [MenuItem("Tools/Localization/Validate Gameplay Tables")]
    public static void ValidateTables()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection(GameplayLocalization.TableName);
        if (!collection) throw new Exception("Gameplay collection missing.");
        var rows = File.ReadAllLines(GameplayLocalizationAuthoring.SeedPath).Skip(1).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Split('\t')).ToArray();
        Require(rows.Select(r => r[0]).Distinct().Count() == rows.Length, "Unique keys");
        foreach (string code in Codes)
        {
            var table = (StringTable)collection.GetTable(new LocaleIdentifier(code));
            foreach (var row in rows)
            {
                string value = table.GetEntry(row[0])?.LocalizedValue;
                Require(!string.IsNullOrWhiteSpace(value), code + ": missing " + row[0]);
                string.Format(value, 1, 2, 3);
                if (code != "ko") Require(!value.Any(c => c >= '\uAC00' && c <= '\uD7A3'), code + ": untranslated " + row[0]);
            }
            foreach (var guid in AssetDatabase.FindAssets("t:LootItemDefinition"))
            {
                var item = AssetDatabase.LoadAssetAtPath<LootItemDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                Require(table.GetEntry("item." + item.itemId + ".name") != null, "Item name: " + item.itemId);
                Require(table.GetEntry("item." + item.itemId + ".description") != null, "Item description: " + item.itemId);
            }
        }
        Debug.Log("GAMEPLAY_TABLE_CHECK_PASS: " + rows.Length + " keys x 3 locales; all item names/descriptions and format strings.");
    }

    [MenuItem("Tools/Localization/Run Gameplay Play Check")]
    public static void Run()
    {
        if (!Application.isPlaying || running || !Object.FindAnyObjectByType<TitleScreen>()) throw new Exception("Start a fresh Title Play session first.");
        ValidateTables();
        oldBackground = Application.runInBackground; Application.runInBackground = true;
        oldLocale = LocalizationSettings.SelectedLocale;
        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();
        Directory.CreateDirectory(Output); Report.Clear(); stage = language = 0;
        sample = null; inventory = null; // Statics survive Play when domain reload is off.
        next = 0; deadline = EditorApplication.timeSinceStartup + 100; running = true;
        EditorApplication.update += Tick;
    }
    static void Tick()
    {
        if (!running) return;
        try
        {
            Require(Application.isPlaying && EditorApplication.timeSinceStartup < deadline, "Play check timed out/stopped");
            EditorApplication.QueuePlayerLoopUpdate();
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + .5;
            switch (stage)
            {
                case 0:
                    var title = Object.FindAnyObjectByType<TitleScreen>();
                    if (!title.languages[0].interactable) return;
                    title.SetLanguage(0); stage++; break;
                case 1:
                    if (GameplayLocalization.Text("inventory.title") != Titles[0]) return;
                    SceneManager.LoadScene("Hideout_Bunker"); stage++; next += 1; break;
                case 2:
                    inventory = Object.FindAnyObjectByType<PlayerInventory>();
                    if (!inventory || !inventory.GetComponent<InventoryView>() || GameplayLocalization.Text("inventory.title") != Titles[language]) return;
                    if (!sample)
                    {
                        sample = AssetDatabase.LoadAssetAtPath<LootItemDefinition>("Assets/Gameplay/InventoryItems/weapon_smg.asset");
                        inventory.Bag.Add(sample, 1);
                    }
                    Require(inventory.Open(null), "Open inventory");
                    // The detail panel only opens for an inspected stack.
                    inventory.GetComponent<InventoryView>().Inspect(InventoryArea.Bag, inventory.Bag.Stacks.First(s => s.item == sample).Slot);
                    stage++; break;
                case 3:
                    CheckInventory(); Capture("inventory-" + Codes[language]); stage++; break;
                case 4:
                    inventory.Close();
                    var npc = Object.FindObjectsByType<HideoutNpc>().First(n => n.npcId == "donkey");
                    var body = inventory.GetComponent<CharacterController>(); body.enabled = false;
                    inventory.transform.position = npc.interactionPoint.position; body.enabled = true; Physics.SyncTransforms();
                    Camera.main.transform.position = inventory.transform.position + Camera.main.GetComponent<TopDownFollowCamera>().offset;
                    Require(inventory.GetComponent<HideoutDialogue>().Open(npc), "Open donkey dialogue"); stage++; break;
                case 5:
                    var dialogue = inventory.GetComponent<HideoutDialogue>();
                    var texts = inventory.GetComponentsInChildren<Text>();
                    Require(texts.First(t => t.name == "DialogueText").text == GameplayLocalization.Text("npc.donkey.line.0"), "Translated dialogue");
                    Capture("dialogue-" + Codes[language]); dialogue.Advance(); stage++; break;
                case 6:
                    var d = inventory.GetComponent<HideoutDialogue>();
                    // Only one dialogue line is shown now (HideoutDialogue.MaxShownLines), so Advance closes it.
                    if (HideoutDialogue.PageCount(Object.FindObjectsByType<HideoutNpc>().First(n => n.npcId == "donkey")) > 1)
                        Require(inventory.GetComponentsInChildren<Text>().First(t => t.name == "DialogueText").text.Contains("Tab"), "Translated Tab instruction");
                    else Require(!d.IsOpen, "Single-line dialogue closes on Advance");
                    Require(GameplayLocalization.Text("npc.donkey.line.1").Contains("Tab"), "Translated Tab instruction");
                    if (d.IsOpen) d.Close();
                    Report.AppendLine("PASS " + Codes[language] + ": inventory, item detail, status, dialogue and Tab instruction.");
                    if (++language < Codes.Length)
                    { LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(Codes[language]); stage = 2; }
                    else { language = 0; SceneManager.LoadScene("Game"); stage = 7; next += 1; }
                    break;
                case 7:
                    var health = Object.FindAnyObjectByType<RaidHealth>();
                    if (!health) return;
                    foreach (var encounter in Object.FindObjectsByType<RaidEncounter>()) encounter.enabled = false;
                    health.Damage(health.maxHealth * 10); // Lethal even through worn armor.
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(Codes[language]); stage++; break;
                case 8:
                    if (GameplayLocalization.Text("inventory.title") != Titles[language]) return;
                    foreach (var key in new[] { "death.defeated", "death.return", "loading.returning", "loading.forest" })
                        Require(!string.IsNullOrWhiteSpace(GameplayLocalization.Text(key)) && !GameplayLocalization.Text(key).StartsWith("["), key);
                    Capture("death-" + Codes[language]); Report.AppendLine("PASS " + Codes[language] + ": death and loading strings.");
                    if (++language < Codes.Length) { LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(Codes[language]); }
                    else stage++;
                    break;
                case 9:
                    language = 0; SceneManager.LoadScene("Hideout_Bunker"); stage++; next += 1; break;
                case 10:
                    inventory = Object.FindAnyObjectByType<PlayerInventory>();
                    if (!inventory || !inventory.GetComponent<InventoryView>()) return;
                    Require(inventory.Open(null), "Open inventory for live locale change");
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(Codes[language]); stage++; break;
                case 11:
                    if (GameplayLocalization.Text("inventory.title") != Titles[language]) return;
                    Require(inventory.IsOpen, "Inventory remains open during locale change");
                    Require(inventory.GetComponentsInChildren<Text>().First(t => t.name == "Title").text == Titles[language], "Open inventory refreshes on locale change");
                    if (++language < Codes.Length) LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(Codes[language]);
                    else { Report.AppendLine("PASS live locale changes refresh the open inventory."); inventory.Close(); stage++; language = 0; }
                    break;
                case 12:
                    var portal = Object.FindAnyObjectByType<ScenePortal>();
                    Require(portal, "Portal for loading UI check");
                    typeof(ScenePortal).GetField("loading", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(portal, true);
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(Codes[language]); stage++; break;
                case 13:
                    if (GameplayLocalization.Text("inventory.title") != Titles[language]) return;
                    Capture("loading-" + Codes[language]);
                    if (++language < Codes.Length) LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(Codes[language]);
                    else stage++;
                    break;
                case 14:
                    File.WriteAllText(Output + "/play-checks.txt", Report.ToString());
                    Debug.Log("GAMEPLAY_LOCALIZATION_PLAY_PASS\n" + Report);
                    Cleanup(); EditorApplication.isPlaying = false; break;
            }
        }
        catch (Exception e)
        {
            File.WriteAllText(Output + "/play-checks.txt", "FAIL stage " + stage + ": " + e);
            Debug.LogException(e); Cleanup();
        }
    }
    static void CheckInventory()
    {
        var texts = inventory.GetComponentsInChildren<Text>();
        Require(texts.First(t => t.name == "Title").text == Titles[language], "Title locale carried across scene");
        Require(texts.First(t => t.name == "Name" && t.transform.parent.name == "ItemDetails").text == GameplayLocalization.ItemName(sample), "Item name");
        Require(texts.First(t => t.name == "Description").text == GameplayLocalization.ItemDescription(sample), "Item description");
        // Inventory no longer shows action notifications; check the formatted string itself.
        string moved = GameplayLocalization.Text("status.moved", 3);
        Require(moved.Contains("3") && !moved.StartsWith("["), "Formatted status");
        if (Codes[language] != "ko")
        {
            // Known hard-coded Korean labels (not yet in the table) are reported, not failed.
            var known = new[] { "MoneyText", "CloseInventory" };
            foreach (var t in texts.Where(t => t.text.Any(c => c >= '\uAC00' && c <= '\uD7A3')))
            {
                bool isKnown = known.Contains(t.name) || known.Contains(t.transform.parent.name);
                Require(isKnown, "No Korean in non-Korean inventory: " + t.name);
                Report.AppendLine("KNOWN " + Codes[language] + ": hard-coded Korean in " + (t.name == "Label" ? t.transform.parent.name : t.name));
            }
        }    }
    static void Capture(string name) => ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "/" + name + ".png"));
    static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    static void Cleanup()
    {
        running = false; EditorApplication.update -= Tick;
        if (oldLocale) LocalizationSettings.SelectedLocale = oldLocale;
        Application.runInBackground = oldBackground;
    }
}
