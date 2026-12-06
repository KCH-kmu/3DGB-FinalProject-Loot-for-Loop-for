using UnityEngine;

public enum QuestStatus { NotAccepted, Active, Completed }

[System.Serializable]
public sealed class QuestItemAmount
{
    public LootItemDefinition item;
    [Min(1)] public int quantity = 1;
}

[CreateAssetMenu(menuName = "Loot for Loop/Quest", fileName = "NewQuest")]
public sealed class QuestDefinition : ScriptableObject
{
    public string questId;
    public string questName;
    [TextArea(3, 8)] public string description;
    public QuestItemAmount[] requiredItems;
    [Min(0)] public int rewardMoney;
    public QuestItemAmount[] rewardItems;

    public bool IsValid => !string.IsNullOrWhiteSpace(questId) &&
        !string.IsNullOrWhiteSpace(questName) && rewardMoney >= 0 &&
        requiredItems != null && requiredItems.Length > 0 &&
        ValidItems(requiredItems) && ValidItems(rewardItems);

    static bool ValidItems(QuestItemAmount[] entries)
    {
        if (entries == null) return true;
        var seen = new System.Collections.Generic.HashSet<LootItemDefinition>();
        foreach (var entry in entries)
            if (entry == null || !entry.item || entry.quantity <= 0 || !seen.Add(entry.item)) return false;
        return true;
    }
}
