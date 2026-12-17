using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public sealed class HideoutDialogueView : MonoBehaviour
{
    HideoutDialogue owner;
    Font font;
    GameObject window, hint;
    Text title, body, next, progress, prompt;
    Image stripe;
    GameObject shopButton, questButton, serviceButton;
    Text serviceText;
    Text closeLabel, tradeLabel, questLabel;
    int localeRevision = -1;
    public bool WindowVisible => window && window.activeSelf;

    public void Initialize(HideoutDialogue dialogue, Font dialogueFont)
    {
        owner = dialogue; font = dialogueFont ? dialogueFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var root = new GameObject("HideoutDialogueCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 120;
        var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        if (!FindAnyObjectByType<EventSystem>())
        {
            var events = new GameObject("HideoutEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.transform.SetParent(transform, false);
            events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }
        // Small "[E] 대화" tag that floats above the NPC the player can talk to.
        var hintRect = Panel(root.transform, "NpcInteractionHint", 132, 38, 0);
        hintRect.anchorMin = hintRect.anchorMax = Vector2.zero;
        hint = hintRect.gameObject; hintRect.GetComponent<Image>().raycastTarget = false;
        prompt = Label(hintRect, "Prompt", 6, 3, 120, 32, 18); prompt.alignment = TextAnchor.MiddleCenter;
        var card = Panel(root.transform, "NpcDialogueWindow", 860, 252, 24); window = card.gameObject;
        var strip = new GameObject("RoleAccent", typeof(RectTransform), typeof(Image)); strip.transform.SetParent(card, false);
        Place(strip.GetComponent<RectTransform>(), 0, 0, 860, 4); stripe = strip.GetComponent<Image>();
        title = Label(card, "Speaker", 28, 20, 660, 36, 24);
        body = Label(card, "DialogueText", 28, 70, 804, 96, 21);
        body.alignment = TextAnchor.UpperLeft;
        progress = Label(card, "Page", 28, 198, 220, 32, 15);
        closeLabel = Button(card, "CloseDialogue", "", 690, 20, 142, 36, owner.Close);
        next = Button(card, "NextDialogue", "", 654, 190, 178, 42, owner.Advance);
        tradeLabel = Button(card, "OpenShop", "", 460, 190, 178, 42, owner.OpenShop);

        shopButton = tradeLabel.transform.parent.gameObject;
        shopButton.SetActive(false);
        questLabel = Button(card, "OpenQuests", "", 266, 190, 178, 42, owner.OpenQuests);
        questButton = questLabel.transform.parent.gameObject;
        questButton.SetActive(false);
        // Same slot as the trade button: NPCs with a service have no shop.
        serviceText = Button(card, "OpenService", "", 460, 190, 178, 42, owner.OpenService);
        serviceButton = serviceText.transform.parent.gameObject;
        serviceButton.SetActive(false);
        Hide();
    }

    public void Show(HideoutNpc npc, int page)
    {
        hint.SetActive(false); window.SetActive(true);
        closeLabel.text = GameplayLocalization.Text("ui.closeEsc");
        tradeLabel.text = GameplayLocalization.Text("dialogue.trade");
        questLabel.text = GameplayLocalization.Text("quest.title");
        title.text = GameplayLocalization.Text("dialogue.speaker", GameplayLocalization.Text("npc." + npc.npcId + ".name"), GameplayLocalization.Text("npc." + npc.npcId + ".role"));
        stripe.color = npc.accent; title.color = npc.accent;
        body.text = npc.dialogue != null && page < npc.dialogue.Length ? GameplayLocalization.Text("npc." + npc.npcId + ".line." + page) : GameplayLocalization.Text("dialogue.greeting");
        int count = HideoutDialogue.PageCount(npc);
        // Only one line is shown, so the page counter is hidden.
        progress.gameObject.SetActive(count > 1);
        progress.text = GameplayLocalization.Text("dialogue.page", page + 1, count);
        next.text = GameplayLocalization.Text(page + 1 < count ? "dialogue.next" : "dialogue.finish");
        shopButton.SetActive(npc.hasShop);
        questButton.SetActive(QuestView.HasQuests(npc));
        serviceButton.SetActive(!npc.hasShop && npc.service != NpcService.None);
        serviceText.text = npc.service == NpcService.Stash ? GameplayLocalization.Text("dialogue.stash") : GameplayLocalization.Text("dialogue.guide");
    }
    void Update()
    {
        if (localeRevision == GameplayLocalization.Revision) return;
        localeRevision = GameplayLocalization.Revision;
        if (owner && owner.IsOpen && !owner.IsQuestOpen) Show(owner.CurrentNpc, owner.Page);
    }
    public void Hide() { window.SetActive(false); hint.SetActive(false); }
    public void SetPrompt(HideoutNpc npc)
    {
        var camera = Camera.main;
        if (!npc || !camera) { hint.SetActive(false); return; }
        Vector3 screen = camera.WorldToScreenPoint(PromptAnchor(npc));
        if (screen.z <= 0) { hint.SetActive(false); return; }
        prompt.text = GameplayLocalization.Text("dialogue.prompt");
        hint.transform.position = new Vector3(screen.x, screen.y, 0);
        hint.SetActive(true);
    }

    readonly System.Collections.Generic.Dictionary<HideoutNpc, Vector3> promptAnchors = new();
    // World point just above the NPC's head (top-center of its animated model).
    Vector3 PromptAnchor(HideoutNpc npc)
    {
        if (promptAnchors.TryGetValue(npc, out Vector3 anchor)) return anchor;
        var animator = npc.GetComponentInChildren<Animator>();
        Bounds? bounds = null;
        foreach (var r in (animator ? animator.gameObject : npc.gameObject).GetComponentsInChildren<Renderer>())
        {
            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            if (bounds is Bounds b) { b.Encapsulate(r.bounds); bounds = b; } else bounds = r.bounds;
        }
        anchor = bounds is Bounds model
            ? new Vector3(model.center.x, model.max.y + .7f, model.center.z)
            : npc.transform.position + Vector3.up * 2.2f;
        promptAnchors[npc] = anchor;
        return anchor;
    }

    RectTransform Panel(Transform parent, string name, float width, float height, float bottom)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0);
        rect.sizeDelta = new Vector2(width, height); rect.anchoredPosition = new Vector2(0, bottom);
        go.GetComponent<Image>().color = new Color(.055f, .075f, .09f, .98f); return rect;
    }
    Text Label(Transform parent, string name, float x, float y, float width, float height, int size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
        Place(go.GetComponent<RectTransform>(), x, y, width, height);
        var text = go.GetComponent<Text>(); text.font = font; text.fontSize = size; text.color = new Color(.94f, .93f, .86f);
        text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false;
        text.resizeTextForBestFit = true; text.resizeTextMinSize = 14; text.resizeTextMaxSize = size;
        return text;
    }
    Text Button(Transform parent, string name, string caption, float x, float y, float width, float height, UnityEngine.Events.UnityAction action)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button)); go.transform.SetParent(parent, false);
        Place(go.GetComponent<RectTransform>(), x, y, width, height); go.GetComponent<Image>().color = new Color(.18f, .26f, .25f);
        var button = go.GetComponent<Button>(); button.targetGraphic = go.GetComponent<Image>(); button.onClick.AddListener(action);
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        var text = Label(go.transform, "Label", 0, 0, width, height, 17); text.alignment = TextAnchor.MiddleCenter; text.text = caption; return text;
    }
    static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1); rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(width, height);
    }
}
