using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Versioned IDs only: no scene object IDs or Unity asset paths in player saves.
public sealed class InventorySaveStore
{
    [Serializable] public sealed class StackData { public string itemId; public int quantity, slot, loaded; }
    [Serializable] public sealed class SaveData
    {
        public int version;
        public int money;
        public QuestProgressEntry[] quests;
        // Repeatable quest rotation; missing in older saves.
        public string repeatOffer, repeatLast;
        public int repeatCompletions;
        public string backpackId, armorId;
        public StackData weapon;
        public int pocketCapacity, secureCapacity;
        public StackData[] bag, pockets, secure;
        public StackData[] stash; // Missing in older saves: treated as an empty stash.
        public StackData[] sellBox; // Items waiting in a shop's sell box; missing in older saves.
    }
    [Serializable] sealed class Envelope { public string payload, checksum; }
    public readonly string Path;
    public bool WritesBlocked { get; private set; }
    public string LastError { get; private set; }
    string lastPayload;
    bool recoverBackup;
    const int Version = 2;
    sealed class IncompatibleSaveException : Exception { public IncompatibleSaveException(Exception inner) : base(inner.Message, inner) { } }
    public InventorySaveStore(string path) { Path = path; }
    static string Hash(string payload)
    {
        using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }
    static StackData CaptureStack(LootStack stack, LootInventory pockets) => stack == null ? null : new StackData {
        itemId = stack.item.itemId, quantity = stack.quantity, slot = stack.Slot,
        loaded = stack.GetWeaponState(pockets)?.Loaded ?? 0
    };
    public static string Capture(PlayerInventoryState state)
    {
        StackData[] Area(LootInventory inventory) => inventory.Stacks.OrderBy(s => s.Slot).Select(s => CaptureStack(s, state.Pockets)).ToArray();
        return JsonUtility.ToJson(new SaveData {
            version = Version, money = state.Money, quests = state.Quests.Capture(), repeatOffer = state.Quests.OfferedRepeatable, repeatLast = state.Quests.LastRepeatable, repeatCompletions = state.Quests.RepeatCompletions, backpackId = state.Backpack ? state.Backpack.itemId : "", armorId = state.Armor ? state.Armor.itemId : "",
            weapon = CaptureStack(state.Weapon, state.Pockets), pocketCapacity = state.Pockets.Capacity, secureCapacity = state.Secure.Capacity,
            bag = Area(state.Bag), pockets = Area(state.Pockets), secure = Area(state.Secure), stash = Area(state.Stash), sellBox = Area(state.SellBox)
        });
    }
    public static PlayerInventoryState Decode(string payload, ItemCatalog catalog)
    {
        var data = JsonUtility.FromJson<SaveData>(payload);
        if (data == null || (data.version != 1 && data.version != Version)) throw new InvalidDataException("Unsupported inventory save version.");
        if (!catalog || catalog.items == null || catalog.items.Any(i => !i || string.IsNullOrWhiteSpace(i.itemId)) || catalog.items.GroupBy(i => i.itemId).Any(g => g.Count() != 1))
            throw new InvalidDataException("Invalid item catalog.");
        var ids = catalog.items.ToDictionary(i => i.itemId, StringComparer.Ordinal);
        LootItemDefinition Item(string id) => !string.IsNullOrWhiteSpace(id) && ids.TryGetValue(id, out var item) ? item : throw new InvalidDataException("Unknown saved item: " + id);
        LootItemDefinition Equipment(string id, InventoryEquipment kind)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var item = Item(id);
            if (item.equipment != kind) throw new InvalidDataException("Saved equipment type mismatch: " + id);
            return item;
        }
        var backpack = Equipment(data.backpackId, InventoryEquipment.Backpack);
        var armor = Equipment(data.armorId, InventoryEquipment.Armor);
        if (data.pocketCapacity < PlayerInventoryState.BasePockets || data.pocketCapacity > PlayerInventoryState.MaxPockets ||
            data.secureCapacity < PlayerInventoryState.BaseSecure || data.secureCapacity > PlayerInventoryState.MaxSecure ||
            (backpack && (backpack.backpackSlots < 1 || backpack.backpackSlots > 1024))) throw new InvalidDataException("Invalid saved capacity.");
        var state = PlayerInventoryState.Restore(backpack, armor, null, data.pocketCapacity, data.secureCapacity);
        if (data.version == Version)
        {
            if (data.money < 0) throw new InvalidDataException("Invalid saved money.");
            state.RestoreMoney(data.money);
            state.Quests.Restore(data.quests, data.repeatOffer, data.repeatLast, data.repeatCompletions);
        }
        LootStack Stack(StackData saved)
        {
            if (saved == null) throw new InvalidDataException("Missing stack.");
            var item = Item(saved.itemId);
            if (saved.quantity < 1 || saved.quantity > item.StackLimit) throw new InvalidDataException("Invalid saved quantity.");
            var stack = new LootStack(item, saved.quantity);
            if (item.equipment == InventoryEquipment.Weapon)
            {
                if (!item.weapon || saved.quantity != 1 || saved.loaded < 0 || saved.loaded > item.weapon.Capacity + NpcLevelRewards.MagazineBonus(item.weapon)) throw new InvalidDataException("Invalid magazine.");
                stack.GetWeaponState(state.Pockets, saved.loaded);
            }
            else if (saved.loaded != 0) throw new InvalidDataException("Non-weapon has a magazine.");
            return stack;
        }
        void Area(StackData[] saved, LootInventory target)
        {
            if (saved == null || saved.Length > target.Capacity) throw new InvalidDataException("Missing/oversized inventory area.");
            foreach (var entry in saved) target.RestoreStack(Stack(entry), entry.slot);
        }
        // A backpack enlarged by the 의류점 max-level reward keeps its extra slots.
        if (backpack && data.bag != null)
        {
            int bagNeeded = 0;
            foreach (var entry in data.bag) if (entry != null) bagNeeded = Math.Max(bagNeeded, entry.slot + 1);
            if (bagNeeded > state.Bag.Capacity && bagNeeded <= backpack.backpackSlots + NpcLevelRewards.BagBonus) state.Bag.TryResize(bagNeeded);
        }
        Area(data.bag, state.Bag); Area(data.pockets, state.Pockets); Area(data.secure, state.Secure);
        if (data.stash != null) Area(data.stash, state.Stash);
        if (data.sellBox != null)
        {
            // A sell box enlarged by the 잡화점 max-level reward keeps its extra slots.
            int needed = 0;
            foreach (var entry in data.sellBox) if (entry != null) needed = Math.Max(needed, entry.slot + 1);
            if (needed > state.SellBox.Capacity && needed <= PlayerInventoryState.SellBoxCapacity + NpcLevelRewards.SellBoxBonus) state.SellBox.TryResize(needed);
            Area(data.sellBox, state.SellBox);
        }
        // JsonUtility may materialize an empty object for a serialized null class.
        if (data.weapon != null && !string.IsNullOrEmpty(data.weapon.itemId))
        {
            var weapon = Stack(data.weapon);
            if (weapon.item.equipment != InventoryEquipment.Weapon || data.weapon.slot != -1) throw new InvalidDataException("Invalid equipped weapon.");
            // Use the normal equip path, with a transient one-slot source outside the saved areas.
            var source = new LootInventory(1); source.AddSingle(weapon);
            if (!state.EquipFrom(source, 0)) throw new InvalidDataException("Cannot restore equipped weapon.");
        }
        return state;
    }
    PlayerInventoryState Read(string path, ItemCatalog catalog)
    {
        if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new InvalidDataException("Save file is too large.");
        var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(path, Encoding.UTF8));
        if (envelope == null || string.IsNullOrEmpty(envelope.payload) || envelope.checksum != Hash(envelope.payload)) throw new InvalidDataException("Inventory save checksum mismatch.");
        PlayerInventoryState state;
        try { state = Decode(envelope.payload, catalog); }
        catch (Exception ex) { throw new IncompatibleSaveException(ex); }
        lastPayload = envelope.payload;
        return state;
    }
    public PlayerInventoryState Load(ItemCatalog catalog)
    {
        if (!File.Exists(Path) && !File.Exists(Path + ".bak")) return null;
        try { return Read(Path, catalog); }
        catch (IncompatibleSaveException ex)
        {
            WritesBlocked = true; LastError = ex.Message;
            Debug.LogError("Inventory save is incompatible with current item data. Saving is disabled; file preserved. " + LastError);
            return null;
        }
        catch (Exception ex) { LastError = ex.Message; }
        try
        {
            var state = Read(Path + ".bak", catalog); recoverBackup = true;
            Debug.LogWarning("Inventory save recovered from backup: " + LastError); return state;
        }
        catch (Exception ex)
        {
            WritesBlocked = true; LastError += " Backup: " + ex.Message;
            Debug.LogError("Inventory save could not be loaded. Existing files are preserved; saving is disabled for this session. " + LastError);
            return null;
        }
    }
    public bool Save(PlayerInventoryState state, ItemCatalog catalog)
    {
        if (WritesBlocked || state == null) return false;
        try
        {
            string payload = Capture(state);
            if (!recoverBackup && payload == lastPayload && File.Exists(Path)) return true;
            Decode(payload, catalog); // Refuse an invalid runtime snapshot before replacing a valid file.
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            string temporary = Path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Envelope { payload = payload, checksum = Hash(payload) }));
                stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
            }
            if (recoverBackup && File.Exists(Path))
                File.Move(Path, Path + ".rejected-" + Guid.NewGuid().ToString("N"));
            if (File.Exists(Path)) File.Replace(temporary, Path, Path + ".bak");
            else File.Move(temporary, Path);
            recoverBackup = false; lastPayload = payload; LastError = null; return true;
        }
        catch (Exception ex)
        {
            if (LastError != ex.Message) Debug.LogError("Inventory save failed (previous file preserved): " + ex.Message);
            LastError = ex.Message; return false;
        }
    }
}
