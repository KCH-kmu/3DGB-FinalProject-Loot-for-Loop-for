using System;
using System.Collections.Generic;
using UnityEngine;

public static class HideoutProgression
{
    static readonly Dictionary<string, int> levels = new Dictionary<string, int>();
    static readonly Dictionary<InventoryUpgrade, int> upgrades = new Dictionary<InventoryUpgrade, int>();
    public static event Action<InventoryUpgrade, int> Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession() { levels.Clear(); upgrades.Clear(); Changed = null; }
    public static int Level(string npcId) => !string.IsNullOrEmpty(npcId) && levels.TryGetValue(npcId, out var level) ? level : 1;
    public static int UpgradeLevel(InventoryUpgrade upgrade) => upgrades.TryGetValue(upgrade, out var level) ? level : 1;

    public static void SetLevel(string npcId, InventoryUpgrade upgrade, int level)
    {
        if (string.IsNullOrEmpty(npcId)) return;
        int earned = Math.Max(Level(npcId), Math.Max(1, level));
        levels[npcId] = earned;
        if (upgrade == InventoryUpgrade.None) return;
        upgrades[upgrade] = Math.Max(UpgradeLevel(upgrade), earned);
        Changed?.Invoke(upgrade, upgrades[upgrade]);
    }
}
