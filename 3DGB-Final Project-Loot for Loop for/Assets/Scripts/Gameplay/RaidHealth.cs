using UnityEngine;
using UnityEngine.SceneManagement;

public class RaidHealth : MonoBehaviour
{
    public int health = 100;
    [Min(1)] public int maxHealth = 100;
    float hurtUntil;
    bool returning;

    public void Heal(int amount) { if (health > 0 && amount > 0) health = Mathf.Min(maxHealth, health + amount); }
    public void Damage(int amount)
    {
        if (health <= 0 || amount <= 0) return;
        health = Mathf.Max(0, health - amount); hurtUntil = Time.time + .25f;
        if (health == 0)
        {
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
            GUI.Box(new Rect(16, 80, 220, 45), health > 0 ? "HP: " + health : "Defeated - secure items kept");
            if (health <= 0 && GUI.Button(new Rect(16, 132, 220, 40), returning ? "Returning..." : "Return to Hideout")) ReturnToHideout();
        }
        if (Time.time < hurtUntil)
        {
            var old = GUI.color; GUI.color = new Color(1, 0, 0, .12f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = old;
        }
    }
}
