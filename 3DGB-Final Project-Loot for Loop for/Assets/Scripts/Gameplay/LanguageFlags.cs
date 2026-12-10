using UnityEngine;

// Flag sprites for the in-game language buttons (English, Korean, French — same order as the title).
[CreateAssetMenu(menuName = "Loot for Loop for/Language Flags")]
public sealed class LanguageFlags : ScriptableObject
{
    public Sprite[] flags;
}
