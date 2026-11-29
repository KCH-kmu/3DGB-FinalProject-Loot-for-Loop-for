using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerVitals : MonoBehaviour
{
    static float hunger = 100, hydration = 100;
    // Balance is intentionally opt-in until raid depletion rates are specified.
    [Min(0)] public float hungerPerMinute;
    [Min(0)] public float hydrationPerMinute;
    public float Hunger => hunger;
    public float Hydration => hydration;
    public int Health => GetComponent<RaidHealth>() ? GetComponent<RaidHealth>().health : 100;
    public int MaxHealth => GetComponent<RaidHealth>() ? GetComponent<RaidHealth>().maxHealth : 100;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession() => ResetNeeds();
    public static void ResetNeeds() { hunger = hydration = 100; }

    void Update()
    {
        var health = GetComponent<RaidHealth>();
        if (!health || health.health <= 0) return;
        hunger = Mathf.Max(0, hunger - hungerPerMinute * Time.deltaTime / 60);
        hydration = Mathf.Max(0, hydration - hydrationPerMinute * Time.deltaTime / 60);
    }

    public bool TryConsume(LootItemDefinition item)
    {
        if (!item || !item.IsConsumable || Health <= 0) return false;
        var health = GetComponent<RaidHealth>();
        bool heals = item.restoreHealth > 0 && health && health.health < health.maxHealth;
        bool feeds = item.restoreHunger > 0 && hunger < 100;
        bool hydrates = item.restoreHydration > 0 && hydration < 100;
        if (!heals && !feeds && !hydrates) return false;
        if (heals) health.Heal(item.restoreHealth);
        hunger = Mathf.Min(100, hunger + item.restoreHunger);
        hydration = Mathf.Min(100, hydration + item.restoreHydration);
        return true;
    }
}
