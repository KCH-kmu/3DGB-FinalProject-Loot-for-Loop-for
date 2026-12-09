using UnityEngine;

// Level rewards of hideout NPCs. Each NPC is bound to one InventoryUpgrade value (its reward kind); the level of
// that kind is read from the saved NPC progress, so it also works in raid scenes where the NPCs do not exist.
public static class NpcLevelRewards
{
    public static int Level(InventoryUpgrade kind) => HideoutProgression.UpgradeLevel(kind);
    public static bool IsMax(InventoryUpgrade kind) => Level(kind) >= HideoutNpc.MaxLevel;

    // Levels 3, 6 and 9 are milestones.
    public static int Milestones(int level) => level >= 9 ? 3 : level >= 6 ? 2 : level >= 3 ? 1 : 0;

    // ---- 여우 잡화점 (Store) ----
    public const float StoreMaxDiscount = .1f;
    public const int SellBoxBonus = 10;

    // The general store's rate for other shops' goods rises from its base (70%) to 100% at max level.
    public static float StoreBuybackRate(float baseRate)
    {
        float t = (Level(InventoryUpgrade.Store) - 1f) / (HideoutNpc.MaxLevel - 1f);
        return Mathf.Lerp(baseRate, 1f, Mathf.Clamp01(t));
    }

    // Restock period: 5 min, then 4/3/2 min at levels 3/6/9.
    public static float StoreRestockSeconds(float baseSeconds)
        => Mathf.Max(1f, baseSeconds * (1f - .2f * Milestones(Level(InventoryUpgrade.Store))));

    // Max level: every shop sells 10% cheaper. Ammunition is also 10% cheaper per 무기점 milestone (levels 3/6/9).
    public static int BuyPrice(LootItemDefinition item)
    {
        if (!item || item.buyPrice <= 0) return 0;
        float price = item.buyPrice;
        if (IsMax(InventoryUpgrade.Store)) price *= 1f - StoreMaxDiscount;
        if (IsAmmunition(item)) price *= 1f - AmmoDiscountPerMilestone * Milestones(Level(InventoryUpgrade.Weapon));
        return Mathf.Max(1, Mathf.RoundToInt(price));
    }

    // ---- 늑대 무기점 (Weapon) ----
    public const float AmmoDiscountPerMilestone = .1f;

    static bool IsAmmunition(LootItemDefinition item)
        => item && string.Equals(item.category, "Ammunition", System.StringComparison.OrdinalIgnoreCase);

    // Player reload time: -2.5% per level above 1, at most -20%.
    public static float ReloadMultiplier => 1f - Mathf.Min(.2f, .025f * (Level(InventoryUpgrade.Weapon) - 1));

    // Max level: player magazines hold a third more (6 -> 8, 8 -> 11, 30 -> 40).
    public static int MagazineBonus(WeaponDefinition weapon) => weapon ? Mathf.RoundToInt(weapon.Capacity / 3f) : 0;
    public static int MagazineCapacity(WeaponDefinition weapon)
        => !weapon ? 0 : weapon.Capacity + (IsMax(InventoryUpgrade.Weapon) ? MagazineBonus(weapon) : 0);

    // ---- 시바견 안내소 (Guide) ----
    // See-through circles around the player and the pointer: +3% radius per level above 1.
    public static float VisionRadiusMultiplier => 1f + .03f * (Level(InventoryUpgrade.Guide) - 1);
    // Hunger and thirst drain 5% slower per milestone (levels 3/6/9).
    public static float GuideDrainMultiplier => 1f - .05f * Milestones(Level(InventoryUpgrade.Guide));
    // Total hunger/thirst drain: 안내소 and 작업장 reductions multiply.
    public static float VitalsDrainMultiplier => GuideDrainMultiplier * WorkshopDrainMultiplier;
    // Max level: enemies show as red dots on the raid map.
    public static bool ShowsEnemiesOnMap => IsMax(InventoryUpgrade.Guide);

    // ---- 알파카 의류점 (Tailor) ----
    public const int BagBonus = 4;
    // Running speed: +2.5% per level above 1, at most +20%.
    public static float SprintSpeedMultiplier => 1f + Mathf.Min(.2f, .025f * (Level(InventoryUpgrade.Tailor) - 1));
    // Walking speed: +5% per milestone (levels 3/6/9).
    public static float WalkSpeedMultiplier => 1f + .05f * Milestones(Level(InventoryUpgrade.Tailor));
    // Max level: every backpack holds 4 more items.
    public static int BagCapacity(LootItemDefinition backpack, int tailorLevel)
        => backpack ? Mathf.Max(1, backpack.backpackSlots) + (tailorLevel >= HideoutNpc.MaxLevel ? BagBonus : 0) : 0;
    public static int BagCapacity(LootItemDefinition backpack) => BagCapacity(backpack, Level(InventoryUpgrade.Tailor));

    // ---- 황소 작업장 (Workshop) ----
    // Hunger and thirst drain 3% slower per level above 1 (-27% at level 10).
    public static float WorkshopDrainMultiplier => 1f - .03f * (Level(InventoryUpgrade.Workshop) - 1);
    // Max stamina: +10% per milestone (levels 3/6/9).
    public static float MaxStaminaMultiplier => 1f + .1f * Milestones(Level(InventoryUpgrade.Workshop));
    // Max level: food, drink and medicine can be used while running.
    public static bool CanUseItemsWhileRunning => IsMax(InventoryUpgrade.Workshop);

    // ---- 사슴 의무실 (Medical) ----
    public const int MaxHealthPerMilestone = 10;
    public const float RegenIntervalSeconds = 5, OutOfCombatSeconds = 10;
    // Healing items (anything that restores health) take 2.5% less time per level above 1, at most 20%.
    public static float HealingUseMultiplier => 1f - Mathf.Min(.2f, .025f * (Level(InventoryUpgrade.Medical) - 1));
    // Max health: +10 per milestone (levels 3/6/9).
    public static int MaxHealthBonus => MaxHealthPerMilestone * Milestones(Level(InventoryUpgrade.Medical));
    // Max level: 1 health every 5 s after 10 s without taking damage or firing.
    public static bool RegeneratesOutOfCombat => IsMax(InventoryUpgrade.Medical);

    // ---- 수사슴 임무소 (Mission) ----
    // Repeatable job money: +5% per level above 1, and x1.5 on top at max level.
    public static float RepeatRewardMultiplier
    {
        get
        {
            int level = Level(InventoryUpgrade.Mission);
            float multiplier = 1f + .05f * (Mathf.Min(level, HideoutNpc.MaxLevel) - 1);
            return level >= HideoutNpc.MaxLevel ? multiplier * 1.5f : multiplier;
        }
    }

    public static int RepeatRewardMoney(QuestDefinition quest)
        => quest ? Mathf.RoundToInt(quest.rewardMoney * RepeatRewardMultiplier) : 0;

    // Repeatable kill goal: one fewer kill at levels 3, 6 and 9 (never below 1).
    public static int RepeatKillGoal(QuestDefinition quest)
        => quest ? Mathf.Max(1, quest.killCount - Milestones(Level(InventoryUpgrade.Mission))) : 1;
}
