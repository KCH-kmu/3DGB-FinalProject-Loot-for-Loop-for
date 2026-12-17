using UnityEngine;
using UnityEngine.UI;

// 안내소: topic list on the left, explanation on the right. Same layout as QuestView.
public sealed class GuideView : MonoBehaviour
{
    const int TopicCount = 7;
    Text closeLabel, listHeading;
    static string TopicTitle(int index) => GameplayLocalization.Text("guide." + index + ".title");

    HideoutDialogue owner;
    Font font;
    GameObject window;
    RectTransform list;
    Text heading, body;
    int selected = -1;
    readonly System.Collections.Generic.List<Image> rows = new System.Collections.Generic.List<Image>();
    public bool Visible => window && window.activeSelf;
    public int Selected => selected;

    public void Initialize(HideoutDialogue dialogue, Font dialogueFont)
    {
        owner = dialogue;
        font = dialogueFont ? dialogueFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var root = new GameObject("GuideCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 125;
        var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var overlay = Box(root.transform, "GuideOverlay", 0, 0, 0, 0, new Color(0, 0, 0, .65f));
        overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one; overlay.offsetMin = overlay.offsetMax = Vector2.zero;
        window = overlay.gameObject;
        var panel = Box(overlay, "GuidePanel", 0, 0, 1040, 600, new Color(.055f, .075f, .09f, 1));
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f); panel.anchoredPosition = Vector2.zero;
        heading = Label(panel, "Heading", 20, 12, 820, 48, 26);
        closeLabel = Button(panel, "CloseGuide", "", 860, 16, 160, 40, owner.Close).GetComponentInChildren<Text>();
        listHeading = Label(panel, "ListHeading", 20, 66, 290, 32, 18);
        list = Box(panel, "GuideList", 20, 104, 300, 476, new Color(.085f, .11f, .135f, 1));
        var detail = Box(panel, "GuideDetail", 340, 66, 680, 514, new Color(.085f, .11f, .135f, 1));
        body = Label(detail, "GuideText", 16, 14, 648, 486, 20);
        body.alignment = TextAnchor.UpperLeft; body.resizeTextForBestFit = true; body.resizeTextMinSize = 14; body.resizeTextMaxSize = 20;
        for (int i = 0; i < TopicCount; i++)
        {
            int index = i;
            rows.Add(Button(list, "Topic_" + i, "", 8, i * 62 + 8, 284, 54, () => Select(index)).GetComponent<Image>());
        }
        Hide();
    }

    int localeRevision;
    void Update()
    {
        if (Visible && owner.CurrentNpc && localeRevision != GameplayLocalization.Revision)
        {
            RefreshLabels(owner.CurrentNpc);
            Select(selected);
        }
    }

    public void Show(HideoutNpc npc)
    {
        RefreshLabels(npc);
        window.SetActive(true);
        Select(0);
    }

    void RefreshLabels(HideoutNpc npc)
    {
        localeRevision = GameplayLocalization.Revision;
        heading.text = GameplayLocalization.Text("npc." + npc.npcId + ".role") + " - " + GameplayLocalization.Text("guide.title");
        closeLabel.text = GameplayLocalization.Text("ui.closeEsc");
        listHeading.text = GameplayLocalization.Text("guide.topics");
        for (int i = 0; i < rows.Count; i++)
            rows[i].GetComponentInChildren<Text>(true).text = TopicTitle(i);
    }

    public void Select(int index)
    {
        if (index < 0 || index >= TopicCount) return;
        selected = index;
        body.text = TopicTitle(index) + "\n\n" + GameplayLocalization.Text("guide." + index + ".body");
        for (int i = 0; i < rows.Count; i++)
            rows[i].color = i == index ? new Color(.28f, .4f, .36f, 1) : new Color(.18f, .26f, .25f, 1);
    }

    public void Hide() { selected = -1; if (window) window.SetActive(false); }

    RectTransform Box(Transform parent, string name, float x, float y, float w, float h, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>(); Place(rect, x, y, w, h); go.GetComponent<Image>().color = color; return rect;
    }
    Text Label(Transform parent, string name, float x, float y, float w, float h, int size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
        Place(go.GetComponent<RectTransform>(), x, y, w, h);
        var text = go.GetComponent<Text>(); text.font = font; text.fontSize = size; text.color = new Color(.94f, .93f, .86f);
        text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false; return text;
    }
    Button Button(Transform parent, string name, string caption, float x, float y, float w, float h, UnityEngine.Events.UnityAction action)
    {
        var rect = Box(parent, name, x, y, w, h, new Color(.18f, .26f, .25f, 1));
        var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = rect.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None }; button.onClick.AddListener(action);
        var text = Label(rect, "Label", 4, 0, w - 8, h, 18); text.alignment = TextAnchor.MiddleCenter; text.text = caption;
        return button;
    }
    static void Place(RectTransform rect, float x, float y, float w, float h)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(w, h);
    }
}
