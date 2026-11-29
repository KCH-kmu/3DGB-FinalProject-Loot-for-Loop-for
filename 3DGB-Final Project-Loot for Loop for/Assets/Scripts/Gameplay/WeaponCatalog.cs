using UnityEngine;

public sealed class WeaponCatalog : ScriptableObject
{
    public WeaponDefinition[] weapons;
    public LootItemDefinition startingWeapon;
    public Material tracerMaterial;
}
