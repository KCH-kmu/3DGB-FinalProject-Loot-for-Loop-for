using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class WeaponItemValidation
{
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    // Test fixtures explicitly create and own their weapons; production has no hidden four-gun loadout.
    public static void EquipForCheck(PlayerInventory inventory, WeaponKind kind)
    {
        if (inventory.State.Weapon?.item.weapon.kind == kind) return;
        var item = WeaponItemAuthoring.Item(kind);
        var existing = inventory.Bag.Stacks.FirstOrDefault(s => s.item == item);
        if (existing == null)
        {
            Require(inventory.Bag.Add(item, 1) == 1, "Room for weapon test fixture");
            existing = inventory.Bag.Stacks.Last(s => s.item == item);
            existing.GetWeaponState(inventory.Pockets, item.weapon.Capacity);
        }
        Require(inventory.State.EquipFrom(inventory.Bag, existing.Slot), "Equip actual inventory weapon fixture");
    }

    [MenuItem("Tools/Gameplay/Weapons/Validate Inventory Weapons")]
    public static void Model()
    {
        var catalog = Resources.Load<WeaponCatalog>("WeaponCatalog");
        var state = new PlayerInventoryState(Resources.Load<LootItemDefinition>("StarterBackpack"), catalog.startingWeapon);
        Require(state.Weapon != null && state.Weapon.item == WeaponItemAuthoring.Item(WeaponKind.Revolver), "Starter is a real revolver item");
        var starter = state.Weapon;
        var starterState = starter.GetWeaponState(state.Pockets);
        starterState.Tick(0, true, true, false);
        Require(starterState.Loaded == 5, "Starter begins loaded and spends a real round");
        var rifle = WeaponItemAuthoring.Item(WeaponKind.Rifle);
        Require(rifle.StackLimit == 1 && rifle.icon == rifle.weapon.icon, "Weapon inventory icon and non-stacking");
        state.Bag.Add(rifle, 2);
        var first = state.Bag.At(0); var second = state.Bag.At(1);
        Require(first != second && first.quantity == 1 && second.quantity == 1, "Identical weapons are separate physical items");
        Require(state.EquipFrom(state.Bag, 0) && state.Bag.At(0) == starter, "Exchange returns previous gun to source slot");
        var firstState = first.GetWeaponState(state.Pockets);
        Require(firstState.Loaded == 0, "Loot weapons start empty rather than generating ammunition");
        state.Pockets.Add(rifle.weapon.ammunition, 9);
        firstState.StartReload(1); firstState.Tick(10, false, false, false);
        Require(firstState.Loaded == 9 && firstState.Reserve == 0, "Loot gun reloads from pockets");
        Require(state.EquipFrom(state.Bag, 1) && state.Bag.At(1) == first, "Same-family weapon exchange preserves identity");
        Require(second.GetWeaponState(state.Pockets).Loaded == 0 && firstState.Loaded == 9, "Copies do not share magazine state");
        var box = new LootInventory(1);
        Require(state.Bag.TransferSlotTo(1, box) == 1 && box.At(0) == first && box.At(0).GetWeaponState(state.Pockets).Loaded == 9, "Quick transfer preserves loaded gun instance");
        Require(box.TransferAllTo(state.Bag) == 1 && state.Bag.At(1) == first, "Take-all preserves gun instance");
        Require(state.Unequip(InventoryEquipment.Weapon) && state.Weapon == null, "Unequip stores exact weapon");
        int secondSlot = second.Slot;
        Require(state.Bag.Move(1, state.Bag, secondSlot, 1) == 1 && state.Bag.At(secondSlot) == first, "Drag swaps identical guns without merging magazines");
        Require(state.EquipFrom(state.Bag, 0) && state.Weapon == starter && starterState.Loaded == 5, "Re-equipping retains prior loaded rounds");
        var filler = AssetDatabase.LoadAssetAtPath<LootItemDefinition>("Assets/Gameplay/InventoryItems/parts.asset");
        state.Bag.Add(filler, 1000); state.Pockets.Add(filler, 1000); state.Secure.Add(filler, 1000);
        Require(!state.Unequip(InventoryEquipment.Weapon) && state.Weapon == starter, "Full storage rejects unequip without losing weapon");

        foreach (var weapon in catalog.weapons)
        {
            var pockets = new LootInventory(3); pockets.Add(weapon.ammunition, 6);
            var gun = new WeaponState(weapon, pockets, 2);
            Require(gun.StartReload(0) && gun.ReloadProgress(0) == 0, "Timer starts at zero");
            float half = gun.ReloadDue * .5f;
            Require(Mathf.Abs(gun.ReloadProgress(half) - .5f) < .001f, "Timer reflects current reload cycle");
            if (weapon.kind != WeaponKind.Shotgun)
                Require(!gun.Tick(half, true, true, false) && gun.Loaded == 2 && gun.IsReloading, "Non-shotguns cannot fire during reload");
            else
            {
                float insertedAt = gun.ReloadDue + .01f;
                gun.Tick(insertedAt, false, false, false);
                Require(gun.Loaded == 3 && gun.IsReloading && gun.ReloadProgress(insertedAt) == 0 &&
                    Mathf.Abs(gun.ReloadRemaining(insertedAt) - weapon.reloadSeconds) < .001f, "Shotgun timer resets for each shell");
                Require(gun.Tick(insertedAt + .1f, true, true, false) && !gun.IsReloading && gun.Loaded == 2, "Shotgun can interrupt reload to fire");
            }
            gun.CancelActions(20);
            Require(gun.ReloadProgress(20) == 0 && gun.ReloadRemaining(20) == 0, "Canceled timer resets");
        }
        Directory.CreateDirectory("../.utmp/InventoryLoadout");
        File.WriteAllText("../.utmp/InventoryLoadout/weapon-item-checks.txt", "PASS physical weapon ownership, separate magazines, drag/quick transfer/take-all identity, same-family swapping, empty loot guns, full-storage rejection, reload timing, per-shell timer resets, non-shotgun firing lock, shotgun interruption.");
        Debug.Log("WEAPON_ITEM_MODEL: PASS");
    }
}
