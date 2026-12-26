using System;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;

namespace MDSM.Gameplay;

internal sealed partial class WorldCommands
{
    private CommandResult Spawn(string[] args, GameSession session, GameSettings settings, Player senderPlayer)
    {
        if (args.Length is < 2 or > 3) return Error("Usage: /spawn <mob name_or_ID> [quantity 1-32]");
        if (!TryMob(args[1], out MobSpecies species)) return Error("Unknown mob. Use /help mobs for names and IDs.");
        if (!Quantity(args, 2, MaximumSpawn, out int count)) return Error("Spawn quantity must be a whole number from 1 to 32.");
        if (MobDefinitions.IsHostile(species) && settings.Difficulty == Difficulty.Peaceful) return Error("Hostile mobs cannot spawn on Peaceful difficulty.");
        int spawned = 0;
        using (session.World.TemporaryOrigin(senderPlayer.AbsolutePosition))
        {
            for (; spawned < count; spawned++)
            {
                if (MobDefinitions.IsPassive(species) ? session.Mobs.Entities.Count + session.Mobs.PendingRespawns.Count >= PassiveMobPopulation.MaximumMobs : session.Hostiles.Entities.Count >= HostilePopulation.Maximum) break;
                if (!MobCommandPlacement.TryFind(session, species, _random, out var feet, senderPlayer)) break;
                if (!(MobDefinitions.IsPassive(species) ? session.Mobs.TrySummon(species, feet) : session.Hostiles.TrySummon(species, feet))) break;
            }
        }
        return new(spawned > 0, $"Spawned {spawned}/{count} {species}." + (spawned < count ? " No more safe nearby space or population limit reached." : ""));
    }

    private static CommandResult Give(string[] args, GameSession session, GameSettings settings, MultiplayerHost host, string hostName, RemotePlayerSession senderPeer)
    {
        if (args.Length is < 3 or > 4) return Error("Usage: /give <@p|@s|@a|player> <item name_or_ID> [quantity 1-2304]");
        if (!TryResolveTargets(args[1], session, settings, host, hostName, senderPeer, out var targets, out _, out string err))
            return Error(err);
        if (!TryItem(args[2], out ItemId item)) return Error("Unknown item. Use /help items [page] for names and IDs.");
        if (!Quantity(args, 3, MaximumGive, out int quantity)) return Error("Give quantity must be a whole number from 1 to 2304.");

        int limit = Items.StackLimit(item);
        int given = 0;
        int lastCapacity = 0;
        foreach (var target in targets)
        {
            int capacity = 0;
            for (int i = 0; i < Inventory.SlotCount; i++)
            {
                ItemStack stack = target.Inventory[i];
                if (stack.IsEmpty) capacity += limit;
                else if (stack.Item == item && limit > 1) capacity += limit - stack.Count;
            }
            lastCapacity = capacity;
            if (capacity < quantity) continue;
            target.Inventory.Add(item, quantity);
            if (target.Peer != null) target.Peer.InventoryDirty = true;
            given++;
        }
        if (given == 0) return Error($"Not enough inventory space: room for {lastCapacity}. Nothing given.");
        return targets.Count == 1
            ? new(true, $"Given {quantity} {Items.Name(item)}{(targets[0].Peer != senderPeer ? $" to {targets[0].Name}" : "")}.")
            : new(true, $"Given {quantity} {Items.Name(item)} to {given}/{targets.Count} players.");
    }

    private static CommandResult Kill(string[] args, GameSession session, MultiplayerHost host, string hostName, RemotePlayerSession senderPeer)
    {
        const string usage = "Usage: /kill <@p|@s|@a|player> OR /kill @e [type=mob|passive|hostile|player|item|arrow|snowball|falling_block|tnt|boat|species name_or_ID]";
        if (args.Length is < 2 or > 3) return Error(usage);
        bool entitySelector = args[1].Equals("@e", StringComparison.OrdinalIgnoreCase);
        if (!entitySelector)
        {
            if (args.Length != 2) return Error(usage);
            if (!TryResolveTargets(args[1], session, session.Player.Settings, host, hostName, senderPeer, out var targets, out _, out string err))
                return Error(err);
            int killed = 0;
            foreach (var t in targets)
            {
                if (t.Peer == null)
                {
                    if (session.Player.Kill()) killed++;
                    session.HandleDeath();
                }
                else
                {
                    if (t.Player.Kill()) { killed++; t.Peer.VitalsDirty = true; }
                }
            }
            return new(true, $"Killed/removed {killed} entities.");
        }
        string type = "all";
        MobSpecies? species = null;
        if (args.Length == 3)
        {
            if (!args[2].StartsWith("type=", StringComparison.OrdinalIgnoreCase)) return Error(usage);
            type = args[2][5..].ToLowerInvariant();
            if (TryMob(type, out MobSpecies selected)) species = selected;
            else if (type is not ("mob" or "passive" or "hostile" or "player" or "item" or "arrow" or "snowball" or "falling_block" or "tnt" or "boat")) return Error("Unknown entity type. Use /help kill.");
        }
        bool all = type == "all";
        int count = 0, failed = 0;
        if (all || type == "item") count += session.Items.RemoveAll();
        if (all) count += session.Projectiles.RemoveAll();
        else if (type is "arrow" or "snowball") count += session.Projectiles.RemoveAll(type == "arrow" ? ProjectileKind.Arrow : ProjectileKind.Snowball);
        if (all || type == "falling_block") count += session.World.Gravity.RemoveActive();
        if (all || type == "tnt") count += session.Tnt.RemoveAll();
        if (all || type == "boat") count += session.Boats.RemoveAll(session.Player);
        if (all || type is "mob" or "passive" || (species.HasValue && MobDefinitions.IsPassive(species.Value)))
            for (int i = session.Mobs.Entities.Count - 1; i >= 0; i--)
            {
                PassiveMob mob = session.Mobs.Entities[i];
                if (species.HasValue && mob.Species != species.Value) continue;
                if (mob.Species == MobSpecies.Slime) continue;
                using (session.World.TemporaryOrigin(mob.AbsolutePosition))
                    if (session.Mobs.Hit(mob, mob.Health, mob.Position, session.Items)) count++; else failed++;
            }
        if (all || type is "mob" or "hostile" || (species.HasValue && MobDefinitions.IsHostile(species.Value)))
            for (int i = session.Hostiles.Entities.Count - 1; i >= 0; i--)
            {
                PassiveMob mob = session.Hostiles.Entities[i];
                if (species.HasValue && mob.Species != species.Value) continue;
                using (session.World.TemporaryOrigin(mob.AbsolutePosition))
                    if (session.Hostiles.Hit(mob, mob.Health, mob.Position, session.Items)) count++; else failed++;
            }
        if (all || type == "player")
        {
            if (session.Player.Kill()) count++;
            session.HandleDeath();
            if (host != null)
                foreach (var peer in host.Peers.Values)
                    if (peer.Joined && peer.Player != null && peer.Player.Kill()) { count++; peer.VitalsDirty = true; }
        }
        if (all) session.Items.RemoveAll();
        return new(failed == 0, $"Killed/removed {count} entities." + (failed > 0 ? $" {failed} mobs retained: no room for their drops." : ""));
    }
}
