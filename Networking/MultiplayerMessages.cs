using System;
using MDSM.ContentModel;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

[Flags]
public enum PlayerPoseFlags : byte
{
    None = 0,
    Crouching = 1 << 0,
    Walking = 1 << 1,
    Swinging = 1 << 2,
    Flying = 1 << 3,
    Grounded = 1 << 4,
    Hurt = 1 << 5,
    Dead = 1 << 6,
    Swimming = 1 << 7
}

public enum InteractionKind : byte
{
    PlayerJoin = 1, BlockBreak = 2, BlockPlace = 3, BlockUse = 4,
    InventoryAction = 5, ContainerOpen = 6, EatItem = 7, AttackEntity = 8,
    RespawnRequest = 9, DropSelected = 10, ProjectileFire = 11,
    InteractEntity = 12, BedSleep = 13, SignEdit = 14, ChatMessage = 15, PickBlock = 16, BoatAction = 17
}

public enum WorldStateKind : byte
{
    Snapshot = 1, ClockAndWeather = 2, PlayerCorrection = 3, BlockDelta = 4,
    InventorySync = 5, ContainerSync = 6, ContainerClose = 7, PlayerVitals = 8,
    SleepState = 9, SignSync = 10, ChatBroadcast = 11, MachineStats = 12, TowerLights = 13, BoatStates = 14, TntStates = 15, BlockDeltaBatch = 16
}

public enum EntityLifecycleKind : byte
{
    PlayerJoined = 1, PlayerLeft = 2,
    MobSpawned = 3, DropSpawned = 4, ProjectileSpawned = 5, EntityRemoved = 6,
    FallingSpawned = 7
}

public enum ChunkRequestAction : byte { Subscribe = 1, Unsubscribe = 2 }

public enum InventoryActionKind : byte
{
    Click = 1,
    ShiftClick = 2,
    DoubleClick = 3,
    CraftOutput = 4,
    DropCursor = 5,
    DropHovered = 6,
    CreativeGrant = 7,
    DeleteCursor = 8,
    SelectRecipe = 9,
    OpenCrafting = 10,
    CloseInterface = 11,
    SelectHotbar = 12,
    EquipSelected = 13,
    QuickDelete = 14
}

[Flags]
public enum WorldEntityFlags : byte
{
    None = 0,
    Walking = 1 << 0,
    Hurt = 1 << 1,
    Sheared = 1 << 2,
    Baby = 1 << 3,
    Hostile = 1 << 4,
    Discontent = 1 << 5
}

public enum BoatActionKind : byte { Place = 1, ToggleMount = 2, Hit = 3, Steer = 4 }

public readonly record struct ChunkRequestPacket(ChunkRequestAction Action, ChunkAddress Address);

public readonly record struct ChunkSlicePacket(uint TransferId, ChunkAddress Address, int CompressedBytes,
    int UncompressedBytes, ushort SliceIndex, ushort SliceCount, byte[] Data);

public readonly record struct BlockDeltaPacket(Point3 Cell, RegisteredBlockState State);

public readonly record struct BlockBreakRequestPacket(Point3 Cell);
public readonly record struct BlockPlaceRequestPacket(Point3 Cell, Point3 Normal, float Yaw, byte HotbarSlot, string ItemKey, bool UpperHalf = false);
public readonly record struct BlockUseRequestPacket(Point3 Cell);

public readonly record struct PlayerJoinPacket(Guid PlayerId, string Name, byte ColorIndex = 0);

public readonly record struct PlayerInputPacket(uint Sequence, WorldPosition Position, float Yaw, float Pitch,
    float WalkPhase, PlayerPoseFlags Flags, string HeldItemKey);

public readonly record struct WorldSnapshotPacket(int Seed, int GeneratorVersion, GameMode GameMode, Difficulty Difficulty,
    bool AllowCheats, double TimeOfDay, bool WeatherActive, double WeatherX, double WeatherZ, float WeatherRadius,
    WorldPosition Spawn, string WorldName, string HostName, string GeneratorKey, uint AssignedPeerId = 0,
    SeasonsMode Seasons = SeasonsMode.Off, Season CurrentSeason = Season.Spring, Season? SeasonOverride = null, bool NoiseBiomes = true);

public readonly record struct WorldClockPacket(double TimeOfDay, bool WeatherActive, double WeatherX, double WeatherZ,
    float WeatherRadius, GameMode GameMode, Difficulty Difficulty, Season CurrentSeason = Season.Spring);

public readonly record struct PlayerCorrectionPacket(uint LastSequence, WorldPosition Position, double Health, bool Dead);

public readonly record struct EntityLifecyclePacket(EntityLifecycleKind Kind, uint PeerId, Guid PlayerId, string Name,
    WorldPosition Position, float Yaw, float Pitch, byte ColorIndex = 0);

public readonly record struct EntityStatePacket(uint Tick, uint PeerId, WorldPosition Position, float Yaw, float Pitch,
    float WalkPhase, PlayerPoseFlags Flags, string HeldItemKey);

public readonly record struct InventoryActionPacket(InventoryActionKind Kind, byte Region = 0, short Slot = 0,
    byte Flags = 0, int Argument = 0, string ItemKey = "");

public readonly record struct ContainerOpenRequestPacket(Point3 Cell);
public readonly record struct EatItemRequestPacket(byte HotbarSlot);
public readonly record struct AttackEntityRequestPacket(uint EntityId, byte HotbarSlot);
public readonly record struct DropSelectedRequestPacket(byte HotbarSlot, bool WholeStack);
public readonly record struct ProjectileFireRequestPacket(ProjectileKind Kind, byte HotbarSlot, WorldPosition Origin,
    float DirX, float DirY, float DirZ, float Power);
public readonly record struct InteractEntityRequestPacket(uint EntityId, byte HotbarSlot);
public readonly record struct BedSleepRequestPacket(bool Enter, Point3 Cell);
public readonly record struct SignEditRequestPacket(Point3 Cell, string Text);
public readonly record struct ChatMessageRequestPacket(string Text);
public readonly record struct PickBlockRequestPacket(Point3 Cell);

public readonly record struct SleepStatePacket(bool Sleeping, Point3 BedCell, string Notice);
public readonly record struct SignSyncPacket(Point3 Cell, string Text);
public readonly record struct ChatBroadcastPacket(string Sender, string Text);
public readonly record struct MachineStatsPacket(Point3 Cell, double Production, double Consumption, double Available,
    double Requested, int Sources, int Outputs, int Consumers, double Supply, double Allocated, double FlowWatts,
    double CapacityWh, int BatteryCount, bool Ready, string Status);
public readonly record struct TowerLightsPacket(Point3[] ActiveLamps);
public readonly record struct FallingSpawnPacket(uint EntityId, string BlockKey, WorldPosition Position);

public readonly record struct InventorySyncPacket(byte StartSlot, ItemStack[] Slots, bool HasExtras, byte SelectedSlot,
    ItemStack Cursor, ItemStack[] Armor, byte CraftWidth, byte CraftStation, ItemStack[] CraftingSlots,
    bool ForceSelectedSlot = false, bool HasArmorAndCursor = true, bool HasCrafting = true);

public readonly record struct ContainerSyncPacket(Point3 Cell, string BlockKey, byte TotalSlots, byte StartSlot,
    ItemStack[] Slots, bool OpenWindow, double Progress, double Burn, double BurnTotal, int SelectedRecipe, double EnergyWh);

public readonly record struct ContainerClosePacket(Point3 Cell);

public readonly record struct PlayerVitalsPacket(double Health, bool Dead, float Breath, float BurningSeconds,
    bool Respawned, WorldPosition Position);

public readonly record struct MobSpawnPacket(uint EntityId, MobSpecies Species, WorldPosition Position, float Yaw,
    int Health, WorldEntityFlags Flags);

public readonly record struct DropSpawnPacket(uint EntityId, ItemStack Stack, WorldPosition Position, float Phase);

public readonly record struct ProjectileSpawnPacket(uint EntityId, ProjectileKind Kind, bool Hostile,
    WorldPosition Position, float VelX, float VelY, float VelZ);

public readonly record struct WorldEntityStatePacket(uint Tick, uint EntityId, WorldPosition Position, float Yaw,
    float WalkPhase, WorldEntityFlags Flags, short Health, byte Count);

public readonly record struct BoatActionRequestPacket(BoatActionKind Kind, uint BoatId, byte HotbarSlot,
    float X, float Y, float Z, float Yaw, bool Flag = false);
