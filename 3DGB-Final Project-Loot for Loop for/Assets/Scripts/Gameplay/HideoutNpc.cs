using UnityEngine;
using UnityEngine.UI;

// Extra interaction shown as a dialogue button for NPCs without a shop.
public enum NpcService { None, Stash, Guide }

public sealed class HideoutNpc : MonoBehaviour
{
    public string npcId;
    public string displayName;
    public string roleName;
    public NpcService service = NpcService.None;
    //NPC
    [Header("Shop Settings")]

    public bool hasShop = false;

    public LootItemDefinition[] shopItems;

    [Header("Quest Settings")]
    public QuestDefinition[] quests;

    [Header("Stock Settings")]
    [Min(0)] public int defaultMaxStock = 10;
    [Min(1)] public float restockSeconds = 300f;
    public ShopStockOverride[] stockOverrides;

    public int StockLimit(LootItemDefinition item)
    {
        if (stockOverrides != null)
            foreach (var entry in stockOverrides)
                if (entry != null && entry.item == item)
                    return entry.unlimited ? -1 : Mathf.Max(0, entry.maxStock);
        return Mathf.Max(0, defaultMaxStock);
    }

    [Header("Buyback Settings")]
    public bool buyAllItems = true;
    public string[] acceptedCategories;
    public LootItemDefinition[] acceptedItems;

    // With buyAllItems on, accepted items/categories are this shop's specialty and get full price;
    // everything else is bought at generalBuybackRate (e.g. a general store paying 70%).
    [Range(0f, 1f)] public float generalBuybackRate = 1f;

    public bool AcceptsItem(LootItemDefinition item)
    {
        if (!hasShop || !item || item.sellPrice <= 0) return false;
        return buyAllItems || IsSpecialty(item);
    }

    bool IsSpecialty(LootItemDefinition item)
    {
        if (acceptedItems != null && System.Array.IndexOf(acceptedItems, item) >= 0) return true;
        if (acceptedCategories != null && !string.IsNullOrWhiteSpace(item.category))
            foreach (string category in acceptedCategories)
                if (!string.IsNullOrWhiteSpace(category) && string.Equals(category.Trim(), item.category.Trim(), System.StringComparison.OrdinalIgnoreCase))
                    return true;
        return false;
    }

    public int BuybackPrice(LootItemDefinition item)
    {
        if (!AcceptsItem(item)) return 0;
        if (IsSpecialty(item)) return item.sellPrice;
        // 잡화점 levels raise its rate for other shops' goods toward full price.
        float rate = inventoryUpgrade == InventoryUpgrade.Store ? NpcLevelRewards.StoreBuybackRate(generalBuybackRate) : generalBuybackRate;
        return Mathf.Max(1, Mathf.RoundToInt(item.sellPrice * rate));
    }

    [TextArea(2, 5)] public string[] dialogue;
    public Transform interactionPoint;
    public Color accent = Color.white;
    public InventoryUpgrade inventoryUpgrade;
    [Min(1)] public int startingLevel = 1;
    public const int MaxLevel = 10;
    public int Level => HideoutProgression.Level(npcId);
    Text nameplate;
    int localeRevision = -1;
    void Start()
    {
        SetLevel(startingLevel);
        if (hasShop) ShopStockState.Initialize(this);
        var plate = transform.Find("NameplateText/Label");
        // Existing stations place the nameplate beneath the counter.
        if (plate) nameplate = plate.GetComponent<Text>();
        if (!nameplate) nameplate = GetComponentInChildren<Text>(true);
        if (nameplate)
        {
            nameplate.resizeTextForBestFit = true;
            nameplate.resizeTextMinSize = 14; nameplate.resizeTextMaxSize = 26;
        }
        RefreshNameplate();
    }
    void Update() => RefreshNameplate();
    void RefreshNameplate()
    {
        if (!nameplate || localeRevision == GameplayLocalization.Revision) return;
        localeRevision = GameplayLocalization.Revision;
        nameplate.text = GameplayLocalization.Text("npc.sign", GameplayLocalization.Text("npc." + npcId + ".role"), GameplayLocalization.Text("npc." + npcId + ".name"));
    }
    public void SetLevel(int level) => HideoutProgression.SetLevel(npcId, inventoryUpgrade, level);
    public const float InteractionRange = 1.65f;

    public bool CanTalk(TopDownPlayer player)
    {
        if (!isActiveAndEnabled || !player || !interactionPoint) return false;
        Vector3 delta = player.transform.position - interactionPoint.position;
        if (Mathf.Abs(delta.y) > 1.5f || new Vector2(delta.x, delta.z).sqrMagnitude > InteractionRange * InteractionRange)
            return false;
        // Only the customer side of the counter is an interaction zone.
        if (Vector3.Dot(player.transform.position - transform.position, transform.forward) < 1.35f) return false;
        Vector3 from = player.transform.position + Vector3.up * .8f;
        Vector3 to = interactionPoint.position + Vector3.up * .8f;
        foreach (var hit in Physics.RaycastAll(from, to - from, Vector3.Distance(from, to), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!hit.transform.IsChildOf(player.transform) && !hit.transform.IsChildOf(transform)) return false;
        return true;
    }
}
