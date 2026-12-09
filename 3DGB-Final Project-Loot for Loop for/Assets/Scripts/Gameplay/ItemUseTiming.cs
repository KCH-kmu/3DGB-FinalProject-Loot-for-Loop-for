using UnityEngine;

// Food, drink and medicine take time to use, in proportion to how much they restore
// (health + hunger + hydration points). The effect lands when the timer ends.
public static class ItemUseTiming
{
    public const float SecondsPerPoint = .08f;
    public const float MinSeconds = .5f;

    // Time before any NPC reward.
    public static float BaseSeconds(LootItemDefinition item)
    {
        if (!item || !item.IsConsumable) return 0;
        float points = item.restoreHealth + item.restoreHunger + item.restoreHydration;
        return Mathf.Max(MinSeconds, points * SecondsPerPoint);
    }

    // 의무실 levels shorten items that restore health.
    public static float Seconds(LootItemDefinition item)
        => BaseSeconds(item) * (item && item.restoreHealth > 0 ? NpcLevelRewards.HealingUseMultiplier : 1f);
}
