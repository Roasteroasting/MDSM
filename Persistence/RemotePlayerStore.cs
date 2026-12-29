using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds.Streaming;

namespace MDSM.Persistence;

public sealed record SavedRemoteStack(string Key, int Count, int Durability, Guid InstanceId, string CustomName = null,
    SavedRemoteStack[] Sack = null, Guid PairId = default);

public sealed record RemotePlayerRecord(Guid PlayerId, string Name, double X, double Y, double Z, float Yaw, float Pitch,
    double Health, int SelectedSlot, SavedRemoteStack[] Inventory, SavedRemoteStack[] Equipment,
    bool IsOperator = false, GameMode? GameMode = null)
{
    [JsonIgnore] public WorldPosition Position => new(X, Y, Z);
}

// Persists per-friend state alongside an Infinite world without modifying world.dat.
public sealed class RemotePlayerStore
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };
    private readonly string _directory;
    public RemotePlayerStore(string worldDirectory)
    {
        if (string.IsNullOrWhiteSpace(worldDirectory)) throw new ArgumentException("World directory required.", nameof(worldDirectory));
        _directory = Path.Combine(Path.GetFullPath(worldDirectory), "players");
    }

    private string FilePath(Guid playerId)
    {
        if (playerId == Guid.Empty) throw new ArgumentException("PlayerId cannot be empty.", nameof(playerId));
        return Path.Combine(_directory, playerId.ToString("N") + ".json");
    }

    private static void RejectReparse(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Refusing to follow reparse point in player save path.");
        }
    }

    public RemotePlayerRecord Load(Guid playerId)
    {
        string path = FilePath(playerId);
        if (!File.Exists(path)) return null;
        RejectReparse(_directory);
        RejectReparse(path);
        var info = new FileInfo(path);
        if (info.Length > 65536) throw new InvalidDataException("Player save file exceeds size bound.");
        using var stream = File.OpenRead(path);
        var record = JsonSerializer.Deserialize<RemotePlayerRecord>(stream);
        if (record == null || record.PlayerId != playerId || !record.Position.Valid
            || !float.IsFinite(record.Yaw) || !float.IsFinite(record.Pitch)
            || !double.IsFinite(record.Health) || record.Health < 0 || record.Health > Player.MaximumHealth
            || record.SelectedSlot < 0 || record.SelectedSlot >= Inventory.HotbarSlots)
            throw new InvalidDataException("Invalid remote player record.");
        return record with { Name = GameSettings.SanitizePlayerName(record.Name) };
    }

    public void Save(RemotePlayerRecord record)
    {
        if (record == null || record.PlayerId == Guid.Empty || !record.Position.Valid)
            throw new ArgumentException("Invalid remote player record.", nameof(record));
        Directory.CreateDirectory(_directory);
        RejectReparse(_directory);
        string path = FilePath(record.PlayerId);
        RejectReparse(path);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, record, WriteOptions);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static SavedRemoteStack EncodeStack(ItemStack stack)
    {
        if (stack.IsEmpty) return null;
        SavedRemoteStack[] sack = null;
        if (stack.Sack is { IsEmpty: false } contents)
        {
            sack = new SavedRemoteStack[contents.Count];
            for (int i = 0; i < contents.Count; i++) sack[i] = EncodeStack(contents[i]);
        }
        return new(RuntimeContent.Key(stack.Item).Value, stack.Count, stack.Durability, stack.InstanceId, stack.CustomName, sack, stack.PairId);
    }

    public static ItemStack DecodeStack(SavedRemoteStack saved)
    {
        if (saved == null || string.IsNullOrWhiteSpace(saved.Key) || saved.Count <= 0) return default;
        ItemId id = RuntimeContent.ResolveItem(new ContentKey(saved.Key));
        int count = Math.Clamp(saved.Count, 1, Items.StackLimit(id));
        int maxDurability = Items.Get(id).Durability;
        int durability = maxDurability > 0 ? Math.Clamp(saved.Durability > 0 ? saved.Durability : maxDurability, 1, maxDurability) : 0;
        Guid instance = maxDurability > 0 ? (saved.InstanceId == Guid.Empty ? Guid.NewGuid() : saved.InstanceId) : Guid.Empty;
        SackContents sack = null;
        if (id == MDSM.Worlds.SubterraneanContent.ObsidianSack && saved.Sack is { Length: > 0 })
        {
            var decoded = new ItemStack[saved.Sack.Length];
            for (int i = 0; i < saved.Sack.Length; i++) decoded[i] = DecodeStack(saved.Sack[i]);
            sack = SackContents.FromEntries(decoded);
        }
        return new ItemStack(id, count, durability, instance, saved.CustomName, sack, saved.PairId);
    }

    public static void RestoreInventory(Inventory target, RemotePlayerRecord record)
    {
        target.SelectedSlot = Math.Clamp(record.SelectedSlot, 0, Inventory.HotbarSlots - 1);
        for (int i = 0; i < Inventory.SlotCount; i++)
            target.SetSlot(i, record.Inventory != null && i < record.Inventory.Length ? DecodeStack(record.Inventory[i]) : default);
        for (int i = 0; i < Inventory.EquipmentSlotCount; i++)
        {
            ItemStack eq = record.Equipment != null && i < record.Equipment.Length ? DecodeStack(record.Equipment[i]) : default;
            if (!eq.IsEmpty && !RuntimeContent.IsMissing(eq.Item) && Items.Get(eq.Item).Armor != (ArmorSlot)i) eq = default;
            target.SetEquipment(i, eq);
        }
    }

    public static RemotePlayerRecord Capture(Guid playerId, string name, Player player, Inventory inventory, float yaw, float pitch,
        bool isOperator = false, GameMode? gameMode = null)
    {
        var inv = new SavedRemoteStack[Inventory.SlotCount];
        for (int i = 0; i < Inventory.SlotCount; i++) inv[i] = EncodeStack(inventory[i]);
        var eq = new SavedRemoteStack[Inventory.EquipmentSlotCount];
        for (int i = 0; i < Inventory.EquipmentSlotCount; i++) eq[i] = EncodeStack(inventory.Equipped(i));
        WorldPosition pos = player.AbsolutePosition;
        return new(playerId, GameSettings.SanitizePlayerName(name), pos.X, pos.Y, pos.Z, yaw, pitch,
            player.HealthValue, inventory.SelectedSlot, inv, eq, isOperator, gameMode);
    }
}
