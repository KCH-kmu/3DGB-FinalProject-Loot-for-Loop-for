using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerVitals : MonoBehaviour
{
    static float hunger = 100, hydration = 100;
    // Raid drain per minute: 100 -> 80 (end of the x1.2 bonus) in 10 / 6.7 min, below 20 after 40 / 27 min.
    [Min(0)] public float hungerPerMinute = 2;
    [Min(0)] public float hydrationPerMinute = 3;
    public float Hunger => hunger;
    public float Hydration => hydration;
    public int Health => GetComponent<RaidHealth>() ? GetComponent<RaidHealth>().health : 100;
    public int MaxHealth => GetComponent<RaidHealth>() ? GetComponent<RaidHealth>().maxHealth : 100;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSession() => ResetNeeds();
    public static void ResetNeeds() { hunger = hydration = 100; }

    // ---- Stamina ----
    // Running spends stamina; it comes back after a short pause. At 0 the player is out of breath and
    // can run again only once a quarter of it has returned.
    public const float BaseMaxStamina = 100;
    [Min(0)] public float runStaminaPerSecond = 20;
    [Min(0)] public float staminaRecoveryPerSecond = 15;
    [Min(0)] public float staminaRecoveryDelay = 1;
    [Range(0, 1)] public float breathRecoveredFraction = .25f;
    float stamina = -1, recoverAt;
    bool outOfBreath;
    public float MaxStamina => BaseMaxStamina * NpcLevelRewards.MaxStaminaMultiplier;
    public float Stamina { get { if (stamina < 0) stamina = MaxStamina; return Mathf.Min(stamina, MaxStamina); } }
    public bool CanRun => !outOfBreath && Stamina > 0;

    // 80-100%: x1.2, 20-80%: from x0.7 up to x1.2, below 20%: x0.5.
    public static float NeedMultiplier(float value)
        => value >= 80 ? 1.2f : value >= 20 ? Mathf.Lerp(.7f, 1.2f, (value - 20) / 60f) : .5f;
    // Fullness sets running speed; hydration sets how fast stamina comes back.
    public float RunSpeedMultiplier => NeedMultiplier(hunger);
    // Walking only takes the slowdown part (x0.5 to x1), not the x1.2 bonus.
    public float WalkSpeedMultiplier => Mathf.Min(1f, NeedMultiplier(hunger));
    public float StaminaRecoveryMultiplier => NeedMultiplier(hydration);

    public void TickStamina(bool running, float deltaTime)
    {
        float max = MaxStamina, current = Stamina;
        if (running)
        {
            current = Mathf.Max(0, current - runStaminaPerSecond * deltaTime);
            recoverAt = Time.time + staminaRecoveryDelay;
            if (current <= 0) outOfBreath = true;
        }
        else if (Time.time >= recoverAt)
            current = Mathf.Min(max, current + staminaRecoveryPerSecond * StaminaRecoveryMultiplier * deltaTime);
        if (outOfBreath && current >= max * breathRecoveredFraction) outOfBreath = false;
        stamina = current;
    }

    // QA: set needs directly.
    public static void SetNeeds(float fullness, float water) { hunger = Mathf.Clamp(fullness, 0, 100); hydration = Mathf.Clamp(water, 0, 100); }

    void Update()
    {
        var health = GetComponent<RaidHealth>();
        // Hunger and thirst drop only during a raid, never in the hideout.
        if (!health || health.health <= 0 || gameObject.scene.name == "Hideout_Bunker") return;
        // 안내소 milestones slow hunger and thirst.
        float drain = NpcLevelRewards.VitalsDrainMultiplier;
        hunger = Mathf.Max(0, hunger - hungerPerMinute * drain * Time.deltaTime / 60);
        hydration = Mathf.Max(0, hydration - hydrationPerMinute * drain * Time.deltaTime / 60);
    }

    // True when using the item would raise at least one stat that is not already full.
    public bool CanConsume(LootItemDefinition item)
    {
        if (!item || !item.IsConsumable || Health <= 0) return false;
        var health = GetComponent<RaidHealth>();
        return (item.restoreHealth > 0 && health && health.health < health.maxHealth) ||
            (item.restoreHunger > 0 && hunger < 100) || (item.restoreHydration > 0 && hydration < 100);
    }

    public bool TryConsume(LootItemDefinition item)
    {
        if (!CanConsume(item)) return false;
        var health = GetComponent<RaidHealth>();
        if (item.restoreHealth > 0 && health) health.Heal(item.restoreHealth);
        hunger = Mathf.Min(100, hunger + item.restoreHunger);
        hydration = Mathf.Min(100, hydration + item.restoreHydration);
        return true;
    }
}
