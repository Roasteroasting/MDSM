using System;
using System.Buffers.Binary;
using LiteNetLib;

namespace MDSM.Networking;

// These are persistent wire IDs, independent of block/item IDs and save versions.
public enum MessageType : byte
{
    Hello=1, Welcome=2, Acknowledge=3,
    DiagnosticReliable=10, DiagnosticUnreliable=11,
    PlayerInput=20, InteractionRequest=21, ChunkRequest=22,
    ChunkData=30, WorldState=31, EntityState=32, EntityLifecycle=33,
    DiscoveryQuery=40, DiscoveryReply=41
}
public readonly record struct MessageRoute(byte Channel,DeliveryMethod Delivery);
public readonly record struct NetworkPacket(MessageType Type,ReadOnlyMemory<byte> Payload);

public static class NetworkProtocol
{
    public const ushort Version=2;
    public const uint Magic=0x4D53444D; // MDSM, little endian
    public const int HeaderBytes=10,MaximumPacketBytes=1024,MaximumPayloadBytes=MaximumPacketBytes-HeaderBytes;
    public static MessageRoute Route(MessageType type)=>type switch
    {
        MessageType.Hello or MessageType.Welcome or MessageType.Acknowledge or MessageType.DiagnosticReliable
            or MessageType.InteractionRequest or MessageType.ChunkRequest or MessageType.WorldState or MessageType.EntityLifecycle=>new(0,DeliveryMethod.ReliableOrdered),
        MessageType.PlayerInput or MessageType.EntityState=>new(1,DeliveryMethod.Sequenced),
        MessageType.ChunkData=>new(2,DeliveryMethod.ReliableUnordered),
        MessageType.DiagnosticUnreliable or MessageType.DiscoveryQuery or MessageType.DiscoveryReply=>new(0,DeliveryMethod.Unreliable),
        _=>throw new ArgumentOutOfRangeException(nameof(type))
    };
    public static bool Diagnostic(MessageType type)=>type is MessageType.DiagnosticReliable or MessageType.DiagnosticUnreliable;
    public static bool Implemented(MessageType type)=>Diagnostic(type)
        || type is MessageType.PlayerInput or MessageType.InteractionRequest or MessageType.ChunkRequest
            or MessageType.ChunkData or MessageType.WorldState or MessageType.EntityState or MessageType.EntityLifecycle;
    public static bool MaySend(MessageType type,bool fromServer)=>type switch
    {
        MessageType.Hello or MessageType.Acknowledge or MessageType.PlayerInput or MessageType.InteractionRequest or MessageType.ChunkRequest or MessageType.DiscoveryQuery=>!fromServer,
        MessageType.Welcome or MessageType.ChunkData or MessageType.WorldState or MessageType.EntityState or MessageType.EntityLifecycle or MessageType.DiscoveryReply=>fromServer,
        MessageType.DiagnosticReliable or MessageType.DiagnosticUnreliable=>true,
        _=>false
    };
    private static bool ValidLength(MessageType type,int length)=>type switch
    {
        MessageType.Hello=>length==16,
        MessageType.Welcome or MessageType.Acknowledge=>length==36,
        MessageType.DiagnosticReliable or MessageType.DiagnosticUnreliable=>length<=MaximumPayloadBytes,
        MessageType.PlayerInput=>length is >=42 and <=106,
        MessageType.InteractionRequest=>length is >=1 and <=MaximumPayloadBytes,
        MessageType.ChunkRequest=>length==17,
        MessageType.ChunkData=>length is >=33 and <=MaximumPayloadBytes,
        MessageType.WorldState=>length is >=1 and <=MaximumPayloadBytes,
        MessageType.EntityState=>length is >=44 and <=110,
        MessageType.EntityLifecycle=>length is >=5 and <=160,
        MessageType.DiscoveryQuery=>length==4,
        MessageType.DiscoveryReply=>length is >=14 and <=256,
        _=>false
    };
    public static byte[] Encode(MessageType type,ReadOnlySpan<byte> payload)
    {
        if(!ValidLength(type,payload.Length))throw new ArgumentException("Unsupported message or invalid payload length.");
        var bytes=new byte[HeaderBytes+payload.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes,Magic);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4),Version);bytes[6]=(byte)type;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8),(ushort)payload.Length);
        payload.CopyTo(bytes.AsSpan(HeaderBytes));return bytes;
    }
    public static bool TryDecode(ReadOnlySpan<byte> bytes,out NetworkPacket packet)
    {
        packet=default;
        if(bytes.Length<HeaderBytes||bytes.Length>MaximumPacketBytes
            ||BinaryPrimitives.ReadUInt32LittleEndian(bytes)!=Magic
            ||BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(4))!=Version||bytes[7]!=0
            ||BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(8))!=bytes.Length-HeaderBytes
            ||!ValidLength((MessageType)bytes[6],bytes.Length-HeaderBytes))return false;
        packet=new((MessageType)bytes[6],bytes.Slice(HeaderBytes).ToArray());return true;
    }
}
