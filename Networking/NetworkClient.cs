using System.Net;

namespace MDSM.Networking;

public sealed class NetworkClient : NetworkEndpoint
{
    public NetworkClient(NetworkOptions options=null):base(false,options??new NetworkOptions{Port=0}){}
    // Resolve hostnames outside the render loop, then pass an endpoint here.
    public void Connect(IPEndPoint server)=>ConnectTo(server);
}

/// <summary>Hosts transport only. A future host connects its local client through
/// the same input/request protocol as remote players; this class never owns a World yet.</summary>
public sealed class ListenServer : NetworkEndpoint
{
    public ListenServer(NetworkOptions options=null):base(true,options??new NetworkOptions{}){}
}
