using System;
using System.Collections.Generic;
using System.IO;
using MDSM.Inventories;
using MDSM.Audio;

namespace MDSM.Worlds;

public readonly record struct SmeltingRecipe(ItemId Input,ItemId Output);
public static class Smelting
{
    public const double Seconds=10;
    public const double MaximumBurnSeconds=1000;
    public static readonly SmeltingRecipe[] Recipes={new(Items.FromBlock(BlockType.Sand),Items.FromBlock(BlockType.Glass)),
        new(Items.FromBlock(BlockType.IronOre),Items.IronIngot),new(Items.FromBlock(BlockType.WoodLog),Items.Charcoal),new(Items.RawPorkchop,Items.CookedPorkchop),new(Items.Potato,Items.BakedPotato),new(MeatContent.RawBeef,MeatContent.Steak),new(MeatContent.RawChicken,MeatContent.CookedChicken),new(MeatContent.RawMutton,MeatContent.CookedMutton),
        new(Items.FromBlock(BlockType.CopperOre),Items.CopperIngot),new(Items.ClayBall,Items.Brick),new(Items.UnfiredPot,Items.CeramicPot),new(Items.FromBlock(BlockType.Cobblestone),Items.FromBlock(BlockType.Stone)),new(Items.FromBlock(BlockType.Stone),Items.FromBlock(StoneMaterials.SmoothStone)),
        new(WildlifeContent.RawVenison,WildlifeContent.CookedVenison),new(WildlifeContent.RawBearMeat,WildlifeContent.CookedBearSteak),new(WildlifeContent.RawChevon,WildlifeContent.CookedChevon),new(WildlifeContent.RawFrogLegs,WildlifeContent.CookedFrogLegs),
        new(WildlifeContent.RawRabbit,WildlifeContent.CookedRabbit),new(WildlifeContent.RawPheasant,WildlifeContent.CookedPheasant),new(WildlifeContent.RawTurkey,WildlifeContent.RoastTurkey),
        new(Items.FromBlock(DeepContent.TitaniumOre),DeepContent.TitaniumIngot),
        new(Items.FromBlock(DeepContent.MolybdenumOre),DeepContent.MolybdenumIngot),
        new(Items.FromBlock(DeepContent.TantalumOre),DeepContent.TantalumIngot)};
    public static ItemId Result(ItemId input){if(WoodContent.IsLogItem(input))return Items.Charcoal;foreach(var recipe in Recipes)if(recipe.Input==input)return recipe.Output;return default;}
    public static bool CoalLike(ItemId item)=>item==Items.Coal || item==Items.Charcoal || item==Items.FromBlock(MaterialBlocks.Coal);
    public static int CoalUnits(ItemId item)=>item==Items.FromBlock(MaterialBlocks.Coal)?9:1;
    public static bool Machine(BlockType block)=>block is BlockType.Furnace or BlockType.Smoker or BlockType.BlastFurnace or BlockType.BrickKiln;
    public static double Speed(BlockType block)=>block is BlockType.Smoker or BlockType.BlastFurnace or BlockType.BrickKiln ? 2 : 1;
    public static ItemId Result(ItemId input,BlockType block) => (input==Items.FromBlock(BlockType.Cobblestone)||input==Items.FromBlock(BlockType.Stone))?Result(input):block switch
    {
        BlockType.BrickKiln when input!=Items.ClayBall && input!=Items.UnfiredPot => default,
        BlockType.Smoker when input!=Items.RawPorkchop && !MeatContent.Raw(input) && input!=Items.Potato => default,
        BlockType.BlastFurnace when input!=Items.FromBlock(BlockType.IronOre) && input!=Items.FromBlock(BlockType.CopperOre)
            && input!=Items.FromBlock(DeepContent.TitaniumOre) && input!=Items.FromBlock(DeepContent.MolybdenumOre)
            && input!=Items.FromBlock(DeepContent.TantalumOre) => default,
        _ when block!=BlockType.BrickKiln && input==Items.UnfiredPot => default,
        _ => Result(input)
    };
    public static bool Output(ItemId item,BlockType block){foreach(var recipe in Recipes)if(recipe.Output==item && Result(recipe.Input,block)==item)return true;return false;}
    public static double Fuel(ItemId item)=>item==Items.LavaBucket?1000:CoalLike(item)?80*CoalUnits(item):WoodContent.FuelSeconds(item);
}

public sealed record BlockEntityState(Point3 Cell,BlockType Block,ItemStack[] Slots,double Progress=0,double Burn=0,double BurnTotal=0,int Recipe=0,ItemId WorkItem=default,double EnergyWh=0)
{
    [System.Text.Json.Serialization.JsonExtensionData]
    public System.Collections.Generic.Dictionary<string,System.Text.Json.JsonElement> Extensions {get;init;}
}
public sealed partial class BlockContainer
{
    private readonly ItemStack[] _slots;
    private System.Collections.Generic.Dictionary<string,System.Text.Json.JsonElement> _extensions;
    private readonly Action _wake;
    private readonly Action _processed;
    private readonly BlockContainer _first,_second;
    public Point3 Cell { get; }
    public BlockType Block { get; }
    public int SlotCount=>_first!=null?54:_slots.Length;
    public ItemStack this[int slot]=>_first!=null?(slot<27?_first[slot]:_second[slot-27]):_slots[slot];
    internal BlockContainer(BlockContainer first,BlockContainer second){_first=first;_second=second;Cell=first.Cell;Block=BlockType.Chest;}
    public double Progress { get; private set; }
    public double Burn { get; private set; }
    public double BurnTotal { get; private set; }
    public bool IsOverheated => MDSM.Gameplay.DepthHeatSystem.IsMachineOverheated(Block, Cell.Y);
    public BlockContainer(Point3 cell,BlockType block,Action wake,Action processed=null)
    {Cell=cell;Block=block;_slots=new ItemStack[BlockEntities.SlotCount(block)];_wake=wake;_processed=processed;}
    public void SetSlot(int slot,ItemStack stack)
    {
        if(_first!=null){if((uint)slot>=54)throw new ArgumentOutOfRangeException(nameof(slot));if(slot<27)_first.SetSlot(slot,stack);else _second.SetSlot(slot-27,stack);return;}
        if(Smelting.Machine(Block) && slot==0 && (stack.IsEmpty || stack.Item!=_slots[0].Item))Progress=0;
        _slots[slot]=stack;ElectricSlotChanged(slot);_wake?.Invoke();
    }
    public bool Empty { get {for(int i=0;i<SlotCount;i++)if(!this[i].IsEmpty)return false;return true;} }
    public bool Active=>Smelting.Machine(Block) && (Burn>0 || CanSmelt && Smelting.Fuel(_slots[1].Item)>0);
    private bool CanSmelt => !_slots[0].IsEmpty && Smelting.Result(_slots[0].Item,Block).Value!=0
        && (_slots[2].IsEmpty || _slots[2].Item==Smelting.Result(_slots[0].Item,Block) && _slots[2].Count<_slots[2].Limit);
    internal bool CanInsert(int slot,ItemStack stack)
    {
        if(stack.IsEmpty||slot<0||slot>=SlotCount)return false;
        if(Block==BlockType.Chest)return true;
        if(AdvancedProcessing.Machine(Block))return slot<AdvancedProcessing.Inputs(Block)&&AdvancedProcessing.Input(Block,stack.Item);
        if(Block==BlockType.CoalGenerator)return Smelting.CoalLike(stack.Item);
        if(Smelting.Machine(Block))return slot==0?Smelting.Result(stack.Item,Block)!=default:slot==1&&Smelting.Fuel(stack.Item)>0;
        return false;
    }
    public void Click(int slot,InventoryInteraction interaction,bool right)
    {
        if(AdvancedProcessing.Machine(Block))
        {
            if(slot>=AdvancedProcessing.Inputs(Block)){SetSlot(slot,interaction.TakeStack(_slots[slot],right));return;}
            if(!interaction.Cursor.IsEmpty&&!AdvancedProcessing.Input(Block,interaction.Cursor.Item))return;
        }
        if(Block==BlockType.CoalGenerator && !interaction.Cursor.IsEmpty && !Smelting.CoalLike(interaction.Cursor.Item))return;
        if(Smelting.Machine(Block))
        {
            if(slot==2){SetSlot(2,interaction.TakeStack(_slots[2],right));return;}
            if(!interaction.Cursor.IsEmpty && (slot==0?Smelting.Result(interaction.Cursor.Item,Block).Value==0:Smelting.Fuel(interaction.Cursor.Item)<=0))return;
        }
        SetSlot(slot,interaction.ClickStack(this[slot],right));
    }
    internal double Generate(double elapsed)
    {
        if(Block!=BlockType.CoalGenerator || elapsed<=0 || IsOverheated)return 0;
        double time=elapsed,produced=0;
        for(int i=0;i<65 && time>1e-9;i++)
        {
            if(Burn<=1e-9)
            {
                Burn=0;if(_slots[0].IsEmpty || !Smelting.CoalLike(_slots[0].Item))break;
                Burn=BurnTotal=ElectricalBalance.CoalBurnSeconds*Smelting.CoalUnits(_slots[0].Item);_slots[0]=_slots[0].WithCount(_slots[0].Count-1);
            }
            double step=Math.Min(time,Burn);Burn-=step;time-=step;produced+=step;
        }
        return ElectricalBalance.CoalWatts*produced/elapsed;
    }
    internal void Update(double elapsed)
    {
        if(!Smelting.Machine(Block) || !double.IsFinite(elapsed) || elapsed<=0)return;
        double time=elapsed*Smelting.Speed(Block);
        // A stack has at most 64 inputs; even a very large time step has bounded transitions.
        for(int eventCount=0;eventCount<256 && time>1e-9;eventCount++)
        {
            bool ready=CanSmelt;
            if(Burn<=1e-8)
            {
                Burn=0;if(!ready || _slots[1].IsEmpty || Smelting.Fuel(_slots[1].Item)<=0)break;
                Burn=BurnTotal=Smelting.Fuel(_slots[1].Item);_slots[1]=_slots[1].Item==Items.LavaBucket?new(Items.Bucket,1):_slots[1].WithCount(_slots[1].Count-1);
            }
            double step=Math.Min(time,Burn);if(ready)step=Math.Min(step,Smelting.Seconds-Progress);
            Burn=Math.Max(0,Burn-step);time-=step;
            if(!ready)continue;
            Progress+=step;
            if(Progress+1e-8>=Smelting.Seconds)
            {
                ItemId result=Smelting.Result(_slots[0].Item,Block);
                _slots[0]=_slots[0].WithCount(_slots[0].Count-1);
                _slots[2]=new(result,_slots[2].Count+1);Progress=0;
            }
        }
    }
    public bool Wear(Guid id)
    {if(_first!=null)return _first.Wear(id)||_second.Wear(id);for(int i=0;i<_slots.Length;i++)if(id!=Guid.Empty && _slots[i].InstanceId==id){_slots[i]=_slots[i].Wear();return true;}return false;}
    public BlockEntityState Capture(){var stacks=new ItemStack[SlotCount];for(int i=0;i<stacks.Length;i++)stacks[i]=this[i];return new(Cell,Block,stacks,Progress,Burn,BurnTotal,SelectedRecipe,_workItem,EnergyWh){Extensions=_extensions};}
    internal void ApplyRemoteTimers(double progress, double burn, double burnTotal, int selectedRecipe, double energyWh)
    {
        if (AdvancedProcessing.Machine(Block) && selectedRecipe >= 0 && selectedRecipe < AdvancedProcessing.Choices(Block))
        {
            Progress = 0;
            SelectRecipe(selectedRecipe);
        }
        Progress = Math.Max(0, double.IsFinite(progress) ? progress : 0);
        Burn = Math.Max(0, double.IsFinite(burn) ? burn : 0);
        BurnTotal = Math.Max(Burn, double.IsFinite(burnTotal) ? burnTotal : 0);
        EnergyWh = Block == IndustrialContent.Battery && double.IsFinite(energyWh) ? Math.Clamp(energyWh, 0, IndustrialBalance.Capacity) : 0;
    }
    internal void Restore(BlockEntityState state)
    {
        if(state.Slots.Length!=SlotCount || !double.IsFinite(state.Progress) || state.Progress<0 || state.Progress>=(AdvancedProcessing.Machine(Block)?Math.Max(Smelting.Seconds,AdvancedProcessing.Recipe(Block,state.Recipe,state.WorkItem).Seconds):Smelting.Seconds)
            || !double.IsFinite(state.Burn) || state.Burn<0 || state.Burn>Smelting.MaximumBurnSeconds || !double.IsFinite(state.BurnTotal) || state.BurnTotal<state.Burn || state.BurnTotal>Smelting.MaximumBurnSeconds)
            throw new InvalidDataException("Invalid block container state.");
        if(Block==BlockType.Chest && (state.Progress!=0 || state.Burn!=0 || state.BurnTotal!=0))throw new InvalidDataException("Chest contains furnace timers.");
        if(Smelting.Machine(Block) && ((!state.Slots[0].IsEmpty && Smelting.Result(state.Slots[0].Item,Block).Value==0)
            || (!state.Slots[1].IsEmpty && Smelting.Fuel(state.Slots[1].Item)<=0 && state.Slots[1].Item!=Items.Bucket)
            || (!state.Slots[2].IsEmpty && !Smelting.Output(state.Slots[2].Item,Block))
            || state.Progress>0 && state.Slots[0].IsEmpty))throw new InvalidDataException("Invalid furnace contents/progress.");
        if(Block==BlockType.CoalGenerator && (state.Progress!=0 || !state.Slots[0].IsEmpty&&!Smelting.CoalLike(state.Slots[0].Item)
            || state.BurnTotal>ElectricalBalance.CoalBurnSeconds&&state.BurnTotal!=ElectricalBalance.CoalBurnSeconds*9))throw new InvalidDataException("Invalid generator state.");
        if((Block is BlockType.AccessPanel or BlockType.OutputPanel||IndustrialContent.Controller(Block)||IndustrialContent.Storage(Block)) && (state.Progress!=0||state.Burn!=0||state.BurnTotal!=0))throw new InvalidDataException("Non-processing electrical block contains timers.");
        if(!double.IsFinite(state.EnergyWh)||state.EnergyWh<0||state.EnergyWh>1e12||Block!=IndustrialContent.Battery&&state.EnergyWh!=0)throw new InvalidDataException("Invalid battery energy.");
        EnergyWh=Math.Min(state.EnergyWh,IndustrialBalance.Capacity);
        _extensions=state.Extensions;state.Slots.CopyTo(_slots,0);Progress=state.Progress;Burn=state.Burn;BurnTotal=state.BurnTotal;
        if(AdvancedProcessing.Machine(Block))RestoreElectric(state);
        else if(state.Recipe!=0||state.WorkItem!=default)throw new InvalidDataException("Non-electric container has electric work metadata.");
        if(GlassProcessing.IsVase(Block)&&(state.Progress!=0||state.Burn!=0||state.BurnTotal!=0||!_slots[0].IsEmpty&&(_slots[0].Count!=1||!Items.TryGetBlock(_slots[0].Item,out var flower)||!Blocks.Flower(flower))))throw new InvalidDataException("Invalid vase contents.");
        _wake?.Invoke();
    }
}

public sealed partial class BlockEntities(World world)
{
    internal readonly System.Collections.Generic.Dictionary<Point3,BlockEntityState> Unknown=new();
    private BlockContainer _view,_viewFirst,_viewSecond;
    private static readonly Point3[] ChestSides={new(1,0,0),new(-1,0,0),new(0,0,1),new(0,0,-1)};
    private Point3? Partner(Point3 cell)
    {Point3? found=null;foreach(var d in ChestSides){var p=cell+d;if(world.IsLoaded(p)&&world.GetBlock(p.X,p.Y,p.Z)==BlockType.Chest){if(found.HasValue)return null;found=p;}}return found;}
    public BlockContainer View(Point3 cell)
    {
        var first=Get(cell);if(first?.Block!=BlockType.Chest)return first;
        var other=Partner(cell);if(!other.HasValue||Partner(other.Value)!=cell)return first;
        var second=Get(other.Value);if(first.Cell.Z>second.Cell.Z||first.Cell.Z==second.Cell.Z&&first.Cell.X>second.Cell.X)(first,second)=(second,first);
        if(_viewFirst!=first||_viewSecond!=second){_viewFirst=first;_viewSecond=second;_view=new(first,second);}return _view;
    }
    internal bool CanPlaceChest(Point3 cell)
    {int adjacent=0;foreach(var d in ChestSides){var p=cell+d;if(world.GetBlock(p.X,p.Y,p.Z)!=BlockType.Chest)continue;if(++adjacent>1)return false;foreach(var side in ChestSides){var next=p+side;if(world.GetBlock(next.X,next.Y,next.Z)==BlockType.Chest)return false;}}return true;}
    public const int Maximum=65536;
    private readonly Dictionary<Point3,BlockContainer> _entries=new();
    private readonly HashSet<Point3> _active=new();
    private readonly List<Point3> _sleep=new();
    public IReadOnlyDictionary<Point3,BlockContainer> Entries=>_entries;
    public int LastProcessed { get; private set; }
    public static bool HasState(BlockType block)=>IndustrialContent.Controller(block)||IndustrialContent.Storage(block)||block is BlockType.Chest or BlockType.CoalGenerator or BlockType.AccessPanel or BlockType.OutputPanel || Smelting.Machine(block) || AdvancedProcessing.Machine(block) || GlassProcessing.IsVase(block);
    public static int SlotCount(BlockType block)=>IndustrialContent.Controller(block)||IndustrialContent.Storage(block)?0:AdvancedProcessing.Machine(block)?AdvancedProcessing.Slots(block):GlassProcessing.IsVase(block)?1:block==BlockType.Chest?27:block==BlockType.CoalGenerator?1:block is BlockType.AccessPanel or BlockType.OutputPanel?0:3;
    public BlockContainer Get(Point3 cell)
    {
        BlockType block=world.GetBlock(cell.X,cell.Y,cell.Z);if(!HasState(block))return null;
        if(_entries.TryGetValue(cell,out var entry))return entry;
        if(_entries.Count>=Maximum)throw new InvalidOperationException("Block container limit reached.");
        entry=new(cell,block,()=>{if(Smelting.Machine(block))_active.Add(cell);if(GlassProcessing.IsVase(block))world.DirtyDetail(cell);if(world.IsInfinite)world.MarkStreamedDirty(cell);},()=>world.Sounds?.At(SoundKind.Smelt,world.Center(cell)));_entries.Add(cell,entry);if(AdvancedProcessing.Machine(block))world.Electricity.Register(entry);return entry;
    }
    internal bool CanChange(Point3 cell,BlockType next)
        => (!_entries.TryGetValue(cell,out var existing) || existing.Empty)
        && (!HasState(next) || _entries.ContainsKey(cell) || _entries.Count<Maximum);
    internal void Changed(Point3 cell,BlockType next)
    {
        Unknown.Remove(cell);if(_entries.Remove(cell,out var old)&&AdvancedProcessing.Machine(old.Block))world.Electricity.Unregister(old);_active.Remove(cell);if(HasState(next))Get(cell);
    }
    public BlockContainer Detach(Point3 cell)
    {if(!_entries.Remove(cell,out var entry))return null;if(AdvancedProcessing.Machine(entry.Block))world.Electricity.Unregister(entry);_active.Remove(cell);return entry;}
    public void Reattach(BlockContainer entry)
    {if(entry==null)return;_entries.Add(entry.Cell,entry);if(AdvancedProcessing.Machine(entry.Block))world.Electricity.Register(entry);if(entry.Active)_active.Add(entry.Cell);}
    public void Update(double elapsed)
    {
        LastProcessed=0;_sleep.Clear();
        foreach(Point3 cell in _active)
        {
            if(!_entries.TryGetValue(cell,out var entry)){_sleep.Add(cell);continue;}
            if(!world.IsSimulated(cell))continue;double burn=entry.Burn;int output=entry[2].Count;
            entry.Update(elapsed);LastProcessed++;if(!entry.Active)_sleep.Add(cell);
            if((burn>0)!=(entry.Burn>0))world.Lighting.Invalidate(cell);
            if(burn<=0 && entry.Burn>0)world.Sounds?.At(SoundKind.Ignite,world.Center(cell));
            if(entry[2].Count>output)world.Sounds?.At(SoundKind.Smelt,world.Center(cell));
        }
        foreach(Point3 cell in _sleep)_active.Remove(cell);
    }
    internal void CopyActiveHaloTo(Point3 origin,BlockEntities target)
    {
        if(_entries.Count==0)return;
        foreach(var entry in _entries.Values)
            if((entry.Burn>0||GlassProcessing.IsVase(entry.Block))&&entry.Cell.X>=origin.X-16&&entry.Cell.X<origin.X+32&&entry.Cell.Z>=origin.Z-16&&entry.Cell.Z<origin.Z+32)
                target.Restore(new[]{entry.Capture() with{Cell=new(entry.Cell.X-origin.X,entry.Cell.Y,entry.Cell.Z-origin.Z)}});
    }
    public BlockEntityState[] Capture()
    {
        var result=new BlockEntityState[_entries.Count];int i=0;foreach(var entry in _entries.Values)result[i++]=entry.Capture();
        Array.Sort(result,(a,b)=>a.Cell.Y!=b.Cell.Y?a.Cell.Y.CompareTo(b.Cell.Y):a.Cell.Z!=b.Cell.Z?a.Cell.Z.CompareTo(b.Cell.Z):a.Cell.X.CompareTo(b.Cell.X));return result;
    }
    public void Restore(BlockEntityState[] states)
    {
        if(states.Length>Maximum)throw new InvalidDataException("Too many block entities.");
        foreach(var state in states)
        {
            if(MDSM.ContentModel.RuntimeContent.IsMissing(state.Block))
            {
                if(!world.Contains(state.Cell.X,state.Cell.Y,state.Cell.Z)||world.GetBlock(state.Cell.X,state.Cell.Y,state.Cell.Z)!=state.Block||state.Slots==null||!Unknown.TryAdd(state.Cell,state))throw new InvalidDataException("Invalid unknown block entity.");
                continue;
            }
            if(!world.Contains(state.Cell.X,state.Cell.Y,state.Cell.Z) || !HasState(state.Block)
                || world.GetBlock(state.Cell.X,state.Cell.Y,state.Cell.Z)!=state.Block || _entries.ContainsKey(state.Cell))throw new InvalidDataException("Invalid/duplicate container position.");
            Get(state.Cell).Restore(state);
        }
    }
}
