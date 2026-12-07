using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class NpcProgressValidation
{
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
    [MenuItem("Tools/Gameplay/Inventory/Validate NPC Persistence")]
    public static void Run()
    {
        if (EditorApplication.isPlaying) throw new Exception("Run NPC persistence validation outside play mode");
        string previous = SessionState.GetString("InventorySave.TestPath", "");
        string folder = Path.GetFullPath("../.utmp/NpcQA/" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var reset = typeof(HideoutProgression).GetMethod("ResetSession", BindingFlags.Static | BindingFlags.NonPublic);
        try
        {
            SessionState.SetString("InventorySave.TestPath", Path.Combine(folder, "inventory.json")); reset.Invoke(null, null);
            Require(HideoutProgression.Level("medic") == 1, "New NPC defaults");
            Require(HideoutProgression.SetLevel("medic", InventoryUpgrade.Pockets, 3), "Save level");
            Require(HideoutProgression.SetProgress("medic", "quest.first.delivered", 4), "Save counter");
            Require(HideoutProgression.SetFlag("trader", "intro.completed", true), "Save flag");
            reset.Invoke(null, null);
            Require(HideoutProgression.Level("medic") == 3 && HideoutProgression.UpgradeLevel(InventoryUpgrade.Pockets) == 3, "Reload upgrade");
            Require(HideoutProgression.GetProgress("medic", "quest.first.delivered") == 4 && HideoutProgression.GetFlag("trader", "intro.completed"), "Reload teammate keys");
            HideoutProgression.SetLevel("medic", InventoryUpgrade.Pockets, 1);
            Require(HideoutProgression.Level("medic") == 3, "Level cannot regress");
            HideoutProgression.SetProgress("medic", "quest.first.delivered", 5);
            string path = HideoutProgression.SavePath;
            File.WriteAllText(path, "corrupted"); reset.Invoke(null, null);
            Require(HideoutProgression.GetProgress("medic", "quest.first.delivered") == 4, "Recover last good backup");
            Require(HideoutProgression.SetProgress("medic", "quest.first.delivered", 6), "Repair primary after recovery");
            reset.Invoke(null, null);
            Require(HideoutProgression.GetProgress("medic", "quest.first.delivered") == 6, "Recovered save persists");
            File.WriteAllText(path, "broken-primary"); File.WriteAllText(path + ".bak", "broken-backup"); reset.Invoke(null, null);
            Require(!HideoutProgression.SetFlag("medic", "blocked", true), "Corrupt pair blocks writes");
            Require(File.ReadAllText(path) == "broken-primary", "Corrupt files preserved");
            File.WriteAllText(Path.Combine(folder, "result.txt"), "PASS defaults, levels, upgrade restore, keyed counters/flags, session restart, monotonic level, backup recovery, repaired save, corrupt-file preservation. Expected warning/error emitted for corruption cases.");
            Debug.Log("NPC_PERSISTENCE: PASS " + folder);
        }
        finally { SessionState.SetString("InventorySave.TestPath", previous); reset.Invoke(null, null); }
    }
}
