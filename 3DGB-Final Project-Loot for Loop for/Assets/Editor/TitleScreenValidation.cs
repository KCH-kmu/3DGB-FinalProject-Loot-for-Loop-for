using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Batch entry: -executeMethod TitleScreenValidation.Run (without -quit).
[InitializeOnLoad]
public static class TitleScreenValidation
{
    const string Key = "TitleScreenValidation.Active";
    const string Output = "../.utmp/TitleQA";
    static double started;
    static int stage;
    static Vector3 firstPosition;
    static bool hadLanguage;
    static string oldLanguage;
    static TitleScreenValidation()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            { started = EditorApplication.timeSinceStartup; stage = 0; EditorApplication.update += Tick; }
        };
    }
    public static void Run()
    {
        TitleScreenAuthoring.Build();
        BeginValidation();
    }
    public static void RunRefinement()
    {
        TitleScreenAuthoring.RefineExistingScene();
        SessionState.SetBool(Key + ".Viewpoints", true);
        BeginValidation();
    }
    static void BeginValidation()
    {
        SessionState.SetBool(Key, true);
        SessionState.SetBool(Key + ".LanguageExists", PlayerPrefs.HasKey(TitleLocalizationAuthoring.LocalePreference));
        SessionState.SetString(Key + ".Language", PlayerPrefs.GetString(TitleLocalizationAuthoring.LocalePreference, "ko"));
        EditorApplication.isPlaying = true;
    }
    static void Tick()
    {
        try
        {
            double elapsed = EditorApplication.timeSinceStartup - started;
            if (elapsed > 120) throw new Exception("Timed out during title play validation.");
            EditorApplication.QueuePlayerLoopUpdate();
            var title = UnityEngine.Object.FindFirstObjectByType<TitleScreen>();
            if (stage == 0 && title && elapsed > 4)
            {
                Require(title.backdrop.texture && title.backdropCamera.targetTexture.IsCreated(), "Backdrop render target");
                Require(title.continueGame.interactable == SaveSlot.Exists, "Continue enabled only with a save");
                Require(UnityEngine.Object.FindObjectsByType<TopDownPlayer>(FindObjectsSortMode.None).Length == 0, "No active raid player");
                firstPosition = title.backdropCamera.transform.position;
                title.SetLanguage(1);
                Directory.CreateDirectory(Output);
                Capture(title, "title-korean");
                if (SessionState.GetBool(Key + ".Viewpoints", false))
                {
                    SessionState.SetBool(Key + ".Viewpoints", false);
                    var position = title.backdropCamera.transform.position;
                    var rotation = title.backdropCamera.transform.rotation;
                    for (int view = 0; view < title.viewpoints.Length; view++)
                    {
                        title.backdropCamera.transform.SetPositionAndRotation(title.viewpoints[view].position, title.viewpoints[view].rotation);
                        Capture(title, "title-view-" + (view + 1));
                    }
                    title.backdropCamera.transform.SetPositionAndRotation(position, rotation);
                }
                stage++;
            }
            else if (stage == 1 && elapsed > 7)
            {
                Require(Vector3.Distance(firstPosition, title.backdropCamera.transform.position) > .01f, "Camera dolly moves");
                Require(title.labels[0].text == "새로하기", "Korean table");
                title.languages[0].onClick.Invoke(); stage++;
            }
            else if (stage == 2 && elapsed > 10)
            {
                Require(title.labels[0].text == "New Game", "English flag and String Table");
                title.languages[2].onClick.Invoke(); stage++;
            }
            else if (stage == 3 && elapsed > 13)
            {
                Require(title.labels[0].text == "Nouvelle partie", "French flag and String Table");
                Capture(title, "title-french"); stage++;
            }
            else if (stage == 4 && elapsed > 16)
            {
                title.languages[1].onClick.Invoke(); stage++;
            }
            else if (stage == 5 && elapsed > 19)
            {
                Require(title.labels[0].text == "새로하기", "Korean flag and String Table");
                title.settings.onClick.Invoke(); Require(title.settingsPanel.activeSelf, "Settings opens");
                float volume = title.volume.value; title.volume.value = .4f;
                Require(Mathf.Abs(AudioListener.volume - .4f) < .001f, "Master volume changes"); title.volume.value = volume;
                Capture(title, "title-settings"); stage++;
            }
            else if (stage == 6 && elapsed > 22)
            {
                title.closeSettings.onClick.Invoke(); Require(!title.settingsPanel.activeSelf, "Settings closes");
                title.secondsPerView = 5; stage++;
            }
            else if (stage == 7 && elapsed > 28)
            {
                Require(Vector3.Distance(firstPosition, title.backdropCamera.transform.position) > 15, "Camera cycles viewpoints");
                title.newGame.onClick.Invoke(); stage++;
            }
            else if (stage == 8 && SceneManager.GetActiveScene().name == "Hideout_Bunker")
            {
                Require(UnityEngine.Object.FindFirstObjectByType<TopDownPlayer>(), "New game loads playable hideout");
                Finish(0, "TITLE_PLAY_PASS: camera moves and cycles; 3 languages; settings; volume; continue disabled; new game enters hideout.");
            }
        }
        catch (Exception ex) { Finish(1, "TITLE_PLAY_FAIL: " + ex); }
    }
    static void Require(bool condition, string description) { if (!condition) throw new Exception(description); Debug.Log("TITLE_CHECK_PASS: " + description); }
    static void Capture(TitleScreen title, string name)
    {
        var canvas = title.backdrop.canvas;
        var cameraObject = new GameObject("Title QA Capture", typeof(Camera));
        var camera = cameraObject.GetComponent<Camera>();
        camera.cullingMask = 1 << 5;
        camera.clearFlags = CameraClearFlags.SolidColor;
        var target = new RenderTexture(1920, 1080, 24);
        var previous = RenderTexture.active;
        var previousMode = canvas.renderMode;
        var previousCamera = canvas.worldCamera;
        var previousPlane = canvas.planeDistance;
        var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
        float previousScale = canvas.scaleFactor;
        try
        {
            camera.targetTexture = target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1;
            scaler.enabled = false;
            canvas.scaleFactor = 1;
            foreach (var label in canvas.GetComponentsInChildren<UnityEngine.UI.Text>()) label.SetAllDirty();
            Canvas.ForceUpdateCanvases();
            title.backdropCamera.Render();
            camera.Render(); camera.Render();
            var eventSystem = UnityEngine.EventSystems.EventSystem.current;
            var button = title.settingsPanel.activeSelf ? title.closeSettings : title.languages[0];
            var pointer = new UnityEngine.EventSystems.PointerEventData(eventSystem)
            { position = RectTransformUtility.WorldToScreenPoint(camera, button.transform.position) };
            var hits = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            eventSystem.RaycastAll(pointer, hits);
            Require(hits.Count > 0 && hits[0].gameObject == button.gameObject, "Visible button accepts pointer raycasts: " + button.name);
            Require(eventSystem.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>().actionsAsset != null, "UI input actions assigned");
            RenderTexture.active = target;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
            File.WriteAllBytes(Output + "/" + name + ".png", image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
        }
        finally
        {
            canvas.renderMode = previousMode; canvas.worldCamera = previousCamera; canvas.planeDistance = previousPlane;
            canvas.scaleFactor = previousScale; scaler.enabled = true;
            RenderTexture.active = previous; camera.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(cameraObject);
        }
    }
    static void Finish(int code, string message)
    {
        EditorApplication.update -= Tick;
        SessionState.SetBool(Key, false);
        hadLanguage = SessionState.GetBool(Key + ".LanguageExists", false); oldLanguage = SessionState.GetString(Key + ".Language", "ko");
        if (hadLanguage) PlayerPrefs.SetString(TitleLocalizationAuthoring.LocalePreference, oldLanguage); else PlayerPrefs.DeleteKey(TitleLocalizationAuthoring.LocalePreference);
        PlayerPrefs.Save();
        File.WriteAllText(Output + "/validation.txt", message); Debug.Log(message);
        EditorApplication.Exit(code);
    }
}
