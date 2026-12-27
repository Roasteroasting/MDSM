using System;
using MDSM.ContentModel;

namespace MDSM.Worlds;

public sealed partial class World
{
    private readonly System.Collections.Generic.Dictionary<Point3,BlockStates.Entry> _changingGeometry;
    private readonly struct GeometryScope : IDisposable
    {
        private readonly World _world;private readonly Point3 _cell;
        private readonly BlockStates.Entry _prior;
        internal GeometryScope(World world,Point3 cell){_world=world;_cell=cell;world._changingGeometry.TryGetValue(cell,out _prior);world._changingGeometry[cell]=BlockStates.Get(world.StateHandle(cell));}
        public void Dispose(){if(_prior==null)_world._changingGeometry.Remove(_cell);else _world._changingGeometry[_cell]=_prior;}
    }
    private GeometryScope PreserveGeometry(Point3 cell)=>new(this,cell);
    private BlockStates.Entry StructureGeometry(Point3 cell)=>_changingGeometry!=null&&_changingGeometry.TryGetValue(cell,out var prior)?prior:BlockStates.Get(StateHandle(cell));
    internal int StateHandle(Point3 cell)
    {
        if (IsInfinite)
            return cell.Y >= MinY && cell.Y < MaxY && TryGetCubicSection(Streaming.SectionCoord.At(cell.X, cell.Y, cell.Z), out var sec)
                ? sec.GetStateHandle(Streaming.Coordinates.Mod16(cell.X), cell.Y & 15, Streaming.Coordinates.Mod16(cell.Z))
                : BlockStates.Default(BlockType.Air);
        return TryGetChunkAt(cell.X,cell.Z,out var chunk)&&cell.Y>=0&&cell.Y<Height?chunk.Storage[(cell.Y*16+Streaming.Coordinates.Mod(cell.Z,16))*16+Streaming.Coordinates.Mod(cell.X,16)]:BlockStates.Default(BlockType.Air);
    }
    internal void SetStateHandle(Point3 cell,int handle)
    {
        if (IsInfinite)
        {
            if (cell.Y < MinY || cell.Y >= MaxY || !TryGetCubicSection(Streaming.SectionCoord.At(cell.X, cell.Y, cell.Z), out var sec))
                throw new InvalidOperationException("State section is not resident.");
            int lx = Streaming.Coordinates.Mod16(cell.X), ly = cell.Y & 15, lz = Streaming.Coordinates.Mod16(cell.Z);
            BlockType prev = sec.GetBlock(lx, ly, lz);
            if (!sec.SetStateHandle(lx, ly, lz, handle)) return;
            BlockType next = BlockStates.Get(handle).Type;
            if (cell.Y >= 0 && TryGetChunkAt(cell.X, cell.Z, out var colChunk))
                colChunk.SyncCellMetadata(lx, cell.Y, lz, prev, next);
            Heightmaps?.NotifyBlockChanged(cell, next, this);
            MarkStreamedDirty(cell);
            return;
        }
        if(!TryGetChunkAt(cell.X,cell.Z,out var chunk)||cell.Y<0||cell.Y>=Height)throw new InvalidOperationException("State cell is not resident.");
        chunk.Storage[(cell.Y*16+Streaming.Coordinates.Mod(cell.Z,16))*16+Streaming.Coordinates.Mod(cell.X,16)]=handle;
    }
    public RegisteredBlockState BlockState(Point3 cell)=>BlockStates.Get(StateHandle(cell)).State;
    public int WoolColor(Point3 cell)=>BlockStates.Get(StateHandle(cell)).Color;
    public bool SetBlockState(Point3 cell,RegisteredBlockState state)
    {
        if(!Contains(cell.X,cell.Y,cell.Z)||!IsLoaded(cell))return false;
        int handle=BlockStates.Intern(state);var entry=BlockStates.Get(handle);
        if(StateHandle(cell)==handle)return false;
        if(GetBlock(cell.X,cell.Y,cell.Z)!=entry.Type&&!SetBlock(cell.X,cell.Y,cell.Z,entry.Type))return false;
        SetStateHandle(cell,handle);Industry.StateChanged(cell);Structures.IndexCell(cell,entry);DirtyDetail(cell);Lighting.Invalidate(cell);Electricity.Invalidate();Shelters.Invalidate(Streaming.ChunkAddress.At(cell.X,cell.Z));BlockStateChanged?.Invoke(cell);return true;
    }
}
