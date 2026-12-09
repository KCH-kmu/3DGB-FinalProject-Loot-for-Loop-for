using UnityEngine;
using UnityEngine.SceneManagement;

public class RaidHealth : MonoBehaviour
{
    public int health = 100;
    [Min(1)] public int maxHealth = 100;
    float hurtUntil;
    float nextHeal;
    bool returning;
    GUIStyle messageStyle, buttonStyle;

    public void Heal(int amount) { if (health > 0 && amount > 0) health = Mathf.Min(maxHealth, health + amount); }
    void Update()
    {
        if (health <= 0 || health >= maxHealth || Time.time < nextHeal) return;
        nextHeal = Time.time + 1f;
        var weapons = GetComponent<PlayerWeaponController>();
        float playerRange = weapons ? weapons.AttackRange : 0f;
        foreach (var enemy in FindObjectsByType<RaidEncounter>())
        {
            float battleRange = Mathf.Max(playerRange, Mathf.Max(enemy.detectionRange, enemy.attackRange));
            if (enemy.isActiveAndEnabled && enemy.CurrentState == RaidEncounter.State.Battle &&
                Vector3.Distance(transform.position, enemy.transform.position) <= battleRange)
                return;
        }
        Heal(1);
    }
    public void Damage(int amount)
    {
        if (health <= 0 || amount <= 0) return;
        health = Mathf.Max(0, health - amount); hurtUntil = Time.time + .25f;
        if (health > 0) GameAudio.Play(Sfx.PlayerHurt, 1, .08f);
        nextHeal = Time.time + 1f;
        if (health == 0)
        {
            GameAudio.Play(Sfx.PlayerDeath, 1, 0);
            GameAudio.StopMusic();
            GetComponent<TopDownPlayer>().InputEnabled = false;
            GetComponent<PlayerInventory>()?.HandleDeath();
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }
    }

    public void ReturnToHideout()
    {
        if (health > 0 || returning || !Application.CanStreamedLevelBeLoaded("Hideout_Bunker")) return;
        returning = true;
        PlayerVitals.ResetNeeds();
        SceneManager.LoadSceneAsync("Hideout_Bunker");
    }

    void OnGUI()
    {
        var inventory = GetComponent<PlayerInventory>();
        if (!inventory || !inventory.IsOpen)
        {
            if (health <= 0)
            {
                if (messageStyle == null) messageStyle = GameplayLocalization.MessageStyle(GUI.skin.box);
                if (buttonStyle == null) buttonStyle = GameplayLocalization.MessageStyle(GUI.skin.button);
                GUI.Box(new Rect(16, 80, 420, 60), GameplayLocalization.Text("death.defeated"), messageStyle);
                if (GUI.Button(new Rect(16, 148, 420, 44), GameplayLocalization.Text(returning ? "loading.returning" : "death.return"), buttonStyle)) ReturnToHideout();
            }
        }
        if (Time.time < hurtUntil)
        {
            var old = GUI.color; GUI.color = new Color(1, 0, 0, .12f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = old;
        }
    }
}
