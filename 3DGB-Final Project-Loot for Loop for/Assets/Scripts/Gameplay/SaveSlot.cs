using System.IO;
using UnityEngine;

// The single save profile: inventory (with quests and money) plus NPC progress.
// New Game moves the current files aside as "*.previous" (one level of undo) and clears
// everything the running game still holds in memory, so the next scene starts fresh.
public static class SaveSlot
{
    static readonly string[] Suffixes = { "", ".bak", ".tmp" };
    static string[] Files => new[] { PlayerInventory.SavePath, HideoutProgression.SavePath };

    public static bool Exists
    {
        get
        {
            foreach (string file in Files)
                if (File.Exists(file) || File.Exists(file + ".bak")) return true;
            return false;
        }
    }

    public static void StartFresh()
    {
        foreach (string file in Files)
            foreach (string suffix in Suffixes)
            {
                string source = file + suffix, previous = file + suffix + ".previous";
                if (!File.Exists(source)) continue;
                if (File.Exists(previous)) File.Delete(previous);
                File.Move(source, previous);
            }
        PlayerInventory.ForgetSession();
        HideoutProgression.ForgetLoaded();
        ShopStockState.Reset();
        PlayerVitals.ResetNeeds();
        Debug.Log("New game: previous save kept as *.previous next to " + PlayerInventory.SavePath);
    }
}
