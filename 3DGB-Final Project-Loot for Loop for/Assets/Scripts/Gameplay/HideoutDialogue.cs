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

    public int QuestItemCount(LootItemDefinition item) => inventory && item ? inventory.Bag.Count(item) : 0;
    public int QuestKills(QuestDefinition quest) => inventory && quest ? inventory.State.Quests.GetKills(quest.questId) : 0;
    public int RepeatCompletions => inventory ? inventory.State.Quests.RepeatCompletions : 0;

    // Regular quests plus the one repeatable quest currently offered.
    public System.Collections.Generic.List<QuestDefinition> VisibleQuests(HideoutNpc npc)
    {
        var list = new System.Collections.Generic.List<QuestDefinition>();
        if (!npc || npc.quests == null) return list;
        var offered = inventory ? inventory.State.Quests.GetOfferedRepeatable(npc.quests) : null;
        foreach (var quest in npc.quests)
            if (quest && quest.IsValid && (!quest.repeatable || quest == offered)) list.Add(quest);
        return list;
    }

    bool IsVisible(QuestDefinition quest) => CurrentNpc && VisibleQuests(CurrentNpc).Contains(quest);

    public bool CanSubmitQuest(QuestDefinition quest)
        => IsQuestOpen && CurrentNpc && inventory && quest && CurrentNpc.quests != null &&
           IsVisible(quest) && inventory.State.Quests.CanSubmit(quest, inventory.Bag);

    public bool TrySubmitQuest(QuestDefinition quest, out string message)
    {
        var health = GetComponent<RaidHealth>();
        if (!CanSubmitQuest(quest) || !player.InputEnabled ||
            (health && health.health <= 0) || !CurrentNpc.CanTalk(player))
        { message = "퀘스트를 제출할 수 없습니다."; return false; }
        bool finished = inventory.State.TryFinishQuest(quest, inventory.SaveInventoryNow, out message);
        GameAudio.Play(finished ? Sfx.QuestComplete : Sfx.UiError);
        return finished;
    }

    public bool TryAcceptQuest(QuestDefinition quest, out string message)
    {
        var health = GetComponent<RaidHealth>();
        if (!IsQuestOpen || !CurrentNpc || !inventory || !player.InputEnabled ||
            (health && health.health <= 0) || !CurrentNpc.CanTalk(player) || !quest || !quest.IsValid ||
            !IsVisible(quest))
        { message = "퀘스트를 수락할 수 없습니다."; return false; }
        var progress = inventory.State.Quests;
        if (!progress.TryAccept(quest))
        { message = "이미 수락하거나 완료한 퀘스트입니다."; return false; }
        if (!inventory.SaveInventoryNow())
        {
            progress.CancelAcceptance(quest.questId);
            message = "저장 실패: 퀘스트를 수락하지 못했습니다."; return false;
        }
        message = "퀘스트를 수락했습니다."; GameAudio.Play(Sfx.QuestAccept); return true;
    }

    public void OpenQuests()
    {
        if (!IsOpen || IsQuestOpen || !questView || !QuestView.HasQuests(CurrentNpc) || !player.InputEnabled || !CurrentNpc.CanTalk(player)) return;
        view.Hide();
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
