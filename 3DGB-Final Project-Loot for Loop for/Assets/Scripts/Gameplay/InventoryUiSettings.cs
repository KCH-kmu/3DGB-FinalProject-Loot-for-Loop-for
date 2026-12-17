using UnityEngine;

public sealed class InventoryUiSettings : ScriptableObject
{
    public Font font;
    // Raid scenes have no NPCs to supply the quest definitions.
    public QuestDefinition[] quests;
}
