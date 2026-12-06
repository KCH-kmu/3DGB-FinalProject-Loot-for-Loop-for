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

    public void Show(HideoutNpc npc)
    {
        if (!HasQuests(npc)) return;
        heading.text = GameplayLocalization.Text("npc." + npc.npcId + ".role") + " - 퀘스트";
        foreach (Transform child in list) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
        rowLabels.Clear();
        statusMessage.text = "";
        QuestDefinition first = null;
        int row = 0;
        foreach (var quest in npc.quests)
        {
            if (!quest || !quest.IsValid) continue;
            var selected = quest;
            if (!first) first = selected;
            var button = Button(list,"Quest_"+row,selected.questName,8,row*62+8,284,54,()=>Select(selected));
            rowLabels[selected] = button.GetComponentInChildren<Text>();
            row++;
        }
        list.sizeDelta = new Vector2(300,Mathf.Max(476,row*62+16));
        list.anchoredPosition = Vector2.zero;
        window.SetActive(true);
        Select(first);
    }

    void Select(QuestDefinition quest)
    {
        if (!quest || !quest.IsValid) return;
        selectedQuest = quest;
        statusMessage.text = "";
        RefreshDetails(true);
        RefreshStatus();
    }

    void RefreshDetails(bool resetScroll)
    {
        var quest = selectedQuest;
        if (!quest || !quest.IsValid) return;
        float scrollPosition = detailScroll.verticalNormalizedPosition;
        var text = new StringBuilder();
        text.AppendLine(quest.questName).AppendLine().AppendLine(quest.description).AppendLine();
        text.AppendLine("[제출 요구 아이템]");
        foreach (var entry in quest.requiredItems)
        {
            if (owner.GetQuestStatus(quest) == QuestStatus.Completed)
            {
                text.AppendLine(GameplayLocalization.ItemName(entry.item) + "  <color=#8ED1A3>제출 완료</color>");
                continue;
            }
            int count = owner.QuestItemCount(entry.item);
            string color = count >= entry.quantity ? "#8ED1A3" : "#EF8888";
            text.AppendLine(GameplayLocalization.ItemName(entry.item) + "  <color=" + color + ">" + count + " / " + entry.quantity + "</color>");
        }
        text.AppendLine().AppendLine("[완료 보상]");
        text.AppendLine(quest.rewardMoney.ToString("N0") + " G");
        if (quest.rewardItems != null)
            foreach (var entry in quest.rewardItems)
                text.AppendLine(GameplayLocalization.ItemName(entry.item) + "  x" + entry.quantity);
        if (owner.GetQuestStatus(quest) == QuestStatus.Completed)
            text.AppendLine().AppendLine("<color=#8ED1A3>보상 지급 완료</color>");
        string updated = text.ToString();
        if (!resetScroll && description.text == updated) return;
        description.text = updated;
        Canvas.ForceUpdateCanvases();
        float height = Mathf.Max(490,description.preferredHeight + 12);
        description.rectTransform.sizeDelta = new Vector2(646,height);
        detail.sizeDelta = new Vector2(680,height+24);
        detail.anchoredPosition = Vector2.zero;
        detailScroll.verticalNormalizedPosition = resetScroll ? 1 : scrollPosition;
    }

    static string StatusName(QuestStatus status) => status == QuestStatus.Completed ? "완료" : status == QuestStatus.Active ? "진행 중" : "수락 가능";

    void RefreshStatus()
    {
        foreach (var pair in rowLabels)
            pair.Value.text = pair.Key.questName + "\n" + StatusName(owner.GetQuestStatus(pair.Key));
        var status = owner.GetQuestStatus(selectedQuest);
        acceptButton.interactable = selectedQuest && (status == QuestStatus.NotAccepted ||
            (status == QuestStatus.Active && owner.CanSubmitQuest(selectedQuest)));
        acceptLabel.text = status == QuestStatus.NotAccepted ? "퀘스트 수락" :
            status == QuestStatus.Completed ? "완료된 퀘스트" : owner.CanSubmitQuest(selectedQuest) ? "아이템 제출" : "요구 아이템 부족";
        acceptLabel.color = status == QuestStatus.Active ? (owner.CanSubmitQuest(selectedQuest) ? new Color(.56f,.82f,.64f) : new Color(.94f,.53f,.53f)) : new Color(.94f,.93f,.86f);
    }

    void Update()
    {
        if (!Visible || !selectedQuest) return;
        RefreshDetails(false);
        RefreshStatus();
    }

    void AcceptSelected()
    {
        string message;
        if (owner.GetQuestStatus(selectedQuest) == QuestStatus.Active)
            owner.TrySubmitQuest(selectedQuest, out message);
        else
            owner.TryAcceptQuest(selectedQuest, out message);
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
