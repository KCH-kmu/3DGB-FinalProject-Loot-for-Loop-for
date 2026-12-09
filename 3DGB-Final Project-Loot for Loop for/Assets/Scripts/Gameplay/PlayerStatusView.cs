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
    Image weaponIcon, healthFill, staminaFill;
    Text ammunition, healthText;
    GameObject enemyCard;
    Image enemyHealthFill;
    Text enemyName, enemyHealthText, enemyState, enemyDistance;
    RaidEncounter enemy;
    RaidEnemyHealth enemyHealth;
    bool enemyPortraitShown;
    float nextEnemySearch;
    Font font;
    InventoryPortrait portrait;
    InventoryPortrait enemyPortrait;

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
        var panel = Box(root.transform, "StatusCard", 0, 0, 330, 120, new Color(.055f, .073f, .09f, .82f));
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
        var staminaBar = Box(panel, "StaminaBar", 110, 104, 210, 8, new Color(.12f, .2f, .12f, .9f));
        staminaFill = Box(staminaBar, "Fill", 0, 0, 210, 8, new Color(.45f, .85f, .35f)).GetComponent<Image>();

        var enemyPanel = Box(root.transform, "EnemyStatusCard", 0, 0, 330, 108,
            new Color(.055f, .073f, .09f, .82f));
        enemyPanel.anchorMin = enemyPanel.anchorMax = enemyPanel.pivot = new Vector2(1, 0);
        enemyPanel.anchoredPosition = new Vector2(-16, 16);
        enemyCard = enemyPanel.gameObject;

        var enemyFrame = Box(enemyPanel, "EnemyHeadFrame", 10, 10, 88, 88,
            new Color(.13f, .18f, .19f, .8f));
        var enemyHead = new GameObject("EnemyHead", typeof(RectTransform), typeof(RawImage));
        enemyHead.transform.SetParent(enemyFrame, false);
        Place(enemyHead.GetComponent<RectTransform>(), 0, 0, 88, 88);
        enemyPortrait = gameObject.AddComponent<InventoryPortrait>();
        enemyPortrait.Initialize(enemyHead.GetComponent<RawImage>(), true, 2000f);

        enemyName = Label(enemyPanel, "EnemyName", 210, 25, 18);
        Place(enemyName.rectTransform, 110, 10, 210, 25);
        enemyName.alignment = TextAnchor.MiddleLeft;
        enemyState = Label(enemyPanel, "EnemyState", 140, 26, 14);
        Place(enemyState.rectTransform, 110, 38, 140, 26);
        enemyState.alignment = TextAnchor.MiddleLeft;
        enemyDistance = Label(enemyPanel, "EnemyDistance", 70, 26, 14);
        Place(enemyDistance.rectTransform, 250, 38, 70, 26);
        enemyDistance.alignment = TextAnchor.MiddleRight;

        var enemyBar = Box(enemyPanel, "EnemyHealthBar", 110, 74, 210, 24,
            new Color(.26f, .09f, .10f, .9f));
        enemyHealthFill = Box(enemyBar, "Fill", 0, 0, 210, 24,
            new Color(.82f, .22f, .25f)).GetComponent<Image>();
        enemyHealthText = Label(enemyBar, "HealthValue", 210, 24, 14);
        Update();
    }

    void Update()
    {
        if (!card) return;
        bool visible = (!inventory || !inventory.IsOpen) && (!dialogue || !dialogue.IsOpen);
        card.SetActive(visible);
        UpdateEnemy();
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
        if (vitals)
        {
            float stamina = vitals.Stamina / Mathf.Max(1, vitals.MaxStamina);
            staminaFill.rectTransform.sizeDelta = new Vector2(210 * Mathf.Clamp01(stamina), 8);
            // Grey while out of breath.
            staminaFill.color = vitals.CanRun ? new Color(.45f, .85f, .35f) : new Color(.55f, .55f, .5f);
        }
    }

    void UpdateEnemy()
    {
        if (Time.time >= nextEnemySearch)
        {
            nextEnemySearch = Time.time + .25f;
            RaidEncounter nearest = null;
            RaidEnemyHealth nearestHealth = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (var candidate in FindObjectsByType<RaidEncounter>())
            {
                if (!candidate.isActiveAndEnabled) continue;
                var candidateHealth = candidate.GetComponent<RaidEnemyHealth>();
                if (!candidateHealth || candidateHealth.Health <= 0) continue;
                float candidateDistance = Vector3.Distance(transform.position, candidate.transform.position);
                if (candidateDistance > candidate.MaxEngagementRange || candidateDistance >= nearestDistance) continue;
                nearest = candidate;
                nearestHealth = candidateHealth;
                nearestDistance = candidateDistance;
            }
            if (nearest != enemy)
            {
                if (enemyPortraitShown) enemyPortrait.Release();
                enemyPortraitShown = false;
            }
            enemy = nearest;
            enemyHealth = nearestHealth;
        }

        float distance = enemy ? Vector3.Distance(transform.position, enemy.transform.position) : 0f;
        bool visible = enemy && enemy.isActiveAndEnabled && enemyHealth &&
            enemyHealth.Health > 0 && distance <= enemy.MaxEngagementRange;
        enemyCard.SetActive(visible);
        if (!visible)
        {
            if (enemyPortraitShown) enemyPortrait.Release();
            enemyPortraitShown = false;
            return;
        }

        if (!enemyPortraitShown)
        {
            enemyPortrait.Show(enemy.transform);
            enemyPortraitShown = true;
        }
        enemyHealthFill.rectTransform.sizeDelta = new Vector2(
            210f * enemyHealth.Health / RaidEnemyHealth.MaxHealth, 24);
        enemyHealthText.text = enemyHealth.Health + " / " + RaidEnemyHealth.MaxHealth;
        enemyName.text = enemy.name.Replace('_', ' ').ToUpperInvariant();
        enemyState.text = enemy.CurrentState.ToString().ToUpperInvariant();
        enemyState.color = enemy.CurrentState == RaidEncounter.State.Wait ? Color.white :
            enemy.CurrentState == RaidEncounter.State.Suspicion ? Color.yellow :
            enemy.CurrentState == RaidEncounter.State.Warning ? new Color(1f, .65f, .25f) : Color.red;
        enemyDistance.text = Mathf.CeilToInt(distance) + " m";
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
