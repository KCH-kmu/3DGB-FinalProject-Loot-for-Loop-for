using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class InventoryLifecycleValidation
{
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
    [MenuItem("Tools/Gameplay/Inventory/Validate Lifecycle In Preview")]
    public static void Run()
    {
        Require(EditorApplication.isPlaying && SessionState.GetString("InventorySave.TestPath", "").Contains("preview-"), "Use isolated icon preview");
        var owner = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>();
        var view = owner.GetComponent<InventoryView>();
        var crateObject = new GameObject("Lifecycle QA Container");
        crateObject.transform.position = owner.transform.position + Vector3.forward;
        var lootCrate = crateObject.AddComponent<LootCrate>(); lootCrate.crateLabel = "Medical case";
        var crate = crateObject.AddComponent<LootContainer>();
        var item = ItemCatalog.Load().Find("bandage");
        crate.Contents.Add(item, 5);
        owner.Close(); Require(owner.Open(crate), "Open nearby crate");
        try
        {
            for (int i = 0; i < 10; i++)
            {
                view.Inspect(InventoryArea.Container, 0); Require(GameObject.Find("ItemDetails"), "Container details opens");
                owner.Close(); Require(!GameObject.Find("ItemDetails"), "Container close clears details");
                Require(owner.Open(crate), "Reopen container"); Require(!GameObject.Find("ItemDetails"), "No details resurrection");
            }
            view.Inspect(InventoryArea.Container, 0); view.Quick(InventoryArea.Container, 0);
            Require(!GameObject.Find("ItemDetails") && crate.Contents.Stacks.Count == 0, "Moving inspected stack closes details");
            // Looting may place the item in pockets (usable items) or the bag.
            var lootedArea = owner.Pockets.Count(item) > 0 ? InventoryArea.Pockets : InventoryArea.Bag;
            var stack = owner.InventoryFor(lootedArea).Stacks.First(s => s.item == item);
            view.Inspect(lootedArea, stack.Slot); view.Quick(lootedArea, stack.Slot);
            Require(!GameObject.Find("ItemDetails"), "Return transfer clears details");
            view.Inspect(InventoryArea.Container, 0);
            crateObject.transform.position += Vector3.forward * 20;
            owner.SendMessage("Update");
            Require(!owner.IsOpen && !GameObject.Find("ItemDetails"), "Range close clears details");
            owner.Open(null);
            var animator = owner.GetComponentInChildren<Animator>();
            Require(animator, "Player animator exists");
            animator.Play("Base Layer.Run", 0, .25f); animator.Update(0);
            int liveState = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            var portrait = (InventoryPortrait)typeof(InventoryView).GetField("portrait", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(view);
            portrait.Show(owner.transform); portrait.SendMessage("LateUpdate");
            var stage = (GameObject)typeof(InventoryPortrait).GetField("stage", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(portrait);
            var pose = stage.GetComponentInChildren<Animator>();
            Require(pose && !pose.enabled && pose.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Idle"), "Moving player portrait uses frozen idle");
            Require(animator.GetCurrentAnimatorStateInfo(0).fullPathHash == liveState, "Portrait does not alter live animation");
            var bones = stage.GetComponentsInChildren<Transform>(); var positions = bones.Select(b => b.localPosition).ToArray(); var rotations = bones.Select(b => b.localRotation).ToArray();
            animator.Play("Base Layer.Run", 0, .75f); animator.Update(0); portrait.SendMessage("LateUpdate");
            for (int i = 0; i < bones.Length; i++) Require(bones[i].localPosition == positions[i] && bones[i].localRotation == rotations[i], "Portrait does not track moving bones");
            File.WriteAllText("../.utmp/WeaponIcons/lifecycle-check.txt", "PASS container inspect, 10 close/reopen cycles, bidirectional inspected-stack transfer, range close, moving player idle portrait, live animation unchanged, independent portrait bones.");
            Debug.Log("INVENTORY_LIFECYCLE: PASS");
        }
        finally { owner.Close(); UnityEngine.Object.Destroy(crateObject); }
    }
}
