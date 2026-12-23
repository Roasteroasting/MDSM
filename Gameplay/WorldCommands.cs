using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Gameplay;

internal readonly record struct CommandResult(bool Success, string Message, bool SettingsChanged = false);

// Commands operate through existing gameplay owners; no direct save/mesh manipulation.
internal sealed class WorldCommands
{
    public const int MaximumGive = Inventory.SlotCount * ItemStack.Maximum, MaximumSpawn = 32;
    private readonly Random _random = new();
    private const string HelpUsage = "/help [give|spawn|kill|time|weather|season|gamemode|locate|tp|op|deop|precision|items [page]|mobs]";
    private const string WeatherUsage = "/weather [clear|rain]";
    private const string SeasonUsage = "/season <spring|summer|autumn|winter|auto>";
    private const string Overview = HelpUsage + "\n/give <@p|@a|player> <item> [quantity]\n/spawn <mob> [quantity]\n/kill <@p|@a|player> OR /kill @e [type=<entity>]\n/time set <0-23999|day|noon|sunset|night|midnight|sunrise>\n/time query\n" + WeatherUsage + "\n" + SeasonUsage + "\n/gamemode <survival|creative> [player|@a]\n/locate <dungeon|biome <name>>\n/tp [source] <targetPlayer|x y z>\n/op <player>  /deop <player>\n/precision <modern|legacy>\nTip: Put quotes around names with spaces, e.g. /op \"wd gaster\".";
    private static CommandResult Error(string text) => new(false, text);

    internal static bool TryTokenize(string text, out string[] tokens, out string error)
    {
        tokens = Array.Empty<string>();
        error = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var list = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false, hasToken = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '\\' && i + 1 < text.Length && text[i + 1] is '"' or '\\')
                {
                    current.Append(text[++i]);
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (char.IsWhiteSpace(c))
            {
                if (hasToken)
                {
                    list.Add(current.ToString());
                    current.Clear();
                    hasToken = false;
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
                hasToken = true;
            }
            else
            {
                current.Append(c);
                hasToken = true;
            }
        }
        if (inQuotes)
        {
            error = "Unclosed quotation mark in command.";
            return false;
        }
        if (hasToken) list.Add(current.ToString());
        tokens = list.ToArray();
        return true;
    }

    private readonly record struct CommandTarget(string Name, Player Player, Inventory Inventory, GameSettings Settings, RemotePlayerSession Peer);

    public CommandResult Execute(string text, GameSession session, GameSettings settings,
        MultiplayerHost host = null, string hostName = null, RemotePlayerSession senderPeer = null)
    {
        Player senderPlayer = senderPeer?.Player ?? session?.Player;
        if (session == null || senderPlayer == null || senderPlayer.IsDead) return Error("Commands require a living player in a world.");
        if (string.IsNullOrWhiteSpace(text) || text.Length > 256 || !text.TrimStart().StartsWith('/')) return Error("Commands begin with /. Use /help.");
        if (!TryTokenize(text.Trim(), out string[] args, out string parseError)) return Error(parseError);
        if (args.Length == 0) return Error("Commands begin with /. Use /help.");
        string command = args[0].ToLowerInvariant();

        if (command is "/op" or "/deop")
            return OperatorCommand(command == "/op", args, session, host, hostName, senderPeer);

        if (!session.World.AllowCheats) return Error("Commands are disabled for this world (Allow Cheats: OFF).");

        string resolvedHostName = GameSettings.SanitizePlayerName(hostName ?? "HOST");
        switch (command)
        {
            case "/help": return Help(args);
            case "/kill": return Kill(args, session, host, resolvedHostName, senderPeer);
            case "/precision":
                if (senderPeer != null) return Error("/precision is a local visual setting and can only be toggled by the host.");
                if(args.Length!=2 || args[1].ToLowerInvariant() is not ("modern" or "legacy"))return Error("Usage: /precision <modern|legacy> (visual camera precision only)");
                settings.LegacyVisualPrecision=args[1].Equals("legacy",StringComparison.OrdinalIgnoreCase);
                return new(true,settings.LegacyVisualPrecision?"Legacy visual camera snapping enabled. Physics and targeting remain precise.":"Modern precise rendering enabled.",true);
            case "/locate":
                if (args.Length == 2 && args[1].Equals("dungeon", StringComparison.OrdinalIgnoreCase))
                {
                    using (session.World.TemporaryOrigin(senderPlayer.AbsolutePosition))
                    {
                        var room = ExplorationTools.NearestDungeon(session.World, senderPlayer.Position);
                        if (room is not Point3 p) return Error("No intact chest-bearing dungeon found in this world.");
                        return new(true, FormattableString.Invariant($"Nearest dungeon: {p.X + .5} {p.Y} {p.Z + .5}\n/tp @p {p.X + .5} {p.Y} {p.Z + .5}"));
                    }
                }
                if (args.Length >= 2 && args[1].Equals("biome", StringComparison.OrdinalIgnoreCase))
                {
                    if (args.Length != 3 || !Climate.TryParseBiome(args[2], out Biome targetBiome))
                        return Error("Usage: /locate biome <" + string.Join("|", Climate.BiomeKeys) + ">");
                    if (!ExplorationTools.NearestBiome(session.World, senderPlayer.AbsolutePosition, targetBiome, out long bx, out long bz, out int dist))
                        return Error($"Biome {Climate.DisplayName(targetBiome)} was not found within search range in this world.");
                    int tpY = 96;
                    if (session.World.IsInfinite && session.World.TryGetChunkAt(bx, bz, out var chunk))
                        tpY = Math.Max(64, chunk.SurfaceY(Coordinates.Mod(bx, 16), Coordinates.Mod(bz, 16)) + 1);
                    else if (!session.World.IsInfinite && session.World.Contains(bx, 0, bz))
                        tpY = Math.Max(1, session.World.SurfaceY((int)bx, (int)bz) + 1);
                    return new(true, FormattableString.Invariant($"Nearest {Climate.DisplayName(targetBiome)}: {bx} ~ {bz} ({dist} blocks away)\n/tp @p {bx} {tpY} {bz}"));
                }
                return Error("Usage: /locate dungeon OR /locate biome <" + string.Join("|", Climate.BiomeKeys) + ">");
            case "/tp": return Teleport(args, session, settings, host, resolvedHostName, senderPeer);
            case "/give": return Give(args, session, settings, host, resolvedHostName, senderPeer);
            case "/spawn":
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
            case "/time":
                if (args.Length == 2 && args[1].Equals("query", StringComparison.OrdinalIgnoreCase))
                    return new(true, $"Time: {(int)Math.Floor(session.World.Time.Seconds / WorldTime.DaySeconds * 24000 + .0000001)} / 24000 (0 = sunrise).");
                if (args.Length != 3 || !args[1].Equals("set", StringComparison.OrdinalIgnoreCase)) return Error("Usage: /time set <0-23999|day|noon|sunset|night|midnight|sunrise> OR /time query");
                int ticks = args[2].ToLowerInvariant() switch { "sunrise" => 0, "day" => 1000, "noon" => 6000, "sunset" => 12000, "night" => 14000, "midnight" => 18000, _ => -1 };
                if (ticks < 0 && (!int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) || ticks is < 0 or > 23999)) return Error("Time must be a whole number 0-23999 or a named preset. Use /help time.");
                session.World.Time.Restore(ticks * (WorldTime.DaySeconds / 24000));
                return new(true, $"Time set to {ticks} / 24000.");
            case "/weather":
                if (args.Length == 1)
                    return new(true, session.World.Weather.Active
                        ? $"Weather: rain ({(int)Math.Ceiling(session.World.Weather.Remaining)}s remaining). Use {WeatherUsage}."
                        : $"Weather: clear. Use {WeatherUsage}.");
                if (args.Length != 2) return Error("Usage: " + WeatherUsage);
                string weatherArg = args[1].ToLowerInvariant();
                if (weatherArg == "clear")
                {
                    session.World.Weather.SetClear();
                    if (host != null) foreach (var peer in host.Peers.Values) if (peer.Joined) peer.ClockDirty = true;
                    return new(true, "Weather set to clear.");
                }
                if (weatherArg == "rain")
                {
                    session.World.Weather.SetRain(senderPlayer.AbsolutePosition);
                    if (host != null) foreach (var peer in host.Peers.Values) if (peer.Joined) peer.ClockDirty = true;
                    return new(true, "Weather set to rain.");
                }
                return Error("Usage: " + WeatherUsage);
            case "/season":
                if (args.Length != 2) return Error("Usage: " + SeasonUsage);
                string seasonArg = args[1].ToLowerInvariant();
                if (seasonArg is "auto" or "reset")
                {
                    if (!session.World.Seasons.ClearOverride())
                        return Error("Season override requires a world created with Seasons: On.");
                    return new(true, $"Season reset to automatic ({session.World.Seasons.Current}).");
                }
                Season? season = seasonArg switch
                {
                    "winter" => Season.Winter, "summer" => Season.Summer,
                    "spring" => Season.Spring, "autumn" => Season.Autumn,
                    _ => null
                };
                if (!season.HasValue) return Error("Usage: " + SeasonUsage);
                if (!session.World.Seasons.TryOverride(season.Value))
                    return Error("Season override requires a world created with Seasons: On.");
                return new(true, $"Season set to {season.Value} (saved with world). Use /season auto to resume calendar seasons.");
            case "/gamemode": return SetGameMode(args, session, settings, host, resolvedHostName, senderPeer);
            default: return Error("Unknown command. Use /help.");
        }
    }

    private static CommandResult OperatorCommand(bool grant, string[] args, GameSession session, MultiplayerHost host, string hostName, RemotePlayerSession senderPeer)
    {
        if (host == null || !host.IsRunning) return Error("Operator commands require an active multiplayer host session.");
        if (args.Length != 2) return Error(grant ? "Usage: /op <player>" : "Usage: /deop <player>");
        string name = args[1];
        string resolvedHost = GameSettings.SanitizePlayerName(hostName ?? "HOST");
        if (name.Equals(resolvedHost, StringComparison.OrdinalIgnoreCase))
            return grant ? new(true, $"{resolvedHost} (host) is already an operator.") : Error("Cannot remove operator status from the host.");
        RemotePlayerSession target = FindPeerByName(host, name);
        if (target == null) return Error($"Player '{name}' is not online.");
        if (target.IsOperator == grant)
            return new(true, grant ? $"{target.Name} is already an operator." : $"{target.Name} is not an operator.");
        target.IsOperator = grant;
        host.SavePeerPublic(target);
        host.SendSystemMessage(target, grant ? "You are now an operator." : "You are no longer an operator.");
        return new(true, grant ? $"Made {target.Name} an operator." : $"Removed operator status from {target.Name}.");
    }

    private static CommandResult SetGameMode(string[] args, GameSession session, GameSettings settings, MultiplayerHost host, string hostName, RemotePlayerSession senderPeer)
    {
        if (args.Length is < 2 or > 3 || !(args[1].Equals("survival", StringComparison.OrdinalIgnoreCase) || args[1].Equals("creative", StringComparison.OrdinalIgnoreCase)))
            return Error("Usage: /gamemode <survival|creative> [player|@p|@s|@a]");
        GameMode mode = args[1].Equals("creative", StringComparison.OrdinalIgnoreCase) ? GameMode.Creative : GameMode.Survival;
        string selector = args.Length == 3 ? args[2] : "@s";
        if (!TryResolveTargets(selector, session, settings, host, hostName, senderPeer, out var targets, out bool isGlobal, out string err))
            return Error(err);

        var previousWorldMode = session.World.SavedGameMode;
        bool hostChanged = false;
        foreach (var target in targets)
        {
            if (target.Peer == null)
            {
                settings.GameMode = mode;
                session.ApplySettings(settings);
                hostChanged = true;
            }
            else
            {
                target.Peer.PlayerSettings.GameMode = mode;
                target.Peer.ClockDirty = true;
                host?.SavePeerPublic(target.Peer);
                if (target.Peer != senderPeer)
                    host?.SendSystemMessage(target.Peer, $"Your game mode was set to {mode}.");
            }
        }
        if (isGlobal || host == null) session.World.SavedGameMode = mode;
        else session.World.SavedGameMode = previousWorldMode;
        if (isGlobal)
            return new(true, $"Game mode set to {mode} for all players ({targets.Count}).", hostChanged);
        var single = targets[0];
        if (args.Length == 2 && single.Peer == senderPeer)
            return new(true, $"Game mode: {mode}.", hostChanged);
        return new(true, $"Set {single.Name}'s game mode to {mode}.", hostChanged);
    }

    private static CommandResult Teleport(string[] args, GameSession session, GameSettings settings, MultiplayerHost host, string hostName, RemotePlayerSession senderPeer)
    {
        const string usage = "Usage: /tp <player> | /tp <source|@a> <targetPlayer> | /tp [target|@a] <x> <y> <z>";
        Player senderPlayer = senderPeer?.Player ?? session.Player;
        // 1. /tp <targetPlayer> (teleport sender to targetPlayer)
        if (args.Length == 2)
        {
            if (!TryResolveSinglePlayer(args[1], session, settings, host, hostName, senderPeer, out var destPlayer, out string err))
                return Error(err);
            var senderTarget = MakeSenderTarget(session, settings, hostName, senderPeer);
            if (!TryTeleportTarget(senderTarget, destPlayer.Player.AbsolutePosition, session, host, allowFluid: true, out string tpErr))
                return Error(tpErr);
            return new(true, $"Teleported {senderTarget.Name} to {destPlayer.Name}.");
        }
        // 2. /tp <source|@p|@s|@a> <targetPlayer>
        if (args.Length == 3)
        {
            if (!TryResolveTargets(args[1], session, settings, host, hostName, senderPeer, out var sources, out _, out string srcErr))
                return Error(srcErr);
            if (!TryResolveSinglePlayer(args[2], session, settings, host, hostName, senderPeer, out var destPlayer, out string dstErr))
                return Error(dstErr);
            WorldPosition dest = destPlayer.Player.AbsolutePosition;
            int moved = 0;
            string lastErr = null;
            foreach (var src in sources)
            {
                if (src.Peer == destPlayer.Peer) { moved++; continue; }
                if (TryTeleportTarget(src, dest, session, host, allowFluid: true, out string tpErr))
                {
                    moved++;
                    if (src.Peer != null && src.Peer != senderPeer)
                        host?.SendSystemMessage(src.Peer, $"You were teleported to {destPlayer.Name}.");
                }
                else lastErr = tpErr;
            }
            if (moved == 0) return Error(lastErr ?? "Teleport failed.");
            return new(true, sources.Count == 1
                ? $"Teleported {sources[0].Name} to {destPlayer.Name}."
                : $"Teleported {moved}/{sources.Count} players to {destPlayer.Name}.");
        }
        // 3 & 4. /tp <x> <y> <z> OR /tp <target|@p|@s|@a> <x> <y> <z>
        if (args.Length is 4 or 5)
        {
            int coordStart = args.Length == 4 ? 1 : 2;
            string selector = args.Length == 4 ? "@s" : args[1];
            if (!TryResolveTargets(selector, session, settings, host, hostName, senderPeer, out var targets, out _, out string selErr))
                return Error(selErr);
            var origin = senderPlayer.AbsolutePosition;
            if (!Coordinate(args[coordStart], origin.X, out double x)
                || !Coordinate(args[coordStart + 1], origin.Y, out double y)
                || !Coordinate(args[coordStart + 2], origin.Z, out double z))
                return Error("Coordinates must be finite numbers, ~, or offsets such as ~5.");
            var dest = new WorldPosition(x, y, z);
            int moved = 0;
            string lastErr = null;
            foreach (var target in targets)
            {
                if (TryTeleportTarget(target, dest, session, host, allowFluid: false, out string tpErr))
                {
                    moved++;
                    if (target.Peer != null && target.Peer != senderPeer)
                        host?.SendSystemMessage(target.Peer, FormattableString.Invariant($"You were teleported to {x} {y} {z}."));
                }
                else lastErr = tpErr;
            }
            if (moved == 0) return Error(lastErr ?? "Unsafe destination: outside world, blocked, occupied, or in water/lava/fire. Nothing moved.");
            if (targets.Count == 1 && targets[0].Peer == null)
                return new(true, FormattableString.Invariant($"{(session.World.IsInfinite ? "Loading teleport destination" : "Teleported to")} {x} {y} {z}."));
            return new(true, targets.Count == 1
                ? FormattableString.Invariant($"Teleported {targets[0].Name} to {x} {y} {z}.")
                : FormattableString.Invariant($"Teleported {moved}/{targets.Count} players to {x} {y} {z}."));
        }
        return Error(usage);
    }

    private static bool TryTeleportTarget(CommandTarget target, WorldPosition dest, GameSession session, MultiplayerHost host, bool allowFluid, out string error)
    {
        error = "Unsafe destination: outside world, blocked, occupied, or in water/lava/fire. Nothing moved.";
        double maxY = target.Player.Creative ? 1_000_000 : World.Height + 16;
        if (!dest.Valid || dest.Y < 0 || dest.Y > maxY) return false;
        if (session.World.IsInfinite)
        {
            if (dest.X < -Coordinates.MaximumBlock + Player.HalfWidth || dest.Z < -Coordinates.MaximumBlock + Player.HalfWidth
                || dest.X > Coordinates.MaximumBlock - Player.HalfWidth || dest.Z > Coordinates.MaximumBlock - Player.HalfWidth)
                return false;
        }
        if (target.Peer == null)
        {
            if (session.World.IsInfinite) return session.RequestTeleport(dest, allowFluid);
            return ExplorationTools.Teleport(session, new((float)dest.X, (float)dest.Y, (float)dest.Z), allowFluid);
        }
        if (host == null) return false;
        return host.TeleportPeer(session, target.Peer, dest, allowFluid);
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

    private static CommandTarget MakeSenderTarget(GameSession session, GameSettings settings, string hostName, RemotePlayerSession senderPeer)
        => senderPeer != null
            ? new(senderPeer.Name, senderPeer.Player, senderPeer.Inventory, senderPeer.PlayerSettings, senderPeer)
            : new(hostName, session.Player, session.Inventory, settings, null);

    private static RemotePlayerSession FindPeerByName(MultiplayerHost host, string name)
    {
        if (host == null || string.IsNullOrWhiteSpace(name)) return null;
        foreach (var peer in host.Peers.Values)
            if (peer.Joined && peer.Player != null && peer.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return peer;
        return null;
    }

    private static bool TryResolveSinglePlayer(string token, GameSession session, GameSettings settings, MultiplayerHost host, string hostName, RemotePlayerSession senderPeer,
        out CommandTarget target, out string error)
    {
        target = default;
        error = null;
        if (token.Equals("@p", StringComparison.OrdinalIgnoreCase) || token.Equals("@s", StringComparison.OrdinalIgnoreCase))
        {
            target = MakeSenderTarget(session, settings, hostName, senderPeer);
            return true;
        }
        if (token.Equals(hostName, StringComparison.OrdinalIgnoreCase))
        {
            target = new(hostName, session.Player, session.Inventory, settings, null);
            return true;
        }
        var peer = FindPeerByName(host, token);
        if (peer != null)
        {
            target = new(peer.Name, peer.Player, peer.Inventory, peer.PlayerSettings, peer);
            return true;
        }
        error = $"Player '{token}' not found.";
        return false;
    }

    private static bool TryResolveTargets(string selector, GameSession session, GameSettings settings, MultiplayerHost host, string hostName, RemotePlayerSession senderPeer,
        out List<CommandTarget> targets, out bool isGlobal, out string error)
    {
        targets = new List<CommandTarget>();
        isGlobal = false;
        error = null;
        if (selector.Equals("@a", StringComparison.OrdinalIgnoreCase) || selector.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            isGlobal = true;
            targets.Add(new(hostName, session.Player, session.Inventory, settings, null));
            if (host != null)
                foreach (var peer in host.Peers.Values)
                    if (peer.Joined && peer.Player != null)
                        targets.Add(new(peer.Name, peer.Player, peer.Inventory, peer.PlayerSettings, peer));
            return true;
        }
        if (TryResolveSinglePlayer(selector, session, settings, host, hostName, senderPeer, out var single, out error))
        {
            targets.Add(single);
            return true;
        }
        return false;
    }

    private static bool Coordinate(string text,double origin,out double value)
    {
        bool relative=text.StartsWith('~');string number=relative?text[1..]:text;
        value=0;if(number.Length>0 && !double.TryParse(number,NumberStyles.Float,CultureInfo.InvariantCulture,out value))return false;
        if(number.Length==0 && !relative)return false;
        if(relative)value+=origin;return double.IsFinite(value);
    }

    private static CommandResult Kill(string[] args, GameSession session, MultiplayerHost host, string hostName, RemotePlayerSession senderPeer)
    {
        const string usage = "Usage: /kill <@p|@s|@a|player> OR /kill @e [type=mob|passive|hostile|player|item|arrow|snowball|falling_block|species name_or_ID]";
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
        // Free pre-existing item capacity first for an all-entity wipe, then use
        // ordinary mob deaths so natural population accounting stays correct.
        if (all || type == "item") count += session.Items.RemoveAll();
        if (all)count+=session.Projectiles.RemoveAll();
        else if(type is "arrow" or "snowball")count+=session.Projectiles.RemoveAll(type=="arrow"?ProjectileKind.Arrow:ProjectileKind.Snowball);
        if (all || type == "falling_block") count += session.World.Gravity.RemoveActive();
        if (all || type == "tnt") count += session.Tnt.RemoveAll();
        if (all || type == "boat") count += session.Boats.RemoveAll(session.Player);
        if (all || type is "mob" or "passive" || species.HasValue && MobDefinitions.IsPassive(species.Value))
            for (int i = session.Mobs.Entities.Count - 1; i >= 0; i--)
            {
                PassiveMob mob = session.Mobs.Entities[i];
                if (species.HasValue && mob.Species != species.Value) continue;
                if (mob.Species == MobSpecies.Slime) continue; // Slimes are invincible.
                using (session.World.TemporaryOrigin(mob.AbsolutePosition))
                    if (session.Mobs.Hit(mob, mob.Health, mob.Position, session.Items)) count++; else failed++;
            }
        if (all || type is "mob" or "hostile" || species.HasValue && MobDefinitions.IsHostile(species.Value))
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
            session.HandleDeath(); // Idempotent, including cursor, crafting and armor.
            if (host != null)
                foreach (var peer in host.Peers.Values)
                    if (peer.Joined && peer.Player != null && peer.Player.Kill()) { count++; peer.VitalsDirty = true; }
        }
        if (all) session.Items.RemoveAll(); // Also remove the just-created death loot.
        return new(failed == 0, $"Killed/removed {count} entities." + (failed > 0 ? $" {failed} mobs retained: no room for their drops." : ""));
    }
    private static bool Quantity(string[] args, int index, int maximum, out int count)
    { count = 1; return args.Length <= index || int.TryParse(args[index], NumberStyles.None, CultureInfo.InvariantCulture, out count) && count >= 1 && count <= maximum; }
    internal static string Key(string name) => name.Replace(" ", "_").ToLowerInvariant();
    internal static bool TryItem(string token, out ItemId item)
    {
        if (ushort.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out ushort id))
        {
            item = new(id);
            foreach (ItemId candidate in Items.Obtainable)
                if (candidate == item) return true;
            item = default;
            return false;
        }
        foreach (ItemId candidate in Items.Obtainable)
            if (Key(Items.Name(candidate)).Equals(token, StringComparison.OrdinalIgnoreCase)
                || Items.TryGetBlock(candidate, out BlockType block) && block.ToString().Equals(token, StringComparison.OrdinalIgnoreCase)) { item = candidate; return true; }
        item = default; return false;
    }
    private static bool TryMob(string token, out MobSpecies species)
    {
        if (byte.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out byte id))
        { species = (MobSpecies)id; return MobDefinitions.IsDefined(species); }
        switch (token.ToLowerInvariant())
        {
            case "bear" or "grizzly" or "grizzly_bear": species = MobSpecies.GrizzlyBear; return true;
            case "goat" or "mountain_goat": species = MobSpecies.MountainGoat; return true;
            case "fox" or "desert_fox": species = MobSpecies.DesertFox; return true;
            case "frog" or "marsh_frog": species = MobSpecies.MarshFrog; return true;
            case "blue_jay" or "bluejay": species = MobSpecies.BlueJay; return true;
        }
        foreach (MobSpecies candidate in Enum.GetValues<MobSpecies>())
            if (candidate.ToString().Equals(token, StringComparison.OrdinalIgnoreCase)) { species = candidate; return true; }
        species = default; return false;
    }
    private static CommandResult Help(string[] args)
    {
        if (args.Length == 1) return new(true, Overview);
        string topic = args[1].ToLowerInvariant();
        if (topic == "items")
        {
            const int perPage = 4;
            int pages = (Items.Obtainable.Length + perPage - 1) / perPage, page = 1;
            if (args.Length > 3 || args.Length == 3 && (!int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out page) || page < 1 || page > pages)) return Error($"Usage: /help items [page 1-{pages}]");
            string listing = $"ITEMS {page}/{pages}: use names with underscores or IDs";
            foreach (ItemId item in Items.Obtainable.Slice((page - 1) * perPage, Math.Min(perPage, Items.Obtainable.Length - (page - 1) * perPage))) listing += $"\n{item.Value}: {Key(Items.Name(item))}";
            return new(true, listing);
        }
        if (args.Length != 2) return Error("Usage: " + HelpUsage);
        return topic switch
        {
            "give" => new(true, "/give <@p|@a|player> <item name_or_ID> [quantity 1-2304]\nExample: /give @p stone 64\nUse underscores in names, e.g. diamond_pickaxe.\nAll items must fit. Equipment arrives at full durability."),
            "precision" => new(true,"/precision <modern|legacy>\nOptional visual camera snapping at large coordinates.\nModern is the default. Physics, targeting, saves and Far Lands noise are unchanged."),
            "locate" => new(true,"/locate dungeon - Find nearest intact chest-bearing dungeon.\n/locate biome <name> - Find nearest biome and print a /tp command.\nBiomes: " + string.Join(", ", Climate.BiomeKeys)),
            "tp" => new(true,"/tp <player> - Teleport yourself to another player.\n/tp <source|@a> <target> - Teleport player(s) to target.\n/tp [target|@a] <x> <y> <z> - Teleport to coordinates (~ relative).\nUses feet coordinates; preserves health, inventory and facing."),
            "op" => new(true,"/op <player>\nGrant operator permissions to a multiplayer player so they can run commands.\nWrap names containing spaces in quotes, e.g. /op \"wd gaster\"."),
            "deop" => new(true,"/deop <player>\nRevoke operator permissions from a multiplayer player.\nWrap names containing spaces in quotes, e.g. /deop \"wd gaster\"."),
            "spawn" => new(true, "/spawn <mob name_or_ID> [quantity 1-32]\nExample: /spawn sheep 3\nFinds safe nearby ground; respects entity limits and Peaceful.\nExplicit passive mobs do not increase respawn targets."),
            "kill" => new(true, "/kill <@p|@a|player> - Kill target player(s), including in Creative.\n/kill @e - Remove ALL entities, including death loot.\n/kill @e type=<entity> - Filter targets.\nTypes: mob, passive, hostile, player, item, arrow,\nsnowball, falling_block, or a mob species name/ID.\nExample: /kill @e type=pig"),
            "mobs" => new(true, string.Join("\n", Enum.GetValues<MobSpecies>().Select(s => $"{(byte)s}: {s.ToString().ToLowerInvariant()}"))),
            "time" => new(true, "/time set <0-23999|sunrise|day|noon|sunset|night|midnight>\n/time query\n0 sunrise, 1000 day, 6000 noon, 12000 sunset,\n14000 night, 18000 midnight. 20 ticks = 1 gameplay second."),
            "weather" => new(true, WeatherUsage + "\nQuery the current weather, clear active precipitation,\nor start rain (snow in snowy biomes) centered on you."),
            "season" => new(true, SeasonUsage + "\nRequires Seasons: On and Allow Cheats: On.\nManual overrides persist with the world; use /season auto (or reset) to resume the local calendar."),
            "gamemode" => new(true, "/gamemode <survival|creative> [player|@a]\nDefaults to yourself. Specify a player name for one player, or @a for everyone.\nPreserves inventory and equipment."),
            _ => Error("Unknown help topic. Use /help.")
        };
    }
}
