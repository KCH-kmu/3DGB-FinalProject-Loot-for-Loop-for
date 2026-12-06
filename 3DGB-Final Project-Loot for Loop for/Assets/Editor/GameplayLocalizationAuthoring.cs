using System;
using System.IO;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine.Localization.Tables;

public static class GameplayLocalizationAuthoring
{
    public const string SeedPath = "Assets/Localization/GameplayUI.tsv";
    [MenuItem("Tools/Localization/Build Gameplay Tables")]
    public static void Build()
    {
        var locales = TitleLocalizationAuthoring.EnsureTables();
        const string folder = "Assets/Localization/Gameplay UI";
        Directory.CreateDirectory(folder); AssetDatabase.Refresh();
        var collection = LocalizationEditorSettings.GetStringTableCollection(GameplayLocalization.TableName);
        if (!collection) collection = LocalizationEditorSettings.CreateStringTableCollection(GameplayLocalization.TableName, folder, locales);
        foreach (var line in File.ReadAllLines(SeedPath))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("key\t")) continue;
            var fields = line.Split('\t');
            if (fields.Length != 4) throw new FormatException("Expected key/en/ko/fr: " + line);
            for (int i = 0; i < locales.Length; i++)
            {
                var table = (StringTable)collection.GetTable(locales[i].Identifier);
                // Seed new entries only, preserving subsequent translator edits in Unity.
                if (table.GetEntry(fields[0]) == null) table.AddEntry(fields[0], fields[i + 1].Replace("\\n", "\n"));
                LocalizationEditorSettings.SetPreloadTableFlag(table, true);
                EditorUtility.SetDirty(table);
            }
        }
        EditorUtility.SetDirty(collection.SharedData); EditorUtility.SetDirty(collection);
        AssetDatabase.SaveAssets();
        UnityEngine.Debug.Log("GAMEPLAY_LOCALIZATION_TABLES_READY");
    }
}
