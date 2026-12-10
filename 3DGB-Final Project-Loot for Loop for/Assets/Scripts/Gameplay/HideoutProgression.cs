using System;
using System.IO;
using UnityEngine;

public static class HideoutProgression
{
    static NpcProgressSaveStore store;
    static NpcProgressSaveStore.Data data;
    public static event Action<InventoryUpgrade, int> Changed;
    public static event Action<string> NpcChanged;
    // Follows the inventory profile, including isolated editor/build QA profiles.
    public static string SavePath => Path.ChangeExtension(PlayerInventory.SavePath, ".npc.json");
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession() { store = null; data = null; Changed = null; NpcChanged = null; }
    // New Game: reload NPC progress from disk on next use (event subscribers are kept).
    public static void ForgetLoaded() { store = null; data = null; }
    static void EnsureLoaded()
    {
        if (data != null) return;
        store = new NpcProgressSaveStore(SavePath); data = store.Load();
    }
    static NpcProgressSaveStore.Npc Find(string id, bool create = false)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(id)) { if (create) throw new ArgumentException("Stable NPC ID is required", nameof(id)); return null; }
        var npc = data.npcs.Find(n => n.id == id);
        if (npc == null && create) { npc = new NpcProgressSaveStore.Npc { id = id }; data.npcs.Add(npc); }
        return npc;
    }
    public static int Level(string npcId) => Find(npcId)?.level ?? 1;
    public static int UpgradeLevel(InventoryUpgrade upgrade)
    {
        EnsureLoaded(); int result = 1;
        if (upgrade != InventoryUpgrade.None)
            foreach (var npc in data.npcs) if (npc.upgrade == upgrade) result = Math.Max(result, npc.level);
        return result;
    }
    public static bool SetLevel(string npcId, InventoryUpgrade upgrade, int level)
    {
        if (!Enum.IsDefined(typeof(InventoryUpgrade), upgrade) || level < 1) throw new ArgumentOutOfRangeException();
        var npc = Find(npcId, true);
        if (npc.upgrade != InventoryUpgrade.None && upgrade != npc.upgrade) throw new InvalidOperationException("NPC upgrade binding cannot change");
        npc.level = Math.Max(npc.level, level); npc.upgrade = upgrade;
        bool saved = SaveNow();
        if (upgrade != InventoryUpgrade.None) Changed?.Invoke(upgrade, UpgradeLevel(upgrade));
        NpcChanged?.Invoke(npcId); return saved;
    }
    public static int GetProgress(string npcId, string key, int fallback = 0) => Find(npcId)?.values.Find(v => v.key == key)?.value ?? fallback;
    public static bool SetProgress(string npcId, string key, int value)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Stable progress key is required", nameof(key));
        var npc = Find(npcId, true); var entry = npc.values.Find(v => v.key == key);
        if (entry == null) { entry = new NpcProgressSaveStore.Value { key = key }; npc.values.Add(entry); }
        entry.value = value; bool saved = SaveNow(); NpcChanged?.Invoke(npcId); return saved;
    }
    public static bool GetFlag(string npcId, string key) => GetProgress(npcId, key) != 0;
    public static bool SetFlag(string npcId, string key, bool value) => SetProgress(npcId, key, value ? 1 : 0);
    public static bool SaveNow() => data == null || store.Save(data);
}
