using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;

// The title is a separate, non-interactive snapshot of the raid environment.
public sealed class TitleScreen : MonoBehaviour
{
    public Camera backdropCamera;
    public RawImage backdrop;
    public Transform[] viewpoints;
    public float secondsPerView = 12f;
    public Text[] labels;
    public Button newGame, continueGame, settings, quit, closeSettings;
    public Button[] languages;
    public GameObject settingsPanel;
    public Slider volume;
    public Toggle fullscreen;
    public Material blurMaterial;
    public Locale[] locales;
    RenderTexture target;
    Material runtimeBlur;
    float elapsed;
    bool loading, hasSave, confirmingNewGame;
    int language;
    public int Language => language;
    bool localizationReady;

    void Awake()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        runtimeBlur = new Material(blurMaterial);
        backdrop.material = runtimeBlur;
        ResizeTarget();
        newGame.onClick.AddListener(StartNewGame);
        continueGame.onClick.AddListener(ContinueGame);
        hasSave = SaveSlot.Exists;
        continueGame.interactable = hasSave;
        // labels[4] is the save status line: "no save" without a save, the New Game warning when confirming.
        labels[4].gameObject.SetActive(!hasSave);
        settings.onClick.AddListener(() => { CancelNewGame(); ShowSettings(true); });
        closeSettings.onClick.AddListener(() => ShowSettings(false));
        quit.onClick.AddListener(Quit);
        for (int i = 0; i < languages.Length; i++) { int index = i; languages[i].onClick.AddListener(() => SetLanguage(index)); }
        volume.SetValueWithoutNotify(PlayerPrefs.GetFloat("Title.MasterVolume", 1f));
        AudioListener.volume = volume.value;
        volume.onValueChanged.AddListener(value => { AudioListener.volume = value; PlayerPrefs.SetFloat("Title.MasterVolume", value); });
        // WindowMode applies the saved choice at startup (borderless by default).
        fullscreen.SetIsOnWithoutNotify(WindowMode.Borderless);
        fullscreen.onValueChanged.AddListener(WindowMode.Set);
        settingsPanel.SetActive(false);
        StartCoroutine(InitializeLocalization());
    }

    IEnumerator InitializeLocalization()
    {
        foreach (var button in languages) button.interactable = false;
        var initialization = LocalizationSettings.InitializationOperation;
        yield return initialization;
        if (initialization.Status != AsyncOperationStatus.Succeeded)
        { Debug.LogError("Title localization initialization failed.", this); yield break; }
        localizationReady = true;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        OnLocaleChanged(LocalizationSettings.SelectedLocale);
        foreach (var button in languages) button.interactable = !settingsPanel.activeSelf;
    }

    void ResizeTarget()
    {
        int height = Mathf.Max(1, Mathf.RoundToInt(640f * Screen.height / Mathf.Max(1, Screen.width)));
        if (target && target.height == height) return;
        if (target) { backdropCamera.targetTexture = null; target.Release(); Destroy(target); }
        target = new RenderTexture(640, height, 24) { name = "Title backdrop (runtime)", filterMode = FilterMode.Bilinear };
        target.Create();
        backdropCamera.targetTexture = target;
        backdropCamera.aspect = (float)target.width / target.height;
        backdrop.texture = target;
    }

    void Update()
    {
        ResizeTarget();
        elapsed += Time.unscaledDeltaTime;
        if (viewpoints != null && viewpoints.Length > 0)
        {
            float shot = elapsed / Mathf.Max(5f, secondsPerView);
            var view = viewpoints[(int)shot % viewpoints.Length];
            float progress = shot - Mathf.Floor(shot);
            // A slow sideways dolly, with a brief dip to dark to hide the shot change.
            backdropCamera.transform.SetPositionAndRotation(view.position + view.right * ((progress - .5f) * 8f),
                view.rotation * Quaternion.Euler(0, (progress - .5f) * 4f, 0));
            float fade = Mathf.SmoothStep(0, 1, Mathf.Min(progress, 1 - progress) * secondsPerView / 1.2f);
            runtimeBlur.SetFloat("_Brightness", Mathf.Lerp(.16f, .88f, fade));
        }
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (settingsPanel.activeSelf) ShowSettings(false);
            else CancelNewGame();
        }
    }

    public void SetLanguage(int index)
    {
        if (!localizationReady || index < 0 || index >= locales.Length) return;
        LocalizationSettings.SelectedLocale = locales[index];
        PlayerPrefs.Save();
    }

    void OnLocaleChanged(Locale locale)
    {
        language = System.Array.FindIndex(locales, candidate => candidate.Identifier == locale.Identifier);
        for (int i = 0; i < languages.Length; i++)
            languages[i].GetComponent<Image>().color = i == language ? new Color(.66f, .54f, .29f, 1) : new Color(.09f, .13f, .15f, .92f);
    }

    public void ShowSettings(bool show)
    {
        settingsPanel.SetActive(show);
        newGame.interactable = settings.interactable = quit.interactable = !show && !loading;
        continueGame.interactable = hasSave && !show && !loading;
        foreach (var button in languages) button.interactable = !show && localizationReady;
        if (!show) PlayerPrefs.Save();
        UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(show ? closeSettings.gameObject : settings.gameObject);
    }

    // With a save present, the first press only warns; the second press replaces the save.
    public void StartNewGame()
    {
        if (loading || settingsPanel.activeSelf) return;
        if (hasSave && !confirmingNewGame)
        {
            confirmingNewGame = true;
            SetStatus("new_game_confirm", new Color(.95f, .62f, .5f));
            return;
        }
        if (!CanLoadHideout()) return;
        SaveSlot.StartFresh();
        LoadHideout(0);
    }

    public void ContinueGame()
    {
        if (loading || settingsPanel.activeSelf || !hasSave || !CanLoadHideout()) return;
        CancelNewGame();
        LoadHideout(1);
    }

    void CancelNewGame()
    {
        if (!confirmingNewGame) return;
        confirmingNewGame = false;
        labels[4].gameObject.SetActive(!hasSave);
        if (!hasSave) SetStatus("no_save", new Color(.7f, .73f, .71f));
    }

    void SetStatus(string key, Color color)
    {
        labels[4].GetComponent<LocalizeStringEvent>().StringReference.TableEntryReference = key;
        labels[4].color = color;
        labels[4].gameObject.SetActive(true);
    }

    static bool CanLoadHideout()
    {
        if (Application.CanStreamedLevelBeLoaded("Hideout_Bunker")) return true;
        Debug.LogError("Hideout_Bunker is missing from Build Settings."); return false;
    }

    void LoadHideout(int pressedLabel)
    {
        loading = true;
        newGame.interactable = continueGame.interactable = settings.interactable = quit.interactable = false;
        labels[pressedLabel].GetComponent<LocalizeStringEvent>().StringReference.TableEntryReference = "loading";
        PlayerPrefs.Save();
        SceneManager.LoadSceneAsync("Hideout_Bunker");
    }

    void Quit()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void OnDestroy()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        if (backdropCamera) backdropCamera.targetTexture = null;
        if (target) { target.Release(); Destroy(target); }
        if (runtimeBlur) Destroy(runtimeBlur);
    }
}
