using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Persistence;

public static partial class WorldSerializer
{
    private const int RegisteredFrameLimit=16*1024*1024;
    private sealed record RegisteredPlayer
    {
        public string Dimension {get;init;}="mdsm:overworld";
        public ItemStack[] Inventory {get;init;}
        public ItemStack[] Armor {get;init;}
        public int Selected {get;init;}
        public int Health {get;init;}
        public double ExactHealth {get;init;}
        public BurningState Burning {get;init;}
        public DroppedItemState[] Drops {get;init;}=Array.Empty<DroppedItemState>();
        public PigState[] Pigs {get;init;}=Array.Empty<PigState>();
        public MobState[] Mobs {get;init;}=Array.Empty<MobState>();
        public MobState[] Hostiles {get;init;}=Array.Empty<MobState>();
        public MobPopulationState Population {get;init;}
        public ArrowState[] Arrows {get;init;}=Array.Empty<ArrowState>();
        public ArrowState[] Snowballs {get;init;}=Array.Empty<ArrowState>();
        public BoatState[] Boats {get;init;}=Array.Empty<BoatState>();
        public double Time {get;init;}
        public GameMode Mode {get;init;}
        public Difficulty Difficulty {get;init;}
        public bool Cheats {get;init;}
        public SeasonsMode Seasons {get;init;}
        public Season? SeasonOverride {get;init;}
        public WeatherState Weather {get;init;}
        public bool VariedGeneration {get;init;}
        public bool NoiseBiomes {get;init;}
        public TeleporterPairRecord[] Teleporters {get;init;}
    }
    private static RegisteredPlayer CaptureRegisteredPlayer(WorldSave save)
    {
        var inventory=save.Inventory??Inventories.Inventory.CreateNewWorld();var w=save.World;
        return new(){Dimension=w.Dimension.Value,Inventory=Enumerable.Range(0,36).Select(i=>inventory[i]).ToArray(),Armor=Enumerable.Range(0,Inventories.Inventory.EquipmentSlotCount).Select(inventory.Equipped).ToArray(),Selected=inventory.SelectedSlot,
            Health=save.Health,ExactHealth=save.ExactHealth<0?save.Health:save.ExactHealth,Burning=save.PlayerFire,Drops=save.DroppedItems??Array.Empty<DroppedItemState>(),
            Pigs=save.Pigs??Array.Empty<PigState>(),Mobs=save.Mobs??Array.Empty<MobState>(),Hostiles=save.Hostiles??Array.Empty<MobState>(),Population=save.Population??MobPopulationState.FromLiving(save.Pigs??Array.Empty<PigState>(),save.Mobs??Array.Empty<MobState>()),
            Arrows=save.Arrows??Array.Empty<ArrowState>(),Snowballs=save.Snowballs??Array.Empty<ArrowState>(),Boats=save.Boats??Array.Empty<BoatState>(),Time=w.Time.Seconds,Mode=w.SavedGameMode??GameMode.Survival,Difficulty=w.SavedDifficulty,Cheats=w.AllowCheats,
            Seasons=w.Seasons.Mode,SeasonOverride=w.Seasons.Override,Weather=w.Weather.Capture(),VariedGeneration=w.Climate.VariedGeneration,NoiseBiomes=w.Climate.NoiseBiomes,
            Teleporters=w.Teleporters.Capture()};
    }
    internal static void WriteRegistered(Stream destination,WorldSave save)
    {
        if(save.World.IsInfinite)throw new ArgumentException("Use the Infinite checkpoint writer.");
        save.World.ValidatePairedPlants();ValidateStructures(save.World,registered:true);
        var player=CaptureRegisteredPlayer(save);ValidateRegisteredPlayer(save.World,player,save.PlayerPosition,save.Yaw,save.Pitch);
        byte[] header=ContainerHeader(save,16);Span<byte> options=stackalloc byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(options,2);BinaryPrimitives.WriteInt32LittleEndian(options[4..],1);
        BinaryPrimitives.WriteInt32LittleEndian(options[8..],RegisteredFrameLimit);BinaryPrimitives.WriteInt32LittleEndian(options[12..],2);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);using var target=new HashedWriteStream(destination,hash);
        target.Write(header);target.Write(options);using(var metadata=IncrementalHash.CreateHash(HashAlgorithmName.SHA256)){metadata.AppendData(header);metadata.AppendData(options);target.Write(metadata.GetHashAndReset());}
        using var codec=new SaveCompression();
        void Frame(uint tag,int sequence,byte[] raw)
        {
            if(raw.Length>RegisteredFrameLimit)throw new InvalidDataException("Registered record exceeds its decoded budget.");
            byte[] packed=new byte[raw.Length+raw.Length/128+4096];int length=raw.Length==0?0:codec.Compress(SaveCodec.Zstandard,raw,packed);
            bool compressed=length<raw.Length;var payload=compressed?packed.AsSpan(0,length):raw.AsSpan();
            Span<byte> record=stackalloc byte[RecordHeaderBytes];RecordHeader(record,tag,sequence,raw,payload.Length,compressed?SaveCodec.Zstandard:SaveCodec.Stored);target.Write(record);target.Write(payload);
        }
        Frame(1,0,StreamingJson.Encode(player));int index=0;
        foreach(var chunk in save.World.Chunks)
        {
            var address=new ChunkAddress(chunk.X,chunk.Z);var gameplay=save.World.CaptureGameplay(address) with{Structures=Array.Empty<StructureState>(),Passive=Array.Empty<LocatedMob>(),Hostile=Array.Empty<LocatedMob>(),Drops=Array.Empty<LocatedDrop>(),Arrows=Array.Empty<LocatedArrow>(),Respawns=Array.Empty<MobRespawnState>()};
            Frame(2,index++,new ChunkSnapshot(address,BetaDensityGenerator.Version,null,Metadata:StreamingJson.Encode(gameplay),StateData:chunk.Storage).Encode());
        }
        Frame(0,0,Array.Empty<byte>());destination.Write(hash.GetHashAndReset());
    }
    private static (byte[] Header,WorldMetadata Metadata) ReadRegisteredHeader(Stream source)
    {
        byte[] prefix=new byte[28];source.ReadExactly(prefix);int length=BinaryPrimitives.ReadInt32LittleEndian(prefix.AsSpan(24));if(length<1||length>MaxNameBytes)throw new InvalidDataException("Invalid registered metadata length.");
        byte[] header=new byte[52+length];prefix.CopyTo(header,0);source.ReadExactly(header.AsSpan(28));
        using var r=new BinaryReader(new MemoryStream(header,false),Utf8);var metadata=ReadHeader(r);
        if(metadata.Version!=16||metadata.StoredHeight!=World.Height)throw new InvalidDataException("Unsupported registered world version.");
        byte[] options=new byte[16];source.ReadExactly(options);
        if(BinaryPrimitives.ReadInt32LittleEndian(options)!=2||BinaryPrimitives.ReadInt32LittleEndian(options.AsSpan(4))!=1||BinaryPrimitives.ReadInt32LittleEndian(options.AsSpan(8))!=RegisteredFrameLimit||BinaryPrimitives.ReadInt32LittleEndian(options.AsSpan(12))!=2)throw new InvalidDataException("Unsupported registered world layout.");
        byte[] expected=new byte[32];source.ReadExactly(expected);using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);hash.AppendData(header);hash.AppendData(options);
        if(!CryptographicOperations.FixedTimeEquals(expected,hash.GetHashAndReset()))throw new InvalidDataException("Registered metadata checksum failed.");
        return(header,metadata);
    }
    internal static WorldSave ReadRegistered(Stream source)
    {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);using var hashed=new HashedReadStream(source,hash);var info=ReadRegisteredHeader(hashed);var metadata=info.Metadata;
        using var codec=new SaveCompression();
        (uint Tag,int Sequence,byte[] Raw) Frame()
        {
            byte[] h=new byte[RecordHeaderBytes];hashed.ReadExactly(h);uint tag=BinaryPrimitives.ReadUInt32LittleEndian(h);int sequence=BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(12)),raw=BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(16)),packed=BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(20));
            if(BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(4))!=1||BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(6))!=RequiredRecord||h[8] is not (0 or 2)||h[9]!=0||h[10]!=0||h[11]!=0||raw<0||raw>RegisteredFrameLimit||packed<0||packed>raw+raw/128+4096)throw new InvalidDataException("Invalid registered frame.");
            byte[] bytes=new byte[packed],decoded=new byte[raw];hashed.ReadExactly(bytes);codec.Decompress((SaveCodec)h[8],bytes,decoded);
            if(!CryptographicOperations.FixedTimeEquals(h.AsSpan(24,32),SHA256.HashData(decoded)))throw new InvalidDataException("Registered record checksum failed.");return(tag,sequence,decoded);
        }
        var core=Frame();if(core.Tag!=1||core.Sequence!=0)throw new InvalidDataException("Missing registered player record.");var player=StreamingJson.Decode<RegisteredPlayer>(core.Raw);
        var world=new World(metadata.Seed,metadata.Size,false,player.Seasons){Dimension=new(player.Dimension)};world.SavedDifficulty=player.Difficulty;world.SavedGameMode=player.Mode;world.AllowCheats=player.Cheats;
        if(player.SeasonOverride.HasValue)world.Seasons.RestoreOverride(player.SeasonOverride);
        for(int i=0;i<world.ChunkCount;i++)
        {
            var record=Frame();if(record.Tag!=2||record.Sequence!=i)throw new InvalidDataException("Missing or unordered registered chunks.");
            var chunk=world.Chunks[i];var address=new ChunkAddress(chunk.X,chunk.Z);var snapshot=ChunkSnapshot.Decode(address,record.Raw);
            chunk.ShareStorage(snapshot.StateData??MDSM.ContentModel.PaletteChunk.FromLegacy(snapshot.Blocks));chunk.RebuildCaches();
            if(snapshot.Metadata!=null)world.RestoreGameplay(address,StreamingJson.Decode<ChunkGameplay>(snapshot.Metadata),true);
            world.Structures.IndexChunk(chunk);
        }
        var end=Frame();if(end.Tag!=0||end.Sequence!=0||end.Raw.Length!=0)throw new InvalidDataException("Missing registered end record.");
        byte[] checksum=new byte[32];source.ReadExactly(checksum);if(!CryptographicOperations.FixedTimeEquals(checksum,hash.GetHashAndReset())||source.ReadByte()!=-1)throw new InvalidDataException("Registered world checksum/trailing bytes.");
        ValidateRegisteredPlayer(world,player,metadata.PlayerPosition,metadata.Yaw,metadata.Pitch);world.ValidatePairedPlants();ValidateStructures(world,registered:true);
        var inventory=new Inventory{SelectedSlot=player.Selected};for(int i=0;i<36;i++)inventory.SetSlot(i,player.Inventory[i]);for(int i=0;i<Math.Min(player.Armor.Length,Inventory.EquipmentSlotCount);i++)inventory.SetEquipment(i,player.Armor[i]);
        if(player.Teleporters!=null)world.Teleporters.Restore(player.Teleporters);
        ValidateOwnership(inventory,player.Drops,world.Containers.Capture());world.Time.Restore(player.Time);world.Weather.Restore(player.Weather);world.Climate.VariedGeneration=player.VariedGeneration;world.Climate.NoiseBiomes=player.NoiseBiomes;
        foreach(var chunk in world.Chunks)world.Electricity.Publish(chunk);
        return new(world,metadata.Name,metadata.PlayerPosition,metadata.Yaw,metadata.Pitch,inventory,player.Drops,player.Health,player.Pigs,player.Mobs,player.Population??MobPopulationState.FromLiving(player.Pigs,player.Mobs),player.Arrows,player.Hostiles,player.ExactHealth,player.Snowballs,player.Burning,Boats:player.Boats??Array.Empty<BoatState>());
    }
    private static void ValidateRegisteredPlayer(World world,RegisteredPlayer p,Vector3 position,float yaw,float pitch)
    {
        ValidatePose(position,yaw,pitch,world.Size);ValidateHealth(p.Health);ValidateBurn(p.Burning);
        if(p.Inventory?.Length!=36||p.Armor?.Length is not (4 or 5)||p.Selected is <0 or >8||!double.IsFinite(p.ExactHealth)||p.ExactHealth<0||p.ExactHealth>20||Math.Ceiling(p.ExactHealth)!=p.Health||!Enum.IsDefined(p.Mode)||!Enum.IsDefined(p.Difficulty)||!Enum.IsDefined(p.Seasons)||(p.SeasonOverride.HasValue&&!Enum.IsDefined(p.SeasonOverride.Value))||!double.IsFinite(p.Time)||p.Time<0||p.Time>=1200||p.Drops==null||p.Pigs==null||p.Mobs==null||p.Hostiles==null||p.Arrows==null||p.Snowballs==null||p.Hostiles.Length>HostilePopulation.Maximum||p.Drops.Length>DroppedItems.MaximumEntities||p.Pigs.Length+p.Mobs.Length>PassiveMobPopulation.MaximumMobs||p.Arrows.Length+p.Snowballs.Length>Projectiles.Maximum)throw new InvalidDataException("Invalid registered player/world state.");
        foreach(var drop in p.Drops)DroppedItems.Validate(drop,world.Size);foreach(var pig in p.Pigs)PassiveMobPopulation.Validate(pig.ToMobState(),world.Size);foreach(var mob in p.Mobs)PassiveMobPopulation.Validate(mob,world.Size);foreach(var mob in p.Hostiles)HostilePopulation.Validate(mob,world);foreach(var arrow in p.Arrows.Concat(p.Snowballs))Projectiles.Validate(arrow,world);
        (p.Population??MobPopulationState.FromLiving(p.Pigs,p.Mobs)).Validate(MobPopulationState.LivingCounts(p.Pigs,p.Mobs));
    }
    internal static byte[] RegisteredFingerprint(WorldSave save)
    {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);using var sink=new HashedWriteStream(Stream.Null,hash);WriteRegistered(sink,save);return hash.GetHashAndReset();
    }
}
