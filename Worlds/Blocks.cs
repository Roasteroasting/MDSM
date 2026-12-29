using System;
using Microsoft.Xna.Framework;

namespace MDSM.Worlds;

// Built-in compatibility aliases. Registered persistence uses names, never these runtime numbers.
public enum BlockType : int
{
    Air = 0,
    Grass = 1,
    Dirt = 2,
    Stone = 3,
    WoodLog = 4,
    Leaves = 5,
    WoodenPlanks = 6,
    Cobblestone = 7,
    Sand = 8,
    Gravel = 9,
    Bedrock = 10,
    TallGrass = 11,
    RedFlower = 12,
    YellowFlower = 13,
    WaterSource = 14,
    WaterFlow1 = 15, WaterFlow2 = 16, WaterFlow3 = 17, WaterFlow4 = 18,
    WaterFlow5 = 19, WaterFlow6 = 20, WaterFlow7 = 21, WaterFalling = 22,
    WhiteWool = 23,
    CraftingTable = 24,
    Glass = 25, IronOre = 26, CoalOre = 27, DiamondOre = 28, Furnace = 29, Chest = 30, Sapling = 31,
    Obsidian=32,FarmlandDry=33,FarmlandWet=34,Wheat1=35,Wheat2=36,Wheat3=37,Wheat4=38,Wheat5=39,Wheat6=40,Wheat7=41,
    Fence=42,FenceGate=43,Door=44,DoorUpper=45,Torch=46,Smoker=47,BlastFurnace=48,
    LavaSource=49,LavaFlow1=50,LavaFlow2=51,LavaFlow3=52,LavaFlow4=53,LavaFlow5=54,LavaFlow6=55,LavaFlow7=56,LavaFalling=57,
    DoubleTallGrassLower=58,DoubleTallGrassUpper=59,GlassPane=60,Bed=61,BedHead=62,
    WoodenSlab=63,CobblestoneSlab=64,WoodenStairs=65,CobblestoneStairs=66,Sign=67,DoubleWoodenSlab=68,DoubleCobblestoneSlab=69,
    MossyCobblestone=70,Carrot1=71,Carrot2=72,Carrot3=73,Carrot4=74,Carrot5=75,Carrot6=76,Carrot7=77,
    Potato1=78,Potato2=79,Potato3=80,Potato4=81,Potato5=82,Potato6=83,Potato7=84,Snow=85,Fire=86,Cactus=87,DeadBush=88,Sandstone=89,
    Peony=90,Violet=91,
    WaterFalling1=92, WaterFalling2=93, WaterFalling3=94, WaterFalling4=95,
    WaterFalling5=96, WaterFalling6=97, WaterFalling7=98,
    LavaFalling1=99, LavaFalling2=100, LavaFalling3=101, LavaFalling4=102,
    LavaFalling5=103, LavaFalling6=104, LavaFalling7=105,
    CopperOre=106, CopperBlock=107, Clay=108, BrickBlock=109, BrickKiln=110, MetalworkingBench=111,
    Cornflower=112, Daisy=113, Marigold=114,
    StainedGlassWhite=115, StainedGlassOrange=116, StainedGlassMagenta=117, StainedGlassLightBlue=118,
    StainedGlassYellow=119, StainedGlassLime=120, StainedGlassPink=121, StainedGlassGray=122,
    StainedGlassLightGray=123, StainedGlassCyan=124, StainedGlassPurple=125, StainedGlassBlue=126,
    StainedGlassBrown=127, StainedGlassGreen=128, StainedGlassRed=129, StainedGlassBlack=130,
    StainedPaneWhite=131, StainedPaneOrange=132, StainedPaneMagenta=133, StainedPaneLightBlue=134,
    StainedPaneYellow=135, StainedPaneLime=136, StainedPanePink=137, StainedPaneGray=138,
    StainedPaneLightGray=139, StainedPaneCyan=140, StainedPanePurple=141, StainedPaneBlue=142,
    StainedPaneBrown=143, StainedPaneGreen=144, StainedPaneRed=145, StainedPaneBlack=146,
    CopperWire=147, SolarPanel=148, CoalGenerator=149, AccessPanel=150, OutputPanel=151, PowerSwitch=152,
    ElectricFurnace=153, ElectricGlassKiln=154, ElectricCooker=155,
    // Each family reserves 17 IDs: clear, then all sixteen colors in DyeColor order.
    GlassSlab=156, StainedGlassSlabWhite=157, StainedGlassSlabBlack=172,
    GlassStairs=173, StainedGlassStairsWhite=174, StainedGlassStairsBlack=189,
    DecorativeGlassTile=190, StainedGlassTileWhite=191, StainedGlassTileBlack=206,
    GlassVase=207, StainedGlassVaseWhite=208, StainedGlassVaseBlack=223,
    DoubleGlassSlab=224, StainedDoubleGlassSlabWhite=225, StainedDoubleGlassSlabBlack=240, Carpet=241
}

public enum BlockShape { None, Cube, Cross, Fluid, Farmland, Fence, Gate, Door, Torch, Crop, Pane, Bed, Slab, Stairs, Sign, Snow, Fire, Cactus, Wire, Solar, Vase, Carpet, GlassDoor, GlassTrapdoor, GlassRailing, Household, WoodenTrapdoor, Industrial, Pad }

public readonly record struct BlockDefinition(string Name, bool Solid, bool Opaque,
    BlockShape Shape, int SideTile, int TopTile = -1, int BottomTile = -1, bool Placeable = true, float MiningSeconds = 2, int FrontTile = -1)
{
    public bool Renderable => Shape != BlockShape.None;
    public bool NeedsGrass => Shape is BlockShape.Cross or BlockShape.Crop;
    public int Tile(Vector3 normal) => normal.Y > 0 && TopTile >= 0 ? TopTile
        : normal.Y < 0 && BottomTile >= 0 ? BottomTile : normal.Z<0 && FrontTile>=0 ? FrontTile : SideTile;
}

public static class Blocks
{
    internal const int SnowyGrassTile=84;
    internal const int GrassSideOverlayTile=212;
    private static readonly BlockDefinition WaterDefinition = new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1);
    private static readonly BlockDefinition LavaDefinition = new("LAVA", false, false, BlockShape.Fluid, 50, Placeable: false, MiningSeconds: -1);
    private static readonly BlockDefinition[] Definitions = CreateDefinitions();
    private static BlockDefinition[] CreateDefinitions()
    {
        BlockDefinition[] original =
        {
        new("AIR", false, false, BlockShape.None, 0, Placeable: false, MiningSeconds: -1),
        new("GRASS", true, true, BlockShape.Cube, 1, 0, 2, MiningSeconds: 1.25f),
        new("DIRT", true, true, BlockShape.Cube, 2, MiningSeconds: 1.25f),
        new("STONE", true, true, BlockShape.Cube, 3, MiningSeconds: 3),
        new("OAK LOG", true, true, BlockShape.Cube, 4, 5, 5, MiningSeconds: 2.5f),
        new("OAK LEAVES", true, false, BlockShape.Cube, 6, MiningSeconds: 0.4f),
        new("OAK PLANKS", true, true, BlockShape.Cube, 7, MiningSeconds: 1.5f),
        new("COBBLESTONE", true, true, BlockShape.Cube, 8, MiningSeconds: 3),
        new("SAND", true, true, BlockShape.Cube, 9, MiningSeconds: 1),
        new("GRAVEL", true, true, BlockShape.Cube, 10, MiningSeconds: 1),
        new("BEDROCK", true, true, BlockShape.Cube, 11, MiningSeconds: -1),
        new("TALL GRASS", false, false, BlockShape.Cross, 12, MiningSeconds: 0),
        new("ROSE", false, false, BlockShape.Cross, 13, MiningSeconds: 0),
        new("DANDELION", false, false, BlockShape.Cross, 14, MiningSeconds: 0),
        new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1),
        new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1),
        new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1),
        new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1),
        new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1),
        new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1),
        new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1),
        new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1),
        new("WATER", false, false, BlockShape.Fluid, 0, Placeable: false, MiningSeconds: -1),
        new("WHITE WOOL", true, true, BlockShape.Cube, 15, MiningSeconds: 1.25f),
        // Workbenches keep a front entry to preserve top rotation and saved orientation.
        new("CRAFTING TABLE", true, true, BlockShape.Cube, 17, 16, 7, MiningSeconds: 2.5f, FrontTile: 17),
        new("GLASS",true,false,BlockShape.Cube,18,MiningSeconds:.45f),
        new("IRON ORE",true,true,BlockShape.Cube,19,MiningSeconds:4.5f),
        new("COAL ORE",true,true,BlockShape.Cube,20,MiningSeconds:4.5f),
        new("DIAMOND ORE",true,true,BlockShape.Cube,21,MiningSeconds:4.5f),
        new("FURNACE",true,true,BlockShape.Cube,23,22,22,MiningSeconds:5.25f,FrontTile:24),
        new("CHEST",true,true,BlockShape.Cube,26,25,25,MiningSeconds:3.75f,FrontTile:27),
        new("OAK SAPLING",false,false,BlockShape.Cross,28,MiningSeconds:0),
        new("OBSIDIAN",true,true,BlockShape.Cube,29,MiningSeconds:30),
        new("DRY FARMLAND",true,false,BlockShape.Farmland,2,30,2,Placeable:false,MiningSeconds:1.25f),
        new("WET FARMLAND",true,false,BlockShape.Farmland,2,31,2,Placeable:false,MiningSeconds:1.25f),
        new("WHEAT",false,false,BlockShape.Crop,32,Placeable:false,MiningSeconds:0),
        new("WHEAT",false,false,BlockShape.Crop,33,Placeable:false,MiningSeconds:0),
        new("WHEAT",false,false,BlockShape.Crop,34,Placeable:false,MiningSeconds:0),
        new("WHEAT",false,false,BlockShape.Crop,35,Placeable:false,MiningSeconds:0),
        new("WHEAT",false,false,BlockShape.Crop,36,Placeable:false,MiningSeconds:0),
        new("WHEAT",false,false,BlockShape.Crop,37,Placeable:false,MiningSeconds:0),
        new("WHEAT",false,false,BlockShape.Crop,38,Placeable:false,MiningSeconds:0),
        new("OAK FENCE",true,false,BlockShape.Fence,39,MiningSeconds:2),
        new("OAK FENCE GATE",true,false,BlockShape.Gate,40,MiningSeconds:2),
        new("OAK DOOR",true,false,BlockShape.Door,41,MiningSeconds:3),
        new("OAK DOOR",true,false,BlockShape.Door,42,Placeable:false,MiningSeconds:3),
        new("TORCH",false,false,BlockShape.Torch,43,MiningSeconds:0),
        new("SMOKER",true,true,BlockShape.Cube,45,44,44,MiningSeconds:5.25f,FrontTile:46),
        new("BLAST FURNACE",true,true,BlockShape.Cube,48,47,47,MiningSeconds:5.25f,FrontTile:49),
        new("LAVA",false,false,BlockShape.Fluid,50,Placeable:false,MiningSeconds:-1),
        new("LAVA",false,false,BlockShape.Fluid,50,Placeable:false,MiningSeconds:-1),
        new("LAVA",false,false,BlockShape.Fluid,50,Placeable:false,MiningSeconds:-1),
        new("LAVA",false,false,BlockShape.Fluid,50,Placeable:false,MiningSeconds:-1),
        new("LAVA",false,false,BlockShape.Fluid,50,Placeable:false,MiningSeconds:-1),
        new("LAVA",false,false,BlockShape.Fluid,50,Placeable:false,MiningSeconds:-1),
        new("LAVA",false,false,BlockShape.Fluid,50,Placeable:false,MiningSeconds:-1),
        new("LAVA",false,false,BlockShape.Fluid,50,Placeable:false,MiningSeconds:-1),
        new("LAVA",false,false,BlockShape.Fluid,50,Placeable:false,MiningSeconds:-1),
        new("DOUBLE TALL GRASS",false,false,BlockShape.Cross,51,Placeable:false,MiningSeconds:0),
        new("DOUBLE TALL GRASS",false,false,BlockShape.Cross,52,Placeable:false,MiningSeconds:0),
        new("GLASS PANE",true,false,BlockShape.Pane,18,MiningSeconds:.45f),
        new("BED",true,false,BlockShape.Bed,56,54,59,MiningSeconds:.4f),
        new("BED",true,false,BlockShape.Bed,55,53,59,Placeable:false,MiningSeconds:.4f),
        new("OAK SLAB",true,false,BlockShape.Slab,7,MiningSeconds:1.5f),
        new("COBBLESTONE SLAB",true,false,BlockShape.Slab,8,MiningSeconds:3),
        new("OAK STAIRS",true,false,BlockShape.Stairs,7,MiningSeconds:1.5f),
        new("COBBLESTONE STAIRS",true,false,BlockShape.Stairs,8,MiningSeconds:3),
        new("OAK SIGN",false,false,BlockShape.Sign,7,MiningSeconds:1.5f),
        new("DOUBLE OAK SLAB",true,true,BlockShape.Cube,7,Placeable:false,MiningSeconds:1.5f),
        new("DOUBLE COBBLESTONE SLAB",true,true,BlockShape.Cube,8,Placeable:false,MiningSeconds:3),
        new("MOSSY COBBLESTONE",true,true,BlockShape.Cube,60,MiningSeconds:3),
        new("CARROTS",false,false,BlockShape.Crop,63,Placeable:false,MiningSeconds:0),
        new("CARROTS",false,false,BlockShape.Crop,64,Placeable:false,MiningSeconds:0),
        new("CARROTS",false,false,BlockShape.Crop,65,Placeable:false,MiningSeconds:0),
        new("CARROTS",false,false,BlockShape.Crop,66,Placeable:false,MiningSeconds:0),
        new("CARROTS",false,false,BlockShape.Crop,67,Placeable:false,MiningSeconds:0),
        new("CARROTS",false,false,BlockShape.Crop,68,Placeable:false,MiningSeconds:0),
        new("CARROTS",false,false,BlockShape.Crop,69,Placeable:false,MiningSeconds:0),
        new("POTATOES",false,false,BlockShape.Crop,70,Placeable:false,MiningSeconds:0),
        new("POTATOES",false,false,BlockShape.Crop,71,Placeable:false,MiningSeconds:0),
        new("POTATOES",false,false,BlockShape.Crop,72,Placeable:false,MiningSeconds:0),
        new("POTATOES",false,false,BlockShape.Crop,73,Placeable:false,MiningSeconds:0),
        new("POTATOES",false,false,BlockShape.Crop,74,Placeable:false,MiningSeconds:0),
        new("POTATOES",false,false,BlockShape.Crop,75,Placeable:false,MiningSeconds:0),
        new("POTATOES",false,false,BlockShape.Crop,76,Placeable:false,MiningSeconds:0),
        new("SNOW",false,false,BlockShape.Snow,61,Placeable:false,MiningSeconds:.2f),
        new("FIRE",false,false,BlockShape.Fire,62,Placeable:false,MiningSeconds:0),
        new("CACTUS",true,false,BlockShape.Cactus,77,78,79,MiningSeconds:.6f),
        new("DEAD BUSH",false,false,BlockShape.Cross,80,MiningSeconds:0),
        new("SANDSTONE",true,true,BlockShape.Cube,81,82,83,MiningSeconds:1.2f),
        new("PEONY",false,false,BlockShape.Cross,85,MiningSeconds:0),
        new("VIOLET",false,false,BlockShape.Cross,86,MiningSeconds:0),
        WaterDefinition, WaterDefinition, WaterDefinition, WaterDefinition, WaterDefinition, WaterDefinition, WaterDefinition,
        LavaDefinition, LavaDefinition, LavaDefinition, LavaDefinition, LavaDefinition, LavaDefinition, LavaDefinition,
        new("COPPER ORE",true,true,BlockShape.Cube,87,MiningSeconds:4.5f),
        new("COPPER BLOCK",true,true,BlockShape.Cube,88,MiningSeconds:3),
        new("CLAY",true,true,BlockShape.Cube,89,MiningSeconds:.9f),
        new("BRICKS",true,true,BlockShape.Cube,90,MiningSeconds:2.5f),
        new("BRICK KILN",true,true,BlockShape.Cube,91,92,90,MiningSeconds:3.75f,FrontTile:93),
        new("METALWORKING BENCH",true,true,BlockShape.Cube,94,95,7,MiningSeconds:2.5f,FrontTile:94),
        new("CORNFLOWER",false,false,BlockShape.Cross,96,MiningSeconds:0),
        new("DAISY",false,false,BlockShape.Cross,97,MiningSeconds:0),
        new("MARIGOLD",false,false,BlockShape.Cross,98,MiningSeconds:0)
        };
        Array.Resize(ref original,original.Length+2*DyePalette.Count+6);
        for(int i=0;i<DyePalette.Count;i++)
        {
            var color=(DyeColor)i;
            string name=DyePalette.Name(color);
            original[(int)DyePalette.Glass(color)]=new(name+" STAINED GLASS",true,false,BlockShape.Cube,DyePalette.GlassTile,MiningSeconds:.45f);
            original[(int)DyePalette.Glass(color,true)]=new(name+" STAINED GLASS PANE",true,false,BlockShape.Pane,DyePalette.GlassTile,MiningSeconds:.45f);
        }
        original[(int)BlockType.CopperWire]=new("COPPER WIRE",false,false,BlockShape.Wire,100,MiningSeconds:.2f);
        original[(int)BlockType.SolarPanel]=new("SOLAR PANEL",true,false,BlockShape.Solar,102,101,102,MiningSeconds:2);
        original[(int)BlockType.CoalGenerator]=new("COAL GENERATOR",true,true,BlockShape.Cube,103,104,104,MiningSeconds:4,FrontTile:105);
        original[(int)BlockType.AccessPanel]=new("ACCESS PANEL",true,true,BlockShape.Cube,106,104,104,MiningSeconds:3,FrontTile:107);
        original[(int)BlockType.OutputPanel]=new("OUTPUT PANEL",true,true,BlockShape.Cube,106,104,104,MiningSeconds:3,FrontTile:108);
        original[(int)BlockType.PowerSwitch]=new("POWER SWITCH",true,true,BlockShape.Cube,106,104,104,MiningSeconds:2,FrontTile:109);
        GlassProcessing.Define(ref original);
        Array.Resize(ref original,242);
        original[241]=new("WHITE CARPET",true,false,BlockShape.Carpet,15,MiningSeconds:.2f);
        return original;
    }
    private static readonly BlockType[] Palette =
    {
        BlockType.Grass, BlockType.Dirt, BlockType.Stone, BlockType.WoodLog, BlockType.Leaves,
        BlockType.WoodenPlanks, BlockType.Cobblestone, BlockType.Sand, BlockType.Gravel,
        BlockType.Bedrock, BlockType.TallGrass, BlockType.RedFlower, BlockType.YellowFlower, BlockType.WhiteWool, BlockType.CraftingTable,
        BlockType.Glass,BlockType.IronOre,BlockType.CoalOre,BlockType.DiamondOre,BlockType.Furnace,BlockType.Chest,BlockType.Sapling,
        BlockType.Obsidian,BlockType.Fence,BlockType.FenceGate,BlockType.Door,BlockType.Torch,BlockType.Smoker,BlockType.BlastFurnace,BlockType.GlassPane,BlockType.Bed,
        BlockType.WoodenSlab,BlockType.CobblestoneSlab,BlockType.WoodenStairs,BlockType.CobblestoneStairs,BlockType.Sign,BlockType.MossyCobblestone,BlockType.Cactus,BlockType.DeadBush,BlockType.Sandstone,BlockType.Peony,BlockType.Violet
    };
    public static ReadOnlySpan<BlockType> Selection => Palette;
    public static int MaximumId=>MDSM.ContentModel.RuntimeContent.MaximumBlockHandle;
    public static bool IsDefined(BlockType block) => (uint)block < Definitions.Length || MDSM.ContentModel.RuntimeContent.HasBlock(block);
    public static BlockDefinition Get(BlockType block) => (uint)block < Definitions.Length ? Definitions[(int)block] : MDSM.ContentModel.RuntimeContent.BlockDefinition(block);
    public static bool IsSolid(BlockType block) => Get(block).Solid;
    public static bool IsOpaque(BlockType block) => Get(block).Opaque;
    public static bool IsRenderable(BlockType block) => Get(block).Renderable;
    public static bool IsPlaceable(BlockType block) => Get(block).Placeable;
    public static int Tile(BlockType block, Vector3 normal) => normal.Z>0&&IndustrialContent.Storage(block)?block==IndustrialContent.Battery?123:126:Get(block).Tile(normal);
    internal static bool HasPlacementOrientation(BlockType block) => WoolMaterials.Block(block)||WoodContent.IsLog(block)||WildlifeContent.IsRug(block) || Get(block).FrontTile>=0;
    public static bool SupportsPlant(BlockType block) => block == BlockType.Grass;
    public static bool SupportsPlant(BlockType ground,BlockType plant) => plant==BlockType.DoubleTallGrassUpper?ground==BlockType.DoubleTallGrassLower
        :plant==CoastalContent.Sugarcane?ground==CoastalContent.Sugarcane||ground is BlockType.Grass or BlockType.Sand
        :DesertFloraContent.IsPlant(plant)?ground==BlockType.Sand
        :plant==BlockType.DeadBush?ground is BlockType.Sand or BlockType.Dirt
        :plant==WildlifeContent.LavenderBlock?ground is BlockType.Grass or BlockType.Dirt
        :Crop(plant)?Soil(ground):SupportsPlant(ground) || WoodContent.IsSapling(plant) && ground==BlockType.Dirt;
    public static bool Soil(BlockType block)=>block is BlockType.FarmlandDry or BlockType.FarmlandWet;
    public static bool Crop(BlockType block)=>block is >=BlockType.Wheat1 and <=BlockType.Wheat7 or >=BlockType.Carrot1 and <=BlockType.Potato7;
    public static bool MatureCrop(BlockType block)=>block is BlockType.Wheat7 or BlockType.Carrot7 or BlockType.Potato7;
    public static int CropStage(BlockType block)=>block>=BlockType.Potato1?(int)block-(int)BlockType.Potato1:block>=BlockType.Carrot1?(int)block-(int)BlockType.Carrot1:(int)block-(int)BlockType.Wheat1;
    public static bool DoubleGrass(BlockType block)=>block is BlockType.DoubleTallGrassLower or BlockType.DoubleTallGrassUpper;
    // Occupied voxel may be replaced, independently of collision/selection bounds.
    public static bool Replaceable(BlockType block)=>block==BlockType.Air || block==BlockType.Snow || Get(block).Shape==BlockShape.Cross && block!=CoastalContent.Sugarcane && block!=DesertFloraContent.PricklyPear || Crop(block);
    internal static bool ReplaceableBySolid(BlockType block) => Replaceable(block) || Lava.Fluid(block);
    public static int CropVisualPixels(BlockType block)
    {
        int stage = Math.Clamp(CropStage(block), 0, 6);
        if (block >= BlockType.Potato1) return stage switch { 0 => 3, 1 => 7, 2 => 8, 3 => 9, 4 => 11, 5 => 12, _ => 14 };
        if (block >= BlockType.Carrot1) return stage switch { 0 => 4, 1 => 6, 2 => 7, 3 => 9, 4 => 10, 5 => 12, _ => 14 };
        return stage switch { 0 => 4, 1 => 6, 2 => 8, 3 => 10, 4 => 12, 5 => 14, _ => 15 };
    }
    public static float CropInset(BlockType block)
    {
        int stage = Math.Clamp(CropStage(block), 0, 6);
        if (block >= BlockType.Potato1) return stage switch { 0 => 0.3125f, 1 => 0.25f, 2 or 3 => 0.21875f, 4 or 5 => 0.15625f, _ => 0.125f };
        if (block >= BlockType.Carrot1) return stage switch { 0 or 1 => 0.25f, 2 or 3 => 0.21875f, 4 or 5 => 0.15625f, _ => 0.125f };
        return stage switch { 0 or 1 => 0.1875f, 2 or 3 => 0.15625f, _ => 0.125f };
    }
    public static float PlantHeight(BlockType block)=>block==CoastalContent.Sugarcane?1:Crop(block)?CropVisualPixels(block)/16f
        :block==DesertFloraContent.PricklyPear?.85f:DesertFloraContent.IsPlant(block)?.75f:block==WildlifeContent.LavenderBlock?.8f:WoodContent.IsSapling(block)?.8f:Flower(block) || block==BlockType.DeadBush?.7f:.9f;
    public static bool Falls(BlockType block) => block is BlockType.Sand or BlockType.Gravel;
    public static bool Bed(BlockType block)=>block is BlockType.Bed or BlockType.BedHead;
    internal static bool Flower(BlockType block)=>block is BlockType.RedFlower or BlockType.YellowFlower or BlockType.Peony or BlockType.Violet
        or BlockType.Cornflower or BlockType.Daisy or BlockType.Marigold;
    public static bool RejectsUnderside(BlockType block)=>block==CoastalContent.Sugarcane||DesertFloraContent.IsPlant(block)||block==WildlifeContent.LavenderBlock||block is BlockType.Torch or BlockType.TallGrass || Flower(block);
    internal static bool GlassCube(BlockType block)=>block==BlockType.Glass || block is >=BlockType.StainedGlassWhite and <=BlockType.StainedGlassBlack || GlassProcessing.IsGlass(block)&&Get(block).Shape==BlockShape.Cube;
    internal static bool GlassPane(BlockType block)=>Get(block).Shape==BlockShape.Pane;
    public static bool ConnectsPane(BlockType block)=>GlassPane(block) || IsSolid(block) && Get(block).Shape==BlockShape.Cube;
}
