using UnityEngine;
using UnityEngine.InputSystem;

// Resolve E before inventory input. The closing frame also stays consumed.
[DefaultExecutionOrder(-200)]
[RequireComponent(typeof(TopDownPlayer))]
public sealed class HideoutDialogue : MonoBehaviour
{
    public Font koreanFont;
    public HideoutNpc CurrentNpc { get; private set; }
    public HideoutNpc NearbyNpc { get; private set; }
    public bool IsOpen => CurrentNpc;
    public bool IsBlocking => IsOpen || closedFrame == Time.frameCount;
    public int Page { get; private set; }
    TopDownPlayer player;
    PlayerInventory inventory;
    HideoutNpc[] npcs;
    HideoutDialogueView view;
    QuestView questView;
    GuideView guideView;
    public bool IsQuestOpen => (questView && questView.Visible) || IsGuideOpen;
    public bool IsGuideOpen => guideView && guideView.Visible;
    int closedFrame = -1;
    bool cursorWasVisible;
    CursorLockMode cursorWasLocked;

    void Start()
    {
        player = GetComponent<TopDownPlayer>();
        inventory = GetComponent<PlayerInventory>();
        npcs = FindObjectsByType<HideoutNpc>(FindObjectsSortMode.None);
        view = gameObject.AddComponent<HideoutDialogueView>();
        view.Initialize(this, koreanFont);
        questView = gameObject.AddComponent<QuestView>();
        questView.Initialize(this, koreanFont);
        guideView = gameObject.AddComponent<GuideView>();
        guideView.Initialize(this, koreanFont);
    }

    void Update()
    {
        if (!view) return;
        if ((view.WindowVisible || IsQuestOpen) && !CurrentNpc) { Close(); return; }
        var health = GetComponent<RaidHealth>();
        bool available = player.InputEnabled && (!health || health.health > 0);
        var keyboard = Keyboard.current;
        if (IsOpen)
        {
            if (!available || !CurrentNpc.CanTalk(player)) { Close(); return; }
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) Close();
                else if (!IsQuestOpen && keyboard.eKey.wasPressedThisFrame) Advance();
            }
            return;
        }
        NearbyNpc = null;
        if (available && (!inventory || !inventory.IsOpen) && !IsBlocking)
        {
            float nearest = float.PositiveInfinity;
            foreach (var npc in npcs)
            {
                if (!npc || !npc.CanTalk(player)) continue;
                float distance = (npc.interactionPoint.position - player.transform.position).sqrMagnitude;
                if (distance < nearest) { nearest = distance; NearbyNpc = npc; }
            }
        }
        view.SetPrompt(NearbyNpc);
        if (NearbyNpc && keyboard != null && keyboard.eKey.wasPressedThisFrame) Open(NearbyNpc);
    }

    public bool Open(HideoutNpc npc)
    {
        if (!view || IsBlocking || !player.InputEnabled || (inventory && inventory.IsOpen) || !npc || !npc.CanTalk(player)) return false;
        var health = GetComponent<RaidHealth>();
        if (health && health.health <= 0) return false;
        CurrentNpc = npc; NearbyNpc = npc; Page = 0;
        cursorWasVisible = Cursor.visible; cursorWasLocked = Cursor.lockState;
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        view.Show(npc, Page);
        GameAudio.Play(Sfx.DialogueOpen);
        return true;
    }

    // Only the first line is shown; the trade/quest buttons sit right beside it.
    public const int MaxShownLines = 1;
    public static int PageCount(HideoutNpc npc)
        => Mathf.Clamp(npc && npc.dialogue != null ? npc.dialogue.Length : 0, 1, MaxShownLines);

    public void Advance()
    {
        if (!IsOpen || IsQuestOpen) return;
        if (!player.InputEnabled || !CurrentNpc.CanTalk(player)) { Close(); return; }
        if (++Page >= PageCount(CurrentNpc)) { Close(); return; }
        view.Show(CurrentNpc, Page);
    }

    public void OpenShop()
    {
        if (!IsOpen || IsQuestOpen || !CurrentNpc.hasShop || !inventory)
            return;

        HideoutNpc npc = CurrentNpc;

        Close();

        inventory.OpenShop(npc);
    }
    public QuestStatus GetQuestStatus(QuestDefinition quest)
        => inventory && quest ? inventory.State.Quests.GetStatus(quest.questId) : QuestStatus.NotAccepted;

    public int QuestItemCount(LootItemDefinition item) => inventory && item ? inventory.State.QuestItemCount(item) : 0;
    public int QuestKills(QuestDefinition quest) => inventory && quest ? inventory.State.Quests.GetKills(quest.questId) : 0;
    public int RepeatCompletions => inventory ? inventory.State.Quests.RepeatCompletions : 0;

    // Kill goal shown and required: an accepted quest keeps the goal it was accepted with; a new repeatable
    // job gets the 임무소 level reduction.
    public int QuestKillGoal(QuestDefinition quest)
    {
        if (!quest) return 0;
        if (GetQuestStatus(quest) == QuestStatus.Active && inventory) return inventory.State.Quests.GetKillGoal(quest);
        return quest.repeatable ? NpcLevelRewards.RepeatKillGoal(quest) : quest.killCount;
    }

    // Repeatable job money grows with the 임무소 level.
    public int QuestRewardMoney(QuestDefinition quest)
        => !quest ? 0 : quest.repeatable ? NpcLevelRewards.RepeatRewardMoney(quest) : quest.rewardMoney;

    // Regular quests form a chain in the order of npc.quests: the finished ones plus the next one are shown.
    // The one repeatable quest currently offered is shown as well.
    public System.Collections.Generic.List<QuestDefinition> VisibleQuests(HideoutNpc npc)
    {
        var list = new System.Collections.Generic.List<QuestDefinition>();
        if (!npc || npc.quests == null) return list;
        var offered = inventory ? inventory.State.Quests.GetOfferedRepeatable(npc.quests) : null;
        bool nextShown = false;
        foreach (var quest in npc.quests)
        {
            if (!quest || !quest.IsValid) continue;
            if (quest.repeatable) { if (quest == offered) list.Add(quest); continue; }
            if (nextShown) continue;
            list.Add(quest);
            if (GetQuestStatus(quest) != QuestStatus.Completed) nextShown = true;
        }
        return list;
    }

    // An NPC starts at level 1 and gains a level for each regular quest finished for them, up to MaxLevel
    // (nine regular quests take an NPC from 1 to 10).
    public int NpcQuestLevel(HideoutNpc npc)
    {
        int level = 1;
        if (npc && npc.quests != null)
            foreach (var quest in npc.quests)
                if (quest && quest.IsValid && !quest.repeatable && GetQuestStatus(quest) == QuestStatus.Completed) level++;
        return Mathf.Min(level, HideoutNpc.MaxLevel);
    }

    // Keeps the saved NPC level in step with the quest progress (older saves included).
    void SyncNpcLevel(HideoutNpc npc)
    {
        if (npc && inventory && !string.IsNullOrWhiteSpace(npc.npcId)) npc.SetLevel(NpcQuestLevel(npc));
    }

    bool IsVisible(QuestDefinition quest) => CurrentNpc && VisibleQuests(CurrentNpc).Contains(quest);

    public bool CanSubmitQuest(QuestDefinition quest)
        => IsQuestOpen && CurrentNpc && inventory && quest && CurrentNpc.quests != null &&
           IsVisible(quest) && inventory.State.Quests.CanSubmit(quest, inventory.State);

    public bool TrySubmitQuest(QuestDefinition quest, out string message)
    {
        var health = GetComponent<RaidHealth>();
        if (!CanSubmitQuest(quest) || !player.InputEnabled ||
            (health && health.health <= 0) || !CurrentNpc.CanTalk(player))
        { message = GameplayLocalization.Text("quest.cannotSubmit"); return false; }
        int oldLevel = NpcQuestLevel(CurrentNpc);
        bool finished = inventory.State.TryFinishQuest(quest, inventory.SaveInventoryNow, out message, QuestRewardMoney(quest));
        GameAudio.Play(finished ? Sfx.QuestComplete : Sfx.UiError);
        if (finished && !quest.repeatable)
        {
            SyncNpcLevel(CurrentNpc);
            int level = NpcQuestLevel(CurrentNpc);
            if (level > oldLevel)
                message = GameplayLocalization.Text("quest.level", GameplayLocalization.Text("npc." + CurrentNpc.npcId + ".name"), level);
        }
        return finished;
    }

    public bool TryAcceptQuest(QuestDefinition quest, out string message)
    {
        var health = GetComponent<RaidHealth>();
        if (!IsQuestOpen || !CurrentNpc || !inventory || !player.InputEnabled ||
            (health && health.health <= 0) || !CurrentNpc.CanTalk(player) || !quest || !quest.IsValid ||
            !IsVisible(quest))
        { message = GameplayLocalization.Text("quest.cannotAccept"); return false; }
        var progress = inventory.State.Quests;
        if (!progress.TryAccept(quest, QuestKillGoal(quest)))
        { message = GameplayLocalization.Text("quest.already"); return false; }
        if (!inventory.SaveInventoryNow())
        {
            progress.CancelAcceptance(quest.questId);
            message = GameplayLocalization.Text("quest.saveFailed"); return false;
        }
        message = GameplayLocalization.Text("quest.accepted"); GameAudio.Play(Sfx.QuestAccept); return true;
    }

    public void OpenQuests()
    {
        if (!IsOpen || IsQuestOpen || !questView || !QuestView.HasQuests(CurrentNpc) || !player.InputEnabled || !CurrentNpc.CanTalk(player)) return;
        view.Hide();
        SyncNpcLevel(CurrentNpc);
        questView.Show(CurrentNpc);
    }

    // 보관소 opens the inventory with the stash beside it; 안내소 opens the guide window.
    public void OpenService()
    {
        if (!IsOpen || IsQuestOpen || !player.InputEnabled || !CurrentNpc.CanTalk(player)) return;
        HideoutNpc npc = CurrentNpc;
        if (npc.service == NpcService.Stash && inventory)
        {
            Close();
            inventory.OpenStash(npc);
        }
        else if (npc.service == NpcService.Guide && guideView)
        {
            view.Hide();
            guideView.Show(npc);
        }
    }

    public void Close()
    {
        if (!CurrentNpc && (view == null || !view.WindowVisible) && !IsQuestOpen) return;
        CurrentNpc = null; NearbyNpc = null; closedFrame = Time.frameCount;
        Cursor.lockState = cursorWasLocked; Cursor.visible = cursorWasVisible;
        if (view) view.Hide();
        if (questView) questView.Hide();
        if (guideView) guideView.Hide();
    }

    void OnDisable() => Close();
}
