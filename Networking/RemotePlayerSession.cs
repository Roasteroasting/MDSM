using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MDSM.Core;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Networking;

internal readonly record struct WorldEntitySnapshot(WorldPosition Position, float Yaw, float WalkPhase, WorldEntityFlags Flags, short Health, byte Count);

public sealed class RemotePlayerSession
{
    public uint ConnectionId { get; }
    public Guid PlayerId { get; internal set; }
    public string Name { get; internal set; } = "PLAYER";
    public byte ColorIndex { get; internal set; }
    public bool Joined { get; internal set; }
    public bool IsOperator { get; internal set; }
    public GameSettings PlayerSettings { get; } = new();
    public Player Player { get; internal set; }
    public Inventory Inventory { get; } = Inventory.CreateNewWorld();
    public InventoryInteraction InventoryInteraction { get; }
    public CraftingGrid Crafting { get; internal set; } = new(2);
    public Point3? ContainerCell { get; internal set; }
    public float Yaw { get; internal set; }
    public float Pitch { get; internal set; }
    public float WalkPhase { get; internal set; }
    public PlayerPoseFlags Flags { get; internal set; }
    public string HeldItemKey { get; internal set; } = "";
    public uint LastInputSequence { get; internal set; }
    public RemotePlayerVisual Visual { get; internal set; }
    internal readonly HashSet<ChunkAddress> SubscribedChunks = new();
    internal readonly HashSet<ChunkAddress> SentChunks = new();
    internal readonly HashSet<ChunkAddress> FailedChunks = new();
    internal readonly Dictionary<ChunkAddress, byte> ChunkRetries = new();
    internal readonly Queue<(ChunkAddress Address, byte[] Data)> PendingSlices = new();
    internal readonly Queue<(ChunkAddress? Chunk, byte[] Data)> PendingWorldState = new();
    internal readonly Queue<(MessageType Type, byte[] Data)> PendingControl = new();
    internal bool InventoryDirty;
    internal bool ForceHotbarSync;
    internal bool VitalsDirty;
    internal bool ClockDirty;
    internal bool ContainerDirty;
    internal bool PendingContainerOpen;
    internal float AttackCooldown;
    internal readonly FallTracker Fall = new();
    internal bool WasGrounded = true;
    internal double CactusSeconds;
    internal bool TouchingCactus;
    internal double LavaSeconds;
    internal DepthHeatTracker DepthHeat;
    internal double LastKnownHealth = Player.MaximumHealth;
    internal double LastSyncedBreath = BreathMeter.Capacity;
    internal double LastSyncedBurning;
    internal bool Sleeping;
    internal Point3 BedCell;
    internal Vector3 BoatMovement;
    internal bool BoatCrouch;
    internal double LastBoatSteerAge;
    internal bool WasInBoat;
    internal bool HadBoats;
    internal bool HadTnt;
    internal double TeleportGraceSeconds;
    internal WorldPosition TeleportTarget;
    internal double TeleporterCooldown;
    internal Point3? TeleporterLatch;
    internal double KnockbackHoldSeconds;
    internal readonly HashSet<uint> TrackedEntities = new();
    internal readonly Dictionary<uint, WorldEntitySnapshot> SentEntities = new();
    public ChunkAddress ChunkCenter => Player == null ? new(0, 0) : ChunkAddress.At((long)Math.Floor(Player.AbsolutePosition.X), (long)Math.Floor(Player.AbsolutePosition.Z));

    internal RemotePlayerSession(uint connectionId)
    {
        ConnectionId = connectionId;
        InventoryInteraction = new InventoryInteraction(Inventory);
    }
}
