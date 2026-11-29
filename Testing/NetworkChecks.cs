using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using LiteNetLib;
using MDSM.Networking;

namespace MDSM.Testing;

internal static class NetworkChecks
{
    internal static readonly (string Name,Action Check)[] All={
        ("Network packet validation, bounds, reserved schemas and delivery routes",Codec),
        ("Opt-in localhost server/client handshakes, multiple peers, messages and clean disposal",Loopback),
        ("Network incompatible requests, forged handshake, rate/queue bounds and resource cleanup",Rejection)};
    internal static int Run(){try{foreach(var t in All){t.Check();Console.WriteLine("PASS: "+t.Name);}return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
    private static void C(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    private static void Wait(Func<bool> done,params NetworkEndpoint[] endpoints)
    {
        var timer=Stopwatch.StartNew();
        while(!done()){
            foreach(var endpoint in endpoints)endpoint.Pump();
            if(timer.Elapsed.TotalSeconds>8)throw new TimeoutException("Localhost networking stalled.");Thread.Sleep(2);
        }
    }
    private static List<NetworkEvent> Drain(NetworkEndpoint endpoint)
    {var events=new List<NetworkEvent>();while(endpoint.TryDequeue(out var e))events.Add(e);return events;}
    private static void Codec()
    {
        var bytes=NetworkProtocol.Encode(MessageType.DiagnosticReliable,new byte[]{1,2,3});
        C(NetworkProtocol.TryDecode(bytes,out var packet)&&packet.Payload.Span.SequenceEqual(new byte[]{1,2,3}),"Round trip failed");
        bytes[^1]=9;C(packet.Payload.Span[2]==3,"Decoded payload retained transport memory");
        for(int i=0;i<NetworkProtocol.HeaderBytes;i++){
            var corrupt=NetworkProtocol.Encode(MessageType.DiagnosticReliable,new byte[]{1});corrupt[i]^=0xff;
            C(!NetworkProtocol.TryDecode(corrupt,out _),"Corrupt header accepted at "+i);
        }
        C(!NetworkProtocol.TryDecode(new byte[NetworkProtocol.MaximumPacketBytes+1],out _),"Oversize accepted");
        C(!NetworkProtocol.TryDecode(bytes.AsSpan(0,bytes.Length-1),out _),"Truncation accepted");
        C(NetworkProtocol.TryDecode(NetworkProtocol.Encode(MessageType.DiagnosticReliable,new byte[NetworkProtocol.MaximumPayloadBytes]),out _),"Maximum legal packet failed");
        bool rejected=false;try{NetworkProtocol.Encode(MessageType.ChunkData,new byte[1]);}catch(ArgumentException){rejected=true;}C(rejected,"Future schema activated accidentally");
        C(NetworkProtocol.Route(MessageType.PlayerInput).Delivery==DeliveryMethod.Sequenced&&NetworkProtocol.Route(MessageType.ChunkData).Channel==2,"Channel plan changed");
        C(!NetworkProtocol.MaySend(MessageType.PlayerInput,true)&&!NetworkProtocol.MaySend(MessageType.WorldState,false)
            &&NetworkProtocol.MaySend(MessageType.ChunkRequest,false)&&NetworkProtocol.MaySend(MessageType.ChunkData,true),"Server authority direction changed");
        var random=new Random(173);for(int i=0;i<2000;i++){var junk=new byte[random.Next(0,1100)];random.NextBytes(junk);NetworkProtocol.TryDecode(junk,out _);}
    }
    private static void Loopback()
    {
        using var server=new ListenServer(new(){Port=0});using var client=new NetworkClient();using var second=new NetworkClient();
        C(!server.IsRunning&&!client.IsRunning,"Constructor started a service");
        server.Start();client.Start();second.Start();int port=server.LocalPort,clientPort=client.LocalPort;
        client.Connect(new(IPAddress.Loopback,port));second.Connect(new(IPAddress.Loopback,port));
        Wait(()=>server.ConnectedCount==2&&client.ConnectedCount==1&&second.ConnectedCount==1,server,client,second);
        var connections=Drain(server);C(connections.Count==2&&connections.TrueForAll(e=>e.Kind==NetworkEventKind.Connected),"Duplicate handshake events");
        uint id=Drain(client)[0].ConnectionId,other=Drain(second)[0].ConnectionId;
        C(id!=other&&id!=0&&client.ServerIdentity==second.ServerIdentity&&client.ServerIdentity==server.ServerIdentity&&client.ServerIdentity!=Guid.Empty,"Session identity failed");
        foreach(var type in new[]{MessageType.DiagnosticReliable,MessageType.DiagnosticUnreliable})
        {
            C(client.Send(id,type,new byte[]{7,8,9}),"Send failed");
            Wait(()=>server.QueuedEventCount>0,server,client,second);var received=Drain(server);
            C(received.Count==1&&received[0].ConnectionId==id&&received[0].Packet.Type==type&&received[0].Packet.Payload.Span.SequenceEqual(new byte[]{7,8,9}),"Wrong routed message");
            C(server.Send(id,type,received[0].Packet.Payload.Span),"Reply failed");Wait(()=>client.QueuedEventCount>0,server,client,second);
            C(Drain(client)[0].Packet.Payload.Span.SequenceEqual(new byte[]{7,8,9})&&second.QueuedEventCount==0,"Reply leaked to another player");
        }
        var ordered=new List<byte>();for(byte i=0;i<6;i++)C(client.Send(id,MessageType.DiagnosticReliable,new[]{i}),"Ordered send failed");
        Wait(()=>{foreach(var e in Drain(server))if(e.Kind==NetworkEventKind.Message)ordered.Add(e.Packet.Payload.Span[0]);return ordered.Count==6;},server,client,second);
        for(int i=0;i<6;i++)C(ordered[i]==i,"Reliable order changed");
        client.Disconnect(id);Wait(()=>server.ConnectedCount==1&&client.ConnectedCount==0,server,client,second);
        C(Drain(server).Exists(e=>e.Kind==NetworkEventKind.Disconnected&&e.ConnectionId==id),"Disconnect missing");
        Drain(client);
        client.Connect(new(IPAddress.Loopback,port));Wait(()=>client.ConnectedCount==1&&server.ConnectedCount==2,server,client,second);
        C(Drain(client)[0].ConnectionId!=id,"Reconnected peer reused application identity");
        Exception threadError=null;var thread=new Thread(()=>{try{client.Pump();}catch(Exception e){threadError=e;}});thread.Start();thread.Join();
        C(threadError is InvalidOperationException,"Cross-thread access permitted");
        client.Dispose();client.Dispose();second.Stop();server.Stop();C(!client.IsRunning&&!server.IsRunning,"Socket remained active");
        using var socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);socket.Bind(new IPEndPoint(IPAddress.Loopback,port));
        using var clientSocket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);clientSocket.Bind(new IPEndPoint(IPAddress.Loopback,clientPort));
    }
    private static void Rejection()
    {
        using(var idleSocket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp))
        using(var pending=new NetworkClient(new(){Port=0,HandshakeTimeoutMilliseconds=150}))
        {
            idleSocket.Bind(new IPEndPoint(IPAddress.Loopback,0));pending.Start();pending.Connect((IPEndPoint)idleSocket.LocalEndPoint);
            Wait(()=>pending.QueuedEventCount>0,pending);var timedOut=Drain(pending);
            C(timedOut.Count==1&&timedOut[0].Kind==NetworkEventKind.Disconnected&&pending.ConnectedCount==0,"Pending connection timeout emitted duplicate events");
        }
        BadPeer("Invalid handshake.",true,false,false);
        BadPeer("Malformed packet",false,true,false);
        BadPeer("Malformed packet",false,false,true);
        using var server=new ListenServer(new(){Port=0,MaximumClients=1,MaximumQueuedEvents=8,PacketsPerSecond=16,HandshakeTimeoutMilliseconds=150});server.Start();
        var listener=new EventBasedNetListener();using var raw=new RawPeer(listener);raw.Manager.StartInManualMode(IPAddress.Loopback,IPAddress.IPv6Any,0);
        bool disconnected=false;listener.PeerDisconnectedEvent+=(_,_)=>disconnected=true;
        var hello=NetworkProtocol.Encode(MessageType.Hello,Guid.NewGuid().ToByteArray());hello[4]++;
        raw.Manager.Connect(new IPEndPoint(IPAddress.Loopback,server.LocalPort),hello);
        var timer=Stopwatch.StartNew();while(!disconnected&&timer.Elapsed.TotalSeconds<5){server.Pump();raw.Pump();Thread.Sleep(2);}
        C(disconnected&&server.ConnectedCount==0,"Incompatible client admitted");
        // A transport connection without the application acknowledgement expires.
        raw.Manager.Connect(new IPEndPoint(IPAddress.Loopback,server.LocalPort),NetworkProtocol.Encode(MessageType.Hello,Guid.NewGuid().ToByteArray()));
        Wait(()=>server.QueuedEventCount>0,server);C(Drain(server).Exists(e=>e.Detail=="Handshake timed out."),"Unacknowledged peer retained");
        using var client=new NetworkClient();client.Start();client.Connect(new(IPAddress.Loopback,server.LocalPort));
        Wait(()=>client.ConnectedCount==1&&server.ConnectedCount==1,server,client);uint id=Drain(client)[0].ConnectionId;Drain(server);
        using var extra=new NetworkClient();extra.Start();extra.Connect(new(IPAddress.Loopback,server.LocalPort));
        Wait(()=>extra.QueuedEventCount>0,server,client,extra);C(extra.ConnectedCount==0&&server.ConnectedCount==1,"Server peer limit bypassed");
        for(int i=0;i<16;i++)client.Send(id,MessageType.DiagnosticReliable,new byte[]{1});
        Wait(()=>!server.IsRunning,server,client);var events=Drain(server);
        C(events.Count==1&&events[0].Kind==NetworkEventKind.Overflow&&server.QueuedEventCount==0,"Event queue did not stop safely at its limit");
    }
    private static void BadPeer(string expected,bool forge,bool wrongChannel,bool flood)
    {
        using var server=new ListenServer(new(){Port=0,PacketsPerSecond=16});server.Start();
        var listener=new EventBasedNetListener();using var raw=new RawPeer(listener);
        raw.Manager.ChannelsCount=3;raw.Manager.StartInManualMode(IPAddress.Loopback,IPAddress.IPv6Any,0);
        listener.NetworkReceiveEvent+=(peer,reader,_,_)=>{
            if(!NetworkProtocol.TryDecode(reader.GetRemainingBytesSpan(),out var welcome))return;
            var ack=welcome.Payload.ToArray();if(forge)ack[0]^=1;
            peer.Send(NetworkProtocol.Encode(MessageType.Acknowledge,ack),0,DeliveryMethod.ReliableOrdered);
            if(wrongChannel)peer.Send(NetworkProtocol.Encode(MessageType.DiagnosticReliable,new byte[]{1}),1,DeliveryMethod.ReliableOrdered);
            if(flood)for(int i=0;i<80;i++)peer.Send(NetworkProtocol.Encode(MessageType.DiagnosticUnreliable,new byte[]{1}),0,DeliveryMethod.Unreliable);
        };
        raw.Manager.Connect(new IPEndPoint(IPAddress.Loopback,server.LocalPort),NetworkProtocol.Encode(MessageType.Hello,Guid.NewGuid().ToByteArray()));
        bool rejected=false;var timer=Stopwatch.StartNew();
        while(!rejected&&timer.Elapsed.TotalSeconds<5){
            raw.Pump();server.Pump();foreach(var e in Drain(server))if(e.Kind==NetworkEventKind.Disconnected&&e.Detail.StartsWith(expected,StringComparison.Ordinal))rejected=true;
            Thread.Sleep(2);
        }
        C(rejected&&server.ConnectedCount==0,"Malformed/rate-limited peer remained admitted");
    }
    private sealed class RawPeer(EventBasedNetListener listener):IDisposable
    {
        internal readonly NetManager Manager=new(listener){IPv6Enabled=false,AutoRecycle=true};
        internal void Pump(){Manager.PollEvents();Manager.ManualUpdate(2);}
        public void Dispose()=>Manager.Stop();
    }
}
