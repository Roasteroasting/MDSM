using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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
internal sealed partial class WorldCommands
{
    public const int MaximumGive = Inventory.SlotCount * ItemStack.Maximum, MaximumSpawn = 32;
    private readonly Random _random = new();
    private const string HelpUsage = "/help [give|spawn|kill|time|weather|season|gamemode|locate|tp|op|deop|precision|fullbright|gottadigfast|noclip|gottagofast|fill|chunkborders|items [page]|mobs]";
    private const string WeatherUsage = "/weather [clear|rain]";
    private const string SeasonUsage = "/season <spring|summer|autumn|winter|auto>";
    private const string Overview = HelpUsage + "\n/give <@p|@a|player> <item> [quantity]\n/spawn <mob> [quantity]\n/kill <@p|@a|player> OR /kill @e [type=<entity>]\n/time set <0-23999|day|noon|sunset|night|midnight|sunrise>\n/time query\n" + WeatherUsage + "\n" + SeasonUsage + "\n/gamemode <survival|creative> [player|@a]\n/locate <biome <name>|structure [name]>\n/tp [source] <targetPlayer|x y z>\n/fullbright [on|off]  /gottadigfast [on|off]  /noclip [on|off]\n/gottagofast <multiplier|default>  /chunkborders [on|off]\n/fill <x1> <y1> <z1> <x2> <y2> <z2> <block>\n/op <player>  /deop <player>  /precision <modern|legacy>\nTip: Put quotes around names with spaces, e.g. /op \"wd gaster\".";
    private static CommandResult Error(string text) => new(false, text);

    private readonly record struct CommandTarget(string Name, Player Player, Inventory Inventory, GameSettings Settings, RemotePlayerSession Peer);

    internal static bool TryTokenize(string text, out string[] tokens, out string error)
    {
        tokens = Array.Empty<string>();
        error = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var list = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false, hasToken = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '\\' && i + 1 < text.Length && text[i + 1] is '"' or '\\')
                    current.Append(text[++i]);
                else if (c == '"')
                    inQuotes = false;
                else
                    current.Append(c);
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
        return command switch
        {
            "/help" => Help(args),
            "/kill" => Kill(args, session, host, resolvedHostName, senderPeer),
            "/precision" => Precision(args, settings, senderPeer),
            "/locate" => Locate(args, session, senderPlayer),
            "/tp" => Teleport(args, session, settings, host, resolvedHostName, senderPeer),
            "/give" => Give(args, session, settings, host, resolvedHostName, senderPeer),
            "/spawn" => Spawn(args, session, settings, senderPlayer),
            "/time" => Time(args, session, host),
            "/weather" => Weather(args, session, host, senderPlayer),
            "/season" => SeasonCommand(args, session),
            "/gamemode" => SetGameMode(args, session, settings, host, resolvedHostName, senderPeer),
            "/fullbright" => FullbrightCommand(args, session, senderPeer),
            "/gottadigfast" => GottaDigFastCommand(args, session, senderPeer),
            "/noclip" => NoclipCommand(args, session, senderPlayer),
            "/gottagofast" => GottaGoFastCommand(args, senderPlayer),
            "/fill" => FillCommand(args, session, senderPlayer),
            "/chunkborders" => ChunkBordersCommand(args, session, senderPeer),
            _ => Error("Unknown command. Use /help.")
        };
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

    private static bool Coordinate(string text, double origin, out double value)
    {
        bool relative = text.StartsWith('~');
        string number = relative ? text[1..] : text;
        value = 0;
        if (number.Length > 0 && !double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
        if (number.Length == 0 && !relative) return false;
        if (relative) value += origin;
        return double.IsFinite(value);
    }

    private static bool Quantity(string[] args, int index, int maximum, out int count)
    {
        count = 1;
        return args.Length <= index || (int.TryParse(args[index], NumberStyles.None, CultureInfo.InvariantCulture, out count) && count >= 1 && count <= maximum);
    }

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
                || (Items.TryGetBlock(candidate, out BlockType block) && block.ToString().Equals(token, StringComparison.OrdinalIgnoreCase)))
            {
                item = candidate;
                return true;
            }
        item = default;
        return false;
    }

    internal static bool TryBlock(string token, out BlockType block)
    {
        block = default;
        if (string.IsNullOrWhiteSpace(token)) return false;
        string normalized = token.Trim().ToLowerInvariant();
        if (normalized.StartsWith("mdsm:", StringComparison.Ordinal)) normalized = normalized[5..];
        switch (normalized)
        {
            case "air": block = BlockType.Air; return true;
            case "water" or "water_source": block = BlockType.WaterSource; return true;
            case "lava" or "lava_source": block = BlockType.LavaSource; return true;
            case "bedrock": block = BlockType.Bedrock; return true;
            case "grass" or "grass_block": block = BlockType.Grass; return true;
            case "snow": block = BlockType.Snow; return true;
        }
        var contentKey = new MDSM.ContentModel.ContentKey("mdsm:" + normalized);
        if (MDSM.ContentModel.RuntimeContent.TryBlock(contentKey, out block))
            return true;
        if (Enum.TryParse<BlockType>(normalized.Replace("_", ""), ignoreCase: true, out var parsed) && Blocks.IsDefined(parsed))
        {
            block = parsed;
            return true;
        }
        if (TryItem(normalized, out ItemId item) && Items.TryGetBlock(item, out block))
            return true;
        return false;
    }

    private static bool TryMob(string token, out MobSpecies species)
    {
        if (byte.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out byte id))
        {
            species = (MobSpecies)id;
            return MobDefinitions.IsDefined(species);
        }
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
        species = default;
        return false;
    }
}
