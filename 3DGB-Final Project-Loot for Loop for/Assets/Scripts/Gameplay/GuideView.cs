using UnityEngine;
using UnityEngine.UI;

// 안내소: topic list on the left, explanation on the right. Same layout as QuestView.
public sealed class GuideView : MonoBehaviour
{
    public static readonly (string title, string body)[] Topics =
    {
        ("기본 조작",
         "WASD / 방향키: 이동\nShift: 달리기\n마우스: 조준\n왼쪽 클릭: 사격\nR: 재장전\n" +
         "E: 대화, 상자 열기\nTab: 인벤토리\n1 ~ 0: 주머니 아이템 사용\nESC: 창 닫기"),
        ("인벤토리 사용법",
         "Ctrl + 클릭: 다른 칸으로 빠르게 옮기기\nAlt + 클릭: 장착\n오른쪽 클릭: 행동 메뉴\n" +
         "Ctrl + 드래그: 묶음 나누기\n\n가방은 장착한 가방 크기만큼 칸이 늘어나요.\n" +
         "주머니에 넣은 회복 아이템은 숫자 키로 바로 쓸 수 있어요."),
        ("하이드아웃 시설",
         "왼쪽 방 (생활·보급)\n- 잡화점 (여우): 생활용품 판매, 모든 물건 매입\n- 의무실 (사슴): 의약품 판매·매입\n" +
         "- 의류점 (알파카): 가방·갑옷 판매\n- 보관소 (당나귀): 창고에 물건 보관\n\n" +
         "오른쪽 방 (전투·탐험)\n- 무기점 (늑대): 총기·탄약 판매\n- 작업장 (황소): 도구·재료 판매\n" +
         "- 임무소 (수사슴): 의뢰\n- 안내소 (시바견): 지금 보고 있는 안내\n\n앞쪽 방의 파란 포털로 레이드에 들어가요."),
        ("레이드 진행",
         "1. 앞쪽 방의 파란 포털에 들어가면 숲으로 이동해요.\n" +
         "2. 시작 지점의 보급 상자를 먼저 챙기세요.\n" +
         "3. 상자에 다가가 E를 눌러 물건을 챙겨요.\n" +
         "4. 화면의 지도에 출구까지 거리가 나와요.\n" +
         "5. 출구에 서서 잠시 기다리면 하이드아웃으로 돌아와요."),
        ("사망하면 잃는 것",
         "레이드에서 쓰러지면 장착한 무기·갑옷·가방과\n가방·주머니에 든 물건을 모두 잃어요.\n\n" +
         "잃지 않는 것\n- 보안 컨테이너에 넣은 물건\n- 보관소 창고에 맡긴 물건\n- 소지금과 퀘스트 진행\n\n" +
         "귀한 물건은 출발 전에 보관소에 맡기세요."),
        ("거래 요령",
         "각 상점은 자기 분야 물건을 제값(판매가 100%)에 사들여요.\n" +
         "잡화점은 무엇이든 사들이지만,\n다른 상점의 전문 물건은 70%만 쳐줘요.\n(잡화점 레벨이 오를수록 100%까지 올라가요.)\n\n" +
         "상점 재고는 5분마다 다시 채워져요."),
        ("퀘스트",
         "주민마다 의뢰가 9개씩 차례로 있어요.\n" +
         "대화창의 '퀘스트' 버튼으로 수락한 뒤,\n필요한 물건을 가방에 넣고 다시 찾아가 제출하세요.\n" +
         "의뢰를 하나 끝낼 때마다 그 주민의 레벨이 1 오르고 다음 의뢰가 열려요. (최대 10레벨)\n\n" +
         "보상은 물건을 그냥 파는 것보다 넉넉해요.\n\n" +
         "임무소(수사슴)에는 반복 의뢰도 있어요.\n" +
         "한 번에 하나씩 나오고, 정해진 무기로 적을 처치하면 수가 올라가요.\n" +
         "보상을 받으면 다른 무기의 의뢰가 새로 나와요.\n" +
         "레이드에서 쓰러져도 처치 수는 남아요."),
    };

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
        Button(panel, "CloseGuide", "닫기 [ESC]", 860, 16, 160, 40, owner.Close);
        Label(panel, "ListHeading", 20, 66, 290, 32, 18).text = "안내 항목";
        list = Box(panel, "GuideList", 20, 104, 300, 476, new Color(.085f, .11f, .135f, 1));
        var detail = Box(panel, "GuideDetail", 340, 66, 680, 514, new Color(.085f, .11f, .135f, 1));
        body = Label(detail, "GuideText", 16, 14, 648, 486, 20);
        body.alignment = TextAnchor.UpperLeft; body.verticalOverflow = VerticalWrapMode.Overflow;
        for (int i = 0; i < Topics.Length; i++)
        {
            int index = i;
            rows.Add(Button(list, "Topic_" + i, Topics[i].title, 8, i * 62 + 8, 284, 54, () => Select(index)).GetComponent<Image>());
        }
        Hide();
    }

    public void Show(HideoutNpc npc)
    {
        heading.text = GameplayLocalization.Text("npc." + npc.npcId + ".role") + " - 안내";
        window.SetActive(true);
        Select(0);
    }

    public void Select(int index)
    {
        if (index < 0 || index >= Topics.Length) return;
        selected = index;
        body.text = Topics[index].title + "\n\n" + Topics[index].body;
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
