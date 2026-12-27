using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MDSM.ContentModel;
using MDSM.Worlds.Streaming;

namespace MDSM.Worlds;

/// <summary>Compatibility geometry view and sparse index; values live in chunk state palettes.</summary>
public sealed class StructureStateMap : IEnumerable<KeyValuePair<Point3,StructureState>>
{
    private readonly World _world;
    private readonly HashSet<Point3> _cells=new();
    private readonly Dictionary<ChunkAddress,HashSet<Point3>> _byChunk=new();
    internal StructureStateMap(World world)=>_world=world;
    public int Count=>_cells.Count;
    public IEnumerable<Point3> Keys=>_cells;
    public ICollection<StructureState> Values=>_cells.Select(Read).ToArray();
    private void TrackAdd(Point3 cell)
    {
        if(!_cells.Add(cell))return;
        var addr=ChunkAddress.At(cell.X,cell.Z);
        if(!_byChunk.TryGetValue(addr,out var set))_byChunk[addr]=set=new();
        set.Add(cell);
    }
    private bool TrackRemove(Point3 cell)
    {
        if(!_cells.Remove(cell))return false;
        var addr=ChunkAddress.At(cell.X,cell.Z);
        if(_byChunk.TryGetValue(addr,out var set)&&set.Remove(cell)&&set.Count==0)_byChunk.Remove(addr);
        return true;
    }
    internal bool TryGetChunkCells(ChunkAddress addr,out HashSet<Point3> cells)=>_byChunk.TryGetValue(addr,out cells);
    private StructureState Read(Point3 cell)
    {
        var entry=BlockStates.Get(_world.StateHandle(cell));
        // Only this legacy export view projects color to the old field.
        return new(cell,WoolMaterials.Block(entry.Type)?(byte)entry.Color:entry.Facing,entry.Open,entry.Support);
    }
    public StructureState this[Point3 cell]
    {
        get=>_cells.Contains(cell)?Read(cell):throw new KeyNotFoundException();
        set{_world.SetStateHandle(cell,BlockStates.WithGeometry(_world.StateHandle(cell),value));TrackAdd(cell);_world.NotifyBlockStateChanged(cell);}
    }
    public bool ContainsKey(Point3 cell)=>_cells.Contains(cell);
    public bool TryGetValue(Point3 cell,out StructureState value){if(_cells.Contains(cell)){value=Read(cell);return true;}value=default;return false;}
    public void Add(Point3 cell,StructureState value){if(!TryAdd(cell,value))throw new ArgumentException("Duplicate placement state.");}
    public bool TryAdd(Point3 cell,StructureState value){if(_cells.Contains(cell))return false;this[cell]=value;return true;}
    public bool Remove(Point3 cell)
    {
        if(!TrackRemove(cell))return false;
        if(_world.IsLoaded(cell))_world.SetStateHandle(cell,BlockStates.Default(_world.GetBlock(cell.X,cell.Y,cell.Z)));
        return true;
    }
    internal void Detach(Point3 cell)=>TrackRemove(cell);
    internal void AttachIndex(Point3 cell)=>TrackAdd(cell);
    internal void IndexCell(Point3 cell,BlockStates.Entry entry)
    {
        var type=entry.Type;bool required=WoodContent.IsFenceGate(type)||WoodContent.IsDoorLower(type)||type is BlockType.Torch or BlockType.Bed or BlockType.BedHead||type==WildlifeContent.AntlerTrophy||WildlifeContent.IsRug(type)||World.OrientedBuilding(type);
        if(required||entry.Facing!=0||entry.Open||WoolMaterials.Block(entry.Type)&&entry.Color!=0)TrackAdd(cell);else TrackRemove(cell);
    }
    internal void IndexChunk(Chunk chunk)
    {
        Span<bool> stackMatches=stackalloc bool[256];
        int sectionCount=chunk.Storage.SectionCount;
        for(int sectionIndex=0;sectionIndex<sectionCount;sectionIndex++)
        {
            var section=chunk.Storage.Section(sectionIndex);
            int pCount=section.PaletteCount;
            Span<bool> matches=pCount<=256?stackMatches[..pCount]:new bool[pCount];
            bool any=false;
            for(int n=0;n<pCount;n++)
            {
                var entry=BlockStates.Get(section.StatePalette[n]);var type=entry.Type;
                bool match=WoodContent.IsFenceGate(type)||WoodContent.IsDoorLower(type)||type is BlockType.Torch or BlockType.Bed or BlockType.BedHead||type==WildlifeContent.AntlerTrophy||WildlifeContent.IsRug(type)||World.OrientedBuilding(type)||entry.Facing!=0||entry.Open||WoolMaterials.Block(entry.Type)&&entry.Color!=0;
                matches[n]=match;any|=match;
            }
            if(!any)continue;
            int baseY=sectionIndex*16;
            for(int i=0;i<4096;i++)
            {
                int local=section.LocalIndex(i);
                if(!matches[local])continue;
                var cell=new Point3(chunk.OriginX+(i&15),baseY+(i>>8),chunk.OriginZ+((i>>4)&15));
                TrackAdd(cell);
                if(BlockStates.Get(section.StatePalette[local]).Type==BlockType.Torch)_world.Torches.Add(cell);
            }
        }
    }
    internal void IndexSection(CubicSection cubic)
    {
        var section = cubic.Storage;
        int pCount = section.PaletteCount;
        Span<bool> stackMatches = stackalloc bool[256];
        Span<bool> matches = pCount <= 256 ? stackMatches[..pCount] : new bool[pCount];
        bool any = false;
        for (int n = 0; n < pCount; n++)
        {
            var entry = BlockStates.Get(section.StatePalette[n]);
            var type = entry.Type;
            bool match = WoodContent.IsFenceGate(type) || WoodContent.IsDoorLower(type) || type is BlockType.Torch or BlockType.Bed or BlockType.BedHead || type == WildlifeContent.AntlerTrophy || WildlifeContent.IsRug(type) || World.OrientedBuilding(type) || entry.Facing != 0 || entry.Open || WoolMaterials.Block(entry.Type) && entry.Color != 0;
            matches[n] = match; any |= match;
        }
        if (!any) return;
        for (int i = 0; i < 4096; i++)
        {
            int local = section.LocalIndex(i);
            if (!matches[local]) continue;
            var cell = new Point3(cubic.OriginX + (i & 15), cubic.OriginY + (i >> 8), cubic.OriginZ + ((i >> 4) & 15));
            TrackAdd(cell);
            if (BlockStates.Get(section.StatePalette[local]).Type == BlockType.Torch) _world.Torches.Add(cell);
        }
    }
    public IEnumerator<KeyValuePair<Point3,StructureState>> GetEnumerator()=>_cells.Select(p=>new KeyValuePair<Point3,StructureState>(p,Read(p))).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
}
