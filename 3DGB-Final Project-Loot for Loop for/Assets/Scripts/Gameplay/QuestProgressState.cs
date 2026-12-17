using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

[Serializable]
public sealed class QuestProgressEntry
{
    public string questId;
    public QuestStatus status;
    // Kill objective. Older saves lack these fields and load as "no kill tracking".
    public bool tracksKills;
    public WeaponKind killWeapon;
    public int kills;
    public int killGoal; // 0 in older saves: no cap.
}

public sealed class QuestProgressState
{
    sealed class Progress
    {
        public QuestStatus status;
        public bool tracksKills;
        public WeaponKind killWeapon;
        public int kills, killGoal;
    }

    readonly Dictionary<string, Progress> states = new Dictionary<string, Progress>(StringComparer.Ordinal);
    public event Action Changed;

    // Repeatable quests rotate: one is offered at a time, and the next one never repeats the last one.
    public string OfferedRepeatable { get; private set; } = "";
    public string LastRepeatable { get; private set; } = "";
    public int RepeatCompletions { get; private set; }

    public QuestStatus GetStatus(string id) => Find(id)?.status ?? QuestStatus.NotAccepted;
    public int GetKills(string id) => Find(id)?.kills ?? 0;
    Progress Find(string id) => !string.IsNullOrWhiteSpace(id) && states.TryGetValue(id, out var p) ? p : null;

    // The single repeatable quest to show from this pool. An accepted one always wins; otherwise the saved
    // offer, otherwise a random pick that differs from the last completed one.
    public QuestDefinition GetOfferedRepeatable(IEnumerable<QuestDefinition> quests)
    {
        var pool = (quests ?? Enumerable.Empty<QuestDefinition>()).Where(q => q && q.IsValid && q.repeatable).ToList();
        if (pool.Count == 0) return null;
        var active = pool.FirstOrDefault(q => GetStatus(q.questId) == QuestStatus.Active);
        if (active) return active;
        var offered = pool.FirstOrDefault(q => q.questId == OfferedRepeatable);
        if (offered) return offered;
        var choices = pool.Where(q => q.questId != LastRepeatable).ToList();
        if (choices.Count == 0) choices = pool;
        var pick = choices[UnityEngine.Random.Range(0, choices.Count)];
        OfferedRepeatable = pick.questId;
        Changed?.Invoke();
        return pick;
    }

    // Kill goal fixed when the quest was accepted (level rewards can lower it below the quest's own count).
    public int GetKillGoal(QuestDefinition quest)
    {
        var p = quest ? Find(quest.questId) : null;
        return p != null && p.killGoal > 0 ? p.killGoal : quest ? quest.killCount : 0;
    }

    // killGoal: the kill count required for this acceptance; 0 uses the quest's own count.
    public bool TryAccept(QuestDefinition quest, int killGoal = 0)
    {
        if (!quest || !quest.IsValid || GetStatus(quest.questId) != QuestStatus.NotAccepted) return false;
        states.Add(quest.questId, new Progress
        {
            status = QuestStatus.Active, tracksKills = quest.killObjective, killWeapon = quest.killWeapon,
            killGoal = quest.killObjective ? (killGoal > 0 ? killGoal : quest.killCount) : 0
        });
        if (quest.repeatable) OfferedRepeatable = quest.questId;
        Changed?.Invoke();
        return true;
    }

    // Called for every enemy the player kills, in the hideout or in a raid.
    // Counting stops at the goal: extra kills are not carried into the next quest.
    public int RecordKill(WeaponKind weapon)
    {
        int counted = 0;
        foreach (var p in states.Values)
        {
            if (p.status != QuestStatus.Active || !p.tracksKills || p.killWeapon != weapon) continue;
            if ((p.killGoal > 0 && p.kills >= p.killGoal) || p.kills == int.MaxValue) continue;
            p.kills++; counted++;
        }
        if (counted > 0) Changed?.Invoke();
        return counted;
    }

    public bool CanSubmit(QuestDefinition quest, PlayerInventoryState inventory)
    {
        if (!quest || !quest.IsValid || inventory == null || GetStatus(quest.questId) != QuestStatus.Active) return false;
        if (quest.killObjective && GetKills(quest.questId) < GetKillGoal(quest)) return false;
        if (quest.requiredItems != null)
            foreach (var entry in quest.requiredItems)
                if (inventory.QuestItemCount(entry.item) < entry.quantity) return false;
        return true;
    }

    // A finished repeatable quest is cleared (kills start from zero next time) and the next offer is
    // picked from a different weapon. The returned undo restores the old state.
    internal bool TryComplete(QuestDefinition quest, out Action undo)
    {
        undo = null;
        var p = quest && quest.IsValid ? Find(quest.questId) : null;
        if (p == null || p.status != QuestStatus.Active) return false;
        var old = new Progress { status = p.status, tracksKills = p.tracksKills, killWeapon = p.killWeapon, kills = p.kills, killGoal = p.killGoal };
        string oldOffer = OfferedRepeatable, oldLast = LastRepeatable; int oldCompletions = RepeatCompletions;
        if (quest.repeatable)
        {
            states.Remove(quest.questId);
            LastRepeatable = quest.questId; OfferedRepeatable = "";
            if (RepeatCompletions < int.MaxValue) RepeatCompletions++;
        }
        else p.status = QuestStatus.Completed;
        undo = () =>
        {
            states[quest.questId] = old;
            OfferedRepeatable = oldOffer; LastRepeatable = oldLast; RepeatCompletions = oldCompletions;
        };
        Changed?.Invoke();
        return true;
    }

    internal void CancelAcceptance(string id)
    {
        if (GetStatus(id) == QuestStatus.Active) { states.Remove(id); Changed?.Invoke(); }
    }

    internal QuestProgressEntry[] Capture() => states.OrderBy(p => p.Key, StringComparer.Ordinal)
        .Select(p => new QuestProgressEntry
        {
            questId = p.Key, status = p.Value.status, tracksKills = p.Value.tracksKills,
            killWeapon = p.Value.killWeapon, kills = p.Value.kills, killGoal = p.Value.killGoal
        }).ToArray();

    internal void Restore(QuestProgressEntry[] entries, string offered = "", string last = "", int completions = 0)
    {
        states.Clear();
        if (completions < 0) throw new InvalidDataException("Invalid saved quest progress.");
        OfferedRepeatable = offered ?? ""; LastRepeatable = last ?? ""; RepeatCompletions = completions;
        if (entries != null)
            foreach (var entry in entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.questId) ||
                    (entry.status != QuestStatus.Active && entry.status != QuestStatus.Completed) ||
                    entry.kills < 0 || entry.killGoal < 0 || !Enum.IsDefined(typeof(WeaponKind), entry.killWeapon) || states.ContainsKey(entry.questId))
                    throw new InvalidDataException("Invalid saved quest progress.");
                states.Add(entry.questId, new Progress
                {
                    status = entry.status, tracksKills = entry.tracksKills, killWeapon = entry.killWeapon, kills = entry.kills, killGoal = entry.killGoal
                });
            }
        Changed?.Invoke();
    }
}
