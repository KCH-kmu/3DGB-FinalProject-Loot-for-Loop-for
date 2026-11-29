using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.UI;

public static class TitleLocalizationAuthoring
{
    public const string CollectionName = "Title UI";
    public const string LocalePreference = "Game.SelectedLocale";
    const string Folder = "Assets/Localization";
    public static readonly string[] Keys = { "new_game", "continue", "settings", "quit", "no_save", "language", "settings_heading", "master_volume", "fullscreen", "back", "tagline" };

    public static Locale[] EnsureTables()
    {
        Directory.CreateDirectory(Folder + "/Locales");
        Directory.CreateDirectory(Folder + "/Title UI");
        AssetDatabase.Refresh();
        var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
        if (!settings)
        {
            settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            AssetDatabase.CreateAsset(settings, Folder + "/LocalizationSettings.asset");
            LocalizationEditorSettings.ActiveLocalizationSettings = settings;
            settings.GetStartupLocaleSelectors().Clear();
            settings.GetStartupLocaleSelectors().Add(new PlayerPrefLocaleSelector { PlayerPreferenceKey = LocalePreference });
            settings.GetStartupLocaleSelectors().Add(new SpecificLocaleSelector { LocaleId = new LocaleIdentifier("ko") });
            EditorUtility.SetDirty(settings);
        }
        var codes = new[] { "en", "ko", "fr" };
        var locales = new Locale[3];
        for (int i = 0; i < codes.Length; i++)
        {
            locales[i] = LocalizationEditorSettings.GetLocales().FirstOrDefault(l => l.Identifier.Code == codes[i]);
            if (!locales[i])
            {
                locales[i] = Locale.CreateLocale(codes[i]);
                AssetDatabase.CreateAsset(locales[i], Folder + "/Locales/" + codes[i] + ".asset");
                LocalizationEditorSettings.AddLocale(locales[i]);
            }
        }
        var collection = LocalizationEditorSettings.GetStringTableCollection(CollectionName);
        if (!collection) collection = LocalizationEditorSettings.CreateStringTableCollection(CollectionName, Folder + "/Title UI", locales);
        // Initial seed only. Rebuilding the scene never overwrites translator edits.
        var lines = File.ReadAllLines("Assets/TitleScreen/TitleUI.csv").Skip(1);
        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var fields = line.Split(',');
            if (fields.Length != 4) throw new FormatException("Expected key/en/ko/fr in title seed CSV: " + line);
            for (int i = 0; i < locales.Length; i++)
            {
                var table = (StringTable)collection.GetTable(locales[i].Identifier);
                if (table.GetEntry(fields[0]) == null) table.AddEntry(fields[0], fields[i + 1]);
                LocalizationEditorSettings.SetPreloadTableFlag(table, true);
                EditorUtility.SetDirty(table);
            }
        }
        EditorUtility.SetDirty(collection.SharedData);
        EditorUtility.SetDirty(collection);
        AssetDatabase.SaveAssets();
        return locales;
    }

    public static void Bind(Text label, string key)
    {
        var component = label.gameObject.AddComponent<LocalizeStringEvent>();
        component.StringReference = new LocalizedString(CollectionName, key);
        var setter = (UnityAction<string>)Delegate.CreateDelegate(typeof(UnityAction<string>), label, typeof(Text).GetProperty("text").GetSetMethod());
        UnityEventTools.AddPersistentListener(component.OnUpdateString, setter);
        var table = (StringTable)LocalizationEditorSettings.GetStringTableCollection(CollectionName).GetTable(new LocaleIdentifier("ko"));
        label.text = table.GetEntry(key).LocalizedValue;
    }
}
