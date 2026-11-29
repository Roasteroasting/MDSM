# Networking foundation

MDSM references the exact stable NuGet release **LiteNetLib 2.1.5**, resolved on
2026-11-28. This directory implements transport and a diagnostic protocol only.
No game/session constructor starts networking, and there are no multiplayer menus,
remote players, shared worlds or changes to singleplayer simulation or saves.

## Components and ownership

- `NetworkClient` connects to one resolved IPv4 `IPEndPoint`. Use asynchronous DNS
  outside the frame loop if a future menu accepts hostnames.
- `ListenServer` accepts multiple clients. It hosts transport, not a `World` yet.
  A future listen host should use a local client through the same protocol and
  authorization checks as remote players.
- `NetworkEndpoint` owns LiteNetLib, admission state, timeouts, rate limits and a
  bounded event queue. Each endpoint belongs to its creating thread. Construct,
  start, pump, send, dequeue, disconnect and dispose on that thread. Cross-thread
  operations throw; generation/mesh workers must never call the endpoint.
- `NetworkOptions` configures bind address, UDP port and limits. Default server
  port: **26950**; clients use ephemeral port 0. Server port 0 is useful in tests.
  Binding defaults to IPv4 loopback; explicitly use an appropriate local address
  or `IPAddress.Any` when LAN hosting is implemented. IPv6 is not implemented.
- `NetworkProtocol` owns stable message IDs, little-endian encoding, versioning,
  permitted directions, channel selection and validation. Do not use reflection
  serialization or deserialize network bytes into existing world/save objects.

Creating an endpoint opens no socket or worker. `Start()` explicitly binds UDP in
LiteNetLib's manual mode, with **no receive/update background threads**. `Pump()`
polls available datagrams and advances transport timers; there is no connection
wait, synchronous DNS, world work or user callback in it. Default budget is 64
datagrams per pump. Native socket operations are not a hard real-time guarantee;
measure frame cost when integrating actual world traffic. Transport update time
is capped at 100 ms per pump after stalls, while handshake deadlines use monotonic
wall time. Call regularly rather than catching up in an unbounded loop.

`TryDequeue` returns owned events/payloads, not LiteNetLib reader memory. A future
session adapter should consume a bounded number at the simulation boundary, then
validate and schedule commands. Do not execute world changes from a networking
callback or hand live `World` objects to generation/network workers. If networking
later moves to a dedicated thread, create the endpoint there and add bounded
command/event channels across the ownership boundary.

## Opt-in use

```csharp
using var server = new ListenServer(new NetworkOptions { Port = 0 });
using var client = new NetworkClient();
server.Start();
client.Start();
client.Connect(new IPEndPoint(IPAddress.Loopback, server.LocalPort));

// Call once per future host update; never busy-wait inside rendering.
server.Pump();
client.Pump();
for (int budget = 64; budget > 0 && client.TryDequeue(out var e); budget--)
{
    // Connected supplies ConnectionId; Message supplies a validated owned packet.
    // Only diagnostic messages currently have application payload schemas.
}
```

`Send(connectionId, type, payload)` returns false for a missing/not-ready peer or
exhausted send-rate budget. Bound/retry reliable application commands explicitly;
do not silently discard them. Unreliable state may be replaced by the newest
sample. Invalid local payloads/types throw before touching transport. `Disconnect`
initiates a graceful peer disconnect; keep pumping both sides to observe it.
`Stop` closes sockets and emits local disconnections; `Dispose` stops and clears
queued events. Dispose is idempotent. Endpoints are single-start objects; create a
new instance after stopping. A live client may reconnect after disconnection.

## Handshake and packet format

1. Connection request: `Hello`, carrying a fresh 16-byte client nonce. Server
   checks exact envelope, protocol version and peer limit before accepting.
2. Server sends `Welcome`: echoed nonce (16 bytes), server-session GUID (16), and
   server-assigned connection ID (uint32). Client validates it, sends the same
   payload as `Acknowledge`, and reports Connected.
3. Server validates the acknowledgement before reporting Connected or accepting
   application messages. Reliable client diagnostics use the same ordered channel
   as the acknowledgement. Unreliable diagnostics overtaking admission are ignored.

IDs are monotonic within the server endpoint lifetime, not reused LiteNetLib peer
IDs. The server-session GUID distinguishes server lifetimes; it is **not** a saved
world ID or an authenticated identity. Pending handshakes expire after five seconds
by default. Connection failures/disconnections are queued as events; incompatible
connection requests are rejected by transport without allocating application state.

Envelope: magic uint32 `0x4D53444D`, protocol uint16 **1**, message-type byte,
reserved byte **0**, payload-size uint16, then exactly that many payload bytes.
Maximum complete message: **1,024 bytes**, including the 10-byte envelope. There
are no trailing bytes or variable-length allocations based on untrusted lengths.
Hello/Welcome/Acknowledge have fixed sizes; diagnostics contain bounded opaque
bytes. Any future schema or wire-ID change must review/bump the protocol version.

Wrong magic/version/type/size, wrong direction/channel/delivery, repeated
handshakes or invalid acknowledgements disconnect a peer. Future gameplay and
discovery message IDs are reserved and rejected until explicit schemas exist.
Receive and send rates default to 128 packets/second/peer with a one-second burst.
Maximum clients defaults to 16 and cannot exceed 64. The application event queue
defaults to 256 events; overflow stops the endpoint and replaces the queue with a
single Overflow event instead of silently losing reliable commands. Drain it every
update. LiteNetLib fragmentation is limited to one fragment, with MTU override
1,200; bulk data must be split and budgeted at the application level.

This is compatibility/admission validation, **not authentication or encryption**.
The nonce only correlates a handshake; it is not a secret. Before enabling public
multiplayer, design authentication, permissions, abuse controls and transport
security for that scope. No UPnP, NAT traversal, broadcast listener or discovery
service is enabled here.

## Delivery plan and multiplayer extension

| Message | Direction | Channel / delivery |
| --- | --- | --- |
| Hello, Acknowledge | Client to server | 0 / reliable ordered |
| Welcome | Server to client | 0 / reliable ordered |
| DiagnosticReliable | Either | 0 / reliable ordered |
| DiagnosticUnreliable | Either | 0 / unreliable |
| PlayerInput (reserved) | Client to server | 1 / sequenced |
| InteractionRequest, ChunkRequest (reserved) | Client to server | 0 / reliable ordered |
| WorldState, EntityLifecycle (reserved) | Server to client | 0 / reliable ordered |
| EntityState (reserved) | Server to client | 1 / sequenced |
| ChunkData (reserved) | Server to client | 2 / reliable unordered |
| DiscoveryQuery / DiscoveryReply (reserved) | Client to server / server to client | Unconnected UDP, unreliable (future) |

The future authoritative server owns simulation, inventories, entity identities,
terrain edits and persistence. Clients send tick/sequence-stamped inputs and
interaction requests, never authoritative positions, inventory contents or block
edits. Validate reach, permissions, inventory and simulation rules on the server;
do not trust a protocol-valid packet as an authorized gameplay action.

Future input/state schemas need sequence/tick numbers, stale-sample rejection and
redundant recent inputs to tolerate UDP loss. Critical lifecycle/events remain
reliable. There is no ordering guarantee between channels: world/entity epochs,
revisions and dependencies must be explicit in payloads.

For Infinite streaming, retain absolute long chunk coordinates and double-precision
positions. Add bounded per-peer interest windows, requests, transfer IDs, revision
checks, small chunk slices, transfer byte/count quotas and cancellation. Separate
chunk delivery avoids head-of-line blocking control traffic. Only publish completed
generation results on the authoritative owner's thread, discard stale completions,
and apply received validated snapshots through the client's existing chunk
lifecycle. Do not perform compression or terrain generation in `Pump()`.

The server should retain exclusive save ownership and persist world/entity state,
not transport peer IDs, queued packets or transient connections. Use a distinct
persistent world identity. Discovery will use a separate bounded, opt-in request/
reply schema to find server endpoints; direct IP already uses the same Connect
path. None of these gameplay, discovery or persistence adapters are implemented.

## Verification

`dotnet run --no-build -- --network-test` runs codec/fuzz checks and real loopback
UDP checks without a graphics device, external service or fixed port. It covers
multiple clients, protocol rejection, handshake timeout/forgery, channel and rate
violations, queue overflow, reliable ordering, unreliable messages, replies, fresh
connection IDs on reconnect, thread ownership, clean disconnect and port reuse
after disposal. The checks also run in `--self-test`. Normal launch does not
instantiate any networking component.
