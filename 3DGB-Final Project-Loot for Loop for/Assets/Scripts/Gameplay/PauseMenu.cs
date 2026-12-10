using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// ESC menu for the hideout and the raid. It pauses the game (timeScale 0) and blocks player
// input while open. Hideout: settings and "back to title". Raid: settings and "leave raid",
// which asks first because leaving loses the carried items exactly like dying.
// The language buttons (top right) mirror the title screen's selector.
[DefaultExecutionOrder(100)] // after the dialogue (-200) and inventory (-150) have used this frame's ESC
public sealed class PauseMenu : MonoBehaviour
{
    const string HideoutScene = "Hideout_Bunker", RaidScene = "Game", TitleScene = "Title";
    static readonly string[] LocaleCodes = { "en", "ko", "fr" };
    static readonly string[] LocaleShort = { "EN", "KO", "FR" };
    static readonly Color Ink = new Color(.06f, .09f, .11f, .92f);
    static readonly Color Gold = new Color(.83f, .71f, .44f);
    static readonly Color LanguageOn = new Color(.66f, .54f, .29f, 1), LanguageOff = new Color(.09f, .13f, .15f, .92f);

    static PauseMenu instance;
    public static bool IsOpen => instance && instance.open;

    Font font;
    GameObject root, menuPanel, settingsPanel, confirmPanel;
    Button settingsButton, exitButton, closeSettings, yesButton, noButton;
    Button[] languages;
    Text heading, exitLabel, settingsLabel, settingsHeading, volumeLabel, fullscreenLabel, backLabel, confirmText, yesLabel, noLabel, languageLabel;
    Slider volume;
    Toggle fullscreen;
    bool open, inRaid, leaving;
    bool previousInput, previousCursorVisible;
    CursorLockMode previousCursorLock;
    TopDownPlayer player;
    int localeRevision = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Create()
    {
        var go = new GameObject("Pause Menu");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<PauseMenu>();
    }

    void Awake()
    {
        var settings = Resources.Load<InventoryUiSettings>("InventoryUiSettings");
        font = settings && settings.font ? settings.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Build();
        root.SetActive(false);
        SceneManager.sceneLoaded += OnSceneLoaded;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        if (open) Time.timeScale = 1;
    }

    // A new scene always starts unpaused, with the menu closed.
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        open = leaving = false;
        root.SetActive(false);
        Time.timeScale = 1;
        player = null;
    }

    static bool MenuScene(out bool raid)
    {
        string name = SceneManager.GetActiveScene().name;
        raid = name == RaidScene;
        return raid || name == HideoutScene;
    }

    void Update()
    {
        if (GameplayLocalization.Revision != localeRevision && GameplayLocalization.Ready) RefreshText();
        var keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame || leaving) return;
        if (open)
        {
            if (confirmPanel.activeSelf) ShowConfirm(false);
            else if (settingsPanel.activeSelf) ShowSettings(false);
            else Close();
            return;
        }
        if (CanOpen()) Open();
    }

    bool CanOpen()
    {
        if (SceneTransition.IsRunning || !MenuScene(out inRaid)) return false;
        if (!player) player = FindAnyObjectByType<TopDownPlayer>();
        if (!player || !player.InputEnabled) return false;
        var health = player.GetComponent<RaidHealth>();
        if (health && health.health <= 0) return false;
        // ESC that closed the inventory or a conversation this frame is already used.
        var inventory = player.GetComponent<PlayerInventory>();
        if (inventory && inventory.IsBlocking) return false;
        var dialogue = player.GetComponent<HideoutDialogue>();
        return !dialogue || !dialogue.IsBlocking;
    }

    void Open()
    {
        open = true;
        previousInput = player.InputEnabled;
        player.InputEnabled = false;
        previousCursorVisible = Cursor.visible; previousCursorLock = Cursor.lockState;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        Time.timeScale = 0;
        EnsureEventSystem();
        exitLabel.text = GameplayLocalization.Text(inRaid ? "pause.leave_raid" : "pause.to_title");
        settingsPanel.SetActive(false); confirmPanel.SetActive(false); menuPanel.SetActive(true);
        root.SetActive(true);
        SyncSettings();
        UpdateLanguageButtons();
        SetInteractable();
        Select(settingsButton);
        GameAudio.Play(Sfx.UiOpen);
    }

    void Close()
    {
        if (!open) return;
        open = false;
        root.SetActive(false);
        Time.timeScale = 1;
        PlayerPrefs.Save();
        if (player) player.InputEnabled = previousInput;
        Cursor.lockState = previousCursorLock; Cursor.visible = previousCursorVisible;
    }

    void ShowSettings(bool show)
    {
        settingsPanel.SetActive(show);
        menuPanel.SetActive(!show);
        if (!show) PlayerPrefs.Save();
        SetInteractable();
        Select(show ? closeSettings : settingsButton);
    }

    void ShowConfirm(bool show)
    {
        confirmPanel.SetActive(show);
        SetInteractable();
        Select(show ? noButton : exitButton);
    }

    void SetInteractable()
    {
        bool menu = !confirmPanel.activeSelf && !settingsPanel.activeSelf && !leaving;
        settingsButton.interactable = exitButton.interactable = menu;
        foreach (var button in languages) button.interactable = menu && LocalizationSettings.InitializationOperation.IsDone;
        yesButton.interactable = noButton.interactable = !leaving;
    }

    void Exit()
    {
        if (leaving) return;
        if (inRaid) { ShowConfirm(true); return; }
        // Hideout: save, then return to the title screen.
        var inventory = player ? player.GetComponent<PlayerInventory>() : null;
        if (inventory) inventory.SaveNow();
        PlayerPrefs.Save();
        Leave(TitleScene, "loading.title");
    }

    void LeaveRaid()
    {
        if (leaving || !inRaid) return;
        // Same outcome as dying: everything outside the secure container is lost.
        var inventory = player ? player.GetComponent<PlayerInventory>() : null;
        if (inventory) inventory.HandleDeath();
        PlayerVitals.ResetNeeds();
        Leave(HideoutScene, "loading.returning");
    }

    void Leave(string scene, string messageKey)
    {
        if (!Application.CanStreamedLevelBeLoaded(scene)) { Debug.LogError(scene + " is missing from Build Settings."); return; }
        Time.timeScale = 1;
        if (!SceneTransition.Load(scene, messageKey)) return;
        leaving = true;
        SetInteractable();
        // Input stays off: the scene is about to change under the fade.
        root.SetActive(false);
        open = false;
        if (player) player.InputEnabled = false;
        GameAudio.Play(Sfx.Travel, 1, 0);
    }

    void SetLanguage(int index)
    {
        if (!LocalizationSettings.InitializationOperation.IsDone) return;
        var locale = LocalizationSettings.AvailableLocales.GetLocale(new LocaleIdentifier(LocaleCodes[index]));
        if (!locale) return;
        LocalizationSettings.SelectedLocale = locale;
        PlayerPrefs.Save();
    }

    void OnLocaleChanged(Locale locale) => UpdateLanguageButtons();

    void UpdateLanguageButtons()
    {
        if (!LocalizationSettings.InitializationOperation.IsDone) return;
        var selected = LocalizationSettings.SelectedLocale;
        for (int i = 0; i < languages.Length; i++)
            languages[i].GetComponent<Image>().color =
                selected && selected.Identifier.Code == LocaleCodes[i] ? LanguageOn : LanguageOff;
    }

    void SyncSettings()
    {
        volume.SetValueWithoutNotify(PlayerPrefs.GetFloat("Title.MasterVolume", 1f));
        fullscreen.SetIsOnWithoutNotify(WindowMode.Borderless);
    }

    void RefreshText()
    {
        localeRevision = GameplayLocalization.Revision;
        heading.text = GameplayLocalization.Text("pause.heading");
        settingsLabel.text = GameplayLocalization.Text("pause.settings");
        exitLabel.text = GameplayLocalization.Text(inRaid ? "pause.leave_raid" : "pause.to_title");
        settingsHeading.text = GameplayLocalization.Text("pause.settings");
        volumeLabel.text = GameplayLocalization.Text("pause.master_volume");
        fullscreenLabel.text = GameplayLocalization.Text("pause.fullscreen");
        backLabel.text = GameplayLocalization.Text("pause.back");
        confirmText.text = GameplayLocalization.Text("pause.leave_raid_confirm");
        yesLabel.text = GameplayLocalization.Text("pause.yes");
        noLabel.text = GameplayLocalization.Text("pause.no");
        languageLabel.text = GameplayLocalization.Text("pause.language");
        // The menu may have opened before localization finished initializing.
        UpdateLanguageButtons();
        if (open) SetInteractable();
    }

    static void Select(Button button) => EventSystem.current?.SetSelectedGameObject(button ? button.gameObject : null);

    void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>()) return;
        var events = new GameObject("PauseEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
    }

    // ---- UI construction (same look as the title screen) ----

    void Build()
    {
        root = new GameObject("PauseCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 500;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1565, 870);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var dim = Box("Dim", root.transform, Vector2.zero, Vector2.zero, new Color(0, 0, 0, .6f));
        Stretch(dim); dim.GetComponent<Image>().raycastTarget = true;

        // Main panel
        menuPanel = Box("Menu", root.transform, Vector2.zero, new Vector2(520, 330), new Color(Ink.r, Ink.g, Ink.b, .97f)).gameObject;
        heading = Label("Heading", menuPanel.transform, new Vector2(0, 110), new Vector2(480, 60), 36, Color.white, FontStyle.Bold);
        settingsButton = Button("Settings", menuPanel.transform, new Vector2(0, 15), new Vector2(420, 72), out settingsLabel);
        exitButton = Button("Exit", menuPanel.transform, new Vector2(0, -85), new Vector2(420, 72), out exitLabel);
        settingsButton.onClick.AddListener(() => ShowSettings(true));
        exitButton.onClick.AddListener(Exit);

        // Settings panel (shares the title screen's preferences)
        settingsPanel = Box("Settings", root.transform, Vector2.zero, new Vector2(660, 480), new Color(Ink.r, Ink.g, Ink.b, 1)).gameObject;
        var panel = settingsPanel.transform;
        settingsHeading = Label("Heading", panel, new Vector2(0, 160), new Vector2(600, 64), 38, Color.white);
        volumeLabel = Label("Volume Label", panel, new Vector2(-130, 62), new Vector2(300, 42), 23, Color.white);
        var track = Box("Volume", panel, new Vector2(100, 62), new Vector2(340, 12), new Color(.3f, .35f, .35f));
        track.GetComponent<Image>().raycastTarget = true;
        volume = track.gameObject.AddComponent<Slider>();
        var handle = Box("Handle", track, Vector2.zero, new Vector2(22, 32), Gold);
        handle.GetComponent<Image>().raycastTarget = true;
        volume.handleRect = handle; volume.targetGraphic = handle.GetComponent<Image>();
        volume.onValueChanged.AddListener(value => { AudioListener.volume = value; PlayerPrefs.SetFloat("Title.MasterVolume", value); });
        fullscreenLabel = Label("Fullscreen Label", panel, new Vector2(-130, -33), new Vector2(300, 42), 23, Color.white);
        var toggleBox = Box("Fullscreen", panel, new Vector2(230, -33), new Vector2(34, 34), new Color(.3f, .35f, .35f));
        toggleBox.GetComponent<Image>().raycastTarget = true;
        fullscreen = toggleBox.gameObject.AddComponent<Toggle>();
        var check = Box("Check", toggleBox, Vector2.zero, new Vector2(22, 22), Gold);
        fullscreen.targetGraphic = toggleBox.GetComponent<Image>(); fullscreen.graphic = check.GetComponent<Image>();
        fullscreen.onValueChanged.AddListener(WindowMode.Set);
        closeSettings = Button("Back", panel, new Vector2(0, -165), new Vector2(300, 64), out backLabel);
        closeSettings.onClick.AddListener(() => ShowSettings(false));

        // Leave-raid confirmation
        var confirmDim = Box("Confirm", root.transform, Vector2.zero, Vector2.zero, new Color(0, 0, 0, .55f));
        Stretch(confirmDim); confirmDim.GetComponent<Image>().raycastTarget = true;
        confirmPanel = confirmDim.gameObject;
        var popup = Box("Popup", confirmDim, Vector2.zero, new Vector2(640, 300), new Color(Ink.r, Ink.g, Ink.b, 1));
        Box("Warning Bar", popup, new Vector2(0, 147), new Vector2(640, 6), new Color(.85f, .35f, .28f));
        confirmText = Label("Message", popup, new Vector2(0, 45), new Vector2(570, 150), 25, new Color(.97f, .9f, .86f));
        yesButton = Button("Yes", popup, new Vector2(-120, -95), new Vector2(200, 64), out yesLabel);
        noButton = Button("No", popup, new Vector2(120, -95), new Vector2(200, 64), out noLabel);
        yesButton.onClick.AddListener(LeaveRaid);
        noButton.onClick.AddListener(() => ShowConfirm(false));

        // Language selector, top right like the title screen
        var languageRoot = Box("Language Selector", root.transform, new Vector2(-182, -92), new Vector2(310, 112), new Color(0, 0, 0, 0));
        languageRoot.anchorMin = languageRoot.anchorMax = Vector2.one;
        languageLabel = Label("Language Label", languageRoot, new Vector2(0, 48), new Vector2(300, 44), 28, Color.white, FontStyle.Bold);
        var flags = Resources.Load<LanguageFlags>("LanguageFlags");
        languages = new Button[LocaleCodes.Length];
        for (int i = 0; i < languages.Length; i++)
        {
            int index = i;
            languages[i] = Button("Language " + LocaleShort[i], languageRoot, new Vector2((i - 1) * 94, -15), new Vector2(84, 76), out var caption);
            caption.text = "";
            var flag = Box("Flag", languages[i].transform, new Vector2(0, 8), new Vector2(62, 37), Color.white);
            if (flags && flags.flags != null && i < flags.flags.Length) flag.GetComponent<Image>().sprite = flags.flags[i];
            Label("Language Code", languages[i].transform, new Vector2(0, -24), new Vector2(80, 26), 12, Color.white).text = LocaleShort[i];
            languages[i].onClick.AddListener(() => SetLanguage(index));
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

    Text Label(string name, Transform parent, Vector2 position, Vector2 size, int fontSize, Color color, FontStyle style = FontStyle.Normal)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.layer = 5;
        var rect = go.GetComponent<RectTransform>(); rect.SetParent(parent, false); rect.sizeDelta = size; rect.anchoredPosition = position;
        var label = go.GetComponent<Text>(); label.font = font; label.fontSize = fontSize; label.color = color; label.fontStyle = style;
        label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
        return label;
    }

    Button Button(string name, Transform parent, Vector2 position, Vector2 size, out Text label)
    {
        var rect = Box(name, parent, position, size, Ink);
        var image = rect.GetComponent<Image>(); image.raycastTarget = true;
        var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
        var colors = button.colors; colors.normalColor = Color.white; colors.highlightedColor = new Color(1.6f, 1.6f, 1.6f);
        colors.selectedColor = new Color(1.45f, 1.5f, 1.5f); colors.pressedColor = Gold; colors.disabledColor = new Color(.5f, .5f, .5f, .6f);
        button.colors = colors;
        Box("Accent", rect, new Vector2(-size.x / 2 + 2, 0), new Vector2(3, size.y - 22), Gold);
        label = Label("Label", rect, Vector2.zero, size - new Vector2(30, 8), 28, Color.white);
        return button;
    }
}
