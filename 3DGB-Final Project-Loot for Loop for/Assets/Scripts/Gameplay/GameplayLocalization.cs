using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.ResourceManagement.AsyncOperations;

// Share the title's SelectedLocale. Load asynchronously, including direct scene starts.
public sealed class GameplayLocalization : MonoBehaviour
{
    public const string TableName = "Gameplay UI";
    static StringTable table;
    static int revision;
    int request;
    public static int Revision => revision;
    public static bool Ready => table != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetState() { table = null; revision = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Create()
    {
        var root = new GameObject("Gameplay Localization");
        DontDestroyOnLoad(root); root.AddComponent<GameplayLocalization>();
    }
    IEnumerator Start()
    {
        yield return LocalizationSettings.InitializationOperation;
        LocalizationSettings.SelectedLocaleChanged += ChangeLocale;
        ChangeLocale(LocalizationSettings.SelectedLocale);
    }
    void ChangeLocale(Locale locale) { StartCoroutine(Load(locale, ++request)); }
    IEnumerator Load(Locale locale, int version)
    {
        if (!locale) yield break;
        var operation = LocalizationSettings.StringDatabase.GetTableAsync(TableName, locale);
        yield return operation;
        if (version != request) yield break;
        if (operation.Status != AsyncOperationStatus.Succeeded || !operation.Result)
        { Debug.LogError("Gameplay localization table could not be loaded: " + locale.Identifier); yield break; }
        table = operation.Result; revision++;
    }
    void OnDestroy() { LocalizationSettings.SelectedLocaleChanged -= ChangeLocale; }

    public static string TextOrFallback(string key, string fallback)
        => table ? table.GetEntry(key)?.LocalizedValue ?? fallback : fallback;

    public static string Text(string key, params object[] arguments)
    {
        string value = table ? table.GetEntry(key)?.LocalizedValue : null;
        // No blocking loads from UI Update/OnGUI; the revision refreshes labels when ready.
        if (value == null) return table ? "[" + key + "]" : "";
        if (arguments.Length == 0) return value;
        var localizedArguments = new object[arguments.Length];
        for (int i = 0; i < arguments.Length; i++)
            localizedArguments[i] = arguments[i] is LootItemDefinition item ? ItemName(item) : arguments[i];
        return string.Format(table.LocaleIdentifier.CultureInfo ?? CultureInfo.InvariantCulture, value, localizedArguments);
    }
    public static GUIStyle MessageStyle(GUIStyle source)
    {
        var settings = Resources.Load<InventoryUiSettings>("InventoryUiSettings");
        var style = new GUIStyle(source) { fontSize = 16, wordWrap = true, alignment = TextAnchor.MiddleCenter };
        if (settings && settings.font) style.font = settings.font;
        return style;
    }
    public static string ItemName(LootItemDefinition item) => item ? Text("item." + item.itemId + ".name") : Text("inventory.unequipped");
    public static string ItemDescription(LootItemDefinition item) => item ? Text("item." + item.itemId + ".description") : "";
    public static string WeaponName(WeaponDefinition weapon) => weapon ? Text("weapon." + weapon.kind) : Text("inventory.unequipped");
}
