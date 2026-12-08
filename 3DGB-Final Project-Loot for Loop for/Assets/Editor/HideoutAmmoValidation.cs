using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class HideoutAmmoValidation
{
    [MenuItem("Tools/Gameplay/Inventory/Save/Validate Hideout Ammunition")]
    public static void Run()
    {
        int count = 0;
        foreach (var item in ItemCatalog.Load().items.Where(i => i.equipment == InventoryEquipment.Weapon))
        {
            var pockets = new LootInventory(3); pockets.Add(item.weapon.ammunition, 10); int reserve = pockets.Count(item.weapon.ammunition);
            var weapon = new WeaponState(item.weapon, pockets, 2);
            for (int n = 0; n < 100; n++) weapon.Tick(n * .1f, true, true, false, false);
            if (weapon.TotalShots == 0 || weapon.Loaded != 2 || weapon.Reserve != reserve) throw new Exception("Hideout spent ammunition: " + item.itemId);
            weapon.Tick(20, false, false, true, false); weapon.Tick(100, false, false, false, false);
            if (weapon.Loaded != 2 || weapon.Reserve != reserve || weapon.IsReloading) throw new Exception("Hideout reload spent ammunition");
            var empty = new WeaponState(item.weapon, pockets, 0);
            if (!empty.Tick(0, true, true, false, false) || empty.Loaded != 0) throw new Exception("Empty practice magazine");
            var raid = new WeaponState(item.weapon, pockets, 2);
            if (!raid.Tick(0, true, true, false) || raid.Loaded != 1 || raid.Reserve != reserve) throw new Exception("Raid ammunition regression");
            count++;
        }
        Directory.CreateDirectory("../.utmp/InventorySave");
        File.WriteAllText("../.utmp/InventorySave/hideout-ammo.txt", "PASS " + count + " weapons: practice shots and reload requests preserve magazine/reserve, empty-magazine practice works, raid shots consume ammunition.");
        Debug.Log("HIDEOUT_AMMO: PASS " + count);
    }
}
