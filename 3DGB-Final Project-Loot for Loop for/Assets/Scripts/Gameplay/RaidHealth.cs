using System.Collections;
using UnityEngine;

public class RaidHealth : MonoBehaviour
{
    public int health = 100;
    [Min(1)] public int maxHealth = 100;
    float hurtUntil;
    bool returning;
    GUIStyle messageStyle;

    // ?섎Т??rewards: extra max health, and slow regeneration out of combat at max level.
    int baseMaxHealth = -1;
    float lastCombatTime = float.NegativeInfinity, nextRegenAt;
    public float LastCombatTime => lastCombatTime;
    // Taking damage or firing counts as combat.
    public void MarkCombat() => lastCombatTime = Time.time;
    public bool InCombat => Time.time - lastCombatTime < NpcLevelRewards.OutOfCombatSeconds;

    void Start() { ApplyMaxHealth(); HideoutProgression.Changed += OnNpcLevel; }
    void OnDestroy() => HideoutProgression.Changed -= OnNpcLevel;
    void OnNpcLevel(InventoryUpgrade upgrade, int level) { if (upgrade == InventoryUpgrade.Medical) ApplyMaxHealth(); }

    public void ApplyMaxHealth()
    {
        if (baseMaxHealth < 0) baseMaxHealth = maxHealth;
        bool full = health >= maxHealth;
        maxHealth = baseMaxHealth + NpcLevelRewards.MaxHealthBonus;
        health = full && health > 0 ? maxHealth : Mathf.Min(health, maxHealth);
    }

    void Update()
    {
        if (health <= 0 || health >= maxHealth || !NpcLevelRewards.RegeneratesOutOfCombat || InCombat)
        { nextRegenAt = Time.time + NpcLevelRewards.RegenIntervalSeconds; return; }
        if (Time.time < nextRegenAt) return;
        nextRegenAt = Time.time + NpcLevelRewards.RegenIntervalSeconds;
        Heal(1);
    }

    public void Heal(int amount) { if (health > 0 && amount > 0) health = Mathf.Min(maxHealth, health + amount); }
    public void Damage(int amount)
    {
        if (health <= 0 || amount <= 0) return;
        // Worn armor removes part of each hit, but every hit still costs at least 1.
        var armor = GetComponent<PlayerInventory>()?.State?.Armor;
        if (armor && armor.damageReduction > 0f)
            amount = Mathf.Max(1, Mathf.RoundToInt(amount * (1f - armor.damageReduction)));
        health = Mathf.Max(0, health - amount); hurtUntil = Time.time + .25f; MarkCombat();
        if (health > 0) GameAudio.Play(Sfx.PlayerHurt, 1, .08f);
        if (health == 0)
        {
            GameAudio.Play(Sfx.PlayerDeath, 1, 0);
            GameAudio.StopMusic();
            GetComponent<TopDownPlayer>().InputEnabled = false;
            GetComponent<PlayerInventory>()?.HandleDeath();
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            diedAt = Time.time;
            StartCoroutine(ReturnAfterDeathAnimation());
        }
    }

    // The death animation plays first; then the screen fades out to the hideout.
    [SerializeField, Min(0)] float deathAnimationSeconds = 2.5f;
    float diedAt;
    IEnumerator ReturnAfterDeathAnimation()
    {
        yield return new WaitForSeconds(deathAnimationSeconds);
        ReturnToHideout();
    }

    public void ReturnToHideout()
    {
        if (health > 0 || returning || !Application.CanStreamedLevelBeLoaded("Hideout_Bunker")) return;
        returning = true;
        PlayerVitals.ResetNeeds();
        if (!SceneTransition.Load("Hideout_Bunker", "loading.returning")) returning = false;
    }

    void OnGUI()
    {
        if (SceneTransition.IsRunning || PauseMenu.IsOpen) return; // nothing draws over the fade or the ESC menu
        var inventory = GetComponent<PlayerInventory>();
        if (!inventory || !inventory.IsOpen)
        {
            if (health <= 0 && !returning)
            {
                // A centred notice fades in while the death animation plays.
                if (messageStyle == null) { messageStyle = GameplayLocalization.MessageStyle(GUI.skin.box); messageStyle.fontSize = 22; }
                var old = GUI.color;
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01((Time.time - diedAt) / .6f));
                float width = Mathf.Min(620, Screen.width - 32);
                GUI.Box(new Rect((Screen.width - width) / 2f, Screen.height * .32f, width, 64), GameplayLocalization.Text("death.defeated"), messageStyle);
                GUI.color = old;
            }
        }
        if (Time.time < hurtUntil)
        {
            var old = GUI.color; GUI.color = new Color(1, 0, 0, .12f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = old;
        }
    }
}
