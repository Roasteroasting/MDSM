using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Rendering;

public sealed partial class WorldRenderer
{
    private readonly List<StreamedMeshJob> _jobs=new(4);
    private readonly ConcurrentBag<ChunkMeshBuilder> _builderPool=new();
    private ChunkMeshBuilder RentBuilder()=>_builderPool.TryTake(out var builder)?builder:new ChunkMeshBuilder();
    private void ReturnBuilder(ChunkMeshBuilder builder)
    {
        if (builder == null) return;
        builder.Clear();
        if (_builderPool.Count < 4) _builderPool.Add(builder);
    }
    private void ApplyChunkTransform(ChunkMesh mesh,in Matrix viewProjection,EffectPass pass)
    {
        // Subtract Int64 origins before float conversion, independently for every section/chunk.
        float ox = mesh.OriginX - _world.OriginX;
        float oz = mesh.OriginZ - _world.OriginZ;
        Matrix translation=Matrix.CreateTranslation(ox,0,oz);
        _viewProjectionParam.SetValue(translation*viewProjection);
        _chunkOffsetParam?.SetValue(new Vector3(ox,0,oz));
        pass.Apply();
    }
    private void EnsureSlotCapacity(int capacity)
    {
        if (capacity <= _meshes.Length) return;
        Array.Resize(ref _meshes, capacity);
        Array.Resize(ref _visible, capacity);
        _water.EnsureSlotCapacity(capacity);
    }
    private void DrainPendingJobs()
    {
        for (int i = _jobs.Count - 1; i >= 0; i--)
        {
            var job = _jobs[i];
            try
            {
                var result = job.Task.GetAwaiter().GetResult();
                ReturnBuilder(result.Terrain);
            }
            catch (Exception) { }
        }
        _jobs.Clear();
    }

    private void PrepareStreamed(Camera camera,int budget,bool initial)
    {
        PrepareUnifiedSections(camera, budget, initial);
    }
    private bool AllWantedNeighborsLoaded(Chunk chunk,MDSM.Worlds.Streaming.StreamingChunks lifecycle)
    {
        long cx=chunk.X,cz=chunk.Z;
        for(int dz=-1;dz<=1;dz++)
        for(int dx=-1;dx<=1;dx++)
        {
            if(dx==0 && dz==0)continue;
            var neighbor=new MDSM.Worlds.Streaming.ChunkAddress(cx+dx,cz+dz);
            if(lifecycle.IsWanted(neighbor) && !_world.TryGetChunkAt(neighbor.BlockX,neighbor.BlockZ,out _))
                return false;
        }
        return true;
    }
}
