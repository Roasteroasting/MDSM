using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace MDSM.Networking;

/// <summary>Opt-in, single-owner-thread transport. Pump never invokes gameplay code.
/// Drain owned events on that same thread at a future simulation boundary.</summary>
public abstract class NetworkEndpoint : IDisposable
{
    private sealed class Session(NetPeer peer,uint id,int rate)
    {
        public readonly NetPeer Peer=peer;
        public readonly uint Id=id;
        public readonly long Started=Stopwatch.GetTimestamp();
        public long RateAt=Stopwatch.GetTimestamp();
        public double ReceiveBudget=rate,SendBudget=rate;
        public bool Ready;
        public byte[] Welcome;
    }
    private readonly int _owner=Environment.CurrentManagedThreadId;
    private readonly bool _server;
    private readonly NetworkOptions _options;
    private readonly NetManager _manager;
    private readonly Dictionary<int,Session> _sessions=new();
    private readonly Dictionary<uint,Session> _sessionsById=new();
    private readonly List<Session> _expired=new();
    private readonly Queue<NetworkEvent> _events=new();
    private long _unconnectedWindowStart=Stopwatch.GetTimestamp();
    private int _unconnectedCount;
    private const int MaxUnconnectedRepliesPerSecond=32;
    private Guid _nonce;
    private readonly Guid _serverIdentity=Guid.NewGuid();
    private uint _nextId;
    private bool _started,_disposed,_overflow;
    private long _lastPump,_connectingAt;
    private NetPeer _connecting;
    public bool IsRunning=>_manager.IsRunning;
    public int LocalPort=>_manager.LocalPort;
    public IPAddress BindAddress=>_options.BindAddress;
    public int QueuedEventCount=>_events.Count;
    public int ConnectedCount {get;private set;}
    public Guid ServerIdentity {get;private set;}
    public Func<ReadOnlyMemory<byte>, byte[]> UnconnectedHandler { get; set; }

    protected NetworkEndpoint(bool server,NetworkOptions options)
    {
        options.Validate();_server=server;_options=options;
        var listener=new EventBasedNetListener();
        _manager=new NetManager(listener){ChannelsCount=3,IPv6Enabled=false,AutoRecycle=true,
            MaxPacketPerManualReceive=options.PacketsPerPump,MaxFragmentsCount=1,MtuOverride=1200,
            DisconnectTimeout=30000,ReconnectDelay=500,MaxConnectAttempts=10,
            UnconnectedMessagesEnabled=server,BroadcastReceiveEnabled=server};
        listener.ConnectionRequestEvent+=Request;
        listener.PeerConnectedEvent+=Connected;
        listener.PeerDisconnectedEvent+=(peer,info)=>{
            if(_sessions.Remove(peer.Id,out var session))
            {if(session.Id!=0)_sessionsById.Remove(session.Id);if(session.Ready)ConnectedCount--;Emit(new(NetworkEventKind.Disconnected,session.Id,info.Reason.ToString()));}
            else if(ReferenceEquals(_connecting,peer))Emit(new(NetworkEventKind.Disconnected,0,info.Reason.ToString()));
            if(ReferenceEquals(_connecting,peer))_connecting=null;
        };
        listener.NetworkReceiveEvent+=Receive;
        listener.NetworkReceiveUnconnectedEvent+=(remote,reader,_)=>{
            var handler=UnconnectedHandler;
            if(handler==null)return;
            long now=Stopwatch.GetTimestamp();
            if(Stopwatch.GetElapsedTime(_unconnectedWindowStart,now).TotalSeconds>=1.0){_unconnectedWindowStart=now;_unconnectedCount=0;}
            if(++_unconnectedCount>MaxUnconnectedRepliesPerSecond)return;
            var reply=handler(reader.GetRemainingBytesSpan().ToArray());
            if(reply is { Length: > 0 and <= NetworkProtocol.MaximumPacketBytes })
                _manager.SendUnconnectedMessage(reply,remote);
        };
        listener.NetworkErrorEvent+=(endpoint,error)=>Emit(new(NetworkEventKind.Error,0,error.ToString()));
    }
    private void Check()
    {
        if(Environment.CurrentManagedThreadId!=_owner)throw new InvalidOperationException("Networking belongs to its creating thread.");
        ObjectDisposedException.ThrowIf(_disposed,this);
    }
    public void Start()
    {
        Check();if(_started)throw new InvalidOperationException("Create a new endpoint to restart networking.");
        _started=true;
        if(!_manager.StartInManualMode(_options.BindAddress,IPAddress.IPv6Any,_options.Port))
        {_manager.Stop();throw new InvalidOperationException("Could not bind the UDP socket.");}
        _lastPump=Stopwatch.GetTimestamp();
        if(_server)ServerIdentity=_serverIdentity;
    }
    protected void ConnectTo(IPEndPoint endpoint)
    {
        Check();
        if(!IsRunning||_server||_connecting!=null||_sessions.Count!=0)throw new InvalidOperationException("Client must be started and disconnected before connecting.");
        if(endpoint==null||endpoint.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork||endpoint.Port<=0)throw new ArgumentException("Use a resolved IPv4 endpoint and valid port.");
        _connectingAt=Stopwatch.GetTimestamp();
        _nonce=Guid.NewGuid();
        _connecting=_manager.Connect(endpoint,NetworkProtocol.Encode(MessageType.Hello,_nonce.ToByteArray()));
    }
    private void Request(ConnectionRequest request)
    {
        if(!_server||_overflow||_nextId==uint.MaxValue||_manager.ConnectedPeersCount>=_options.MaximumClients
            ||!NetworkProtocol.TryDecode(request.Data.GetRemainingBytesSpan(),out var hello)||hello.Type!=MessageType.Hello)
        {request.Reject();return;}
        var peer=request.Accept();if(peer==null)return;
        var session=new Session(peer,++_nextId,_options.PacketsPerSecond);
        session.Welcome=new byte[36];hello.Payload.Span.CopyTo(session.Welcome);
        _serverIdentity.TryWriteBytes(session.Welcome.AsSpan(16));BinaryPrimitives.WriteUInt32LittleEndian(session.Welcome.AsSpan(32),session.Id);
        _sessions.Add(peer.Id,session);
        _sessionsById[session.Id]=session;
        // Accept raises PeerConnected synchronously in manual mode; the session
        // must exist before the welcome is sent, rather than in that callback.
        SendInternal(peer,MessageType.Welcome,session.Welcome);
    }
    private void Connected(NetPeer peer)
    {
        if(_server)return;
        _sessions.Add(peer.Id,new(peer,0,_options.PacketsPerSecond));
    }
    private void Receive(NetPeer peer,NetPacketReader reader,byte channel,DeliveryMethod delivery)
    {
        if(!_sessions.TryGetValue(peer.Id,out var session))return;
        Refill(session);
        if(--session.ReceiveBudget<0||!NetworkProtocol.TryDecode(reader.GetRemainingBytesSpan(),out var packet)
            ||!NetworkProtocol.MaySend(packet.Type,!_server)||NetworkProtocol.Route(packet.Type)!=new MessageRoute(channel,delivery))
        {Drop(session,"Malformed packet, wrong channel, or receive rate exceeded.");return;}
        if(!session.Ready)
        {
            if(_server&&packet.Type==MessageType.Acknowledge&&packet.Payload.Span.SequenceEqual(session.Welcome))
            {session.Ready=true;ConnectedCount++;Emit(new(NetworkEventKind.Connected,session.Id));return;}
            if(!_server&&packet.Type==MessageType.Welcome&&packet.Payload.Span.Slice(0,16).SequenceEqual(_nonce.ToByteArray())
                &&BinaryPrimitives.ReadUInt32LittleEndian(packet.Payload.Span.Slice(32))!=0)
            {
                ServerIdentity=new(packet.Payload.Span.Slice(16,16));
                var ready=new Session(peer,BinaryPrimitives.ReadUInt32LittleEndian(packet.Payload.Span.Slice(32)),_options.PacketsPerSecond){Ready=true};
                if(session.Id!=0)_sessionsById.Remove(session.Id);
                _sessions[peer.Id]=ready;_sessionsById[ready.Id]=ready;ConnectedCount++;
                SendInternal(peer,MessageType.Acknowledge,packet.Payload.Span);Emit(new(NetworkEventKind.Connected,ready.Id));return;
            }
            // Unreliable/sequenced traffic can overtake the ordered acknowledgement; never process it before admission.
            if(_server&&packet.Type is MessageType.DiagnosticUnreliable or MessageType.PlayerInput)return;
            Drop(session,"Invalid handshake.");return;
        }
        if(!NetworkProtocol.Implemented(packet.Type)){Drop(session,"Unexpected or reserved message.");return;}
        Emit(new(NetworkEventKind.Message,session.Id,Packet:packet));
    }
    private void SendInternal(NetPeer peer,MessageType type,ReadOnlySpan<byte> payload)
    {var route=NetworkProtocol.Route(type);peer.Send(NetworkProtocol.Encode(type,payload),route.Channel,route.Delivery);}
    private void Refill(Session session)
    {
        long now=Stopwatch.GetTimestamp();double tokens=Stopwatch.GetElapsedTime(session.RateAt,now).TotalSeconds*_options.PacketsPerSecond;
        session.ReceiveBudget=Math.Min(_options.PacketsPerSecond,session.ReceiveBudget+tokens);
        session.SendBudget=Math.Min(_options.PacketsPerSecond,session.SendBudget+tokens);session.RateAt=now;
    }
    public bool Send(uint connectionId,MessageType type,ReadOnlySpan<byte> payload)
    {
        Check();
        if(!NetworkProtocol.Implemented(type)||!NetworkProtocol.MaySend(type,_server))
            throw new ArgumentException("Message type is not implemented or not permitted for this endpoint direction.");
        // Validate even when the requested connection no longer exists.
        var bytes=NetworkProtocol.Encode(type,payload);var route=NetworkProtocol.Route(type);
        if(_sessionsById.TryGetValue(connectionId,out var session)&&session.Ready)
        {
            Refill(session);if(session.SendBudget<1)return false;session.SendBudget--;
            session.Peer.Send(bytes,route.Channel,route.Delivery);return true;
        }
        return false;
    }
    public void Disconnect(uint connectionId)
    {Check();if(_sessionsById.TryGetValue(connectionId,out var session))_manager.DisconnectPeer(session.Peer);}
    private void Drop(Session session,string detail)
    {
        _sessions.Remove(session.Peer.Id);if(session.Id!=0)_sessionsById.Remove(session.Id);if(session.Ready)ConnectedCount--;
        if(ReferenceEquals(_connecting,session.Peer))_connecting=null;
        _manager.DisconnectPeerForce(session.Peer);Emit(new(NetworkEventKind.Disconnected,session.Id,detail));
    }
    private void Emit(NetworkEvent value)
    {if(_events.Count<_options.MaximumQueuedEvents)_events.Enqueue(value);else _overflow=true;}
    public bool TryDequeue(out NetworkEvent value){Check();return _events.TryDequeue(out value);}
    public void Pump()
    {
        Check();if(!IsRunning)return;
        long now=Stopwatch.GetTimestamp();float milliseconds=(float)Math.Min(100,Stopwatch.GetElapsedTime(_lastPump,now).TotalMilliseconds);_lastPump=now;
        _manager.PollEvents();_manager.ManualUpdate(milliseconds);
        // At most MaximumClients entries; no world/chunk scans and no worker callbacks.
        _expired.Clear();foreach(var session in _sessions.Values)
            if(!session.Ready&&Stopwatch.GetElapsedTime(session.Started,now).TotalMilliseconds>_options.HandshakeTimeoutMilliseconds)
                _expired.Add(session);
        foreach(var session in _expired)Drop(session,"Handshake timed out.");
        if(_connecting!=null&&_sessions.Count==0&&Stopwatch.GetElapsedTime(_connectingAt,now).TotalMilliseconds>_options.HandshakeTimeoutMilliseconds)
        {var pending=_connecting;_connecting=null;_manager.DisconnectPeerForce(pending);Emit(new(NetworkEventKind.Disconnected,0,"Connection timed out."));}
        if(_overflow){Stop();_events.Clear();_events.Enqueue(new(NetworkEventKind.Overflow,0,"Event queue full; endpoint stopped."));}
    }
    public void Stop()
    {
        Check();if(!IsRunning)return;
        _manager.Stop();
        foreach(var session in _sessions.Values)Emit(new(NetworkEventKind.Disconnected,session.Id,"Endpoint stopped."));
        _sessions.Clear();_sessionsById.Clear();_connecting=null;ConnectedCount=0;
    }
    public void Dispose()
    {if(_disposed)return;Check();Stop();_events.Clear();_disposed=true;GC.SuppressFinalize(this);}
}
