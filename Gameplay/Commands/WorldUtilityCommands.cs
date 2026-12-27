using System;
using System.Globalization;
using System.Linq;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Networking;
using MDSM.Persistence;
using MDSM.Worlds;
using MDSM.Worlds.Generation.Structures;
using MDSM.Worlds.Streaming;

namespace MDSM.Gameplay;

internal sealed partial class WorldCommands
{
    private static CommandResult Precision(string[] args, GameSettings settings, RemotePlayerSession senderPeer)
    {
        if (senderPeer != null) return Error("/precision is a local visual setting and can only be toggled by the host.");
        if (args.Length != 2 || args[1].ToLowerInvariant() is not ("modern" or "legacy"))
            return Error("Usage: /precision <modern|legacy> (visual camera precision only)");
        settings.LegacyVisualPrecision = args[1].Equals("legacy", StringComparison.OrdinalIgnoreCase);
        return new(true, settings.LegacyVisualPrecision
            ? "Legacy visual camera snapping enabled. Physics and targeting remain precise."
            : "Modern precise rendering enabled.", true);
    }

    private static CommandResult Locate(string[] args, GameSession session, Player senderPlayer)
    {
        if (args.Length >= 2 && args[1].Equals("biome", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length != 3 || !Climate.TryParseBiome(args[2], out Biome targetBiome))
                return Error("Usage: /locate biome <" + string.Join("|", Climate.BiomeKeys) + ">");
            if (!ExplorationTools.NearestBiome(session.World, senderPlayer.AbsolutePosition, targetBiome, out long bx, out long bz, out int dist))
                return Error($"Biome {Climate.DisplayName(targetBiome)} was not found within search range in this world.");
            int tpY = 96;
            if (session.World.IsInfinite && session.World.ChunkLifecycle?.Generator is BetaDensityGenerator planGen)
                tpY = Math.Max(64, planGen.PlanSurface(bx, bz) + 2);
            else if (session.World.IsInfinite && session.World.TryGetChunkAt(bx, bz, out var chunk))
                tpY = Math.Max(64, chunk.SurfaceY(Coordinates.Mod(bx, 16), Coordinates.Mod(bz, 16)) + 1);
            else if (!session.World.IsInfinite && session.World.Contains(bx, 0, bz))
                tpY = Math.Max(1, session.World.SurfaceY((int)bx, (int)bz) + 1);
            return new(true, FormattableString.Invariant($"Nearest {Climate.DisplayName(targetBiome)}: {bx} ~ {bz} ({dist} blocks away)\n/tp @p {bx} {tpY} {bz}"));
        }
        if (args.Length >= 2 && args[1].Equals("structure", StringComparison.OrdinalIgnoreCase))
        {
            string usage = "Usage: /locate structure [" + string.Join("|", StructureRegistry.LocateStructureKeys) + "]";
            if (args.Length > 3) return Error(usage);

            if (args.Length == 3 && (args[2].Equals("dungeon", StringComparison.OrdinalIgnoreCase) || args[2].Equals("mdsm:dungeon", StringComparison.OrdinalIgnoreCase)))
            {
                using (session.World.TemporaryOrigin(senderPlayer.AbsolutePosition))
                {
                    var room = ExplorationTools.NearestDungeon(session.World, senderPlayer.Position);
                    if (room is not Point3 p) return Error("No intact chest-bearing dungeon found in this world.");
                    return new(true, FormattableString.Invariant($"Nearest dungeon: {p.X + .5} {p.Y} {p.Z + .5}\n/tp @p {p.X + .5} {p.Y} {p.Z + .5}"));
                }
            }

            if (args.Length == 2 || args[2].Equals("any", StringComparison.OrdinalIgnoreCase))
            {
                Point3? dungeonCell = null;
                double dungeonDistSq = double.MaxValue;
                using (session.World.TemporaryOrigin(senderPlayer.AbsolutePosition))
                {
                    dungeonCell = ExplorationTools.NearestDungeon(session.World, senderPlayer.Position);
                    if (dungeonCell is Point3 dp)
                    {
                        double dx = dp.X + 0.5 - senderPlayer.AbsolutePosition.X;
                        double dz = dp.Z + 0.5 - senderPlayer.AbsolutePosition.Z;
                        dungeonDistSq = dx * dx + dz * dz;
                    }
                }
                bool hasOverworld = ExplorationTools.NearestStructure(session.World, senderPlayer.AbsolutePosition, null, out var anyAnchor, out int anyDist, out var anyTp);
                if (hasOverworld && (!dungeonCell.HasValue || (double)anyDist * anyDist <= dungeonDistSq))
                    return new(true, FormattableString.Invariant($"Nearest {StructureRegistry.DisplayName(anyAnchor.Kind)} ({StructureRegistry.Key(anyAnchor.Kind)}): {anyAnchor.Origin.X} {anyAnchor.Origin.Y} {anyAnchor.Origin.Z} ({anyDist} blocks away)\n/tp @p {anyTp.X + 0.5} {anyTp.Y} {anyTp.Z + 0.5}"));
                if (dungeonCell is Point3 bestDungeon)
                    return new(true, FormattableString.Invariant($"Nearest dungeon: {bestDungeon.X + .5} {bestDungeon.Y} {bestDungeon.Z + .5}\n/tp @p {bestDungeon.X + .5} {bestDungeon.Y} {bestDungeon.Z + .5}"));
                if (!session.World.IsInfinite || session.World.ChunkLifecycle?.Generator is not BetaDensityGenerator gen || gen.GenerationVersion < BetaDensityGenerator.Version)
                    return Error("No intact chest-bearing dungeon found in this world. Overworld structures only generate in Infinite worlds.");
                return Error("No overworld structure was found within search range.");
            }

            if (!StructureRegistry.TryParse(args[2], out StructureKind targetKind))
                return Error(usage);
            if (!session.World.IsInfinite || session.World.ChunkLifecycle?.Generator is not BetaDensityGenerator v5Gen || v5Gen.GenerationVersion < BetaDensityGenerator.Version)
                return Error("Overworld structures only generate in Infinite worlds.");
            if (!ExplorationTools.NearestStructure(session.World, senderPlayer.AbsolutePosition, targetKind, out var anchor, out int dist, out var tp))
                return Error($"Structure {StructureRegistry.DisplayName(targetKind)} ({StructureRegistry.Key(targetKind)}) was not found within search range.");
            return new(true, FormattableString.Invariant($"Nearest {StructureRegistry.DisplayName(anchor.Kind)} ({StructureRegistry.Key(anchor.Kind)}): {anchor.Origin.X} {anchor.Origin.Y} {anchor.Origin.Z} ({dist} blocks away)\n/tp @p {tp.X + 0.5} {tp.Y} {tp.Z + 0.5}"));
        }
        return Error("Usage: /locate biome <" + string.Join("|", Climate.BiomeKeys) + "> OR /locate structure [" + string.Join("|", StructureRegistry.LocateStructureKeys) + "]");
    }

    private static CommandResult Time(string[] args, GameSession session, MultiplayerHost host)
    {
        if (args.Length == 2 && args[1].Equals("query", StringComparison.OrdinalIgnoreCase))
            return new(true, $"Time: {(int)Math.Floor(session.World.Time.Seconds / WorldTime.DaySeconds * 24000 + .0000001)} / 24000 (0 = sunrise).");
        if (args.Length != 3 || !args[1].Equals("set", StringComparison.OrdinalIgnoreCase))
            return Error("Usage: /time set <0-23999|day|noon|sunset|night|midnight|sunrise> OR /time query");
        int ticks = args[2].ToLowerInvariant() switch
        {
            "sunrise" => 0, "day" => 1000, "noon" => 6000, "sunset" => 12000, "night" => 14000, "midnight" => 18000, _ => -1
        };
        if (ticks < 0 && (!int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) || ticks is < 0 or > 23999))
            return Error("Time must be a whole number 0-23999 or a named preset. Use /help time.");
        session.World.Time.Restore(ticks * (WorldTime.DaySeconds / 24000));
        if (host != null)
            foreach (var peer in host.Peers.Values)
                if (peer.Joined) peer.ClockDirty = true;
        return new(true, $"Time set to {ticks} / 24000.");
    }

    private static CommandResult Weather(string[] args, GameSession session, MultiplayerHost host, Player senderPlayer)
    {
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
    }

    private static CommandResult SeasonCommand(string[] args, GameSession session)
    {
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
        session.World.SavedGameMode = isGlobal || host == null || hostChanged ? mode : previousWorldMode;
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
        if (args.Length == 2)
        {
            if (!TryResolveSinglePlayer(args[1], session, settings, host, hostName, senderPeer, out var destPlayer, out string err))
                return Error(err);
            var senderTarget = MakeSenderTarget(session, settings, hostName, senderPeer);
            if (!TryTeleportTarget(senderTarget, destPlayer.Player.AbsolutePosition, session, host, allowFluid: true, out string tpErr))
                return Error(tpErr);
            return new(true, $"Teleported {senderTarget.Name} to {destPlayer.Name}.");
        }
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
        double maxY = target.Player.Creative ? session.World.MaxY - 2 : session.World.MaxY + 16;
        if (!dest.Valid || dest.Y < session.World.MinY || dest.Y > maxY) return false;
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

    private static CommandResult Help(string[] args)
    {
        if (args.Length == 1) return new(true, Overview);
        string topic = args[1].ToLowerInvariant();
        if (topic == "items")
        {
            const int perPage = 4;
            int pages = (Items.Obtainable.Length + perPage - 1) / perPage, page = 1;
            if (args.Length > 3 || (args.Length == 3 && (!int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out page) || page < 1 || page > pages)))
                return Error($"Usage: /help items [page 1-{pages}]");
            string listing = $"ITEMS {page}/{pages}: use names with underscores or IDs";
            foreach (ItemId item in Items.Obtainable.Slice((page - 1) * perPage, Math.Min(perPage, Items.Obtainable.Length - (page - 1) * perPage)))
                listing += $"\n{item.Value}: {Key(Items.Name(item))}";
            return new(true, listing);
        }
        if (args.Length != 2) return Error("Usage: " + HelpUsage);
        return topic switch
        {
            "give" => new(true, "/give <@p|@a|player> <item name_or_ID> [quantity 1-2304]\nExample: /give @p stone 64\nUse underscores in names, e.g. diamond_pickaxe.\nAll items must fit. Equipment arrives at full durability."),
            "precision" => new(true, "/precision <modern|legacy>\nOptional visual camera snapping at large coordinates.\nModern is the default. Physics, targeting, saves and Far Lands noise are unchanged."),
            "locate" => new(true, "/locate biome <name> - Find nearest biome and print a /tp command.\n/locate structure [name] - Find nearest structure (dungeon or overworld).\nBiomes: " + string.Join(", ", Climate.BiomeKeys) + "\nStructures: " + string.Join(", ", StructureRegistry.LocateStructureKeys)),
            "tp" => new(true, "/tp <player> - Teleport yourself to another player.\n/tp <source|@a> <target> - Teleport player(s) to target.\n/tp [target|@a] <x> <y> <z> - Teleport to coordinates (~ relative).\nUses feet coordinates; preserves health, inventory and facing."),
            "op" => new(true, "/op <player>\nGrant operator permissions to a multiplayer player so they can run commands.\nWrap names containing spaces in quotes, e.g. /op \"wd gaster\"."),
            "deop" => new(true, "/deop <player>\nRevoke operator permissions from a multiplayer player.\nWrap names containing spaces in quotes, e.g. /deop \"wd gaster\"."),
            "spawn" => new(true, "/spawn <mob name_or_ID> [quantity 1-32]\nExample: /spawn sheep 3\nFinds safe nearby ground; respects entity limits and Peaceful.\nExplicit passive mobs do not increase respawn targets."),
            "kill" => new(true, "/kill <@p|@a|player> - Kill target player(s), including in Creative.\n/kill @e - Remove ALL entities, including death loot.\n/kill @e type=<entity> - Filter targets.\nTypes: mob, passive, hostile, player, item, arrow,\nsnowball, falling_block, tnt, boat, or a mob species name/ID.\nExample: /kill @e type=pig"),
            "mobs" => new(true, string.Join("\n", Enum.GetValues<MobSpecies>().Select(s => $"{(byte)s}: {s.ToString().ToLowerInvariant()}"))),
            "time" => new(true, "/time set <0-23999|sunrise|day|noon|sunset|night|midnight>\n/time query\n0 sunrise, 1000 day, 6000 noon, 12000 sunset,\n14000 night, 18000 midnight. 20 ticks = 1 gameplay second."),
            "weather" => new(true, WeatherUsage + "\nQuery the current weather, clear active precipitation,\nor start rain (snow in snowy biomes) centered on you."),
            "season" => new(true, SeasonUsage + "\nRequires Seasons: On and Allow Cheats: On.\nManual overrides persist with the world; use /season auto (or reset) to resume the local calendar."),
            "gamemode" => new(true, "/gamemode <survival|creative> [player|@a]\nDefaults to yourself. Specify a player name for one player, or @a for everyone.\nPreserves inventory and equipment."),
            "fullbright" => new(true, "/fullbright [on|off]\nRenders the world at max visual brightness without changing actual light levels or mob spawning."),
            "gottadigfast" => new(true, "/gottadigfast [on|off]\nIn Creative mode, removes repeat break/place cooldown while holding click. Does nothing in Survival."),
            "noclip" => new(true, "/noclip [on|off]\nDisables block collision so you can fly freely through terrain."),
            "gottagofast" => new(true, "/gottagofast <multiplier|default>\nSets movement/flight speed to default (1x) or a positive float multiplier.\nDisables Creative fast-flight boost whenever speed is not default."),
            "fill" => new(true, "/fill <x1> <y1> <z1> <x2> <y2> <z2> <block>\nFills an inclusive 3D box (optional commas allowed, ~ relative coords supported). Max 65,536 blocks."),
            "chunkborders" => new(true, "/chunkborders [on|off]\nToggles 3D wireframe chunk column and 16x16x16 cubic section borders around the player."),
            _ => Error("Unknown help topic. Use /help.")
        };
    }

    private static bool TryParseToggle(string[] args, bool current, out bool next)
    {
        next = !current;
        if (args.Length == 1) return true;
        if (args.Length != 2) return false;
        switch (args[1].ToLowerInvariant())
        {
            case "on" or "true" or "1": next = true; return true;
            case "off" or "false" or "0": next = false; return true;
            default: return false;
        }
    }

    private static CommandResult FullbrightCommand(string[] args, GameSession session, RemotePlayerSession senderPeer)
    {
        if (senderPeer != null) return Error("/fullbright is a local visual setting and can only be toggled by the host.");
        if (!TryParseToggle(args, session.Fullbright, out bool enabled)) return Error("Usage: /fullbright [on|off]");
        session.Fullbright = enabled;
        return new(true, enabled
            ? "Fullbright enabled (visual only; world light levels unchanged)."
            : "Fullbright disabled.");
    }

    private static CommandResult GottaDigFastCommand(string[] args, GameSession session, RemotePlayerSession senderPeer)
    {
        if (senderPeer != null) return Error("/gottadigfast is only supported for the local player.");
        if (!TryParseToggle(args, session.GottaDigFast, out bool enabled)) return Error("Usage: /gottadigfast [on|off]");
        session.GottaDigFast = enabled;
        return new(true, enabled
            ? "GottaDigFast enabled (Creative break/place cooldown removed; Survival unaffected)."
            : "GottaDigFast disabled.");
    }

    private static CommandResult NoclipCommand(string[] args, GameSession session, Player senderPlayer)
    {
        if (!TryParseToggle(args, senderPlayer.Noclip, out bool enabled)) return Error("Usage: /noclip [on|off]");
        senderPlayer.Noclip = enabled;
        if (enabled) senderPlayer.SetFlightEnabled(true);
        else if (!senderPlayer.Creative) senderPlayer.SetFlightEnabled(false);
        return new(true, enabled ? "Noclip enabled (block collision disabled)." : "Noclip disabled.");
    }

    private static CommandResult GottaGoFastCommand(string[] args, Player senderPlayer)
    {
        if (args.Length != 2) return Error("Usage: /gottagofast <multiplier|default>");
        string token = args[1].Trim().ToLowerInvariant();
        if (token == "default")
        {
            senderPlayer.SetSpeedMultiplier(1f);
            return new(true, "Speed reset to default (1x). Creative fast-flight boost re-enabled.");
        }
        if (!float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float mult) || !float.IsFinite(mult) || mult <= 0f)
            return Error("Speed multiplier must be 'default' or a positive number (negative and zero values are rejected).");
        senderPlayer.SetSpeedMultiplier(mult);
        if (!senderPlayer.HasCustomSpeed)
            return new(true, "Speed reset to default (1x). Creative fast-flight boost re-enabled.");
        return new(true, FormattableString.Invariant($"Speed set to {senderPlayer.SpeedMultiplier:0.###}x. Creative fast-flight boost disabled."));
    }

    private static CommandResult FillCommand(string[] args, GameSession session, Player senderPlayer)
    {
        const string usage = "Usage: /fill <x1> <y1> <z1> <x2> <y2> <z2> <block> (commas optional)";
        // Flatten optional commas inside/between coordinate tokens (e.g. "0,64,0" or "0, 64, 0,").
        var parts = new System.Collections.Generic.List<string>(8);
        for (int i = 1; i < args.Length; i++)
        {
            foreach (string sub in args[i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                parts.Add(sub);
        }
        if (parts.Count != 7) return Error(usage);
        var origin = senderPlayer.AbsolutePosition;
        if (!Coordinate(parts[0], origin.X, out double x1)
            || !Coordinate(parts[1], origin.Y, out double y1)
            || !Coordinate(parts[2], origin.Z, out double z1)
            || !Coordinate(parts[3], origin.X, out double x2)
            || !Coordinate(parts[4], origin.Y, out double y2)
            || !Coordinate(parts[5], origin.Z, out double z2))
            return Error("Fill coordinates must be finite numbers, ~, or offsets such as ~5.");
        if (!TryBlock(parts[6], out BlockType block))
            return Error($"Unknown block '{parts[6]}'.");
        var p1 = new Point3((long)Math.Floor(x1), (int)Math.Floor(y1), (long)Math.Floor(z1));
        var p2 = new Point3((long)Math.Floor(x2), (int)Math.Floor(y2), (long)Math.Floor(z2));
        if (!session.World.FillBox(p1, p2, block, out int changed, out string fillErr))
            return Error(fillErr);
        return new(true, $"Filled {changed} block(s) with {block}.");
    }

    private static CommandResult ChunkBordersCommand(string[] args, GameSession session, RemotePlayerSession senderPeer)
    {
        if (senderPeer != null) return Error("/chunkborders is a local visual overlay and can only be toggled by the host.");
        if (!TryParseToggle(args, session.ChunkBorders, out bool enabled)) return Error("Usage: /chunkborders [on|off]");
        session.ChunkBorders = enabled;
        return new(true, enabled ? "Chunk and cubic section borders enabled." : "Chunk and cubic section borders disabled.");
    }
}
