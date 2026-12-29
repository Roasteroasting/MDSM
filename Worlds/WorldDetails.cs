using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Entities;
using MDSM.Audio;

namespace MDSM.Worlds;

public readonly record struct StructureState(Point3 Cell,byte Facing,bool Open,Point3 Support);
public sealed partial class World
{
    public FarmingSimulation Farming { get; private set; }
    private StructureStateMap _structures;
    public StructureStateMap Structures=>_structures??=new(this);
    public TorchIndex Torches { get; }
    internal DroppedItems LiveDrops { get; set; }
    internal PassiveMobPopulation LiveMobs { get; set; }
    internal HostilePopulation LiveHostiles { get; set; }
    internal bool SuppressSupportDrops { get; set; }
    private bool _structureEdit;
    private Point3? _doorPartnerEdit;
    public CaveStats GeneratedCaves { get; internal set; }
    internal List<Point3> CaveOreSites { get; set; }
    // Temporary ranges into cave sites: one original cave walk plus its branch.
    // Used only during generation; never serialized or retained for simulation.
    internal List<(int Start,int Count)> CaveSystemSites {get;}
    internal void NoteCaveOres(int coal,int iron,int diamond,int veins)=>GeneratedOres=GeneratedOres with {Coal=GeneratedOres.Coal+coal,Iron=GeneratedOres.Iron+iron,Diamond=GeneratedOres.Diamond+diamond,Veins=GeneratedOres.Veins+veins};
    private static readonly Point3[] Adjacent={new(1,0,0),new(-1,0,0),new(0,1,0),new(0,-1,0),new(0,0,1),new(0,0,-1)};
    private void ResolveFluidContact(Point3 cell)
    {
        if (Water.IsWater(GetBlock(cell.X,cell.Y,cell.Z)))
        {
            HardenLava(cell+new Point3(0,-1,0));
            foreach (Point3 direction in FluidSimulation.Horizontal) HardenLava(cell+direction);
        }
        else HardenLava(cell);
    }
    internal bool HardenLava(Point3 cell)
    {
        BlockType block=GetBlock(cell.X,cell.Y,cell.Z);
        if (!Lava.IsLava(block)) return false;
        bool touches=Water.IsWater(GetBlock(cell.X,cell.Y+1,cell.Z));
        foreach (Point3 direction in FluidSimulation.Horizontal)
        {
            Point3 near=cell+direction;
            touches |= Water.IsWater(GetBlock(near.X,near.Y,near.Z));
        }
        if (!touches || !SetBlock(cell.X,cell.Y,cell.Z,block==BlockType.LavaSource ? BlockType.Obsidian : BlockType.Cobblestone))
            return false;
        Sounds?.At(SoundKind.Fizz,Center(cell));
        return true;
    }
    public StructureState Structure(Point3 cell)
    {
        if(WoodContent.IsDoorUpper(GetBlock(cell.X,cell.Y,cell.Z)))cell+=new Point3(0,-1,0);
        var state=StructureGeometry(cell);return new(cell,state.Facing,state.Open,state.Support);
    }
    internal static bool ValidPlacementOrientation(BlockType block,StructureState state)
    {
        if (WildlifeContent.IsRug(block))
        {
            if (state.Open || state.Facing > 3) return false;
            if (state.Support == new Point3(0, -1, 0)) return true; // Legacy 1x1 rug
            var (rw, rl) = RugDimensions(block);
            return state.Support.Y == 0 && state.Support.X >= 0 && state.Support.X < rw && state.Support.Z >= 0 && state.Support.Z < rl;
        }
        return (!state.Open || block==BlockType.PowerSwitch) && state.Support==new Point3(0,-1,0) && state.Facing<=(WoolMaterials.Block(block)?15:WoodContent.IsLog(block)?2:3);
    }
    public bool Toggle(Point3 cell)
    {
        BlockType block=GetBlock(cell.X,cell.Y,cell.Z);
        if(HouseholdElectrical.ToggleSwitch(this,cell))return true;
        if(GlassConstruction.Shape(block)||WoodenTrapdoors.Is(block))return ToggleGlass(cell);
        if(block==BlockType.PowerSwitch)
        {
            var power=Structure(cell);if(!Structures.ContainsKey(cell)&&Structures.Count>=65536)return false;
            Structures[cell]=power with{Open=!power.Open};Electricity.Invalidate();Sounds?.At(SoundKind.SwitchClick,Center(cell));DirtyDetail(cell);return true;
        }
        if(!WoodContent.IsFenceGate(block)&&!WoodContent.IsDoor(block))return false;
        var state=Structure(cell);Structures[state.Cell]=state with {Open=!state.Open};
        if(!WoodContent.IsFenceGate(block) && Seasons.Mode!=SeasonsMode.Off)
            Shelters.Invalidate(Streaming.ChunkAddress.At(state.Cell.X,state.Cell.Z));
        Sounds?.At(WoodContent.IsFenceGate(block)?(state.Open?SoundKind.GateClose:SoundKind.GateOpen):(state.Open?SoundKind.DoorClose:SoundKind.DoorOpen),Center(state.Cell));
        DirtyDetail(state.Cell);return true;
    }
    internal void DirtyDetail(Point3 cell)
    {
        if(IsInfinite)
        {
            var sc=Streaming.SectionCoord.At(cell.X,cell.Y,cell.Z);
            MarkStreamedDirty(cell);
            for(int dy=-1;dy<=1;dy++)for(long z=sc.Z-1;z<=sc.Z+1;z++)for(long x=sc.X-1;x<=sc.X+1;x++)
                MarkSectionDirty(new(x,sc.Y+dy,z));
            if(cell.Y>=0)
                for(long z=sc.Z-1;z<=sc.Z+1;z++)for(long x=sc.X-1;x<=sc.X+1;x++)
                    if(TryGetChunkAt(x*16,z*16,out var chunk)){chunk.MarkDirty();chunk.MarkWaterDirty();}
            return;
        }
        Revision++;for(long z=Math.Max(0,cell.Z/16-1);z<=Math.Min(ChunksZ-1,cell.Z/16+1);z++)for(long x=Math.Max(0,cell.X/16-1);x<=Math.Min(ChunksX-1,cell.X/16+1);x++){GetChunk(x,z).MarkDirty();GetChunk(x,z).MarkWaterDirty();}
    }
    public bool PlaceStructure(Point3 cell,BlockType block,byte facing,Point3 support,BoundingBox player)
    {
        if (support.Y>0 && Blocks.RejectsUnderside(block)) return false;
        if(Structures.Count>=65536)return false;
        byte orientation=(byte)(facing%4);
        if(WoodContent.IsDoorLower(block))
        {Vector3 center=(player.Min+player.Max)*.5f;if((orientation%2==0?center.X-(cell.X-OriginX):center.Z-(cell.Z-OriginZ))<.5f)orientation|=4;}
        var proposed = new StructureState(cell,orientation,false,support);
        if(WoodContent.IsDoorLower(block))
        {
            BlockType upperBlock=WoodContent.DoorUpper(block);
            if(!Contains(cell.X,cell.Y+1,cell.Z) || !Blocks.ReplaceableBySolid(GetBlock(cell.X,cell.Y,cell.Z)) || !Blocks.ReplaceableBySolid(GetBlock(cell.X,cell.Y+1,cell.Z))
                || !SupportsVoxelTop(new(cell.X,cell.Y-1,cell.Z)) || Overlaps(new(LocalPosition(cell),LocalPosition(cell)+new Vector3(1,2,1)),player)
                || PlacementBlockedByMobs(cell,block,proposed)
                || PlacementBlockedByMobs(cell+new Point3(0,1,0),upperBlock,proposed))return false;
            _structureEdit=true;SetBlock(cell.X,cell.Y,cell.Z,block);SetBlock(cell.X,cell.Y+1,cell.Z,upperBlock);_structureEdit=false;
        }
        else
        {
            if(block==BlockType.Torch && !IsSolid(cell.X+support.X,cell.Y+support.Y,cell.Z+support.Z))return false;
            if(block==BlockType.Torch && (support.Y<0?!SupportsVoxelTop(cell+support):Blocks.Get(GetBlock(cell.X+support.X,cell.Y,cell.Z+support.Z)).Shape is BlockShape.Slab or BlockShape.Stairs))return false;
            if(block==WildlifeContent.AntlerTrophy && (support.Y!=0 || !IsSolid(cell.X+support.X,cell.Y,cell.Z+support.Z)))return false;
            if(!TryPlaceBlock(cell,block,player,support,proposed))return false;
        }
        Structures[cell]=proposed;if(block==BlockType.Torch)Torches.Add(cell);DirtyDetail(cell);
        if(WoodContent.IsDoorLower(block))Sounds?.Block(SoundKind.Place,block,Center(cell));return true;
    }
    private bool CanDetailChange(Point3 cell,BlockType previous,BlockType next)
    {
        if(Blocks.Bed(next) && !_bedEdit)return false;
        if(Blocks.Crop(next) && !Blocks.Crop(previous) && !Farming.CanPlant)return false;
        if((next==BlockType.Torch || next==WildlifeContent.AntlerTrophy || WoodContent.IsDoorLower(next) || WoodContent.IsFenceGate(next) || OrientedBuilding(next)) && !Structures.ContainsKey(cell) && Structures.Count>=65536)return false;
        return true; // The outer block-change context reserves the complete cascade's loot.
    }
    private void DetailChanged(Point3 cell,BlockType previous,BlockType next)
    {
        RugChanged(cell,previous,next);
        if(previous!=next && Blocks.HasPlacementOrientation(previous))Structures.Remove(cell);
        BedChanged(cell,previous,next);
        Farming.Changed(cell,previous,next);
        if(previous==BlockType.Torch)Torches.Remove(cell);
        if(next==BlockType.Torch){Torches.Add(cell);Structures.TryAdd(cell,new(cell,0,false,new(0,-1,0)));}
        if(next==WildlifeContent.AntlerTrophy)Structures.TryAdd(cell,new(cell,0,false,new(0,0,-1)));
        if(WoodContent.IsFenceGate(next)||WoodContent.IsDoorLower(next))Structures.TryAdd(cell,new(cell,0,false,new(0,-1,0)));
        if(OrientedBuilding(next))Structures.TryAdd(cell,new(cell,0,false,new(0,-1,0)));
        if(WoodContent.IsSign(previous) && next!=previous)Signs.Remove(cell);
        if(WoodContent.IsSign(next))Signs.TryAdd(cell,"");
        if(previous!=next && next!=BlockType.Torch && next!=WildlifeContent.AntlerTrophy && !WoodContent.IsFenceGate(next) && !WoodContent.IsDoorLower(next) && !Blocks.Bed(next) && !WildlifeContent.IsRug(next) && !OrientedBuilding(next))Structures.Remove(cell);
        if(!_structureEdit && _doorPartnerEdit!=cell && WoodContent.IsDoor(previous))
        {
            Point3 other=cell+new Point3(0,WoodContent.IsDoorLower(previous)?1:-1,0);
            Point3? prior=_doorPartnerEdit;_doorPartnerEdit=other;
            try
            {
                if(WoodContent.IsDoor(GetBlock(other.X,other.Y,other.Z)))SetBlock(other.X,other.Y,other.Z,BlockType.Air);
                Structures.Remove(other);
            }
            finally { _doorPartnerEdit=prior; }
        }
        if(Water.IsWater(previous)&&!Water.IsWater(next))for(int i=0;i<4;i++){var cane=cell+FacingDirection(i)+new Point3(0,1,0);if(GetBlock(cane.X,cane.Y,cane.Z)==CoastalContent.Sugarcane){var supported=CaneSupport(cane);if(supported==false)SetBlock(cane.X,cane.Y,cane.Z,BlockType.Air);else if(!supported.HasValue)Vegetation.DeferCaneSupport(cane);}}
        // Only adjacent special placements need support invalidation.
        foreach(Point3 direction in Adjacent)
        {
            Point3 p=cell+direction;BlockType b=GetBlock(p.X,p.Y,p.Z);
            if(HouseholdElectrical.IsBlock(b)&&p+HouseholdElectrical.Mount(this,p)==cell&&!HouseholdElectrical.Supports(next))SetBlock(p.X,p.Y,p.Z,BlockType.Air);
            if((b==BlockType.Torch||b==WildlifeContent.AntlerTrophy||WoodContent.IsSign(b)) && !IsSolid(cell.X,cell.Y,cell.Z) && p+Structure(p).Support==cell)
                SetBlock(p.X,p.Y,p.Z,BlockType.Air);
            if(direction.Y==1 && WoodContent.IsDoorLower(b) && !IsSolid(cell.X,cell.Y,cell.Z))
                SetBlock(p.X,p.Y,p.Z,BlockType.Air);
            if(direction.Y==1 && b==BlockType.Snow && !IsSolid(cell.X,cell.Y,cell.Z))
                SetBlock(p.X,p.Y,p.Z,BlockType.Air);
            if(b==BlockType.Cactus && !CanCactus(p))SetBlock(p.X,p.Y,p.Z,BlockType.Air);
        }
    }
    // Shared geometry for voxel meshes, collision and accurate ray hitboxes. World-space boxes.
    public int BlockBoxes(Point3 cell,Span<BoundingBox> boxes,bool collision=false)
        => ShapeBoxes(cell,GetBlock(cell.X,cell.Y,cell.Z),boxes,collision);

    private int ShapeBoxes(Point3 cell,BlockType block,Span<BoundingBox> boxes,bool collision,
        StructureState? proposed=null,Point3? changedNeighbor=null,BlockType replacement=BlockType.Air,StructureState? neighborState=null)
    {
        if(Industry.HiddenRim(cell))return Industry.RimBoxes(cell,boxes);
        BlockShape shape=Blocks.Get(block).Shape;
        if(GlassConstruction.Shape(block)||WoodenTrapdoors.Is(block))return GlassBoxes(cell,block,boxes,collision,proposed,changedNeighbor,replacement);
        if(collision && !Blocks.IsSolid(block))return 0;
        if(collision&&shape==BlockShape.Solar)return ElectricalGeometry.Boxes(LocalPosition(cell),block,0,boxes);
        if(shape is BlockShape.Wire or BlockShape.Solar)return ElectricalGeometry.Boxes(this,cell,block,boxes);
        if(HouseholdElectrical.IsBlock(block)){int fixtureParts=block==HouseholdElectrical.Cable?HouseholdCableGeometry.Boxes(this,cell,HouseholdElectrical.Mount(this,cell),boxes):HouseholdElectrical.Boxes(block,HouseholdElectrical.Mount(this,cell),boxes,out _,Structure(cell).Open);var at=LocalPosition(cell);for(int i=0;i<fixtureParts;i++)boxes[i]=new(boxes[i].Min+at,boxes[i].Max+at);return collision?0:fixtureParts;}
        if(shape==BlockShape.Industrial){int n=IndustrialContent.Boxes(block,(Structure(cell).Facing&1)!=0,boxes);var at=LocalPosition(cell);for(int i=0;i<n;i++)boxes[i]=new(boxes[i].Min+at,boxes[i].Max+at);return n;}
        if(shape==BlockShape.Vase)
        {
            int parts=GlassProcessing.VaseBoxes(LocalPosition(cell),boxes);
            if(!collision&&Containers.Entries.TryGetValue(cell,out var vase)&&!vase[0].IsEmpty)
            {var at=LocalPosition(cell);boxes[parts++]=new(at+new Vector3(.25f,.625f,.25f),at+new Vector3(.75f,.98f,.75f));}
            return parts;
        }
        if(shape==BlockShape.Fire)return Fire.SelectionBoxes(cell,boxes);
        if(OrientedBuilding(block))return BuildingBoxes(cell,block,boxes,proposed,changedNeighbor,replacement,neighborState);
        if(shape==BlockShape.Pane)return PaneBoxes(new(cell.X-OriginX,cell.Y,cell.Z-OriginZ),PaneConnections(cell,changedNeighbor,replacement),boxes);
        int count=0;Vector3 origin=LocalPosition(cell);
        count=1;boxes[0]=new(origin,origin+Vector3.One);
        if(shape==BlockShape.Cactus){boxes[0]=new(origin+new Vector3(1f/16,0,1f/16),origin+new Vector3(15f/16,1,15f/16));return 1;}
        if(shape==BlockShape.Fluid)
        {float height=Lava.IsLava(block)?Lava.Height(block):Water.Height(block);boxes[0]=new(origin,origin+new Vector3(1,height,1));return 1;}
        if(shape is BlockShape.Farmland){boxes[0]=new(origin,origin+new Vector3(1,15f/16,1));return 1;}
        if(shape==BlockShape.Snow){boxes[0]=new(origin,origin+new Vector3(1,3f/16,1));return 1;}
        if(shape==BlockShape.Pad){boxes[0]=new(origin,origin+new Vector3(1,SubterraneanContent.TeleporterPadHeight,1));return 1;}
        if(block==BlockType.Carpet || WildlifeContent.IsRug(block)){boxes[0]=new(origin,origin+new Vector3(1,1f/16,1));return 1;}
        if(block==WildlifeContent.MarshLantern){boxes[0]=new(origin+new Vector3(.25f,0,.25f),origin+new Vector3(.75f,.625f,.75f));return 1;}
        if(block==WildlifeContent.AntlerTrophy)
        {
            Point3 s=Structure(cell).Support;
            if(s.Z<0)boxes[0]=new(origin+new Vector3(.125f,.25f,0),origin+new Vector3(.875f,.8125f,.1875f));
            else if(s.Z>0)boxes[0]=new(origin+new Vector3(.125f,.25f,.8125f),origin+new Vector3(.875f,.8125f,1));
            else if(s.X<0)boxes[0]=new(origin+new Vector3(0,.25f,.125f),origin+new Vector3(.1875f,.8125f,.875f));
            else boxes[0]=new(origin+new Vector3(.8125f,.25f,.125f),origin+new Vector3(1,.8125f,.875f));
            return 1;
        }
        if(shape==BlockShape.Bed){boxes[0]=new(origin,origin+new Vector3(1,9f/16,1));return 1;}
        if (shape == BlockShape.Crop)
        {
            float baseY = Blocks.Soil(GetBlock(cell.X, cell.Y - 1, cell.Z)) ? -1f / 16f : 0f;
            float inset = Blocks.CropInset(block);
            boxes[0] = new(origin + new Vector3(inset, baseY, inset), origin + new Vector3(1f - inset, baseY + Blocks.PlantHeight(block), 1f - inset));
            return 1;
        }
        if (shape == BlockShape.Cross)
        {
            float inset = Blocks.DoubleGrass(block) ? .1f : block == BlockType.TallGrass ? .15f : .25f;
            boxes[0] = new(origin + new Vector3(inset, 0, inset), origin + new Vector3(1-inset, Blocks.DoubleGrass(block)?1:Blocks.PlantHeight(block), 1-inset));
            return 1;
        }
        if(shape==BlockShape.Torch)
        {Point3 support=Structure(cell).Support;Vector3 shift=new(support.X*.28f,support.Y==0?.2f:0,support.Z*.28f);boxes[0]=new(origin+shift+new Vector3(.4f,0,.4f),origin+shift+new Vector3(.6f,.7f,.6f));return 1;}
        if(shape is BlockShape.Gate or BlockShape.Door)
        {
            var state=proposed??Structure(cell);if(collision && shape==BlockShape.Gate && state.Open)return 0;
            int facing=((state.Facing&3)+(state.Open?(state.Facing&4)!=0?3:1:0))%4;float height=collision && shape==BlockShape.Gate?1.5f:1;
            if(shape==BlockShape.Gate && !state.Open)
                boxes[0]=facing%2==0?new(origin+new Vector3(0,0,.40625f),origin+new Vector3(1,height,.59375f)):new(origin+new Vector3(.40625f,0,0),origin+new Vector3(.59375f,height,1));
            else boxes[0]=facing switch
            {
                0=>new(origin,origin+new Vector3(1,height,.1875f)),
                1=>new(origin+new Vector3(.8125f,0,0),origin+new Vector3(1,height,1)),
                2=>new(origin+new Vector3(0,0,.8125f),origin+new Vector3(1,height,1)),
                _=>new(origin,origin+new Vector3(.1875f,height,1))
            };
            return 1;
        }
        if(shape==BlockShape.Fence)
        {
            float height=collision?1.5f:1;count=1;boxes[0]=new(origin+new Vector3(.375f,0,.375f),origin+new Vector3(.625f,height,.625f));
            for(int axis=0;axis<4;axis++)
            {
                int dx=axis<2?axis==0?-1:1:0,dz=axis>=2?axis==2?-1:1:0;
                BlockType neighbor=PlacementNeighbor(new(cell.X+dx,cell.Y,cell.Z+dz),changedNeighbor,replacement);if(!WoodContent.IsFence(neighbor)&&!WoodContent.IsFenceGate(neighbor) && !Blocks.IsOpaque(neighbor))continue;
                for(int rail=0;rail<(collision?1:2);rail++)
                {
                    float low=collision?0:rail==0?.3f:.7f,high=collision?1.5f:low+.15f;
                    boxes[count++]=dx!=0?new(origin+new Vector3(dx<0?0:.5f,low,.4375f),origin+new Vector3(dx<0?.5f:1,high,.5625f))
                        :new(origin+new Vector3(.4375f,low,dz<0?0:.5f),origin+new Vector3(.5625f,high,dz<0?.5f:1));
                }
            }
            return count;
        }
        return count;
    }
}

public sealed class TorchIndex
{
    private readonly Dictionary<Point3,HashSet<Point3>> _cells=new();
    private static Point3 Bucket(Point3 p)=>new(Streaming.Coordinates.FloorDiv16(p.X),(int)Streaming.Coordinates.FloorDiv(p.Y,16),Streaming.Coordinates.FloorDiv16(p.Z));
    public void Add(Point3 p){Point3 key=Bucket(p);if(!_cells.TryGetValue(key,out var set))_cells[key]=set=new();set.Add(p);}
    public void Remove(Point3 p){Point3 key=Bucket(p);if(_cells.TryGetValue(key,out var set)){set.Remove(p);if(set.Count==0)_cells.Remove(key);}}
    public bool Protected(Vector3 position)
    {
        Point3 key=Bucket(new((long)MathF.Floor(position.X),(int)MathF.Floor(position.Y),(long)MathF.Floor(position.Z)));
        for(int y=key.Y-1;y<=key.Y+1;y++)for(long z=key.Z-1;z<=key.Z+1;z++)for(long x=key.X-1;x<=key.X+1;x++)
            if(_cells.TryGetValue(new(x,y,z),out var set))foreach(Point3 p in set)if(Vector3.DistanceSquared(position,new(p.X+.5f,p.Y+.5f,p.Z+.5f))<=225)return true;
        return false;
    }
}
