using UnityEngine;
using UnityEngine.UI;

// A compact, non-interactive status card, independent of the inventory modal.
public sealed class PlayerStatusView : MonoBehaviour
{
    PlayerWeaponController weapons;
    PlayerInventory inventory;
    HideoutDialogue dialogue;
    PlayerVitals vitals;
    GameObject card;
    Image weaponIcon, healthFill;
    Text ammunition, healthText;
    Font font;
    InventoryPortrait portrait;

    public void Initialize(PlayerWeaponController controller)
    {
        weapons = controller;
        inventory = GetComponent<PlayerInventory>();
        dialogue = GetComponent<HideoutDialogue>();
        vitals = GetComponent<PlayerVitals>();
        var settings = Resources.Load<InventoryUiSettings>("InventoryUiSettings");
        font = settings && settings.font ? settings.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var root = new GameObject("PlayerStatusCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 90;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1565, 870);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var panel = Box(root.transform, "StatusCard", 0, 0, 330, 108, new Color(.055f, .073f, .09f, .82f));
        panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.zero;
        panel.anchoredPosition = new Vector2(16, 16); card = panel.gameObject;
        var frame = Box(panel, "HeadFrame", 10, 10, 88, 88, new Color(.13f, .18f, .19f, .8f));
        var head = new GameObject("CharacterHead", typeof(RectTransform), typeof(RawImage));
        head.transform.SetParent(frame, false);
        Place(head.GetComponent<RectTransform>(), 0, 0, 88, 88);
        portrait = gameObject.AddComponent<InventoryPortrait>();
        portrait.Initialize(head.GetComponent<RawImage>(), true); portrait.Show(transform);
        var weaponFrame = Box(panel, "WeaponFrame", 110, 10, 64, 54, new Color(.13f, .18f, .19f, .8f));
        weaponIcon = Box(weaponFrame, "WeaponIcon", 4, 4, 56, 46, Color.white).GetComponent<Image>();
        weaponIcon.preserveAspect = true;
        var ammoFrame = Box(panel, "AmmoFrame", 184, 10, 136, 54, new Color(.13f, .18f, .19f, .8f));
        ammunition = Label(ammoFrame, "Ammunition", 136, 54, 24);
        var bar = Box(panel, "HealthBar", 110, 74, 210, 24, new Color(.26f, .09f, .10f, .9f));
        healthFill = Box(bar, "Fill", 0, 0, 210, 24, new Color(.82f, .22f, .25f)).GetComponent<Image>();
        healthText = Label(bar, "HealthValue", 210, 24, 14);
        Update();
    }

    void Update()
    {
        if (!card) return;
        bool visible = (!inventory || !inventory.IsOpen) && (!dialogue || !dialogue.IsOpen);
        card.SetActive(visible);
        if (!visible) return;
        var current = weapons.Current;
        weaponIcon.sprite = current != null ? current.Definition.icon : null;
        weaponIcon.enabled = weaponIcon.sprite;
        ammunition.text = weapons.AmmunitionDisplay;
        ammunition.color = current != null && current.IsReloading ? new Color(1, .8f, .4f) : Color.white;
        int health = vitals ? vitals.Health : 100;
        int maximum = vitals ? vitals.MaxHealth : 100;
        healthFill.rectTransform.sizeDelta = new Vector2(210 * Mathf.Clamp01((float)health / Mathf.Max(1, maximum)), 24);
        healthText.text = health + " / " + maximum;
    }

    static RectTransform Box(Transform parent, string name, float x, float y, float w, float h, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>(); Place(rect, x, y, w, h);
        var image = go.GetComponent<Image>(); image.color = color; image.raycastTarget = false; return rect;
    }
    Text Label(Transform parent, string name, float w, float h, int size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
        Place(go.GetComponent<RectTransform>(), 0, 0, w, h);
        var text = go.GetComponent<Text>(); text.font = font; text.fontSize = size; text.fontStyle = FontStyle.Bold;
        text.color = Color.white; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false; return text;
    }
    static void Place(RectTransform rect, float x, float y, float w, float h)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y); rect.sizeDelta = new Vector2(w, h);
    }
}
