using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using LiteNetLib;
using MDSM.Core;

namespace MDSM.Networking;

public readonly record struct DiscoveryQueryPacket(uint Nonce);

public readonly record struct DiscoveryReplyPacket(uint Nonce, ushort ServerPort, byte PlayerCount, byte MaxPlayers,
    GameMode GameMode, string WorldName, string HostName);

public sealed record LanGameEntry(IPEndPoint Endpoint, string WorldName, string HostName, int PlayerCount,
    int MaxPlayers, GameMode GameMode, DateTime LastSeenUtc);

public static class LanDiscovery
{
    public const int DiscoveryPort = NetworkOptions.DefaultServerPort;
    public const double ScanIntervalSeconds = 2.0;
    public const double EntryExpirySeconds = 6.5;

    public static byte[] EncodeQuery(DiscoveryQueryPacket packet)
    {
        var payload = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, packet.Nonce);
        return NetworkProtocol.Encode(MessageType.DiscoveryQuery, payload);
    }

    public static bool TryDecodeQuery(ReadOnlySpan<byte> datagram, out DiscoveryQueryPacket packet)
    {
        packet = default;
        if (!NetworkProtocol.TryDecode(datagram, out var frame) || frame.Type != MessageType.DiscoveryQuery || frame.Payload.Length != 4)
            return false;
        packet = new(BinaryPrimitives.ReadUInt32LittleEndian(frame.Payload.Span));
        return true;
    }

    public static byte[] EncodeReply(DiscoveryReplyPacket packet)
    {
        if (packet.ServerPort == 0 || packet.MaxPlayers == 0 || !Enum.IsDefined(packet.GameMode))
            throw new ArgumentException("Invalid LAN discovery reply.");
        string world = TruncateUtf8(string.IsNullOrWhiteSpace(packet.WorldName) ? "MDSM World" : packet.WorldName.Trim(), 64);
        string host = TruncateUtf8(GameSettings.SanitizePlayerName(packet.HostName), 32);
        byte[] worldBytes = Encoding.UTF8.GetBytes(world);
        byte[] hostBytes = Encoding.UTF8.GetBytes(host);
        var payload = new byte[11 + worldBytes.Length + hostBytes.Length];
        int o = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(o), packet.Nonce); o += 4;
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(o), packet.ServerPort); o += 2;
        payload[o++] = packet.PlayerCount;
        payload[o++] = packet.MaxPlayers;
        payload[o++] = (byte)packet.GameMode;
        payload[o++] = (byte)worldBytes.Length;
        worldBytes.CopyTo(payload.AsSpan(o)); o += worldBytes.Length;
        payload[o++] = (byte)hostBytes.Length;
        hostBytes.CopyTo(payload.AsSpan(o));
        return NetworkProtocol.Encode(MessageType.DiscoveryReply, payload);
    }

    public static bool TryDecodeReply(ReadOnlySpan<byte> datagram, out DiscoveryReplyPacket packet)
    {
        packet = default;
        if (!NetworkProtocol.TryDecode(datagram, out var frame) || frame.Type != MessageType.DiscoveryReply)
            return false;
        ReadOnlySpan<byte> data = frame.Payload.Span;
        if (data.Length < 11) return false;
        int o = 0;
        uint nonce = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(o)); o += 4;
        ushort port = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(o)); o += 2;
        byte players = data[o++];
        byte maxPlayers = data[o++];
        var mode = (GameMode)data[o++];
        if (port == 0 || maxPlayers == 0 || !Enum.IsDefined(mode)) return false;
        if (o >= data.Length) return false;
        int worldLen = data[o++];
        if (worldLen > 64 || o + worldLen >= data.Length) return false;
        string worldName = worldLen == 0 ? "MDSM World" : Encoding.UTF8.GetString(data.Slice(o, worldLen));
        o += worldLen;
        int hostLen = data[o++];
        if (hostLen > 32 || o + hostLen != data.Length) return false;
        string hostName = hostLen == 0 ? "HOST" : GameSettings.SanitizePlayerName(Encoding.UTF8.GetString(data.Slice(o, hostLen)));
        packet = new(nonce, port, players, maxPlayers, mode, worldName, hostName);
        return true;
    }

    public static bool TryParseAddress(string input, out string host, out int port, out string error)
    {
        host = "";
        port = NetworkOptions.DefaultServerPort;
        error = null;
        string trimmed = (input ?? "").Trim();
        if (trimmed.Length == 0) { error = "ENTER A SERVER IP OR HOSTNAME."; return false; }

        int colon = trimmed.LastIndexOf(':');
        if (colon >= 0)
        {
            host = trimmed[..colon].Trim();
            string portText = trimmed[(colon + 1)..].Trim();
            if (!int.TryParse(portText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out port)
                || port < 1 || port > 65535)
            {
                error = "PORT MUST BE BETWEEN 1 AND 65535.";
                return false;
            }
        }
        else host = trimmed;

        if (host.Length == 0 || host.Length > 253 || host.Contains(' '))
        {
            error = "INVALID SERVER ADDRESS.";
            return false;
        }
        return true;
    }

    public static async Task<IPEndPoint> ResolveAsync(string input)
    {
        if (!TryParseAddress(input, out string host, out int port, out string error))
            throw new ArgumentException(error);
        if (IPAddress.TryParse(host, out IPAddress parsed))
        {
            if (parsed.AddressFamily != AddressFamily.InterNetwork)
                throw new ArgumentException("ONLY IPV4 ADDRESSES ARE SUPPORTED.");
            return new IPEndPoint(parsed, port);
        }
        IPAddress[] addresses = await Dns.GetHostAddressesAsync(host).ConfigureAwait(false);
        foreach (IPAddress addr in addresses)
            if (addr.AddressFamily == AddressFamily.InterNetwork)
                return new IPEndPoint(addr, port);
        throw new InvalidOperationException($"COULD NOT RESOLVE IPV4 ADDRESS FOR '{host}'.");
    }

    public static string GetLocalLanIpv4()
    {
        try
        {
            string best = null;
            int bestScore = -1;
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                string desc = (ni.Name + " " + ni.Description).ToLowerInvariant();
                bool isVirtual = desc.Contains("vethernet") || desc.Contains("wsl") || desc.Contains("hyper-v")
                    || desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("virtualbox")
                    || desc.Contains("docker") || desc.Contains("tailscale") || desc.Contains("zerotier");
                var props = ni.GetIPProperties();
                bool hasGateway = false;
                foreach (var gw in props.GatewayAddresses)
                    if (gw.Address.AddressFamily == AddressFamily.InterNetwork && !gw.Address.Equals(IPAddress.Any))
                    { hasGateway = true; break; }
                foreach (UnicastIPAddressInformation ip in props.UnicastAddresses)
                {
                    if (ip.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    byte[] b = ip.Address.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254) continue; // Skip link-local APIPA.
                    int score = 0;
                    if (!isVirtual) score += 100;
                    if (hasGateway) score += 50;
                    if (b[0] == 192 && b[1] == 168) score += 20;
                    else if (b[0] == 10) score += 15;
                    else if (b[0] == 172 && b[1] is >= 16 and <= 31) score += 10;
                    if (score > bestScore) { bestScore = score; best = ip.Address.ToString(); }
                }
            }
            if (best != null) return best;
        }
        catch (Exception) { }
        return "127.0.0.1";
    }

    private static string TruncateUtf8(string text, int maxBytes)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (Encoding.UTF8.GetByteCount(text) <= maxBytes) return text;
        int len = Math.Min(text.Length, maxBytes);
        while (len > 0 && Encoding.UTF8.GetByteCount(text, 0, len) > maxBytes) len--;
        return text[..len];
    }
}

// Optional secondary listener on default DiscoveryPort when a host binds a custom port != 26950.
public sealed class LanDiscoveryResponder : IDisposable
{
    private const int MaxRepliesPerSecond = 32;
    private readonly NetManager _manager;
    private readonly Func<ReadOnlyMemory<byte>, byte[]> _handler;
    private long _lastPump;
    private long _rateWindowStart = Stopwatch.GetTimestamp();
    private int _rateWindowCount;
    private bool _disposed;

    public bool IsRunning => _manager.IsRunning;

    public LanDiscoveryResponder(Func<ReadOnlyMemory<byte>, byte[]> handler)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        var listener = new EventBasedNetListener();
        _manager = new NetManager(listener)
        {
            IPv6Enabled = false,
            AutoRecycle = true,
            UnconnectedMessagesEnabled = true,
            BroadcastReceiveEnabled = true,
            ReuseAddress = true
        };
        listener.NetworkReceiveUnconnectedEvent += (remote, reader, _) =>
        {
            long now = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(_rateWindowStart, now).TotalSeconds >= 1.0)
            {
                _rateWindowStart = now;
                _rateWindowCount = 0;
            }
            if (++_rateWindowCount > MaxRepliesPerSecond) return;
            byte[] reply = _handler(reader.GetRemainingBytesSpan().ToArray());
            if (reply is { Length: > 0 and <= NetworkProtocol.MaximumPacketBytes })
                _manager.SendUnconnectedMessage(reply, remote);
        };
    }

    public bool TryStart(int port = LanDiscovery.DiscoveryPort)
    {
        if (_disposed || _manager.IsRunning) return _manager.IsRunning;
        if (!_manager.StartInManualMode(IPAddress.Any, IPAddress.IPv6Any, port))
        {
            _manager.Stop();
            return false;
        }
        _lastPump = Stopwatch.GetTimestamp();
        return true;
    }

    public void Pump()
    {
        if (_disposed || !_manager.IsRunning) return;
        long now = Stopwatch.GetTimestamp();
        float ms = (float)Math.Min(100, Stopwatch.GetElapsedTime(_lastPump, now).TotalMilliseconds);
        _lastPump = now;
        _manager.PollEvents();
        _manager.ManualUpdate(ms);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_manager.IsRunning) _manager.Stop();
    }
}

// Client-side LAN game browser scanner (ephemeral UDP port; zero sockets until Start() is called).
public sealed class LanDiscoveryScanner : IDisposable
{
    private readonly NetManager _manager;
    private readonly List<LanGameEntry> _entries = new();
    private readonly int _targetPort;
    private long _lastPump;
    private double _scanElapsed = LanDiscovery.ScanIntervalSeconds;
    private uint _lastNonce;
    private bool _disposed;

    public bool IsRunning => _manager.IsRunning;
    public IReadOnlyList<LanGameEntry> Entries => _entries;

    public LanDiscoveryScanner(int targetPort = LanDiscovery.DiscoveryPort)
    {
        _targetPort = targetPort;
        var listener = new EventBasedNetListener();
        _manager = new NetManager(listener)
        {
            IPv6Enabled = false,
            AutoRecycle = true,
            UnconnectedMessagesEnabled = true,
            BroadcastReceiveEnabled = true
        };
        listener.NetworkReceiveUnconnectedEvent += (remote, reader, _) =>
        {
            if (remote.AddressFamily != AddressFamily.InterNetwork) return;
            if (!LanDiscovery.TryDecodeReply(reader.GetRemainingBytesSpan(), out var reply)) return;
            if (reply.Nonce != _lastNonce) return;
            var endpoint = new IPEndPoint(remote.Address, reply.ServerPort);
            var entry = new LanGameEntry(endpoint, reply.WorldName, reply.HostName, reply.PlayerCount, reply.MaxPlayers, reply.GameMode, DateTime.UtcNow);
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Endpoint.Equals(endpoint))
                {
                    _entries[i] = entry;
                    return;
                }
            }
            if (_entries.Count < 32) _entries.Add(entry);
        };
    }

    public bool Start()
    {
        if (_disposed) return false;
        if (_manager.IsRunning) return true;
        if (!_manager.StartInManualMode(IPAddress.Any, IPAddress.IPv6Any, 0))
        {
            _manager.Stop();
            return false;
        }
        _lastPump = Stopwatch.GetTimestamp();
        _scanElapsed = LanDiscovery.ScanIntervalSeconds;
        return true;
    }

    public void TriggerScan()
    {
        if (_disposed || !_manager.IsRunning) return;
        _lastNonce = unchecked((uint)Random.Shared.Next(1, int.MaxValue));
        byte[] query = LanDiscovery.EncodeQuery(new DiscoveryQueryPacket(_lastNonce));
        try { _manager.SendBroadcast(query, _targetPort); } catch (SocketException) { }
        try { _manager.SendUnconnectedMessage(query, new IPEndPoint(IPAddress.Loopback, _targetPort)); } catch (SocketException) { }
        _scanElapsed = 0;
    }

    public void Update(double elapsedSeconds)
    {
        if (_disposed || !_manager.IsRunning) return;
        long now = Stopwatch.GetTimestamp();
        float ms = (float)Math.Min(100, Stopwatch.GetElapsedTime(_lastPump, now).TotalMilliseconds);
        _lastPump = now;
        _manager.PollEvents();
        _manager.ManualUpdate(ms);

        if (double.IsFinite(elapsedSeconds) && elapsedSeconds > 0) _scanElapsed += elapsedSeconds;
        if (_scanElapsed >= LanDiscovery.ScanIntervalSeconds) TriggerScan();

        DateTime cutoff = DateTime.UtcNow.AddSeconds(-LanDiscovery.EntryExpirySeconds);
        for (int i = _entries.Count - 1; i >= 0; i--)
            if (_entries[i].LastSeenUtc < cutoff) _entries.RemoveAt(i);
    }

    public void Stop()
    {
        if (_disposed) return;
        if (_manager.IsRunning) _manager.Stop();
        _entries.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_manager.IsRunning) _manager.Stop();
        _entries.Clear();
    }
}
