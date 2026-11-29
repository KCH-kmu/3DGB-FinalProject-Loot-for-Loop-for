using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class AmmunitionValidation
{
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    [MenuItem("Tools/Gameplay/Weapons/Validate Pocket Ammunition")]
    public static void Model()
    {
        var definitions = Resources.Load<WeaponCatalog>("WeaponCatalog").weapons;
        Require(definitions.Select(w => w.ammunition).Distinct().Count() == 4, "Four distinct ammunition definitions");
        foreach (var definition in definitions)
        {
            var ammo = definition.ammunition;
            Require(ammo && ammo.icon && ammo.icon == definition.ammoIcon && !ammo.IsConsumable, "Matching ammunition icon and non-consumable type");
            var pockets = new LootInventory(10);
            var bag = new LootInventory(16);
            var secure = new LootInventory(5);
            bag.Add(ammo, 20); secure.Add(ammo, 7);
            foreach (var other in definitions.Where(w => w != definition)) pockets.Add(other.ammunition, 9);
            var state = new WeaponState(definition, pockets, 0);
            Require(state.Reserve == 0 && !state.StartReload(0), "Bag, secure storage, and wrong calibers cannot reload " + definition.kind);

            pockets.Add(ammo, 5);
            int slot = pockets.Stacks.First(s => s.item == ammo).Slot;
            Require(state.StartReload(1), "Matching pocket ammunition starts reload");
            state.Tick(1.01f, false, false, false);
            Require(pockets.Count(ammo) == 5 && state.Loaded == 0, "No ammunition deducted before completion");
            state.CancelActions(1.02f);
            state.Tick(10, false, false, false);
            Require(state.Loaded == 0 && state.Reserve == 5, "Interrupted reload does not consume ammunition");

            Require(state.StartReload(11), "Reload restarts");
            pockets.TransferSlotTo(slot, bag);
            state.Tick(20, false, false, false);
            Require(state.Loaded == 0 && !state.IsReloading, "Removing pocket ammunition during reload cannot create rounds");

            bag.TransferSlotTo(bag.Stacks.First(s => s.item == ammo).Slot, pockets, 5);
            slot = pockets.Stacks.First(s => s.item == ammo).Slot;
            pockets.Split(slot);
            state.StartReload(21);
            for (int tick = 0; tick < 8; tick++) state.Tick(30 + tick, false, false, false);
            Require(state.Loaded == 5 && state.Reserve == 0, "Partial reload consumes matching ammunition across split stacks");
            Require(bag.Count(ammo) == 20 && secure.Count(ammo) == 7, "Reload leaves bag and secure ammunition intact");
            Require(definitions.Where(w => w != definition).All(w => pockets.Count(w.ammunition) == 9), "Other weapon ammunition remains intact");
            Require(!state.StartReload(40), "No hidden fallback reserve");
        }

        var shellPockets = new LootInventory(3);
        var shotgun = definitions[(int)WeaponKind.Shotgun];
        shellPockets.Add(shotgun.ammunition, 4);
        var shells = new WeaponState(shotgun, shellPockets, 0);
        shells.StartReload(0); shells.Tick(shells.ReloadDue + .01f, false, false, false);
        Require(shells.Loaded == 1 && shellPockets.Count(shotgun.ammunition) == 3 && shells.IsReloading, "Shotgun deducts exactly one shell per insertion");
        shells.CancelActions(2); shells.Tick(20, false, false, false);
        Require(shells.Loaded == 1 && shells.Reserve == 3, "Cancel preserves already inserted shells and unspent pocket shells");

        WeaponRulesValidation.Run();
        Directory.CreateDirectory("../.utmp/InventoryLoadout");
        File.WriteAllText("../.utmp/InventoryLoadout/ammunition-checks.txt",
            "PASS four distinct ammo items/icons; all four weapons reject other calibers and bag/secure ammo; live pocket counts; split stacks; partial reload; delayed deduction; removal during reload; cancellation; per-shell consumption; existing firing rules.");
        Debug.Log("POCKET_AMMUNITION: PASS");
    }
}
