using UnityEngine;
using UnityEngine.UI;
using System.Text;

public sealed class QuestView : MonoBehaviour
{
    HideoutDialogue owner;
    Font font;
    GameObject window;
    RectTransform list, detail;
    Text heading, description;
    ScrollRect detailScroll;
    QuestDefinition selectedQuest;
    Button acceptButton;
    Text acceptLabel, statusMessage;
    readonly System.Collections.Generic.Dictionary<QuestDefinition, Text> rowLabels = new System.Collections.Generic.Dictionary<QuestDefinition, Text>();
    public bool Visible => window && window.activeSelf;

    public static bool HasQuests(HideoutNpc npc)
    {
        if (!npc || npc.quests == null) return false;
        foreach (var quest in npc.quests) if (quest && quest.IsValid) return true;
        return false;
    }

    public void Initialize(HideoutDialogue dialogue, Font dialogueFont)
    {
        owner = dialogue;
        font = dialogueFont ? dialogueFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var root = new GameObject("QuestCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 125;
        var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var overlay = Box(root.transform, "QuestOverlay", 0, 0, 0, 0, new Color(0,0,0,.65f));
        overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one; overlay.offsetMin = overlay.offsetMax = Vector2.zero;
        window = overlay.gameObject;
        var panel = Box(overlay, "QuestPanel", 0,0,1040,600,new Color(.055f,.075f,.09f,1));
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f,.5f); panel.anchoredPosition = Vector2.zero;
        heading = Label(panel,"Heading",20,12,820,48,26);
        Button(panel,"Close","닫기 [ESC]",860,16,160,40,owner.Close);
        Label(panel,"ListHeading",20,66,290,32,18).text = "퀘스트 목록";
        list = Scroll(panel,"QuestList",20,104,300,476,out _);
        detail = Scroll(panel,"QuestDetail",340,66,680,450,out detailScroll);
        description = Label(detail,"Description",12,12,646,480,20);
        description.alignment = TextAnchor.UpperLeft;
        description.supportRichText = true;
        description.verticalOverflow = VerticalWrapMode.Overflow;
        statusMessage = Label(panel,"QuestStatus",340,520,680,24,16);
        acceptButton = Button(panel,"AcceptQuest","퀘스트 수락",340,550,680,38,AcceptSelected);
        acceptLabel = acceptButton.GetComponentInChildren<Text>();
        Hide();
    }

    PlayerInventory journal;
    QuestDefinition[] catalog;

    public void InitializeJournal(RectTransform parent, PlayerInventory inventory, InventoryUiSettings settings, Font uiFont, bool hideout)
    {
        journal = inventory;
        catalog = settings && settings.quests != null ? settings.quests : System.Array.Empty<QuestDefinition>();
        font = uiFont;
        float width = hideout ? 646 : 1040;
        float split = hideout ? 216 : 320;
        var panel = Box(parent, "QuestJournal", hideout ? 875 : 455, 135, width, 685, new Color(.055f,.075f,.09f,1));
        window = panel.gameObject;
        Label(panel,"Heading",16,10,width-150,40,22).text = "진행 중인 퀘스트";
        Button(panel,"CloseJournal","닫기",width-116,10,100,38,Hide);
        list = Scroll(panel,"QuestList",16,60,split-24,566,out _);
        detail = Scroll(panel,"QuestDetail",split+8,60,width-split-24,566,out detailScroll);
        description = Label(detail,"Description",12,12,width-split-52,540,hideout ? 17 : 20);
        description.alignment = TextAnchor.UpperLeft;
        description.verticalOverflow = VerticalWrapMode.Overflow;
        statusMessage = Label(panel,"QuestStatus",16,632,width-32,42,16);
        Hide();
    }

    public void ToggleJournal()
    {
        if (Visible) { Hide(); return; }
        foreach (Transform child in list) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        rowLabels.Clear();
        int row = 0;
        QuestDefinition first = null;
        foreach (var quest in catalog)
        {
            if (!quest || !quest.IsValid || journal.State.Quests.GetStatus(quest.questId) != QuestStatus.Active) continue;
            if (!first) first = quest;
            var button = Button(list,"JournalQuest_"+row,quest.questName,8,row*72+8,list.sizeDelta.x-16,64,()=>Select(quest));
            rowLabels[quest] = button.GetComponentInChildren<Text>();
            row++;
        }
        list.sizeDelta = new Vector2(list.sizeDelta.x, Mathf.Max(566,row*72+8));
        list.anchoredPosition = Vector2.zero;
        window.SetActive(true);
        if (first) Select(first);
        else
        {
            description.text = "진행 중인 퀘스트가 없습니다.\n하이드아웃에서 NPC에게 퀘스트를 수락하세요.";
            detail.anchoredPosition = Vector2.zero;
            statusMessage.text = "";
        }
    }

    HideoutNpc shownNpc;

    public void Show(HideoutNpc npc) => Show(npc, null);

    void Show(HideoutNpc npc, QuestDefinition select)
    {
        if (!HasQuests(npc)) return;
        shownNpc = npc;
        heading.text = GameplayLocalization.Text("npc." + npc.npcId + ".role") + " - 퀘스트  <size=20><color=#E0C27A>Lv." + owner.NpcQuestLevel(npc) + "</color></size>";
        foreach (Transform child in list) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        rowLabels.Clear();
        statusMessage.text = "";
        QuestDefinition first = null;
        int row = 0;
        var rows = new System.Collections.Generic.Dictionary<QuestDefinition, int>();
        foreach (var quest in owner.VisibleQuests(npc))
        {
            var selected = quest;
            // Open on the quest in progress rather than an old finished one.
            if (!first || (owner.GetQuestStatus(first) == QuestStatus.Completed && owner.GetQuestStatus(selected) != QuestStatus.Completed))
                first = selected;
            var button = Button(list,"Quest_"+row,selected.questName,8,row*62+8,284,54,()=>Select(selected));
            rowLabels[selected] = button.GetComponentInChildren<Text>();
            rows[selected] = row;
            row++;
        }
        float height = Mathf.Max(476,row*62+16);
        list.sizeDelta = new Vector2(300,height);
        var target = select && rowLabels.ContainsKey(select) ? select : first;
        // Scroll so the selected row is in view (long quest chains run past the list).
        float rowBottom = target && rows.TryGetValue(target, out int index) ? index*62+70 : 0;
        list.anchoredPosition = new Vector2(0, Mathf.Clamp(rowBottom - 476, 0, height - 476));
        window.SetActive(true);
        Select(target);
    }

    void Select(QuestDefinition quest)
    {
        if (!quest || !quest.IsValid) return;
        selectedQuest = quest;
        statusMessage.text = journal ? "가방과 창고 수량을 합산합니다. 제출과 보상 수령은 하이드아웃 NPC에게서 가능합니다." : "";
        RefreshDetails(true);
        RefreshStatus();
    }

    void RefreshDetails(bool resetScroll)
    {
        var quest = selectedQuest;
        if (!quest || !quest.IsValid) return;
        float scrollPosition = detailScroll.verticalNormalizedPosition;
        var progress = journal ? journal.State.Quests : null;
        var status = journal ? progress.GetStatus(quest.questId) : owner.GetQuestStatus(quest);
        var text = new StringBuilder();
        text.AppendLine(quest.questName);
        if (quest.repeatable)
            text.AppendLine("<color=#E0C27A>반복 퀘스트</color>  ·  " + "지금까지 " + (journal ? progress.RepeatCompletions : owner.RepeatCompletions) + "회 완료");
        text.AppendLine().AppendLine(quest.description).AppendLine();
        if (quest.killObjective)
        {
            string weapon = QuestDefinition.WeaponName(quest.killWeapon);
            text.AppendLine("[처치 목표]");
            if (status == QuestStatus.Completed)
                text.AppendLine(weapon + WithRo(weapon) + " 적 처치  <color=#8ED1A3>완료</color>");
            else
            {
                int kills = journal ? progress.GetKills(quest.questId) : status == QuestStatus.Active ? owner.QuestKills(quest) : 0;
                int goal = journal ? progress.GetKillGoal(quest) : owner.QuestKillGoal(quest);
                string color = kills >= goal ? "#8ED1A3" : "#EF8888";
                text.AppendLine(weapon + WithRo(weapon) + " 적 처치  <color=" + color + ">" + kills + " / " + goal + "</color>");
                text.AppendLine("<size=16>수락한 뒤 처치한 수만 셉니다. 레이드에서 쓰러져도 처치 수는 남습니다.</size>");
            }
        }
        if (quest.requiredItems != null && quest.requiredItems.Length > 0)
        {
            if (quest.killObjective) text.AppendLine();
            text.AppendLine("[제출 요구 아이템]");
        }
        foreach (var entry in quest.requiredItems ?? System.Array.Empty<QuestItemAmount>())
        {
            if (status == QuestStatus.Completed)
            {
                text.AppendLine(GameplayLocalization.ItemName(entry.item) + "  <color=#8ED1A3>제출 완료</color>");
                continue;
            }
            int count = journal ? journal.State.QuestItemCount(entry.item) : owner.QuestItemCount(entry.item);
            string color = count >= entry.quantity ? "#8ED1A3" : "#EF8888";
            text.AppendLine(GameplayLocalization.ItemName(entry.item) + "  <color=" + color + ">" + count + " / " + entry.quantity + "</color>");
        }
        text.AppendLine().AppendLine("[완료 보상]");
        int money = journal ? (quest.repeatable ? NpcLevelRewards.RepeatRewardMoney(quest) : quest.rewardMoney) : owner.QuestRewardMoney(quest);
        text.AppendLine(money.ToString("N0") + " G");
        if (quest.rewardItems != null)
            foreach (var entry in quest.rewardItems)
                text.AppendLine(GameplayLocalization.ItemName(entry.item) + "  x" + entry.quantity);
        if (status == QuestStatus.Completed)
            text.AppendLine().AppendLine("<color=#8ED1A3>보상 지급 완료</color>");
        string updated = text.ToString();
        if (!resetScroll && description.text == updated) return;
        description.text = updated;
        Canvas.ForceUpdateCanvases();
        float height = Mathf.Max(detailScroll.viewport.rect.height - 24,description.preferredHeight + 12);
        description.rectTransform.sizeDelta = new Vector2(description.rectTransform.sizeDelta.x,height);
        detail.sizeDelta = new Vector2(detail.sizeDelta.x,height+24);
        detail.anchoredPosition = Vector2.zero;
        detailScroll.verticalNormalizedPosition = resetScroll ? 1 : scrollPosition;
    }

    static string StatusName(QuestStatus status) => status == QuestStatus.Completed ? "완료" : status == QuestStatus.Active ? "진행 중" : "수락 가능";

    // Korean particle: 리볼버로, 소총으로.
    static string WithRo(string word)
    {
        char last = string.IsNullOrEmpty(word) ? 'a' : word[word.Length - 1];
        if (last < 0xAC00 || last > 0xD7A3) return "로";
        int batchim = (last - 0xAC00) % 28;
        return batchim == 0 || batchim == 8 ? "로" : "으로";
    }

    string RowStatus(QuestDefinition quest)
    {
        if (journal)
            return (quest.repeatable ? "반복 · " : "") + (journal.State.Quests.CanSubmit(quest, journal.State) ? "목표 달성" : "진행 중");
        var status = owner.GetQuestStatus(quest);
        string name = status == QuestStatus.Active && owner.CanSubmitQuest(quest) ? "보상 받기 가능" : StatusName(status);
        return quest.repeatable ? "반복 · " + name : name;
    }

    void RefreshStatus()
    {
        foreach (var pair in rowLabels)
            pair.Value.text = pair.Key.questName + "\n" + RowStatus(pair.Key);
        if (journal)
        {
            foreach (var pair in rowLabels)
                pair.Value.transform.parent.GetComponent<Image>().color = pair.Key == selectedQuest
                    ? new Color(.23f,.42f,.35f) : new Color(.18f,.26f,.25f);
            return;
        }
        var status = owner.GetQuestStatus(selectedQuest);
        acceptButton.interactable = selectedQuest && (status == QuestStatus.NotAccepted ||
            (status == QuestStatus.Active && owner.CanSubmitQuest(selectedQuest)));
        bool kill = selectedQuest && selectedQuest.killObjective;
        acceptLabel.text = status == QuestStatus.NotAccepted ? "퀘스트 수락" :
            status == QuestStatus.Completed ? "완료된 퀘스트" :
            owner.CanSubmitQuest(selectedQuest) ? (kill ? "보상 받기" : "아이템 제출") :
            kill && owner.QuestKills(selectedQuest) < owner.QuestKillGoal(selectedQuest) ? "처치 수 부족" : "요구 아이템 부족";
        acceptLabel.color = status == QuestStatus.Active ? (owner.CanSubmitQuest(selectedQuest) ? new Color(.56f,.82f,.64f) : new Color(.94f,.53f,.53f)) : new Color(.94f,.93f,.86f);
    }

    void Update()
    {
        if (!Visible || !window.activeInHierarchy || !selectedQuest) return;
        RefreshDetails(false);
        RefreshStatus();
    }

    void AcceptSelected()
    {
        string message;
        var quest = selectedQuest;
        if (owner.GetQuestStatus(quest) == QuestStatus.Active)
        {
            // A finished repeatable quest is replaced by the next one (another weapon);
            // a finished regular quest unlocks the next one in the NPC's chain.
            if (owner.TrySubmitQuest(quest, out message) && shownNpc)
            {
                var next = quest.repeatable ? owner.VisibleQuests(shownNpc).Find(q => q.repeatable)
                    : owner.VisibleQuests(shownNpc).Find(q => !q.repeatable && owner.GetQuestStatus(q) != QuestStatus.Completed);
                Show(shownNpc, next ? next : quest);
                statusMessage.text = message;
                return;
            }
        }
        else
            owner.TryAcceptQuest(quest, out message);
        RefreshDetails(false);
        RefreshStatus();
        statusMessage.text = message;
    }

    public void Hide() { selectedQuest = null; if (window) window.SetActive(false); }

    RectTransform Scroll(Transform parent,string name,float x,float y,float w,float h,out ScrollRect scroll)
    {
        var viewport = Box(parent,name,x,y,w,h,new Color(.085f,.11f,.135f,1));
        viewport.gameObject.AddComponent<RectMask2D>();
        var content = Box(viewport,"Content",0,0,w,h,Color.clear);
        content.GetComponent<Image>().raycastTarget = false;
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 35;
        return content;
    }
    RectTransform Box(Transform parent,string name,float x,float y,float w,float h,Color color)
    {
        var go = new GameObject(name,typeof(RectTransform),typeof(Image)); go.transform.SetParent(parent,false);
        var rect = go.GetComponent<RectTransform>(); Place(rect,x,y,w,h); go.GetComponent<Image>().color = color; return rect;
    }
    Text Label(Transform parent,string name,float x,float y,float w,float h,int size)
    {
        var go = new GameObject(name,typeof(RectTransform),typeof(Text)); go.transform.SetParent(parent,false);
        Place(go.GetComponent<RectTransform>(),x,y,w,h);
        var text = go.GetComponent<Text>(); text.font = font; text.fontSize = size; text.color = new Color(.94f,.93f,.86f);
        text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false; return text;
    }
    Button Button(Transform parent,string name,string caption,float x,float y,float w,float h,UnityEngine.Events.UnityAction action)
    {
        var rect = Box(parent,name,x,y,w,h,new Color(.18f,.26f,.25f,1));
        var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = rect.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None }; button.onClick.AddListener(action);
        var text = Label(rect,"Label",4,0,w-8,h,18); text.alignment = TextAnchor.MiddleCenter; text.text = caption;
        text.resizeTextForBestFit = true; text.resizeTextMinSize = 12; text.resizeTextMaxSize = 18;
        return button;
    }
    static void Place(RectTransform rect,float x,float y,float w,float h)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0,1);
        rect.anchoredPosition = new Vector2(x,-y); rect.sizeDelta = new Vector2(w,h);
    }
}
