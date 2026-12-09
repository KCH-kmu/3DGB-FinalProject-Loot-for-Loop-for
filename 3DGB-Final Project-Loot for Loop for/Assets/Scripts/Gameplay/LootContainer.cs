using System;
using UnityEngine;

public enum LootContainerKind { Automatic, Mixed, Medical, Food, Military, Salvage, FixedSupply }

[DisallowMultipleComponent]
[RequireComponent(typeof(LootCrate))]
public sealed class LootContainer : MonoBehaviour
{
    [SerializeField] LootStack[] startingContents = Array.Empty<LootStack>();
    [SerializeField] LootContainerKind lootKind;
    LootInventory contents;
    LootCrate crate;
    public const float InteractionRange = 2.5f;
    public string Label => (crate ? crate : crate = GetComponent<LootCrate>()).crateLabel;
    public LootContainerKind LootKind => lootKind == LootContainerKind.Automatic ? KindForLabel(Label) : lootKind;
    public static LootContainerKind KindForLabel(string label) => label switch
    {
        "Medical case" or "Field medical case" => LootContainerKind.Medical,
        "Food supplies" => LootContainerKind.Food,
        "Military supplies" => LootContainerKind.Military,
        "Salvage bin" => LootContainerKind.Salvage,
        "시작 보급 상자" => LootContainerKind.FixedSupply,
        _ => LootContainerKind.Mixed
    };
    public string LocalizedLabel
    {
        get
        {
            // Map existing crate labels to localized names.
            string key = Label switch
            {
                "시작 보급 상자" => "supply",
                "Abandoned parcels" => "abandoned",
                "Supply parcels" => "parcels",
                "Military supplies" => "military",
                "Medical case" => "medical",
                "Field medical case" => "field_medical",
                "Salvage bin" => "salvage",
                "Food supplies" => "food",
                RaidEncounter.BodyLabel => "body",
                _ => "loot"
            };
            return GameplayLocalization.Text("container." + key);
        }
    }
    public bool HasBeenOpened { get; private set; }
    public LootInventory Contents
    {
        get
        {
            if (contents != null) return contents;
            int slots = 12;
            foreach (var entry in startingContents)
                if (entry != null && entry.item && entry.quantity > 0)
                    slots += Mathf.CeilToInt((float)entry.quantity / entry.item.StackLimit);
            contents = new LootInventory(slots);
            foreach (var entry in startingContents)
                if (entry != null) contents.Add(entry.item, entry.quantity);
            return contents;
        }
    }

    public void Configure(LootStack[] entries)
    {
        if (Application.isPlaying) throw new InvalidOperationException("Configure loot in Edit mode.");
        startingContents = entries;
        contents = null;
    }

    // Containers made during play (e.g. a fallen guard) set their contents once, before first opening.
    public void SetRuntimeContents(LootStack[] entries)
    {
        if (contents != null || HasBeenOpened) throw new InvalidOperationException("Cannot refill an initialized container.");
        startingContents = entries ?? Array.Empty<LootStack>();
    }

    public void RollRaidContents(ItemLootSettings.Pool pool, System.Random random)
    {
        if (LootKind == LootContainerKind.FixedSupply) throw new InvalidOperationException("Entry supplies must retain their fixed contents.");
        if (contents != null || HasBeenOpened) throw new InvalidOperationException("Cannot reroll an initialized container.");
        startingContents = pool.Roll(Mathf.Max(1, startingContents.Length), random);
    }

    public bool CanOpen(TopDownPlayer player)
    {
        if (!player || !isActiveAndEnabled || !GetComponent<LootCrate>()) return false;
        var health = player.GetComponent<RaidHealth>();
        return (!health || health.health > 0) &&
            Vector3.Distance(transform.position, player.transform.position) < InteractionRange;
    }

    public void MarkOpened() => HasBeenOpened = true;
}
