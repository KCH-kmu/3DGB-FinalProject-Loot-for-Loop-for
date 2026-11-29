using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class TitleScreenAuthoring
{
    const string ScenePath = "Assets/Scenes/Title.unity";
    const string Art = "Assets/TitleScreen";
    static Font font;
    static Color Ink = new Color(.06f, .09f, .11f, .92f);
    static Color Gold = new Color(.83f, .71f, .44f);

    [MenuItem("Tools/Title Screen/Create Title Scene")]
    public static void Build()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play mode first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Directory.CreateDirectory(Art);
        AssetDatabase.Refresh();
        var locales = TitleLocalizationAuthoring.EnsureTables();
        font = AssetDatabase.LoadAssetAtPath<Font>("Assets/ThirdParty/NotoSansKR/NotoSansKR.ttf");
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Game.unity", OpenSceneMode.Single);
        // Save a copy before editing: the playable raid remains untouched.
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new IOException("Could not save title scene.");
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var player in root.GetComponentsInChildren<TopDownPlayer>(true)) player.gameObject.SetActive(false);
            foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour && behaviour.GetType().Assembly == typeof(TopDownPlayer).Assembly)
                {
                    behaviour.enabled = false;
                    // Disabled behaviours still receive Awake; make gameplay directors inactive.
                    if (behaviour is RaidLootSpawner || behaviour is RaidRouteDirector || behaviour is PlayerSpawnPoint)
                        behaviour.gameObject.SetActive(false);
                }
            foreach (var camera in root.GetComponentsInChildren<Camera>(true)) camera.gameObject.SetActive(false);
            foreach (var raidCanvas in root.GetComponentsInChildren<Canvas>(true)) raidCanvas.gameObject.SetActive(false);
            foreach (var listener in root.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            foreach (var events in root.GetComponentsInChildren<EventSystem>(true)) events.gameObject.SetActive(false);
            foreach (var agent in root.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) agent.enabled = false;
        }
        var controller = new GameObject("Title Screen").AddComponent<TitleScreen>();
        controller.locales = locales;
        var displayCamera = new GameObject("Title Display Camera", typeof(Camera)).GetComponent<Camera>();
        displayCamera.transform.SetParent(controller.transform);
        displayCamera.cullingMask = 0;
        displayCamera.clearFlags = CameraClearFlags.SolidColor;
        displayCamera.backgroundColor = Color.black;
        displayCamera.depth = -10;
        controller.backdropCamera = new GameObject("Title Background Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
        controller.backdropCamera.tag = "MainCamera";
        controller.backdropCamera.fieldOfView = 50;
        controller.backdropCamera.farClipPlane = 650;
        controller.backdropCamera.nearClipPlane = .3f;
        controller.backdropCamera.transform.SetParent(controller.transform);
        var layout = Object.FindFirstObjectByType<RaidMapLayout>();
        Vector3 Map(Vector3 p) => layout ? layout.MapPoint(p) : p;
        Vector3[] centers = { Map(new Vector3(-16, 0, 23)), Map(new Vector3(18, 0, 6)), Map(new Vector3(-18, 0, -9)), Map(Vector3.zero) };
        string[] names = { "01 Supply Outpost", "02 Tank Checkpoint", "03 Salvage Site", "04 Forest Panorama" };
        controller.viewpoints = new Transform[centers.Length];
        for (int i = 0; i < centers.Length; i++)
        {
            var point = new GameObject(names[i]).transform;
            point.SetParent(controller.transform);
            var outward = Vector3.ProjectOnPlane(centers[i] - Map(Vector3.zero), Vector3.up).normalized;
            if (outward.sqrMagnitude < .01f) outward = Vector3.back;
            var offset = outward * 20 + Vector3.up * 25;
            point.position = centers[i] + offset;
            point.LookAt(centers[i] + Vector3.up * 2);
            controller.viewpoints[i] = point;
        }
        controller.backdropCamera.transform.SetPositionAndRotation(controller.viewpoints[0].position, controller.viewpoints[0].rotation);
        var render = AssetDatabase.LoadAssetAtPath<RenderTexture>(Art + "/Backdrop.renderTexture");
        if (!render) { render = new RenderTexture(640, 360, 24) { name = "Title Backdrop", filterMode = FilterMode.Bilinear }; AssetDatabase.CreateAsset(render, Art + "/Backdrop.renderTexture"); }
        controller.backdropCamera.targetTexture = render;
        var material = AssetDatabase.LoadAssetAtPath<Material>(Art + "/Backdrop.mat");
        if (!material) { material = new Material(Shader.Find("LootForLoop/TitleBackdrop")); AssetDatabase.CreateAsset(material, Art + "/Backdrop.mat"); }
        controller.blurMaterial = material;
        var canvas = new GameObject("Title Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvas.layer = 5;
        canvas.transform.SetParent(controller.transform);
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        var background = Box("Blurred Raid", canvas.transform, Vector2.zero, Vector2.zero, Color.white);
        Object.DestroyImmediate(background.GetComponent<Image>());
        Stretch(background);
        controller.backdrop = background.gameObject.AddComponent<RawImage>();
        controller.backdrop.texture = render; controller.backdrop.material = material; controller.backdrop.raycastTarget = false;
        var wash = Box("Atmosphere", canvas.transform, Vector2.zero, Vector2.zero, new Color(.025f, .045f, .06f, .22f)); Stretch(wash);
        Label("Game Title", canvas.transform, "Loot for Loop for", new Vector2(0, 264), new Vector2(1200, 130), 88, Color.white, FontStyle.Bold);
        Box("Title Rule", canvas.transform, new Vector2(0, 187), new Vector2(100, 3), Gold);
        controller.labels = new Text[10];
        controller.newGame = Button("New Game", canvas.transform, new Vector2(0, 44), new Vector2(460, 76), out controller.labels[0]);
        controller.continueGame = Button("Continue", canvas.transform, new Vector2(0, -48), new Vector2(460, 76), out controller.labels[1]);
        controller.continueGame.interactable = false;
        controller.labels[4] = Label("Save Status", canvas.transform, "", new Vector2(0, -108), new Vector2(700, 30), 17, new Color(.7f,.73f,.71f));
        controller.settings = Button("Settings", canvas.transform, new Vector2(0, -170), new Vector2(460, 76), out controller.labels[2]);
        controller.quit = Button("Quit", canvas.transform, new Vector2(0, -262), new Vector2(460, 76), out controller.labels[3]);
        var languageRoot = Box("Language Selector", canvas.transform, new Vector2(-182, -92), new Vector2(310, 112), new Color(0,0,0,0));
        languageRoot.anchorMin = languageRoot.anchorMax = Vector2.one;
        controller.labels[5] = Label("Language Label", languageRoot, "", new Vector2(0, 48), new Vector2(300, 44), 28, Color.white, FontStyle.Bold);
        controller.languages = new Button[3];
        for (int i = 0; i < 3; i++)
        {
            controller.languages[i] = Button(new[] { "English", "한국어", "Français" }[i], languageRoot, new Vector2((i - 1) * 94, -15), new Vector2(84, 76), out var caption);
            caption.text = "";
            var flag = Box("Flag", controller.languages[i].transform, new Vector2(0, 8), new Vector2(62, 37), Color.white);
            flag.GetComponent<Image>().sprite = MakeFlag(i);
            Label("Language Code", controller.languages[i].transform, new[] { "EN", "KO", "FR" }[i], new Vector2(0, -24), new Vector2(80, 26), 12, Color.white);
        }
        var modal = Box("Settings Modal", canvas.transform, Vector2.zero, Vector2.zero, new Color(0,0,0,.72f)); Stretch(modal); modal.GetComponent<Image>().raycastTarget = true;
        controller.settingsPanel = modal.gameObject;
        var panel = Box("Settings Panel", modal, Vector2.zero, new Vector2(660, 480), new Color(Ink.r, Ink.g, Ink.b, 1));
        controller.labels[6] = Label("Heading", panel, "", new Vector2(0, 160), new Vector2(600, 64), 38, Color.white);
        controller.labels[7] = Label("Volume Label", panel, "", new Vector2(-130, 62), new Vector2(300, 42), 23, Color.white);
        var track = Box("Volume", panel, new Vector2(100, 12), new Vector2(340, 12), new Color(.3f,.35f,.35f));
        track.GetComponent<Image>().raycastTarget = true;
        controller.volume = track.gameObject.AddComponent<Slider>();
        var handle = Box("Handle", track, Vector2.zero, new Vector2(22, 32), Gold);
        handle.GetComponent<Image>().raycastTarget = true;
        controller.volume.handleRect = handle;
        controller.volume.targetGraphic = handle.GetComponent<Image>();
        controller.volume.value = 1;
        controller.labels[8] = Label("Fullscreen Label", panel, "", new Vector2(-130, -63), new Vector2(300, 42), 23, Color.white);
        var toggle = Box("Fullscreen", panel, new Vector2(230, -63), new Vector2(34, 34), new Color(.3f,.35f,.35f));
        toggle.GetComponent<Image>().raycastTarget = true;
        controller.fullscreen = toggle.gameObject.AddComponent<Toggle>();
        var check = Box("Check", toggle, Vector2.zero, new Vector2(22, 22), Gold);
        controller.fullscreen.targetGraphic = toggle.GetComponent<Image>(); controller.fullscreen.graphic = check.GetComponent<Image>();
        controller.closeSettings = Button("Back", panel, new Vector2(0, -165), new Vector2(300, 64), out controller.labels[9]);
        var eventsObject = new GameObject("Title Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
        eventsObject.transform.SetParent(controller.transform);
        eventsObject.GetComponent<EventSystem>().firstSelectedGameObject = controller.newGame.gameObject;
        for (int i = 0; i < controller.labels.Length; i++) TitleLocalizationAuthoring.Bind(controller.labels[i], TitleLocalizationAuthoring.Keys[i]);
        StyleMainMenu(controller);
        modal.gameObject.SetActive(false);
        EditorSceneManager.SaveScene(scene);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }.Concat(EditorBuildSettings.scenes.Where(s => s.path != ScenePath)).ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("TITLE_BUILD_PASS: scene saved; title first in build; four shots; three languages; settings and new game wired.");
    }

    [MenuItem("Tools/Title Screen/Refine Existing Title")]
    public static void RefineExistingScene()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play mode first.");
        var openScene = EditorSceneManager.GetActiveScene();
        if (openScene.isDirty) EditorSceneManager.SaveScene(openScene);
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var controller = Object.FindAnyObjectByType<TitleScreen>();
        var canvas = controller.backdrop.canvas.transform;
        foreach (string name in new[] { "Edition", "Tagline", "Footer" })
        {
            var text = canvas.Find(name);
            if (text) Object.DestroyImmediate(text.gameObject);
        }
        controller.labels = controller.labels.Take(10).ToArray();
        StyleMainMenu(controller);
        var label = controller.labels[5];
        label.fontSize = 28; label.fontStyle = FontStyle.Bold;
        label.rectTransform.sizeDelta = new Vector2(300, 44);
        label.rectTransform.anchoredPosition = new Vector2(0, 48);
        ((RectTransform)label.transform.parent).anchoredPosition = new Vector2(-182, -92);
        var layout = Object.FindAnyObjectByType<RaidMapLayout>();
        Vector3 Map(Vector3 p) => layout ? layout.MapPoint(p) : p;
        Vector3[] centers = { Map(new Vector3(-16, 0, 23)), Map(new Vector3(18, 0, 6)), Map(new Vector3(-18, 0, -9)), Map(Vector3.zero) };
        for (int i = 0; i < controller.viewpoints.Length; i++)
        {
            var outward = Vector3.ProjectOnPlane(centers[i] - Map(Vector3.zero), Vector3.up).normalized;
            if (outward.sqrMagnitude < .01f) outward = Vector3.back;
            controller.viewpoints[i].position = centers[i] + outward * 20 + Vector3.up * 25;
            controller.viewpoints[i].LookAt(centers[i] + Vector3.up * 2);
        }
        controller.backdropCamera.fieldOfView = 50;
        controller.secondsPerView = 12f;
        controller.backdropCamera.transform.SetPositionAndRotation(controller.viewpoints[0].position, controller.viewpoints[0].rotation);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    static void StyleMainMenu(TitleScreen controller)
    {
        for (int i = 0; i < 4; i++)
        {
            var label = controller.labels[i];
            label.fontSize = 34;
            label.fontStyle = FontStyle.Bold;
            label.color = Color.white;
        }
    }

    [MenuItem("Tools/Title Screen/Capture Four Views")]
    public static void CaptureFourViews()
    {
        var title = Object.FindAnyObjectByType<TitleScreen>();
        var canvas = title.backdrop.canvas;
        var cameraObject = new GameObject("Title Preview Capture", typeof(Camera));
        var camera = cameraObject.GetComponent<Camera>();
        camera.cullingMask = 1 << 5;
        camera.clearFlags = CameraClearFlags.SolidColor;
        var target = new RenderTexture(1920, 1080, 24);
        var previous = RenderTexture.active;
        var previousMode = canvas.renderMode;
        var previousCamera = canvas.worldCamera;
        var previousPlane = canvas.planeDistance;
        var scaler = canvas.GetComponent<CanvasScaler>();
        float previousScale = canvas.scaleFactor;
        var position = title.backdropCamera.transform.position;
        var rotation = title.backdropCamera.transform.rotation;
        Directory.CreateDirectory("../.utmp/TitleQA");
        try
        {
            camera.targetTexture = target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            scaler.enabled = false; canvas.scaleFactor = 1;
            foreach (var label in canvas.GetComponentsInChildren<Text>()) label.SetAllDirty();
            Canvas.ForceUpdateCanvases();
            for (int i = 0; i < title.viewpoints.Length; i++)
            {
                title.backdropCamera.transform.SetPositionAndRotation(title.viewpoints[i].position, title.viewpoints[i].rotation);
                title.backdropCamera.Render(); camera.Render(); camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
                File.WriteAllBytes("../.utmp/TitleQA/refined-view-" + (i + 1) + ".png", image.EncodeToPNG());
                Object.DestroyImmediate(image);
            }
        }
        finally
        {
            title.backdropCamera.transform.SetPositionAndRotation(position, rotation);
            canvas.renderMode = previousMode; canvas.worldCamera = previousCamera; canvas.planeDistance = previousPlane;
            canvas.scaleFactor = previousScale; scaler.enabled = true;
            RenderTexture.active = previous; camera.targetTexture = null;
            Object.DestroyImmediate(target); Object.DestroyImmediate(cameraObject);
            EditorSceneManager.SaveScene(title.gameObject.scene);
        }
    }

    static RectTransform Box(string name, Transform parent, Vector2 position, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.layer = 5;
        var rect = go.GetComponent<RectTransform>(); rect.SetParent(parent, false); rect.sizeDelta = size; rect.anchoredPosition = position;
        var image = go.GetComponent<Image>(); image.color = color; image.raycastTarget = false;
        return rect;
    }
    static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
    static Text Label(string name, Transform parent, string text, Vector2 position, Vector2 size, int fontSize, Color color, FontStyle style = FontStyle.Normal)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.layer = 5;
        var rect = go.GetComponent<RectTransform>(); rect.SetParent(parent, false); rect.sizeDelta = size; rect.anchoredPosition = position;
        var label = go.GetComponent<Text>(); label.font = font; label.text = text; label.fontSize = fontSize; label.color = color; label.fontStyle = style;
        label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
        return label;
    }
    static Button Button(string name, Transform parent, Vector2 position, Vector2 size, out Text label)
    {
        var rect = Box(name, parent, position, size, Ink);
        var image = rect.GetComponent<Image>(); image.raycastTarget = true;
        var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
        var colors = button.colors; colors.normalColor = Color.white; colors.highlightedColor = new Color(1.6f,1.6f,1.6f); colors.selectedColor = new Color(1.45f,1.5f,1.5f); colors.pressedColor = Gold; colors.disabledColor = new Color(.5f,.5f,.5f,.6f); button.colors = colors;
        Box("Accent", rect, new Vector2(-size.x / 2 + 2, 0), new Vector2(3, size.y - 22), Gold);
        label = Label("Label", rect, name, Vector2.zero, size - new Vector2(30, 8), 28, Color.white);
        return button;
    }

    // Small native UI textures: no platform-dependent flag emoji glyphs.
    static Sprite MakeFlag(int flag)
    {
        string path = Art + "/" + new[] { "English_UK", "Korean_KR", "French_FR" }[flag] + ".png";
        var tex = new Texture2D(192, 120, TextureFormat.RGBA32, false);
        for (int y = 0; y < tex.height; y++) for (int x = 0; x < tex.width; x++)
        {
            float u = (x + .5f) / tex.width, v = (y + .5f) / tex.height;
            Color color = Color.white;
            if (flag == 0)
            {
                color = new Color(.04f,.13f,.36f);
                float diagonal = Mathf.Min(Mathf.Abs(v-u), Mathf.Abs(v-(1-u)));
                if (diagonal < .12f) color = Color.white;
                if (diagonal < .045f) color = new Color(.78f,.05f,.16f);
                if (Mathf.Abs(u-.5f)<.13f || Mathf.Abs(v-.5f)<.17f) color = Color.white;
                if (Mathf.Abs(u-.5f)<.075f || Mathf.Abs(v-.5f)<.105f) color = new Color(.78f,.05f,.16f);
            }
            else if (flag == 2) color = u < 1f/3 ? new Color(.02f,.13f,.45f) : u > 2f/3 ? new Color(.9f,.1f,.16f) : Color.white;
            else
            {
                // Taegeuk and four trigrams in the Korean flag's 3:2 field.
                Vector2 p = new Vector2((u-.5f)*1.6f, v-.5f);
                float angle = -32 * Mathf.Deg2Rad;
                Vector2 q = new Vector2(p.x*Mathf.Cos(angle)-p.y*Mathf.Sin(angle),p.x*Mathf.Sin(angle)+p.y*Mathf.Cos(angle));
                if (p.magnitude < .235f)
                {
                    bool red = q.y > 0;
                    if ((q-new Vector2(-.1175f,0)).magnitude < .1175f) red = true;
                    if ((q-new Vector2(.1175f,0)).magnitude < .1175f) red = false;
                    color = red ? new Color(.8f,.12f,.2f) : new Color(.03f,.25f,.6f);
                }
                for (int k=0;k<4;k++)
                {
                    float sx = k%2==0 ? -1:1, sy = k<2 ? 1:-1;
                    Vector2 d = p-new Vector2(sx*.46f,sy*.29f);
                    Vector2 radial = new Vector2(sx*.46f,sy*.29f).normalized;
                    float r = Vector2.Dot(d,radial), t = Vector2.Dot(d,new Vector2(-radial.y,radial.x));
                    for (int bar=0;bar<3;bar++)
                    {
                        bool broken = k==3 || (k==1 && bar!=1) || (k==2 && bar==1);
                        if (Mathf.Abs(r-(bar-1)*.052f)<.017f && Mathf.Abs(t)<.125f && (!broken || Mathf.Abs(t)>.025f)) color = Color.black;
                    }
                }
            }
            tex.SetPixel(x,y,color);
        }
        tex.Apply(); File.WriteAllBytes(path, tex.EncodeToPNG()); Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path); importer.textureType = TextureImporterType.Sprite; importer.mipmapEnabled = false; importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
