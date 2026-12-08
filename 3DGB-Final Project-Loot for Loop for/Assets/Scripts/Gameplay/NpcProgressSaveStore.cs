using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public sealed class NpcProgressSaveStore
{
    [Serializable] public sealed class Value { public string key; public int value; }
    [Serializable] public sealed class Npc
    {
        public string id;
        public int level = 1;
        public InventoryUpgrade upgrade;
        public List<Value> values = new List<Value>();
    }
    [Serializable] public sealed class Data { public int version = 1; public List<Npc> npcs = new List<Npc>(); }
    [Serializable] sealed class Envelope { public string payload, checksum; }
    sealed class FutureVersion : IOException { }
    readonly string path;
    string lastPayload;
    bool recovered;
    public bool WritesBlocked { get; private set; }
    public NpcProgressSaveStore(string path) { this.path = path; }
    static string Hash(string value)
    {
        using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
    }
    public static void Validate(Data data)
    {
        if (data == null || data.version != 1) throw new FutureVersion();
        if (data.npcs == null || data.npcs.Count > 10000) throw new InvalidDataException("Invalid NPC collection");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var npc in data.npcs)
        {
            if (npc == null || string.IsNullOrWhiteSpace(npc.id) || !ids.Add(npc.id) || npc.level < 1 ||
                !Enum.IsDefined(typeof(InventoryUpgrade), npc.upgrade) || npc.values == null || npc.values.Count > 10000)
                throw new InvalidDataException("Invalid NPC progress");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var value in npc.values)
                if (value == null || string.IsNullOrWhiteSpace(value.key) || !keys.Add(value.key))
                    throw new InvalidDataException("Invalid NPC progress key");
        }
    }
    Data Read(string file)
    {
        if (new FileInfo(file).Length > 4 * 1024 * 1024) throw new InvalidDataException("NPC save too large");
        var envelope = JsonUtility.FromJson<Envelope>(File.ReadAllText(file, Encoding.UTF8));
        if (envelope == null || string.IsNullOrEmpty(envelope.payload) || envelope.checksum != Hash(envelope.payload))
            throw new InvalidDataException("NPC save checksum mismatch");
        var data = JsonUtility.FromJson<Data>(envelope.payload);
        Validate(data); lastPayload = envelope.payload; return data;
    }
    public Data Load()
    {
        if (!File.Exists(path) && !File.Exists(path + ".bak")) return new Data();
        try { return Read(path); }
        catch (FutureVersion) { WritesBlocked = true; Debug.LogError("Unsupported NPC save version; file preserved."); return new Data(); }
        catch (Exception ex)
        {
            try { var data = Read(path + ".bak"); recovered = true; Debug.LogWarning("NPC save recovered from backup: " + ex.Message); return data; }
            catch (Exception backup)
            {
                WritesBlocked = true;
                Debug.LogError("NPC progress could not be loaded; saving blocked to preserve files. " + ex.Message + " / " + backup.Message);
                return new Data();
            }
        }
    }
    public bool Save(Data data)
    {
        if (WritesBlocked) return false;
        try
        {
            Validate(data);
            string payload = JsonUtility.ToJson(data);
            if (!recovered && payload == lastPayload && File.Exists(path)) return true;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)));
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Envelope { payload = payload, checksum = Hash(payload) }));
            using (var file = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
            if (File.Exists(path)) File.Replace(path + ".tmp", path, recovered ? null : path + ".bak");
            else File.Move(path + ".tmp", path);
            lastPayload = payload; recovered = false; return true;
        }
        catch (Exception ex) { Debug.LogError("NPC progress save failed: " + ex.Message); return false; }
    }
}
