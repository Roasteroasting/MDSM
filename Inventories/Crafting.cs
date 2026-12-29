using System;
using MDSM.Worlds;

namespace MDSM.Inventories;

public readonly record struct CraftingIngredient(ItemId Item, int Count = 1, bool AnyPlanks = false, bool AnyLog = false, bool AnyFeather = false, bool AnyStone = false)
{
    internal bool MatchesItem(ItemId actual)
    {
        if (AnyPlanks) return Items.TryGetBlock(actual, out BlockType pb) && WoodContent.IsPlanks(pb);
        if (AnyLog) return Items.TryGetBlock(actual, out BlockType lb) && WoodContent.IsLog(lb);
        if (AnyFeather) return WildlifeContent.IsAnyFeather(actual);
        if (AnyStone) return Items.TryGetBlock(actual, out BlockType sb) && RockContent.IsStoneTag(sb);
        return actual == Item;
    }
}
public enum CraftingStation { Standard, Metalworking, Mortar }

// Patterns are never implicitly mirrored/rotated. Empty cells and all cells outside
// the pattern must be empty; a larger grid may translate the complete pattern.
public sealed class ShapedRecipe
{
    private readonly CraftingIngredient[] _ingredients;
    public int Width { get; }
    public int Height { get; }
    public ItemStack Output { get; }
    public bool Shapeless {get;}
    public CraftingStation Station { get; }
    public ShapedRecipe(int width, int height, ReadOnlySpan<CraftingIngredient> ingredients, ItemStack output,bool shapeless=false,
        CraftingStation station=CraftingStation.Standard)
    {
        if (width < 1 || width > 3 || height < 1 || height > 3 || ingredients.Length != width * height || output.IsEmpty)
            throw new ArgumentException("Invalid crafting recipe.");
        bool any = false;
        foreach (var ingredient in ingredients)
            if (ingredient != default)
            {
                if (!Items.IsDefined(ingredient.Item) || ingredient.Count < 1 || ingredient.Count > ItemStack.Maximum)
                    throw new ArgumentException("Invalid recipe ingredient.");
                any = true;
            }
        if (!any) throw new ArgumentException("Recipes need ingredients.");
        Width = width; Height = height; _ingredients = ingredients.ToArray(); Output = output;
        Shapeless=shapeless; Station=station;
    }
    internal bool Matches(CraftingGrid grid, int offsetX, int offsetY)
    {
        if(Shapeless)
        {
            for(int slot=0;slot<grid.SlotCount;slot++)
            {
                var actual=grid[slot];if(actual.IsEmpty)continue;bool known=false;
                foreach(var need in _ingredients)known|=need.MatchesItem(actual.Item);if(!known)return false;
            }
            foreach(var need in _ingredients)
            {
                if(need==default)continue;int total=0,required=0;
                foreach(var ingredient in _ingredients)if(ingredient.Item==need.Item&&ingredient.AnyPlanks==need.AnyPlanks&&ingredient.AnyLog==need.AnyLog&&ingredient.AnyFeather==need.AnyFeather&&ingredient.AnyStone==need.AnyStone)required+=ingredient.Count;
                for(int slot=0;slot<grid.SlotCount;slot++)if(need.MatchesItem(grid[slot].Item))total+=grid[slot].Count;
                if(total<required)return false;
            }
            return true;
        }
        for (int y = 0; y < grid.Width; y++) for (int x = 0; x < grid.Width; x++)
        {
            int px = x - offsetX, py = y - offsetY;
            CraftingIngredient need = px >= 0 && px < Width && py >= 0 && py < Height ? _ingredients[py * Width + px] : default;
            ItemStack actual = grid[y * grid.Width + x];
            if (need == default ? !actual.IsEmpty : actual.IsEmpty || !need.MatchesItem(actual.Item) || actual.Count < need.Count) return false;
        }
        return true;
    }
    internal void Consume(CraftingGrid grid, int offsetX, int offsetY)
    {
        if(Shapeless)
        {
            foreach(var need in _ingredients)
            {
                int left=need.Count;
                for(int slot=0;slot<grid.SlotCount && left>0;slot++)if(need.MatchesItem(grid[slot].Item))
                {int n=Math.Min(left,grid[slot].Count);grid.SetSlot(slot,grid[slot].WithCount(grid[slot].Count-n));left-=n;}
            }
            return;
        }
        for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++)
        {
            var need = _ingredients[y * Width + x]; if (need == default) continue;
            int slot = (y + offsetY) * grid.Width + x + offsetX;
            grid.SetSlot(slot, grid[slot].WithCount(grid[slot].Count - need.Count));
        }
    }
}

public static class CraftingRecipes
{
    private static readonly CraftingIngredient Planks = new(Items.FromBlock(BlockType.WoodenPlanks));
    private static readonly ShapedRecipe[] Definitions = Create();
    private static ShapedRecipe[] Create()
    {
        var recipes=new System.Collections.Generic.List<ShapedRecipe>();
        ItemId P=Items.FromBlock(BlockType.WoodenPlanks),C=Items.FromBlock(BlockType.Cobblestone),S=Items.Stick,T=Items.String;
        void Add(int w,int h,ItemId output,int count,params ItemId[] cells)
        {
            var pattern=new CraftingIngredient[cells.Length];for(int i=0;i<cells.Length;i++)if(cells[i].Value!=0)pattern[i]=new(cells[i]);
            recipes.Add(new(w,h,pattern,new ItemStack(output,count)));
        }
        void AddAnyWood(int w,int h,ItemId output,int count,params ItemId[] cells)
        {
            var pattern=new CraftingIngredient[cells.Length];
            for(int i=0;i<cells.Length;i++)if(cells[i].Value!=0)pattern[i]=new(cells[i],AnyPlanks:cells[i]==P,AnyLog:cells[i]==Items.FromBlock(BlockType.WoodLog));
            recipes.Add(new(w,h,pattern,new ItemStack(output,count)));
        }
        void AddAnyStone(int w,int h,ItemId output,int count,params ItemId[] cells)
        {
            var pattern=new CraftingIngredient[cells.Length];
            for(int i=0;i<cells.Length;i++)if(cells[i].Value!=0)pattern[i]=new(cells[i],AnyStone:cells[i]==C);
            recipes.Add(new(w,h,pattern,new ItemStack(output,count)));
        }
        AddAnyWood(2,2,Items.FromBlock(BlockType.CraftingTable),1,P,P,P,P);
        recipes.Add(new(3,3,new[]{
            new CraftingIngredient(Items.Feather,AnyFeather:true),default,new CraftingIngredient(Items.Feather,AnyFeather:true),
            new CraftingIngredient(Items.Leather),default,new CraftingIngredient(Items.Leather),
            new CraftingIngredient(Items.IronIngot),default,new CraftingIngredient(Items.IronIngot)},new(Items.RunningBoots,1)));
        ItemId sand=Items.FromBlock(BlockType.Sand);
        Add(2,2,Items.FromBlock(BlockType.Sandstone),1,sand,sand,sand,sand);
        recipes.Add(new(2,1,new[]{new CraftingIngredient(Items.IronIngot),new CraftingIngredient(Items.Flint)},new(Items.FlintAndSteel,1),true));
        Add(3,3,Items.FromBlock(BlockType.Sign),3,P,P,P,P,P,P,default,S,default);
        foreach(var material in new[]{(P,BlockType.WoodenSlab,BlockType.WoodenStairs),(C,BlockType.CobblestoneSlab,BlockType.CobblestoneStairs)})
        {
            Add(3,1,Items.FromBlock(material.Item2),6,material.Item1,material.Item1,material.Item1);
            Add(2,2,Items.FromBlock(material.Item3),4,material.Item1,default,material.Item1,material.Item1);
            Add(2,2,Items.FromBlock(material.Item3),4,default,material.Item1,material.Item1,material.Item1);
        }
        Add(1,1,CoastalContent.Sugar,1,CoastalContent.Cane);
        foreach(var material in new[]{(BlockType.Stone,StoneMaterials.StoneSlab,StoneMaterials.StoneStairs),(StoneMaterials.SmoothStone,StoneMaterials.SmoothSlab,StoneMaterials.SmoothStairs)}){var m=Items.FromBlock(material.Item1);Add(3,1,Items.FromBlock(material.Item2),6,m,m,m);Add(2,2,Items.FromBlock(material.Item3),4,m,default,m,m);Add(2,2,Items.FromBlock(material.Item3),4,default,m,m,m);}
        Add(1,1,P,4,Items.FromBlock(BlockType.WoodLog));
        AddAnyWood(1,2,S,4,P,P);
        AddAnyWood(3,3,Items.FromBlock(BlockType.Chest),1,P,P,P,P,default,P,P,P,P);
        AddAnyStone(3,3,Items.FromBlock(BlockType.Furnace),1,C,C,C,C,default,C,C,C,C);
        recipes.Add(new(1,3,new[]{new CraftingIngredient(Items.Flint),new CraftingIngredient(S),new CraftingIngredient(Items.Feather,AnyFeather:true)},new(Items.Arrow,4)));
        Add(3,3,Items.Lead,1,Items.Leather,Items.Leather,default,Items.Leather,T,default,default,default,T);
        Add(2,2,Items.FromBlock(BlockType.WhiteWool),1,T,T,T,T);
        Add(3,3,Items.Bow,1,default,S,T,S,default,T,default,S,T);
        Add(3,3,Items.Bow,1,T,S,default,T,default,S,T,S,default);
        Add(2,2,Items.Shears,1,Items.IronIngot,default,default,Items.IronIngot);
        Add(2,2,Items.Shears,1,default,Items.IronIngot,Items.IronIngot,default);
        for(int tier=1;tier<=4;tier++)
        {
            ItemId M=tier==1?P:tier==2?C:tier==3?Items.IronIngot:Items.Diamond;
            if(tier==1)
            {
                AddAnyWood(3,3,Items.Tool((ToolTier)tier,ToolKind.Pickaxe),1,M,M,M,default,S,default,default,S,default);
                AddAnyWood(2,3,Items.Tool((ToolTier)tier,ToolKind.Axe),1,M,M,M,S,default,S);
                AddAnyWood(2,3,Items.Tool((ToolTier)tier,ToolKind.Axe),1,M,M,S,M,S,default);
                AddAnyWood(1,3,Items.Tool((ToolTier)tier,ToolKind.Sword),1,M,M,S);
                AddAnyWood(1,3,Items.Tool((ToolTier)tier,ToolKind.Shovel),1,M,S,S);
            }
            else if(tier==2)
            {
                AddAnyStone(3,3,Items.Tool((ToolTier)tier,ToolKind.Pickaxe),1,M,M,M,default,S,default,default,S,default);
                AddAnyStone(2,3,Items.Tool((ToolTier)tier,ToolKind.Axe),1,M,M,M,S,default,S);
                AddAnyStone(2,3,Items.Tool((ToolTier)tier,ToolKind.Axe),1,M,M,S,M,S,default);
                AddAnyStone(1,3,Items.Tool((ToolTier)tier,ToolKind.Sword),1,M,M,S);
                AddAnyStone(1,3,Items.Tool((ToolTier)tier,ToolKind.Shovel),1,M,S,S);
            }
            else
            {
                Add(3,3,Items.Tool((ToolTier)tier,ToolKind.Pickaxe),1,M,M,M,default,S,default,default,S,default);
                Add(2,3,Items.Tool((ToolTier)tier,ToolKind.Axe),1,M,M,M,S,default,S);
                Add(2,3,Items.Tool((ToolTier)tier,ToolKind.Axe),1,M,M,S,M,S,default);
                Add(1,3,Items.Tool((ToolTier)tier,ToolKind.Sword),1,M,M,S);
                Add(1,3,Items.Tool((ToolTier)tier,ToolKind.Shovel),1,M,S,S);
            }
        }
        ItemId O=Items.FromBlock(BlockType.Obsidian),L=Items.FromBlock(BlockType.WoodLog),F=Items.FromBlock(BlockType.Furnace),I=Items.IronIngot;
        Add(3,1,Items.Bread,1,Items.Wheat,Items.Wheat,Items.Wheat);
        Add(3,2,Items.FromBlock(BlockType.Fence),3,P,S,P,P,S,P);
        Add(3,2,Items.FromBlock(BlockType.FenceGate),1,S,P,S,S,P,S);
        Add(2,3,Items.FromBlock(BlockType.Door),3,P,P,P,P,P,P);
        ItemId glass=Items.FromBlock(BlockType.Glass);
        Add(3,2,Items.FromBlock(BlockType.GlassPane),16,glass,glass,glass,glass,glass,glass);
        ItemId wool=Items.FromBlock(BlockType.WhiteWool);
        AddAnyWood(3,2,Items.FromBlock(BlockType.Bed),1,wool,wool,wool,P,P,P);
        Add(1,2,Items.FromBlock(BlockType.Torch),4,Items.Coal,S);Add(1,2,Items.FromBlock(BlockType.Torch),4,Items.Charcoal,S);
        Add(3,2,Items.Bucket,1,I,default,I,default,I,default);
        AddAnyWood(3,3,Items.FromBlock(BlockType.Smoker),1,default,L,default,L,F,L,default,L,default);
        AddAnyStone(3,3,Items.FromBlock(BlockType.BlastFurnace),1,I,I,I,I,F,I,C,C,C);
        void MaterialRecipe(int w,int h,ItemId output,ItemId material,params char[] cells)
        {
            var pattern=new CraftingIngredient[cells.Length];
            for(int j=0;j<cells.Length;j++)if(cells[j]!='.')pattern[j]=new(cells[j]=='S'?S:material,cells[j]=='S'?1:material==O?6:1,AnyPlanks:cells[j]!='S'&&material==P,AnyStone:cells[j]!='S'&&material==C);
            recipes.Add(new(w,h,pattern,new ItemStack(output,1)));
        }
        for(int tier=1;tier<=5;tier++)
        {
            ItemId M=tier==1?P:tier==2?C:tier==3?I:tier==4?Items.Diamond:O;
            MaterialRecipe(2,3,Items.Tool((ToolTier)tier,ToolKind.Hoe),M,"MM.S.S".ToCharArray());
            MaterialRecipe(2,3,Items.Tool((ToolTier)tier,ToolKind.Hoe),M,"MMS.S.".ToCharArray());
        }
        MaterialRecipe(3,3,Items.Tool(ToolTier.Obsidian,ToolKind.Pickaxe),O,"MMM.S..S.".ToCharArray());
        MaterialRecipe(2,3,Items.Tool(ToolTier.Obsidian,ToolKind.Axe),O,"MMMS.S".ToCharArray());
        MaterialRecipe(2,3,Items.Tool(ToolTier.Obsidian,ToolKind.Axe),O,"MMSMS.".ToCharArray());
        MaterialRecipe(1,3,Items.Tool(ToolTier.Obsidian,ToolKind.Sword),O,"MMS".ToCharArray());
        MaterialRecipe(1,3,Items.Tool(ToolTier.Obsidian,ToolKind.Shovel),O,"MSS".ToCharArray());
        for(int material=0;material<6;material++)
        {
            ItemId M=material==0?Items.Leather:material==1?P:material==2?C:material==3?I:material==4?Items.Diamond:O;
            MaterialRecipe(3,2,Items.Armor((ArmorMaterial)material,ArmorSlot.Helmet),M,"MMMM.M".ToCharArray());
            MaterialRecipe(3,3,Items.Armor((ArmorMaterial)material,ArmorSlot.Chestplate),M,"M.MMMMMMM".ToCharArray());
            MaterialRecipe(3,3,Items.Armor((ArmorMaterial)material,ArmorSlot.Leggings),M,"MMMM.MM.M".ToCharArray());
            MaterialRecipe(3,2,Items.Armor((ArmorMaterial)material,ArmorSlot.Boots),M,"M.MM.M".ToCharArray());
        }
        foreach(var spec in DeepContent.TierSpecs)
        {
            ItemId M=DeepContent.IngotFor(spec.ToolTier);
            MaterialRecipe(3,3,Items.Tool(spec.ToolTier,ToolKind.Pickaxe),M,"MMM.S..S.".ToCharArray());
            MaterialRecipe(2,3,Items.Tool(spec.ToolTier,ToolKind.Axe),M,"MMMS.S".ToCharArray());
            MaterialRecipe(2,3,Items.Tool(spec.ToolTier,ToolKind.Axe),M,"MMSMS.".ToCharArray());
            MaterialRecipe(1,3,Items.Tool(spec.ToolTier,ToolKind.Sword),M,"MMS".ToCharArray());
            MaterialRecipe(1,3,Items.Tool(spec.ToolTier,ToolKind.Shovel),M,"MSS".ToCharArray());
            MaterialRecipe(2,3,Items.Tool(spec.ToolTier,ToolKind.Hoe),M,"MM.S.S".ToCharArray());
            MaterialRecipe(2,3,Items.Tool(spec.ToolTier,ToolKind.Hoe),M,"MMS.S.".ToCharArray());
            MaterialRecipe(3,2,Items.Armor(spec.ArmorMaterial,ArmorSlot.Helmet),M,"MMMM.M".ToCharArray());
            MaterialRecipe(3,3,Items.Armor(spec.ArmorMaterial,ArmorSlot.Chestplate),M,"M.MMMMMMM".ToCharArray());
            MaterialRecipe(3,3,Items.Armor(spec.ArmorMaterial,ArmorSlot.Leggings),M,"MMMM.MM.M".ToCharArray());
            MaterialRecipe(3,2,Items.Armor(spec.ArmorMaterial,ArmorSlot.Boots),M,"M.MM.M".ToCharArray());
        }
        // Decorative recipes for the 5 geological rock families (no raw-rock slabs/stairs).
        foreach(var rf in RockContent.Families)
        {
            ItemId raw=Items.FromBlock(rf.Raw),crafted=Items.FromBlock(rf.Crafted),slab=Items.FromBlock(rf.Slab),stairs=Items.FromBlock(rf.Stairs);
            Add(2,2,crafted,4,raw,raw,raw,raw);
            Add(3,1,slab,6,crafted,crafted,crafted);
            Add(2,2,stairs,4,crafted,default,crafted,crafted);
            Add(2,2,stairs,4,default,crafted,crafted,crafted);
        }
        IndustrialRecipes.AddTo(recipes);
        SubterraneanContent.AddRecipes(recipes);
        for(int color=0;color<16;color++)recipes.Add(new(2,1,new[]{new CraftingIngredient(WoolMaterials.Wool(color)),new CraftingIngredient(WoolMaterials.Wool(color))},new(WoolMaterials.Rug(color),3)));
        // Parameterized recipes for all 8 new wood families (Oak uses its existing built-in recipes above).
        for(int wi=1;wi<WoodContent.Families.Length;wi++)
        {
            WoodFamily wf=WoodContent.Families[wi];
            ItemId wp=wf.PlanksItem,wl=wf.LogItem;
            // Wood family building set
            Add(1,1,wp,4,wl);
            Add(1,2,S,4,wp,wp);
            Add(3,1,wf.SlabItem,6,wp,wp,wp);
            Add(2,2,wf.StairsItem,4,wp,default,wp,wp);
            Add(2,2,wf.StairsItem,4,default,wp,wp,wp);
            Add(3,2,wf.FenceItem,3,wp,S,wp,wp,S,wp);
            Add(3,2,wf.FenceGateItem,1,S,wp,S,S,wp,S);
            Add(2,3,wf.DoorItem,3,wp,wp,wp,wp,wp,wp);
            Add(3,2,wf.TrapdoorItem,2,wp,wp,wp,wp,wp,wp);
            Add(3,3,wf.SignItem,3,wp,wp,wp,wp,wp,wp,default,S,default);
            // Shared utility recipes so any biome's wood supports full progression
            Add(2,2,Items.FromBlock(BlockType.CraftingTable),1,wp,wp,wp,wp);
            Add(3,3,Items.FromBlock(BlockType.Chest),1,wp,wp,wp,wp,default,wp,wp,wp,wp);
            Add(3,2,Items.FromBlock(BlockType.Bed),1,wool,wool,wool,wp,wp,wp);
            Add(3,2,MDSM.Entities.BoatContent.WoodenBoat,1,wp,default,wp,wp,wp,wp);
            Add(3,2,PotatoContent.Bowl,3,wp,default,wp,default,wp,default);
            Add(3,3,Items.FromBlock(BlockType.Smoker),1,default,wl,default,wl,F,wl,default,wl,default);
            Add(3,2,Items.FromBlock(BlockType.MetalworkingBench),1,I,Items.FromBlock(BlockType.CraftingTable),I,wp,wp,wp);
            Add(3,3,Items.FromBlock(IndustrialContent.Axle),1,wp,I,wp,wp,Items.CopperWire,wp,wp,I,wp);
            // Wooden tools & wooden armor
            Add(3,3,Items.Tool(ToolTier.Wood,ToolKind.Pickaxe),1,wp,wp,wp,default,S,default,default,S,default);
            Add(2,3,Items.Tool(ToolTier.Wood,ToolKind.Axe),1,wp,wp,wp,S,default,S);
            Add(2,3,Items.Tool(ToolTier.Wood,ToolKind.Axe),1,wp,wp,S,wp,S,default);
            Add(1,3,Items.Tool(ToolTier.Wood,ToolKind.Sword),1,wp,wp,S);
            Add(1,3,Items.Tool(ToolTier.Wood,ToolKind.Shovel),1,wp,S,S);
            MaterialRecipe(2,3,Items.Tool(ToolTier.Wood,ToolKind.Hoe),wp,"MM.S.S".ToCharArray());
            MaterialRecipe(2,3,Items.Tool(ToolTier.Wood,ToolKind.Hoe),wp,"MMS.S.".ToCharArray());
            MaterialRecipe(3,2,Items.Armor(ArmorMaterial.Wood,ArmorSlot.Helmet),wp,"MMMM.M".ToCharArray());
            MaterialRecipe(3,3,Items.Armor(ArmorMaterial.Wood,ArmorSlot.Chestplate),wp,"M.MMMMMMM".ToCharArray());
            MaterialRecipe(3,3,Items.Armor(ArmorMaterial.Wood,ArmorSlot.Leggings),wp,"MMMM.MM.M".ToCharArray());
            MaterialRecipe(3,2,Items.Armor(ArmorMaterial.Wood,ArmorSlot.Boots),wp,"M.MM.M".ToCharArray());
        }
        return recipes.ToArray();
    }
    public static ReadOnlySpan<ShapedRecipe> All => Definitions;
}

public sealed class CraftingGrid
{
    private readonly ItemStack[] _inputs;
    private ItemStack _cachedPreview;
    private bool _previewDirty = true;
    public int Width { get; }
    public CraftingStation Station { get; }
    public int SlotCount => _inputs.Length;
    public ItemStack this[int slot] => _inputs[slot];
    public void SetSlot(int slot, ItemStack stack)
    {
        if (_inputs[slot] == stack) return;
        _inputs[slot] = stack;
        _previewDirty = true;
    }
    public CraftingGrid(int width,CraftingStation station=CraftingStation.Standard)
    {
        if (width is not (2 or 3)) throw new ArgumentOutOfRangeException(nameof(width));
        Width = width; Station=station; _inputs = new ItemStack[width * width];
    }
    public void Click(int slot, InventoryInteraction interaction, bool right)
    {
        ItemStack next = interaction.ClickStack(_inputs[slot], right);
        if (next == _inputs[slot]) return;
        _inputs[slot] = next;
        _previewDirty = true;
    }
    public ItemStack Preview
    {
        get
        {
            if (!_previewDirty) return _cachedPreview;
            _cachedPreview = PreviewFor(CraftingRecipes.All);
            _previewDirty = false;
            return _cachedPreview;
        }
    }
    public ItemStack PreviewFor(ReadOnlySpan<ShapedRecipe> recipes) => ((StoneMaterials.DyeRecipe(this)??WoolMaterials.DyeRecipe(this))??Find(recipes, out _, out _))?.Output ?? default;
    public bool TryCraft(InventoryInteraction interaction) => TryCraft(interaction, CraftingRecipes.All);
    public bool TryCraft(InventoryInteraction interaction, ReadOnlySpan<ShapedRecipe> recipes)
    {
        ShapedRecipe recipe = (StoneMaterials.DyeRecipe(this)??WoolMaterials.DyeRecipe(this));int x=0,y=0;recipe??=Find(recipes,out x,out y);
        if (recipe == null || !interaction.TryReceive(recipe.Output.Fresh())) return false;
        recipe.Consume(this, x, y);
        return true;
    }
    internal bool TryCraftToInventory(Inventory inventory)
    {
        ShapedRecipe recipe=(StoneMaterials.DyeRecipe(this)??WoolMaterials.DyeRecipe(this));int x=0,y=0;recipe??=Find(CraftingRecipes.All,out x,out y);
        if(recipe==null)return false;var copy=inventory.Clone();
        if(!copy.Add(recipe.Output.Fresh()).IsEmpty)return false;
        recipe.Consume(this,x,y);for(int i=0;i<Inventory.SlotCount;i++)inventory.SetSlot(i,copy[i]);return true;
    }
    private ShapedRecipe Find(ReadOnlySpan<ShapedRecipe> recipes, out int x, out int y)
    {
        foreach (ShapedRecipe recipe in recipes)
        {
            if (recipe.Station!=Station) continue;
            for (int row = 0; row <= Width - recipe.Height; row++) for (int column = 0; column <= Width - recipe.Width; column++)
                if (recipe.Matches(this, column, row)) { x = column; y = row; return recipe; }
        }
        x = y = 0; return null;
    }
}
