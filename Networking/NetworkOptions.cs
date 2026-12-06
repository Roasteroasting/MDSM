using System;
using System.Net;
using System.Net.Sockets;

namespace MDSM.Networking;

public sealed record NetworkOptions
{
    public const int DefaultServerPort=26950;
    public IPAddress BindAddress {get;init;}=IPAddress.Loopback;
    public int Port {get;init;}=DefaultServerPort;
    public int MaximumClients {get;init;}=16;
    public int MaximumQueuedEvents {get;init;}=256;
    public int PacketsPerPump {get;init;}=64;
    public int PacketsPerSecond {get;init;}=128;
    public int HandshakeTimeoutMilliseconds {get;init;}=5000;
    internal void Validate()
    {
        if(BindAddress==null||BindAddress.AddressFamily!=AddressFamily.InterNetwork||Port<0||Port>65535
            ||MaximumClients<1||MaximumClients>64||MaximumQueuedEvents<8||MaximumQueuedEvents>8192
            ||PacketsPerPump<1||PacketsPerPump>512||PacketsPerSecond<8||PacketsPerSecond>4096
            ||HandshakeTimeoutMilliseconds<100||HandshakeTimeoutMilliseconds>30000)
            throw new ArgumentException("Invalid network limits, IPv4 bind address or UDP port.");
    }
}

public enum NetworkEventKind { Connected, Disconnected, Message, Error, Overflow }
// Connection IDs belong to this endpoint's lifetime, not LiteNetLib's reusable peer IDs.
public sealed record NetworkEvent(NetworkEventKind Kind,uint ConnectionId,string Detail="",NetworkPacket Packet=default);
