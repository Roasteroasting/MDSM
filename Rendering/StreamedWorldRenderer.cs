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
        // Subtract Int64 origins before float conversion, independently for every chunk.
        float ox = mesh.Chunk.OriginX - _world.OriginX;
        float oz = mesh.Chunk.OriginZ - _world.OriginZ;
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
        EnsureSlotCapacity(_world.ChunkSlotCapacity);
        long started=Stopwatch.GetTimestamp();RebuiltChunks=0;
        _frustum.Matrix=camera.View*camera.Projection(_device.Viewport.AspectRatio);
        if(_region.Update(camera.Position,_device.Viewport.AspectRatio,camera.ViewFarPlane,camera.FieldOfView))
            foreach(int i in _region.Removed)
            {
                if(_meshes[i] is ChunkMesh old){_retiring.Enqueue(old);_retiringBytes+=old.BufferBytes;}
                _meshes[i]=null;_water.Evict(i);
            }
        int retireLimit=initial?MaximumBuildsPerFrame:2;
        for(int i=0;i<retireLimit && _retiring.TryDequeue(out var retiring);i++)
        {
            _retiringBytes-=retiring.BufferBytes;retiring.Dispose();
            if(!initial && Stopwatch.GetElapsedTime(started).TotalMilliseconds>=1.0)break;
        }
        int uploadLimit=initial?budget:Math.Min(budget,1);
        for(int i=_jobs.Count-1;i>=0;i--)
        {
            var job=_jobs[i];if(!job.Task.IsCompleted)continue;
            _jobs.RemoveAt(i);
            StreamedMeshResult result;
            try
            {
                result=job.Task.GetAwaiter().GetResult();
            }
            catch (Exception)
            {
                continue;
            }
            try
            {
                int slot=job.Source.Slot;
                if(_world.ChunkAtSlot(slot)!=job.Source || !_region.Contains(slot) || job.Source.Revision!=job.Revision)continue;
                bool terrainReady=result.Terrain!=null && result.Terrain.SmoothLighting==SmoothLighting && result.Terrain.FancyGraphics==FancyGraphics && result.Terrain.FoliageProfile==_world.Seasons.Profile;
                bool waterReady=result.Water!=null && job.Source.WaterRevision==job.WaterRevision;
                if (!terrainReady && !waterReady) continue;
                if (result.Light!=null) _world.Lighting.AcceptPage(job.Source.X,job.Source.Z,result.Light,result.CompleteLight);
                if (terrainReady)
                {
                    _meshes[slot]??=new ChunkMesh(_device,job.Source);
                    _meshes[slot].UploadPrepared(result.Terrain,job.Revision);
                }
                if (waterReady) _water.UploadPrepared(slot,result.Water,job.WaterRevision);
                RebuiltChunks++;PreparedChunks++;if(RebuiltChunks>=uploadLimit)break;
            }
            finally
            {
                ReturnBuilder(result.Terrain);
            }
        }
        var lifecycle = _world.IsRemote ? null : _world.ChunkLifecycle;
        var camAbs = _world.AbsolutePosition(camera.Position);
        long camCX = MDSM.Worlds.Streaming.Coordinates.FloorDiv((long)Math.Floor(camAbs.X), 16);
        long camCZ = MDSM.Worlds.Streaming.Coordinates.FloorDiv((long)Math.Floor(camAbs.Z), 16);
        if(_jobs.Count<2 && (initial || (RebuiltChunks==0 && Stopwatch.GetElapsedTime(started).TotalMilliseconds<1.5)))
        {
            Chunk next=null;float priority=float.MaxValue;
            foreach(int i in _region.Indices)
            {
                var chunk=_world.ChunkAtSlot(i);
                if(chunk!=null && _meshes[i]!=null && !_meshes[i].NeedsBuild && Math.Abs(chunk.X-camCX)<=2 && Math.Abs(chunk.Z-camCZ)<=2 && !_world.Lighting.HasPage(chunk.X,chunk.Z))
                    _meshes[i].Invalidate();
                if(chunk==null||_meshes[i]!=null&&!_meshes[i].NeedsBuild&&!_water.NeedsBuild(i))continue;
                bool building=false;foreach(var job in _jobs)if(job.Source==chunk){building=true;break;}if(building)continue;
                bool nearCamera=Math.Abs(chunk.X-camCX)<=1 && Math.Abs(chunk.Z-camCZ)<=1;
                bool neighborsReady=lifecycle==null || lifecycle.LoadingCount==0 || AllWantedNeighborsLoaded(chunk,lifecycle);
                // Wait until all wanted halo neighbors are resident for outer chunks while
                // streaming is active, preventing 2-4x wasted light/mesh/GPU rebuilds.
                // Never stall the immediate 3x3 around the camera (required by PrepareInitialMeshes).
                if(!neighborsReady && !nearCamera)continue;
                float dx=chunk.OriginX-_world.OriginX+8-camera.Position.X,dz=chunk.OriginZ-_world.OriginZ+8-camera.Position.Z;
                float score=dx*dx+dz*dz;if(_meshes[i]?.NeedsBuild==true)score-=1000000;
                else if(!_frustum.Intersects(_world.RelativeBounds(chunk))&&score>1024)score+=100000;
                if(!neighborsReady)score+=500000;
                if(score<priority){next=chunk;priority=score;}
            }
            if(next!=null)
            {
                // Lighting and CPU geometry use the same immutable halo on the
                // worker. A tiny main-thread light budget starved this pipeline
                // at capped FPS, especially above terrain where no foreground
                // light query happened to finish a page as a side effect.
                World snapshot=_world.MeshSnapshot(next,false);
                int revision=next.Revision,waterRevision=next.WaterRevision;
                bool smooth=SmoothLighting,fancy=FancyGraphics,buildWater=_water.NeedsBuild(next.Slot);
                SeasonProfile foliageProfile=_world.Seasons.Profile;
                bool buildTerrain=_meshes[next.Slot]==null || _meshes[next.Slot].NeedsBuild;
                bool cachedLight=_world.Lighting.CopyReadyPage(next.X,next.Z,snapshot.Lighting);
                bool completeLight=!snapshot.HasMissingNeighbors;
                var task=Task.Run(()=>
                {
                    try
                    {
                        var center=snapshot.GetChunk(0L,0L);
                        ChunkMeshBuilder builder=null;
                        if (buildTerrain)
                        {
                            builder=RentBuilder();
                            builder.SmoothLighting=smooth;
                            builder.FancyGraphics=fancy;
                            builder.FoliageProfile=foliageProfile;
                            builder.Build(snapshot,center);
                        }
                        List<WaterFace> faces=null;if(buildWater){faces=new();WaterMeshBuilder.Build(snapshot,center,faces);}
                        return new StreamedMeshResult(builder,faces,cachedLight ? null : snapshot.Lighting.GetPage(0,0).Data,completeLight);
                    }
                    finally{snapshot.Lighting.ReleaseWorkerScratch();}
                });
                _jobs.Add(new(next,revision,waterRevision,task));
            }
        }
        MeshedChunks=GpuChunks=PendingChunks=0;BufferBytes=_retiringBytes;VertexCount=0;
        foreach(int i in _region.Indices){var mesh=_meshes[i];if(mesh==null||mesh.NeedsBuild||_water.NeedsBuild(i))PendingChunks++;if(mesh==null)continue;MeshedChunks++;if(mesh.BufferBytes>0)GpuChunks++;BufferBytes+=mesh.BufferBytes;VertexCount+=mesh.VertexCount;}
        PrepareMilliseconds=Stopwatch.GetElapsedTime(started).TotalMilliseconds;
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
