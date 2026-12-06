using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class RouteLocalizationValidation
{
    const string Output = "../.utmp/RouteLocalization";
    static readonly string[] Codes = { "en", "ko", "fr" };
    static readonly string[] Exits = { "EXIT 01", "탈출구 01", "SORTIE 01" };
    static readonly StringBuilder Report = new StringBuilder();
    static int stage, language;
    static bool running, oldBackground;
    static float oldTimeScale;
    static double next, deadline;
    static Locale oldLocale;
    static TopDownPlayer player;
    static RaidRouteDirector route;
    static RaidRoutePoint exit;

    [MenuItem("Tools/Localization/Run Route Play Check")]
    public static void Run()
    {
        if (!Application.isPlaying || running || !Object.FindAnyObjectByType<TitleScreen>()) throw new Exception("Start a fresh Title Play session.");
        GameplayLocalizationValidation.ValidateTables();
        oldLocale = LocalizationSettings.SelectedLocale; oldTimeScale = Time.timeScale;
        oldBackground = Application.runInBackground; Application.runInBackground = true;
        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();
        Directory.CreateDirectory(Output); Report.Clear(); stage = language = 0;
        next = 0; deadline = EditorApplication.timeSinceStartup + 100; running = true;
        EditorApplication.update += Tick;
    }
    static bool LocaleReady() => GameplayLocalization.Text("extraction.exit", 1) == Exits[language];
    static void Tick()
    {
        if (!running) return;
        try
        {
            Require(Application.isPlaying && EditorApplication.timeSinceStartup < deadline, "Route localization timed out/stopped");
            EditorApplication.QueuePlayerLoopUpdate();
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + .25;
            switch (stage)
            {
                case 0:
                    var title = Object.FindAnyObjectByType<TitleScreen>();
                    if (!title.languages[0].interactable) return;
                    title.SetLanguage(0); stage++; break;
                case 1:
                    if (!LocaleReady()) return;
                    SceneManager.LoadScene("Hideout_Bunker"); stage++; next += 1; break;
                case 2:
                    player = Object.FindAnyObjectByType<TopDownPlayer>();
                    if (!player || !LocaleReady()) return;
                    var npcs = Object.FindObjectsByType<HideoutNpc>();
                    Require(npcs.Length == 8, "Eight NPC signs");
                    foreach (var npc in npcs)
                    {
                        string expected = GameplayLocalization.Text("npc.sign", GameplayLocalization.Text("npc." + npc.npcId + ".role"), GameplayLocalization.Text("npc." + npc.npcId + ".name"));
                        Require(npc.GetComponentInChildren<Text>().text == expected, "Localized sign: " + npc.npcId);
                    }
                    Move(new Vector3(-10, .08f, 1));
                    Capture("signs-" + Codes[language]);
                    Report.AppendLine("PASS " + Codes[language] + ": all eight nameplates match selected locale.");
                    stage++; next += 1; break;
                case 3:
                    if (++language < 3) { SelectLocale(); stage = 2; }
                    else { SceneManager.LoadScene("Game"); language = 0; SelectLocale(); stage = 4; next += 1; }
                    break;
                case 4:
                    route = Object.FindAnyObjectByType<RaidRouteDirector>();
                    player = Object.FindAnyObjectByType<TopDownPlayer>();
                    if (!route || !player || !LocaleReady()) return;
                    foreach (var encounter in Object.FindObjectsByType<RaidEncounter>()) encounter.enabled = false;
                    exit = route.Points[route.ExitIndices[0]];
                    Move(exit.transform.position); stage++; break;
                case 5:
                    if (!route.CurrentExtraction || route.ExtractionProgress < .8f) return;
                    Time.timeScale = 0; stage++; break;
                case 6:
                    if (!LocaleReady()) return;
                    Require(route.CurrentExtraction == exit && route.ExtractionProgress > 0 && route.ExtractionProgress < route.ExtractionSeconds, "Live extraction countdown");
                    for (int i = 1; i <= 8; i++)
                    {
                        string place = GameplayLocalization.Text("route." + i.ToString("00"));
                        Require(!string.IsNullOrEmpty(place) && !place.StartsWith("["), "Localized route " + i);
                        if (Codes[language] != "ko") Require(!place.Any(c => c >= '\uAC00' && c <= '\uD7A3'), "No Korean in translated route");
                    }
                    Require(GameplayLocalization.Text("extraction.countdown", 2f).Contains("\n"), "Two-line extraction prompt");
                    Capture("extraction-" + Codes[language]);
                    Report.AppendLine("PASS " + Codes[language] + ": eight route names, exit label and live countdown.");
                    stage++; next += 1; break;
                case 7:
                    if (++language < 3) { SelectLocale(); stage = 6; }
                    else { Move(exit.transform.position + Vector3.right * 8); stage++; }
                    break;
                case 8:
                    Require(!route.CurrentExtraction && route.ExtractionProgress == 0, "Leaving ring resets countdown");
                    Time.timeScale = oldTimeScale; Move(exit.transform.position); stage++; next += 4; break;
                case 9:
                    if (SceneManager.GetActiveScene().name != "Hideout_Bunker") return;
                    Require(LocalizationSettings.SelectedLocale.Identifier.Code == "fr", "Locale persists after extraction");
                    Report.AppendLine("PASS leaving the ring resets progress; normal 3-second extraction returns to hideout with French retained.");
                    File.WriteAllText(Output + "/play-checks.txt", Report.ToString());
                    Debug.Log("ROUTE_LOCALIZATION_PLAY_PASS\n" + Report);
                    Cleanup(); EditorApplication.isPlaying = false; break;
            }
        }
        catch (Exception e)
        {
            File.WriteAllText(Output + "/play-checks.txt", "FAIL stage " + stage + ": " + e);
            Debug.LogException(e); Cleanup();
        }
    }
    static void SelectLocale() => LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(Codes[language]);
    static void Move(Vector3 point)
    {
        var body = player.GetComponent<CharacterController>(); body.enabled = false;
        player.transform.position = point; body.enabled = true; Physics.SyncTransforms();
        Camera.main.transform.position = point + Camera.main.GetComponent<TopDownFollowCamera>().offset;
    }
    static void Capture(string name) => ScreenCapture.CaptureScreenshot(Path.GetFullPath(Output + "/" + name + ".png"));
    static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    static void Cleanup()
    {
        running = false; EditorApplication.update -= Tick; Time.timeScale = oldTimeScale;
        if (oldLocale) LocalizationSettings.SelectedLocale = oldLocale;
        Application.runInBackground = oldBackground;
    }
}
