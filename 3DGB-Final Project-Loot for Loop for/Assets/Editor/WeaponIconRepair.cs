using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class WeaponIconRepair
{
    static double captureAt;
    [MenuItem("Tools/Gameplay/Weapons/Connect Equipment Icons")]
    public static void ConnectEquipment()
    {
        if (EditorApplication.isPlaying) throw new Exception("Use Edit mode");
        var catalog = ItemCatalog.Load();
        foreach (var id in new[] { "armor", "backpack_small", "backpack_large", "backpack_starter" })
        {
            string path = "Assets/Gameplay/InventoryIcons/" + id + ".png";
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 256;
            importer.SaveAndReimport();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (!sprite || catalog.items.Any(i => i.itemId != id && i.icon == sprite)) throw new Exception("Missing or reused icon: " + id);
            catalog.Find(id).icon = sprite;
            EditorUtility.SetDirty(catalog.Find(id));
        }
        AssetDatabase.SaveAssets();
    }
    [MenuItem("Tools/Gameplay/Weapons/Start Isolated Transfer Check")]
    public static void TransferPreview()
    {
        if (EditorApplication.isPlaying) throw new Exception("Use Edit mode");
        var catalog = ItemCatalog.Load();
        var state = new PlayerInventoryState(catalog.Find("backpack_large"), catalog.Find("weapon_revolver"));
        string path = Path.GetFullPath("../.utmp/WeaponIcons/transfer-" + Guid.NewGuid().ToString("N") + ".json");
        if (!new InventorySaveStore(path).Save(state, catalog)) throw new Exception("Cannot create isolated save");
        SessionState.SetString("InventorySave.TestPath", path);
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Game.unity");
        EditorApplication.isPlaying = true;
    }
    static WeaponIconRepair() { EditorApplication.update += CheckPreview; }
    [MenuItem("Tools/Gameplay/Weapons/Preview Inventory Icons")]
    public static void Preview()
    {
        if (EditorApplication.isPlaying) throw new Exception("Use Edit mode");
        var catalog = ItemCatalog.Load(); var state = new PlayerInventoryState(catalog.Find("backpack_large"), catalog.Find("weapon_revolver"));
        foreach (var item in catalog.items.Where(i => i.itemId.StartsWith("weapon_") || i.itemId.StartsWith("ammo_") || i.itemId == "armor" || i.itemId.StartsWith("backpack_"))) state.Bag.Add(item, 1);
        string path = Path.GetFullPath("../.utmp/WeaponIcons/preview-" + Guid.NewGuid().ToString("N") + ".json");
        if (!new InventorySaveStore(path).Save(state, catalog)) throw new Exception("Cannot create isolated preview save");
        UnityEditor.SessionState.SetString("InventorySave.TestPath", path);
        UnityEditor.SessionState.SetBool("WeaponIconRepair.Preview", true);
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Hideout_Bunker.unity");
        EditorApplication.isPlaying = true;
    }
    static void CheckPreview()
    {
        if (!SessionState.GetBool("WeaponIconRepair.Preview", false) || !EditorApplication.isPlaying) return;
        EditorApplication.QueuePlayerLoopUpdate();
        var owner = UnityEngine.Object.FindAnyObjectByType<PlayerInventory>(); if (!owner || !owner.Vitals) return;
        if (!owner.IsOpen) { owner.Open(null); captureAt = EditorApplication.timeSinceStartup + 2; return; }
        if (EditorApplication.timeSinceStartup < captureAt) return;
        var lines = new System.Text.StringBuilder();
        foreach (var stack in owner.Bag.Stacks)
        {
            var slot = GameObject.Find("BagSlot_" + stack.Slot);
            var icon = slot.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>();
            var symbol = slot.transform.Find("Symbol").GetComponent<UnityEngine.UI.Text>();
            if (!icon.enabled || icon.sprite != stack.item.icon || !string.IsNullOrEmpty(symbol.text)) throw new Exception("Icon UI failed: " + stack.item.itemId);
            lines.AppendLine("PASS " + stack.item.itemId + ": sprite visible, text fallback empty");
        }
        ScreenCapture.CaptureScreenshot(Path.GetFullPath("../.utmp/WeaponIcons/inventory.png"));
        File.WriteAllText("../.utmp/WeaponIcons/ui-check.txt", lines.ToString());
        SessionState.SetBool("WeaponIconRepair.Preview", false);
        Debug.Log("WEAPON_ICON_UI: PASS " + owner.Bag.Stacks.Count + " slots (isolated preview save)");
    }
    [MenuItem("Tools/Gameplay/Weapons/Finish Icon Preview")]
    public static void FinishPreview()
    {
        SessionState.SetBool("WeaponIconRepair.Preview", false);
        if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; return; }
        SessionState.EraseString("InventorySave.TestPath");
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Title.unity");
    }
    [MenuItem("Tools/Gameplay/Weapons/Repair Inventory Icon Links")]
    public static void Repair()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Use Edit mode.");
        var catalog = ItemCatalog.Load();
        var report = new System.Text.StringBuilder(); int missing = 0;
        foreach (var id in new[] { "revolver", "rifle", "smg", "shotgun" })
        {
            var item = catalog.Find("weapon_" + id); var ammo = catalog.Find("ammo_" + id);
            if (!item || !item.weapon || !ammo) throw new Exception("Missing weapon/ammo definition: " + id);
            var definition = item.weapon;
            Sprite Load(string name)
            {
                string path = "Assets/Gameplay/InventoryIcons/" + name + ".png";
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (!sprite) throw new Exception("Sprite import missing: " + path);
                return sprite;
            }
            if (!item.icon) missing++; if (!ammo.icon) missing++;
            report.AppendLine(id + " before: item=" + (item.icon ? item.icon.name : "MISSING") + " ammo=" + (ammo.icon ? ammo.icon.name : "MISSING"));
            item.icon = Load("weapon_" + id); ammo.icon = Load("ammo_" + id);
            definition.icon = item.icon; definition.ammoIcon = ammo.icon;
            EditorUtility.SetDirty(item); EditorUtility.SetDirty(ammo); EditorUtility.SetDirty(definition);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item.icon, out string guid, out long fileId);
            report.AppendLine("after: weapon=" + guid + ":" + fileId + " ammo=" + ammo.icon.name);
        }
        AssetDatabase.SaveAssets();
        var targets = catalog.items.Where(i => i.itemId.StartsWith("weapon_") || i.itemId.StartsWith("ammo_")).ToArray();
        if (targets.Length != 8 || targets.Any(i => !i.icon) || targets.Select(i => i.icon).Distinct().Count() != 8) throw new Exception("Weapon/ammo icon validation failed");
        report.AppendLine("PASS 8 unique weapon/ammo sprites; missing before repair=" + missing);
        report.AppendLine("Other items without icons: " + string.Join(", ", catalog.items.Where(i => !i.icon).Select(i => i.itemId)));
        Directory.CreateDirectory("../.utmp/WeaponIcons"); File.WriteAllText("../.utmp/WeaponIcons/repair.txt", report.ToString());
        Debug.Log(report.ToString());
    }
}
