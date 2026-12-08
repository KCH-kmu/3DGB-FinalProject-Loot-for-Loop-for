using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

[Serializable]
public sealed class QuestProgressEntry
{
    public string questId;
    public QuestStatus status;
}

public sealed class QuestProgressState
{
    readonly Dictionary<string, QuestStatus> states = new Dictionary<string, QuestStatus>(StringComparer.Ordinal);

    public QuestStatus GetStatus(string id) => !string.IsNullOrWhiteSpace(id) && states.TryGetValue(id, out var status) ? status : QuestStatus.NotAccepted;

    public bool TryAccept(QuestDefinition quest)
    {
        if (!quest || !quest.IsValid || GetStatus(quest.questId) != QuestStatus.NotAccepted) return false;
        states.Add(quest.questId, QuestStatus.Active);
        return true;
    }

    public bool CanSubmit(QuestDefinition quest, LootInventory bag)
    {
        if (!quest || !quest.IsValid || bag == null || GetStatus(quest.questId) != QuestStatus.Active) return false;
        foreach (var entry in quest.requiredItems)
            if (bag.Count(entry.item) < entry.quantity) return false;
        return true;
    }

    internal bool TryComplete(QuestDefinition quest)
    {
        if (!quest || !quest.IsValid || GetStatus(quest.questId) != QuestStatus.Active) return false;
        states[quest.questId] = QuestStatus.Completed;
        return true;
    }

    internal void UndoCompletion(string id)
    {
        if (GetStatus(id) == QuestStatus.Completed) states[id] = QuestStatus.Active;
    }

    internal void CancelAcceptance(string id)
    {
        if (GetStatus(id) == QuestStatus.Active) states.Remove(id);
    }

    internal QuestProgressEntry[] Capture() => states.OrderBy(p => p.Key, StringComparer.Ordinal)
        .Select(p => new QuestProgressEntry { questId = p.Key, status = p.Value }).ToArray();

    internal void Restore(QuestProgressEntry[] entries)
    {
        states.Clear();
        if (entries == null) return;
        foreach (var entry in entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.questId) ||
                (entry.status != QuestStatus.Active && entry.status != QuestStatus.Completed) || states.ContainsKey(entry.questId))
                throw new InvalidDataException("Invalid saved quest progress.");
            states.Add(entry.questId, entry.status);
        }
    }
}
