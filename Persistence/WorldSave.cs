using Microsoft.Xna.Framework;
using System;

using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;
using MDSM.Core;
using MDSM.Audio;

namespace MDSM.Persistence;

public sealed record WorldSave(World World, string Name, Vector3 PlayerPosition, float Yaw, float Pitch,
    Inventory Inventory = null, DroppedItemState[] DroppedItems = null, int Health = Player.MaximumHealth, PigState[] Pigs = null,
    MobState[] Mobs = null, MobPopulationState Population = null,ArrowState[] Arrows=null,MobState[] Hostiles=null,double ExactHealth=-1,ArrowState[] Snowballs=null,BurningState PlayerFire=default,
    MDSM.Worlds.Streaming.WorldPosition? ExactPosition=null,BoatState[] Boats=null); // Mobs contains non-pig species.

public sealed record WorldMetadata(string Name, int Seed, Vector3 PlayerPosition, float Yaw, float Pitch,
    WorldSize Size = WorldSize.Normal, int Version = 1, int StoredHeight = World.Height)
{
    public int StoredBlockCount => checked(Size.Width() * StoredHeight * Size.Width());
    public bool ExpandsHeight => StoredHeight != World.Height;
}

// A session has no GPU resources. The renderer is replaced/disposed by Game1.
public sealed partial class GameSession
{
    public string Id { get; }
    public string Name { get; }
    public World World { get; }
    public Player Player { get; }
    public Camera Camera { get; }
    public Inventory Inventory { get; }
    public InventoryInteraction InventoryInteraction { get; }
    public SoundEvents Sounds { get; }=new();
    public CraftingGrid Crafting { get; private set; } = new(2);
    public DroppedItems Items { get; }
    public Projectiles Projectiles { get; }
    public BoatCollection Boats { get; }
    public TntCollection Tnt { get; }
    public BowController Bow { get; }=new();
    public ViewBobbing Bobbing { get; }=new();
    public ViewModelSwing Swing { get; }=new();
    public FirstPersonHand Hand { get; }=new();
    public BedSleepController Sleep { get; }=new();
    public PlayerVisualTracker PlayerVisual { get; }=new();
    public EnvironmentalHazards Hazards {get;}=new();
    public TeleporterController Teleporters { get; } = new();
    internal Action<Guid> ProjectileWear { get; }
    public Point3? ContainerCell { get; private set; }
    public BlockContainer ActiveContainer=>ContainerCell.HasValue?World.Containers.View(ContainerCell.Value):null;
    public MiningController Mining { get; } = new();
    public CombatController Combat { get; } = new();
    public bool Fullbright { get; set; }
    public bool GottaDigFast { get; set; }
    public bool ChunkBorders { get; set; }
    public PassiveMobPopulation Mobs { get; }
    public HostilePopulation Hostiles { get; }
    public BossEncounterTracker Bosses { get; } = new();
    private bool _deathHandled;
    public bool UndroppedDeathItems { get; private set; }
    private string _equipmentNotice;
    public string TakeEquipmentNotice(){string notice=_equipmentNotice;_equipmentNotice=null;return notice;}
    public void ApplySettings(GameSettings settings)
    {
        if (!World.AllowCheats)
        {
            settings.GameMode = World.SavedGameMode ?? GameMode.Survival;
            settings.Difficulty = World.SavedDifficulty;
        }
        bool modeChanged = Player.Settings.GameMode != settings.GameMode || _appliedMode != settings.GameMode;
        Player.Settings = settings;
        World.SavedGameMode=settings.GameMode;
        World.SavedDifficulty=settings.Difficulty;
        World.SuppressSupportDrops=Player.Creative;
        if (modeChanged) { Player.StopMovement(); Player.Breath.Reset();if(Player.Creative)Player.Burning.Reset(); Mining.Reset(); Bow.Cancel(); Bobbing.Reset(); Hand.Reset(); }
        _appliedMode = settings.GameMode;
        Camera.FieldOfView = settings.FieldOfView;
        Camera.Sensitivity = settings.MouseSensitivity;
        int effectiveRender = World.IsRemote ? Math.Min(settings.RenderDistance, 8) : settings.RenderDistance;
        Camera.ViewFarPlane = Camera.FarPlaneForRenderDistance(effectiveRender);
        World.SetRenderDistance(effectiveRender);
        Hostiles.ApplySettings(settings);
        if(World.IsInfinite&&settings.Difficulty==Difficulty.Peaceful)World.ClearDormantHostiles();
    }
    private GameMode _appliedMode;

    public GameSession(string id, WorldSave save)
    {
        Id = id;
        ProjectileWear=WearEquipment;
        Name = save.Name;
        World = save.World;
        Inventory = save.Inventory?.Clone() ?? Inventory.CreateNewWorld();
        Inventory.EquipmentBroken+=item=>{_equipmentNotice=MDSM.Inventories.Items.Name(item)+" BROKE";Sounds.Local(SoundKind.ToolBreak);};
        InventoryInteraction = new InventoryInteraction(Inventory);
        Items = new DroppedItems(World, save.DroppedItems);
        World.LiveDrops=Items;
        World.Sounds=Sounds;
        Projectiles=new Projectiles(World,save.Arrows,save.Snowballs);
        Boats=new BoatCollection(World,save.Boats);
        Tnt=new TntCollection(World);
        Mobs = new PassiveMobPopulation(World, save.Pigs, save.Mobs, save.Population);
        Hostiles=new HostilePopulation(World,save.Hostiles);
        World.LiveMobs=Mobs;
        World.LiveHostiles=Hostiles;World.LiveProjectiles=Projectiles;World.LiveBoats=Boats;World.LiveTnt=Tnt;
        World.RefreshSimulationWindow();
        Player = new Player(save.PlayerPosition, save.Health,Inventory);
        Player.Bind(World);
        if(save.ExactPosition.HasValue)Player.SetAbsolute(save.ExactPosition.Value);
        Player.Settings=new GameSettings{GameMode=World.SavedGameMode??GameMode.Survival,Difficulty=World.SavedDifficulty};
        Player.Sounds=Sounds;
        World.SuppressSupportDrops=Player.Creative;
        if(save.ExactHealth>=0)Player.RestoreFraction(save.ExactHealth);
        Player.Burning.Restore(save.PlayerFire);
        if (Player.IsDead) Player.Respawn(World); // Saved drops already exist; never drop again on load.
        Camera = new Camera { Position = Player.EyePosition };
        Camera.RestoreOrientation(save.Yaw, save.Pitch);
    }

    public WorldSave Capture()
    {
        if (!TryReturnInterfaceItems())
            throw new System.InvalidOperationException("Make room for held items and crafting ingredients before saving.");
        return new(World, Name, Player.Position, Sleep.IsSleeping?Sleep.ReturnYaw:Camera.Yaw, Sleep.IsSleeping?Sleep.ReturnPitch:Camera.Pitch, Inventory.Clone(), Items.Capture(), Player.Health,
            Mobs.CapturePigs(), Mobs.CaptureOthers(), Mobs.CapturePopulation(),Projectiles.Capture(),Hostiles.Capture(),Player.HealthValue,Projectiles.CaptureSnowballs(),Player.Burning.Capture(),World.IsInfinite?Player.AbsolutePosition:null,Boats.Capture());
    }

    public bool TryOpenCrafting(int width,CraftingStation station=CraftingStation.Standard)
    {
        if (Player.IsDead || width is not (2 or 3) || !TryReturnInterfaceItems()) return false;
        ContainerCell=null;
        Crafting = new CraftingGrid(width,station);
        return true;
    }

    public bool TryOpenCraftingTable(BlockHit? hit)
    {
        if(hit is not BlockHit target || !(target.Distance>=0 && target.Distance<=BlockRaycaster.Reach))return false;
        return World.GetBlock(target.Cell.X,target.Cell.Y,target.Cell.Z) switch
        {
            BlockType.CraftingTable => TryOpenCrafting(3),
            BlockType.MetalworkingBench => TryOpenCrafting(3,CraftingStation.Metalworking),
            _ => false
        };
    }

    public bool TryOpenContainer(BlockHit hit)
    {
        if(Player.IsDead || !float.IsFinite(hit.Distance) || hit.Distance<0 || hit.Distance>BlockRaycaster.Reach
            || !BlockEntities.HasState(World.GetBlock(hit.Cell.X,hit.Cell.Y,hit.Cell.Z)) || !TryReturnInterfaceItems())return false;
        ContainerCell=hit.Cell;World.Containers.Get(hit.Cell);
        if(World.GetBlock(hit.Cell.X,hit.Cell.Y,hit.Cell.Z)==BlockType.Chest)Sounds.At(SoundKind.ChestOpen,World.Center(hit.Cell));return true;
    }
    public void CloseInterface()
    {if(ActiveContainer?.Block==BlockType.Chest)Sounds.At(SoundKind.ChestClose,World.Center(ContainerCell.Value));ContainerCell=null;}
    internal void SetRemoteContainer(Point3? cell) => ContainerCell = cell;
    internal void SetRemoteCrafting(int width, CraftingStation station)
    {
        if (width is 2 or 3 && (Crafting.Width != width || Crafting.Station != station))
            Crafting = new CraftingGrid(width, station);
    }
    public void WearEquipment(Guid id)
    {
        if(id==Guid.Empty)return;
        if(Inventory.Wear(id) || InventoryInteraction.Wear(id) || Items.Wear(id))return;
        for(int i=0;i<Crafting.SlotCount;i++)if(Crafting[i].InstanceId==id){Crafting.SetSlot(i,Crafting[i].Wear());return;}
        foreach(var entry in World.Containers.Entries.Values)if(entry.Wear(id))return;
    }

    // Inputs and cursor remain owned until inserted or spawned successfully. On an
    // exceptional clearance/entity-limit failure, keep the interface/session open.
    public bool TryReturnInterfaceItems()
    {
        if (!InventoryInteraction.TryReturnCursor() && DropPlacement.TryFind(World, Player, Camera.HorizontalForward, !Player.IsDead, out Vector3 cursorPosition))
            InventoryInteraction.TryDropCursor(Items, cursorPosition, DroppedItems.DeliberatePickupDelay);
        for (int i = 0; i < Crafting.SlotCount; i++)
        {
            ItemStack stack = Crafting[i]; if (stack.IsEmpty) continue;
            ItemStack remaining = Inventory.Add(stack);
            Crafting.SetSlot(i, remaining);
            if (!remaining.IsEmpty && DropPlacement.TryFind(World, Player, Camera.HorizontalForward, !Player.IsDead, out Vector3 position)
                && Items.TrySpawn(Crafting[i], position, DroppedItems.DeliberatePickupDelay)) Crafting.SetSlot(i, default);
        }
        if (!InventoryInteraction.Cursor.IsEmpty) return false;
        for (int i = 0; i < Crafting.SlotCount; i++) if (!Crafting[i].IsEmpty) return false;
        return true;
    }

    public bool HandleDeath()
    {
        if (!Player.IsDead || _deathHandled) return false;
        Sleep.Cancel(Camera);
        Boats.DismountLocal(Player);
        _deathHandled = true;
        ContainerCell=null;Bow.Cancel();
        UndroppedDeathItems = false;
        Mining.Reset(); Player.StopMovement();
        bool hasPosition = DropPlacement.TryFind(World, Player, Camera.HorizontalForward, false, out Vector3 position);
        if (!InventoryInteraction.Cursor.IsEmpty && (!hasPosition
            || !InventoryInteraction.TryDropCursor(Items, position, DroppedItems.DeliberatePickupDelay))) UndroppedDeathItems = true;
        for (int slot = 0; slot < Crafting.SlotCount; slot++)
        {
            ItemStack stack = Crafting[slot]; if (stack.IsEmpty) continue;
            if (hasPosition && Items.TrySpawn(stack, position, DroppedItems.DeliberatePickupDelay)) Crafting.SetSlot(slot, default);
            else UndroppedDeathItems = true;
        }
        for (int slot = 0; slot < Inventory.SlotCount; slot++)
        {
            ItemStack stack = Inventory[slot];
            if (stack.IsEmpty) continue;
            if (hasPosition && Items.TrySpawn(stack, position, DroppedItems.DeliberatePickupDelay)) Inventory.SetSlot(slot, default);
            else UndroppedDeathItems = true; // Explicit capacity/clearance failure retains ownership.
        }
        for(int slot=0;slot<Inventory.EquipmentSlotCount;slot++)
        {
            ItemStack stack=Inventory.Equipped(slot);if(stack.IsEmpty)continue;
            if(hasPosition && Items.TrySpawn(stack,position,DroppedItems.DeliberatePickupDelay))Inventory.SetEquipment(slot,default);else UndroppedDeathItems=true;
        }
        Camera.Position = Player.EyePosition;
        return true;
    }

    public void Respawn()
    {
        Sleep.Cancel(Camera);
        Player.Respawn(World); Mining.Reset(); _deathHandled = false;
        Camera.Position = Player.EyePosition; Camera.RestoreOrientation(0, 0);
    }

    public bool DropCursor(bool wholeStack = true,bool thrown=false)
    {
        return !Player.IsDead && DropPlacement.TryFind(World, Player, Camera.HorizontalForward, true, out Vector3 position)
            && InventoryInteraction.TryDropCursor(Items, position, DroppedItems.DeliberatePickupDelay, wholeStack,thrown?DropPlacement.ThrowVelocity(Camera.Forward):Vector3.Zero);
    }
    internal bool TryDropStack(ItemStack stack, bool wholeStack, out ItemStack remaining)
    {
        remaining = stack;
        if (Player.IsDead || stack.IsEmpty || !DropPlacement.TryFind(World, Player, Camera.HorizontalForward, true, out Vector3 position)) return false;
        int count = wholeStack ? stack.Count : 1;
        if (!Items.TrySpawn(stack.WithCount(count), position, DroppedItems.DeliberatePickupDelay,DropPlacement.ThrowVelocity(Camera.Forward))) return false;
        remaining = stack.WithCount(stack.Count - count);
        return true;
    }
    public bool DropSelected(bool wholeStack = false)
    {
        if (!TryDropStack(Inventory.Selected, wholeStack, out ItemStack remaining)) return false;
        Inventory.SetSlot(Inventory.SelectedSlot, remaining);
        return true;
    }
}
