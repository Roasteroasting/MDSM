using System;
using Microsoft.Xna.Framework;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

public sealed partial class World
{
    private System.Collections.Generic.HashSet<Streaming.ChunkAddress> _meshMissing;
    internal bool MeshSampleKnown(Point3 p)=>TryMeshBlock(p,out _);
    internal bool TryMeshBlock(Point3 p,out BlockType block)
    {
        if(!IsInfinite||p.Y<0||p.Y>=Height){block=GetBlock(p.X,p.Y,p.Z);return true;}
        if(TryGetChunkAt(p.X,p.Z,out var chunk)&&(_meshMissing==null||!_meshMissing.Contains(Streaming.ChunkAddress.At(p.X,p.Z))))
        {block=chunk.GetBlock(Streaming.Coordinates.Mod(p.X,16),p.Y,Streaming.Coordinates.Mod(p.Z,16));return true;}
        block=BlockType.Air;return false; // Only presentation treats unknown samples this way.
    }
    internal long MeshOriginX, MeshOriginZ;
    internal World MeshSnapshot(Chunk center,bool includeLighting=true)
    {
        var copy=new World(Seed,WorldSize.Infinite,false);
        copy.Climate.VariedGeneration=Climate.VariedGeneration;
        copy.Climate.NoiseBiomes=Climate.NoiseBiomes;
        copy.MeshOriginX=center.OriginX;
        copy.MeshOriginZ=center.OriginZ;
        for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)
        {
            var chunk=new Chunk(dx,dz);
            if(TryGetChunkAt(center.OriginX+dx*16,center.OriginZ+dz*16,out var source))chunk.ShareStorage(source.Storage.Clone());
            else {var bytes=new byte[32768];Array.Fill(bytes,(byte)BlockType.Bedrock);chunk.ShareStorage(MDSM.ContentModel.PaletteChunk.FromLegacy(bytes));(copy._meshMissing??=new()).Add(new(dx,dz));}
            copy._resident.Add(new(dx,dz),chunk);
        }
        copy.RefreshResidents();
        copy.Industry.CopyGeometry(Industry,new(center.OriginX,0,center.OriginZ));
        copy.Lighting.CopyTowers(Lighting,new(center.OriginX,0,center.OriginZ));
        copy.Household.CopyLights(Household,new(center.OriginX,0,center.OriginZ));
        copy.Electricity.CopyConsumerGeometry(Electricity,new(center.OriginX,0,center.OriginZ));
        Point3 Relative(Point3 p)=>new(p.X-center.OriginX,p.Y,p.Z-center.OriginZ);
        // Static state is already cloned with the palettes. Copy only index
        // membership inside the actual halo; never re-intern or rewrite states.
        foreach(var cell in Structures.Keys)if(cell.X>=center.OriginX-16&&cell.X<center.OriginX+32&&cell.Z>=center.OriginZ-16&&cell.Z<center.OriginZ+32)
            copy.Structures.AttachIndex(Relative(cell));
        foreach(var pair in Signs)if(pair.Key.X>=center.OriginX-16&&pair.Key.X<center.OriginX+32&&pair.Key.Z>=center.OriginZ-16&&pair.Key.Z<center.OriginZ+32)copy.Signs[Relative(pair.Key)]=pair.Value;
        foreach(var state in Fire.Capture())if(ChunkAddress.At(state.Cell.X,state.Cell.Z)==new ChunkAddress(center.X,center.Z))copy.Fire.Restore(new[]{state with{Cell=Relative(state.Cell)}});
        foreach(var entry in Containers.Entries.Values)
            if((entry.Burn>0||GlassProcessing.IsVase(entry.Block))&&entry.Cell.X>=center.OriginX-16&&entry.Cell.X<center.OriginX+32&&entry.Cell.Z>=center.OriginZ-16&&entry.Cell.Z<center.OriginZ+32)
                copy.Containers.Restore(new[]{entry.Capture() with{Cell=Relative(entry.Cell)}});
        if(includeLighting)copy.Lighting.SetSnapshot((byte[])Lighting.GetPage(center.X,center.Z).Data.Clone());
        else copy.Lighting.UseWorkerScratch();
        return copy;
    }
}
