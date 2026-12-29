using System;
using System.IO;
using MDSM.Inventories;

namespace MDSM.Worlds;

public sealed partial class BlockContainer : IElectricalConsumer
{
    public int SelectedRecipe {get;private set;}
    private ItemId _workItem;
    public double AllocatedWatts {get;private set;}
    // Recipe times and saved progress use reference-power seconds; demand is capped maximum draw.
    public double NominalWatts=>AdvancedProcessing.Machine(Block)?AdvancedProcessing.Watts(Block):0;
    public double MinimumWatts=>AdvancedProcessing.Machine(Block)?AdvancedProcessing.MinimumWatts:0;
    public double MaximumWatts=>AdvancedProcessing.Machine(Block)?AdvancedProcessing.MaximumWatts(Block):0;
    public double RequestedWatts=>AdvancedProcessing.Machine(Block)&&!IsOverheated&&TryJob(out _,out _)?MaximumWatts:0;
    public ProcessingRecipe PreviewRecipe
    {
        get
        {
            if(TryJob(out var active,out _))return active;
            ItemId item=Block==BlockType.ElectricGlassKiln?Items.FromBlock(BlockType.Glass):default;
            for(int i=0;i<AdvancedProcessing.Inputs(Block);i++)if(!_slots[i].IsEmpty&&AdvancedProcessing.Recipe(Block,RecipeChoice(_slots[i].Item),_slots[i].Item).Output!=default){item=_slots[i].Item;break;}
            return AdvancedProcessing.Recipe(Block,RecipeChoice(item),item);
        }
    }
    public double ProcessingSeconds=>TryJob(out var recipe,out _)?recipe.Seconds:
        Block==BlockType.ElectricFurnace?AdvancedProcessing.FurnaceSeconds:AdvancedProcessing.Recipe(Block,SelectedRecipe,Items.FromBlock(BlockType.Glass)).Seconds;
    public bool SelectRecipe(int choice)
    {
        if(!AdvancedProcessing.Machine(Block)||!AdvancedProcessing.AvailableChoice(Block,choice)||Progress>1e-8)return false;
        SelectedRecipe=choice;_workItem=default;_wake?.Invoke();return true;
    }
    private int CountInput(ItemId item)
    {
        int count=0;for(int i=0;i<AdvancedProcessing.Inputs(Block);i++)if(_slots[i].Item==item)count+=_slots[i].Count;return count;
    }
    private int RecipeChoice(ItemId input)=>Block==BlockType.ElectricFurnace&&Progress<=0?
        input==Items.FromBlock(BlockType.Sand)&&CountInput(input)>=4&&CountInput(Items.FromBlock(BlockType.Gravel))>=4?1:0:SelectedRecipe;
    private readonly ItemStack[] _outputScratch = new ItemStack[8];
    private bool OutputsFit(ProcessingRecipe recipe)
    {
        Span<ItemStack> slots=_outputScratch.AsSpan();int start=AdvancedProcessing.Inputs(Block),n=SlotCount-start;
        for(int i=0;i<n;i++)slots[i]=_slots[start+i];
        return Add(recipe.Output,recipe.Quantity,slots[..n])&&(recipe.Remainder==default||Add(recipe.Remainder,recipe.RemainderQuantity,slots[..n]));
        static bool Add(ItemId item,int amount,Span<ItemStack> output){
            for(int pass=0;pass<2;pass++)for(int i=0;i<output.Length&&amount>0;i++){
                var s=output[i];if(pass==0?(s.IsEmpty||s.Item!=item):!s.IsEmpty)continue;
                int add=Math.Min(amount,Items.StackLimit(item)-s.Count);output[i]=new(item,s.Count+add);amount-=add;
            }return amount==0;
        }
    }
    private bool TryJob(out ProcessingRecipe recipe,out int slot)
    {
        recipe=default;slot=-1;if(!AdvancedProcessing.Machine(Block))return false;
        int inputs=AdvancedProcessing.Inputs(Block);
        int passes=Block==BlockType.ElectricFurnace&&Progress<=0?2:1;
        for(int pass=0;pass<passes;pass++)
        for(int i=0;i<inputs;i++)
        {
            if(_slots[i].IsEmpty||Progress>0&&_workItem!=default&&_slots[i].Item!=_workItem)continue;
            var candidate=AdvancedProcessing.Recipe(Block,RecipeChoice(_slots[i].Item),_slots[i].Item);
            if(candidate.Output==default||candidate.Input!=_slots[i].Item)continue;
            if(passes==2)
            {
                bool multi=candidate.Second!=default||candidate.Vessel!=default;
                if((pass==0)!=multi)continue;
            }
            if(CountInput(candidate.Input)<candidate.Amount
                ||candidate.Second!=default&&CountInput(candidate.Second)<candidate.SecondAmount||candidate.Vessel!=default&&CountInput(candidate.Vessel)<candidate.VesselAmount
                ||!OutputsFit(candidate))continue;
            recipe=candidate;slot=i;return true;
        }
        return false;
    }
    private void Consume(ItemId item,int amount)
    {
        for(int i=0;i<AdvancedProcessing.Inputs(Block)&&amount>0;i++)if(_slots[i].Item==item)
        {int take=Math.Min(amount,_slots[i].Count);_slots[i]=_slots[i].WithCount(_slots[i].Count-take);amount-=take;}
    }
    private void Produce(ItemId item,int amount)
    {
        for(int pass=0;pass<2;pass++)for(int i=AdvancedProcessing.Inputs(Block);i<SlotCount&&amount>0;i++)
        {
            var stack=_slots[i];if(pass==0?(stack.IsEmpty||stack.Item!=item):!stack.IsEmpty)continue;
            int add=Math.Min(amount,Items.StackLimit(item)-stack.Count);_slots[i]=new(item,stack.Count+add);amount-=add;
        }
    }
    private void ElectricSlotChanged(int slot)
    {
        if(AdvancedProcessing.Machine(Block)&&slot<AdvancedProcessing.Inputs(Block)&&Progress>0)
        {
            var job=AdvancedProcessing.Recipe(Block,SelectedRecipe,_workItem);
            if(CountInput(job.Input)<job.Amount||job.Second!=default&&CountInput(job.Second)<job.SecondAmount||job.Vessel!=default&&CountInput(job.Vessel)<job.VesselAmount)
            {Progress=0;_workItem=default;}
        }
    }
    public void ReceivePower(double watts,double elapsedSeconds)
    {
        if(IsOverheated){AllocatedWatts=0;return;}
        AllocatedWatts=double.IsFinite(watts)?Math.Clamp(watts,0,MaximumWatts):0;
        if(AllocatedWatts+1e-7<MinimumWatts)AllocatedWatts=0;
        if(!double.IsFinite(elapsedSeconds)||elapsedSeconds<=0||AllocatedWatts<=0)return;
        double work=elapsedSeconds*AllocatedWatts/NominalWatts;
        for(int events=0;events<1024&&work>1e-9&&TryJob(out var recipe,out _);events++)
        {
            SelectedRecipe=RecipeChoice(recipe.Input);_workItem=recipe.Input;double step=Math.Min(work,recipe.Seconds-Progress);Progress+=step;work-=step;
            if(Progress+1e-8<recipe.Seconds)break;
            Consume(recipe.Input,recipe.Amount);if(recipe.Second!=default)Consume(recipe.Second,recipe.SecondAmount);if(recipe.Vessel!=default)Consume(recipe.Vessel,recipe.VesselAmount);
            Produce(recipe.Output,recipe.Quantity);if(recipe.Remainder!=default)Produce(recipe.Remainder,recipe.RemainderQuantity);if(Block==BlockType.ElectricFurnace)SelectedRecipe=0;Progress=0;_workItem=default;_processed?.Invoke();
        }
        _wake?.Invoke();
    }
    private void RestoreElectric(BlockEntityState state)
    {
        if(state.Recipe<0||state.Recipe>=AdvancedProcessing.Choices(Block)||state.Burn!=0||state.BurnTotal!=0)
            throw new InvalidDataException("Invalid electric machine selection/timers.");
        // Removed tile work has not consumed its ingredients. Cancel only that work;
        // retain input/output stacks and the stable vase selection (4).
        if(Block==BlockType.ElectricGlassKiln&&state.Recipe==3){state=state with{Recipe=0,Progress=0,WorkItem=default};Progress=0;}
        SelectedRecipe=state.Recipe;_workItem=state.WorkItem;
        for(int i=0;i<AdvancedProcessing.Inputs(Block);i++)if(!state.Slots[i].IsEmpty&&!AdvancedProcessing.Input(Block,state.Slots[i].Item))
            throw new InvalidDataException("Invalid electric machine input.");
        for(int i=AdvancedProcessing.Inputs(Block);i<SlotCount;i++)if(!state.Slots[i].IsEmpty)
        {
            ItemId item=state.Slots[i].Item;
            bool valid=Block==BlockType.ElectricFurnace?AdvancedProcessing.IsElectricFurnaceOutput(item):Block==BlockType.ElectricGlassKiln?
                Items.TryGetBlock(item,out var glass)&&(GlassProcessing.IsGlass(glass)&&!GlassProcessing.IsDouble(glass)||Blocks.GlassPane(glass)||GlassConstruction.Shape(glass)):
                MeatContent.Cooked(item)||item==CoastalContent.Butter||item==CoastalContent.Shortbread||item==PotatoContent.PotatoKnish||item==PotatoContent.CookedMashedPotatoes||item==Items.Bucket||item==Items.CookedPorkchop||item==Items.BakedPotato||item==Items.RoastedCarrot||item==Items.FriedEgg||item==Items.VegetableStew;
            if(!valid)throw new InvalidDataException("Invalid electric machine output.");
        }
        if(state.Progress>0)
        {
            var recipe=AdvancedProcessing.Recipe(Block,state.Recipe,state.WorkItem);
            if(state.WorkItem==default||recipe.Output==default||state.Progress>=recipe.Seconds
                ||CountInput(recipe.Input)<recipe.Amount||recipe.Second!=default&&CountInput(recipe.Second)<recipe.SecondAmount||recipe.Vessel!=default&&CountInput(recipe.Vessel)<recipe.VesselAmount)
                throw new InvalidDataException("Electric work has no matching ingredients.");
        }
        else if(state.WorkItem!=default)throw new InvalidDataException("Idle machine retained a work item.");
    }
}
