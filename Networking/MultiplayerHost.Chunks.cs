using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

public sealed partial class MultiplayerHost
{
    private const int MaximumChunkRetries = 3;

    public void FillChunkCenters(ChunkAddress hostCenter, List<ChunkAddress> output)
    {
        output.Clear();
        output.Add(hostCenter);
        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined || peer.Player == null) continue;
            var center = peer.ChunkCenter;
            if (!output.Contains(center)) output.Add(center);
        }
    }

    private void HandleChunkRequest(RemotePlayerSession peer, ChunkRequestPacket req)
    {
        if (req.Action == ChunkRequestAction.Subscribe)
        {
            var center = peer.ChunkCenter;
            long dx = req.Address.X - center.X, dz = req.Address.Z - center.Z;
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) > MaximumSubscribeDistanceChunks)
                return;
            if (!peer.SubscribedChunks.Contains(req.Address) && peer.SubscribedChunks.Count >= MaximumSubscribedChunks)
            {
                ChunkAddress farthest = default;
                double bestDist = -1;
                foreach (var existing in peer.SubscribedChunks)
                {
                    double edx = (double)existing.X - center.X, edz = (double)existing.Z - center.Z;
                    double d = edx * edx + edz * edz;
                    if (d > bestDist) { bestDist = d; farthest = existing; }
                }
                if (bestDist >= 0)
                {
                    peer.SubscribedChunks.Remove(farthest);
                    peer.SentChunks.Remove(farthest);
                    peer.FailedChunks.Remove(farthest);
                    peer.ChunkRetries.Remove(farthest);
                }
            }
            peer.SubscribedChunks.Add(req.Address);
        }
        else
        {
            peer.SubscribedChunks.Remove(req.Address);
            peer.SentChunks.Remove(req.Address);
            peer.FailedChunks.Remove(req.Address);
            peer.ChunkRetries.Remove(req.Address);
        }
    }

    private void PumpChunkTransfers(World world)
    {
        for (int i = _chunkJobs.Count - 1; i >= 0; i--)
        {
            var job = _chunkJobs[i];
            if (!job.Task.IsCompleted) continue;
            _chunkJobs.RemoveAt(i);
            if (!_peers.TryGetValue(job.PeerId, out var peer) || !peer.Joined || !peer.SubscribedChunks.Contains(job.Address))
                continue;
            if (!job.Task.IsCompletedSuccessfully)
            {
                byte retries = peer.ChunkRetries.TryGetValue(job.Address, out byte count) ? (byte)(count + 1) : (byte)1;
                peer.ChunkRetries[job.Address] = retries;
                if (retries >= MaximumChunkRetries) peer.FailedChunks.Add(job.Address);
                continue;
            }
            peer.ChunkRetries.Remove(job.Address);
            foreach (byte[] slice in job.Task.Result) peer.PendingSlices.Enqueue((job.Address, slice));
            peer.SentChunks.Add(job.Address);
            SendChunkSigns(world, peer, job.Address);
        }

        if (_chunkJobs.Count < 4)
        {
            foreach (var peer in _peers.Values)
            {
                if (!peer.Joined || peer.PendingSlices.Count > 128) continue;
                _chunkOrderScratch.Clear();
                foreach (var address in peer.SubscribedChunks)
                {
                    if (peer.SentChunks.Contains(address) || peer.FailedChunks.Contains(address) || IsCompressing(peer.ConnectionId, address)) continue;
                    if (!world.TryGetChunkAt(address.BlockX, address.BlockZ, out _)) continue;
                    _chunkOrderScratch.Add(address);
                }
                if (_chunkOrderScratch.Count == 0) continue;
                var center = peer.ChunkCenter;
                _chunkOrderScratch.Sort((a, b) =>
                {
                    double adx = (double)a.X - center.X, adz = (double)a.Z - center.Z;
                    double bdx = (double)b.X - center.X, bdz = (double)b.Z - center.Z;
                    return (adx * adx + adz * adz).CompareTo(bdx * bdx + bdz * bdz);
                });
                foreach (var address in _chunkOrderScratch)
                {
                    if (_chunkJobs.Count >= 4) break;
                    if (!world.TryGetChunkAt(address.BlockX, address.BlockZ, out var chunk)) continue;
                    var snapshot = chunk.Storage.CloneReadOnly();
                    uint transferId = ++_nextTransferId;
                    var addr = address;
                    var task = Task.Run(() =>
                    {
                        var (compressed, rawLen) = ChunkWireCodec.Compress(snapshot);
                        return ChunkWireCodec.Slice(transferId, addr, compressed, rawLen);
                    });
                    _chunkJobs.Add((peer.ConnectionId, addr, task));
                }
                if (_chunkJobs.Count >= 4) break;
            }
        }

        foreach (var peer in _peers.Values)
        {
            if (!peer.Joined) continue;
            int budget = MaximumSlicesPerPeerPerUpdate;
            while (budget > 0 && peer.PendingSlices.TryPeek(out var next))
            {
                if (!peer.SubscribedChunks.Contains(next.Address))
                {
                    peer.PendingSlices.Dequeue();
                    continue;
                }
                if (!_server.Send(peer.ConnectionId, MessageType.ChunkData, next.Data)) break;
                peer.PendingSlices.Dequeue();
                budget--;
            }
        }
    }

    private bool IsCompressing(uint peerId, ChunkAddress address)
    {
        for (int i = 0; i < _chunkJobs.Count; i++)
            if (_chunkJobs[i].PeerId == peerId && _chunkJobs[i].Address == address) return true;
        return false;
    }
}
