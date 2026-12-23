using System;
using System.Linq;
using MDSM.Entities;
using MDSM.Persistence;

namespace MDSM.Worlds.Streaming;

internal readonly record struct CellTimer(Point3 Cell,double Remaining);
internal sealed record ChunkVegetation(Point3[] Leaves,CellTimer[] Decay,CellTimer[] Saplings);
internal readonly record struct LocatedMob(MobState State,WorldPosition Position);
internal readonly record struct LocatedDrop(DroppedItemState State,WorldPosition Position);
internal readonly record struct LocatedArrow(ArrowState State,WorldPosition Position);
internal readonly record struct LocatedBoat(BoatState State,WorldPosition Position);
internal readonly record struct SignState(Point3 Cell,string Text);
internal sealed record ChunkGameplay
{
    public int Version {get;init;}=2;
    public StructureState[] Structures {get;init;}=Array.Empty<StructureState>();
    public SignState[] Signs {get;init;}=Array.Empty<SignState>();
    public BlockEntityState[] Containers {get;init;}=Array.Empty<BlockEntityState>();
    public ChunkVegetation Vegetation {get;init;}=new(Array.Empty<Point3>(),Array.Empty<CellTimer>(),Array.Empty<CellTimer>());
    public CropState[] Crops {get;init;}=Array.Empty<CropState>();
    public Point3[] Hydration {get;init;}=Array.Empty<Point3>();
    public FireState[] Fire {get;init;}=Array.Empty<FireState>();
    public Point3[] Water {get;init;}=Array.Empty<Point3>();
    public Point3[] Lava {get;init;}=Array.Empty<Point3>();
    public Point3[] Gravity {get;init;}=Array.Empty<Point3>();
    public FallingBlockState[] Falling {get;init;}=Array.Empty<FallingBlockState>();
    public LocatedMob[] Passive {get;init;}=Array.Empty<LocatedMob>();
    public LocatedMob[] Hostile {get;init;}=Array.Empty<LocatedMob>();
    public LocatedDrop[] Drops {get;init;}=Array.Empty<LocatedDrop>();
    public LocatedArrow[] Arrows {get;init;}=Array.Empty<LocatedArrow>();
    public LocatedBoat[] Boats {get;init;}=Array.Empty<LocatedBoat>();
    public MobRespawnState[] Respawns {get;init;}=Array.Empty<MobRespawnState>();
    internal static readonly ChunkGameplay Empty = new();
    internal static readonly byte[] EmptyJson = StreamingJson.Encode(Empty);
    internal bool IsEmpty =>
        Structures.Length == 0 && Signs.Length == 0 && Containers.Length == 0
        && Vegetation.Leaves.Length == 0 && Vegetation.Decay.Length == 0 && Vegetation.Saplings.Length == 0
        && Crops.Length == 0 && Hydration.Length == 0 && Fire.Length == 0
        && Water.Length == 0 && Lava.Length == 0 && Gravity.Length == 0 && Falling.Length == 0
        && Passive.Length == 0 && Hostile.Length == 0 && Drops.Length == 0 && Arrows.Length == 0
        && (Boats == null || Boats.Length == 0) && Respawns.Length == 0;
    internal static byte[] Encode(ChunkGameplay state) => state.IsEmpty ? EmptyJson : StreamingJson.Encode(state);
    internal static ChunkGameplay Decode(byte[] bytes) => bytes.AsSpan().SequenceEqual(EmptyJson) ? Empty : StreamingJson.Decode<ChunkGameplay>(bytes);
    // Only the complete owner chunk is persisted; replicas used by mesh workers are read-only.
    internal static bool Owns(ChunkAddress a,Point3 p)=>ChunkAddress.At(p.X,p.Z)==a;
    internal static bool Owns(ChunkAddress a,WorldPosition p)=>ChunkAddress.At((long)Math.Floor(p.X),(long)Math.Floor(p.Z))==a;
    internal static void Validate(ChunkAddress a,ChunkGameplay state)
    {
        if(state.Version is not (1 or 2))throw new System.IO.InvalidDataException("Unsupported chunk gameplay version.");
        if(state.Structures==null||state.Signs==null||state.Containers==null||state.Vegetation==null||state.Vegetation.Leaves==null||state.Vegetation.Decay==null||state.Vegetation.Saplings==null
            ||state.Crops==null||state.Hydration==null||state.Fire==null||state.Water==null||state.Lava==null||state.Gravity==null||state.Falling==null||state.Passive==null||state.Hostile==null||state.Drops==null||state.Arrows==null||state.Respawns==null)
            throw new System.IO.InvalidDataException("Missing chunk gameplay sections.");
        if(ReferenceEquals(state, Empty) || state.IsEmpty) return;
        static void CheckCell(ChunkAddress a,Point3 p){if(!Owns(a,p)||p.Y<0||p.Y>=128)throw new System.IO.InvalidDataException("Chunk metadata escapes its owner.");}
        static void CheckEntity(ChunkAddress a,WorldPosition p){if(!Owns(a,p)||!double.IsFinite(p.X)||!double.IsFinite(p.Y)||!double.IsFinite(p.Z))throw new System.IO.InvalidDataException("Invalid entity owner/position.");}
        for(int i=0;i<state.Structures.Length;i++)CheckCell(a,state.Structures[i].Cell);
        for(int i=0;i<state.Signs.Length;i++)CheckCell(a,state.Signs[i].Cell);
        for(int i=0;i<state.Containers.Length;i++)CheckCell(a,state.Containers[i].Cell);
        for(int i=0;i<state.Vegetation.Leaves.Length;i++)CheckCell(a,state.Vegetation.Leaves[i]);
        for(int i=0;i<state.Vegetation.Decay.Length;i++)CheckCell(a,state.Vegetation.Decay[i].Cell);
        for(int i=0;i<state.Vegetation.Saplings.Length;i++)CheckCell(a,state.Vegetation.Saplings[i].Cell);
        for(int i=0;i<state.Crops.Length;i++)CheckCell(a,state.Crops[i].Cell);
        for(int i=0;i<state.Hydration.Length;i++)CheckCell(a,state.Hydration[i]);
        for(int i=0;i<state.Fire.Length;i++)CheckCell(a,state.Fire[i].Cell);
        for(int i=0;i<state.Water.Length;i++)CheckCell(a,state.Water[i]);
        for(int i=0;i<state.Lava.Length;i++)CheckCell(a,state.Lava[i]);
        for(int i=0;i<state.Gravity.Length;i++)CheckCell(a,state.Gravity[i]);
        for(int i=0;i<state.Passive.Length;i++)CheckEntity(a,state.Passive[i].Position);
        for(int i=0;i<state.Hostile.Length;i++)CheckEntity(a,state.Hostile[i].Position);
        for(int i=0;i<state.Drops.Length;i++)CheckEntity(a,state.Drops[i].Position);
        for(int i=0;i<state.Arrows.Length;i++)CheckEntity(a,state.Arrows[i].Position);
        if(state.Boats!=null)for(int i=0;i<state.Boats.Length;i++)CheckEntity(a,state.Boats[i].Position);
        for(int i=0;i<state.Falling.Length;i++)if(ChunkAddress.At(state.Falling[i].X,state.Falling[i].Z)!=a)throw new System.IO.InvalidDataException("Falling block escapes its owner.");
        for(int i=0;i<state.Respawns.Length;i++)if(state.Respawns[i].Home is not Point3 home||!Owns(a,home))throw new System.IO.InvalidDataException("Replacement escapes its owner.");
        System.Collections.Generic.HashSet<Guid> ids=null;
        for(int i=0;i<state.Passive.Length;i++)
        {
            var mob=state.Passive[i];
            mob.State.Leash.Validate(mob.State.Id);
            if(mob.State.Id!=Guid.Empty && !(ids??=new()).Add(mob.State.Id))
                throw new System.IO.InvalidDataException("Duplicate passive mob identity in chunk.");
        }
    }
}
