using System;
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
    private readonly List<StreamedMeshJob> _jobs=new(2);
    private void ApplyChunkTransform(ChunkMesh mesh,Camera camera,EffectPass pass)
    {
        // Subtract Int64 origins before float conversion, independently for every chunk.
        var translation=Matrix.CreateTranslation(mesh.Chunk.OriginX-_world.OriginX,0,mesh.Chunk.OriginZ-_world.OriginZ);
        _terrainEffect.Parameters["ViewProjection"].SetValue(translation*camera.View*camera.Projection(_device.Viewport.AspectRatio));pass.Apply();
    }
    private void EnsureSlotCapacity(int capacity)
    {
        if (capacity <= _meshes.Length) return;
        Array.Resize(ref _meshes, capacity);
        Array.Resize(ref _visible, capacity);
        _water.EnsureSlotCapacity(capacity);
    }
    private void PrepareStreamed(Camera camera,int budget)
    {
        EnsureSlotCapacity(_world.ChunkSlotCapacity);
        long started=Stopwatch.GetTimestamp();RebuiltChunks=0;
        _frustum.Matrix=camera.View*camera.Projection(_device.Viewport.AspectRatio);
        if(_region.Update(camera.Position,_device.Viewport.AspectRatio,camera.ViewFarPlane,camera.FieldOfView))foreach(int i in _region.Removed){_meshes[i]?.Dispose();_meshes[i]=null;_water.Evict(i);}
        for(int i=_jobs.Count-1;i>=0;i--)
        {
            var job=_jobs[i];if(!job.Task.IsCompleted)continue;
            var result=job.Task.GetAwaiter().GetResult();_jobs.RemoveAt(i);
            int slot=job.Source.Slot;
            if(_world.ChunkAtSlot(slot)!=job.Source || !_region.Contains(slot) || job.Source.Revision!=job.Revision)continue;
            bool terrainReady=result.Terrain!=null && result.Terrain.SmoothLighting==SmoothLighting && result.Terrain.FancyGraphics==FancyGraphics;
            bool waterReady=result.Water!=null && job.Source.WaterRevision==job.WaterRevision;
            if (!terrainReady && !waterReady) continue;
            if (result.Light!=null) _world.Lighting.AcceptPage(job.Source.X,job.Source.Z,result.Light);
            if (terrainReady)
            {
                _meshes[slot]??=new ChunkMesh(_device,job.Source);
                _meshes[slot].UploadPrepared(result.Terrain,job.Revision);
            }
            if (waterReady) _water.UploadPrepared(slot,result.Water,job.WaterRevision);
            RebuiltChunks++;PreparedChunks++;if(RebuiltChunks>=budget)break;
        }
        if(_jobs.Count<2)
        {
            Chunk next=null;float priority=float.MaxValue;
            foreach(int i in _region.Indices)
            {
                var chunk=_world.ChunkAtSlot(i);if(chunk==null||_meshes[i]!=null&&!_meshes[i].NeedsBuild&&!_water.NeedsBuild(i))continue;
                bool building=false;foreach(var job in _jobs)if(job.Source==chunk){building=true;break;}if(building)continue;
                float dx=chunk.OriginX-_world.OriginX+8-camera.Position.X,dz=chunk.OriginZ-_world.OriginZ+8-camera.Position.Z;
                float score=dx*dx+dz*dz;if(_meshes[i]?.NeedsBuild==true)score-=1000000;
                else if(!_frustum.Intersects(_world.RelativeBounds(chunk))&&score>1024)score+=100000;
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
                bool buildTerrain=_meshes[next.Slot]==null || _meshes[next.Slot].NeedsBuild;
                bool cachedLight=_world.Lighting.CopyReadyPage(next.X,next.Z,snapshot.Lighting);
                var task=Task.Run(()=>
                {
                    try
                    {
                        var center=snapshot.GetChunk(0L,0L);center.RebuildCaches();
                        ChunkMeshBuilder builder=null;
                        if (buildTerrain)
                        {
                            builder=new ChunkMeshBuilder{SmoothLighting=smooth,FancyGraphics=fancy};
                            builder.Build(snapshot,center);
                        }
                        List<WaterFace> faces=null;if(buildWater){faces=new();WaterMeshBuilder.Build(snapshot,center,faces);}
                        return new StreamedMeshResult(builder,faces,cachedLight ? null : snapshot.Lighting.GetPage(0,0).Data);
                    }
                    finally{snapshot.Lighting.ReleaseWorkerScratch();}
                });
                _jobs.Add(new(next,revision,waterRevision,task));
            }
        }
        MeshedChunks=GpuChunks=PendingChunks=0;BufferBytes=VertexCount=0;
        foreach(int i in _region.Indices){var mesh=_meshes[i];if(mesh==null||mesh.NeedsBuild||_water.NeedsBuild(i))PendingChunks++;if(mesh==null)continue;MeshedChunks++;if(mesh.BufferBytes>0)GpuChunks++;BufferBytes+=mesh.BufferBytes;VertexCount+=mesh.VertexCount;}
        PrepareMilliseconds=Stopwatch.GetElapsedTime(started).TotalMilliseconds;
    }
}
