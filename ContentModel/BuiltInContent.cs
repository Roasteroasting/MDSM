using System;
using System.Collections.Generic;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.ContentModel;

/// <summary>Independent registered identities with an explicit, frozen legacy translation table.</summary>
public static class BuiltInContent
{
    public static ContentRegistry<BlockDefinition> Blocks {get;}
    public static ContentRegistry<ItemDefinition> Items {get;}
    private static readonly Dictionary<BlockType,ContentKey> BlockNames=new();
    private static readonly Dictionary<ItemId,ContentKey> ItemNames=new();
    static BuiltInContent()
    {
        var blocks=new ContentRegistryBuilder<BlockDefinition>();
        foreach(var row in LegacyContentNames.Blocks)
        {
            var id=(BlockType)row.Id;var key=new ContentKey(row.Key);
            if(!Worlds.Blocks.IsDefined(id))throw new InvalidOperationException("Stale legacy block manifest.");
            BlockNames.Add(id,key);blocks.Add(key,Worlds.Blocks.Get(id));
        }
        Blocks=blocks.Build();
        var items=new ContentRegistryBuilder<ItemDefinition>();
        foreach(var row in LegacyContentNames.Items)
        {
            var id=new ItemId(checked((ushort)row.Id));var key=new ContentKey(row.Key);
            if(!Inventories.Items.IsDefined(id))throw new InvalidOperationException("Stale legacy item manifest.");
            ItemNames.Add(id,key);items.Add(key,Inventories.Items.Get(id));
        }
        Items=items.Build();
    }
    public static ContentKey BlockKey(BlockType legacy)=>BlockNames[legacy];
    public static ContentKey ItemKey(ItemId legacy)=>ItemNames[legacy];
    public static RegisteredBlockState Migrate(BlockType legacy,StructureState metadata)
    {
        var values=new List<KeyValuePair<string,string>>();
        ContentKey key=RuntimeContent.Key(legacy);
        if(legacy is BlockType.Grass or BlockType.Dirt)
        {
            key=new("mdsm:dirt");
            values.Add(new("grass",legacy==BlockType.Grass?"true":"false"));
        }
        else if(WoolMaterials.Block(legacy))
        {
            key=new(legacy==BlockType.Carpet?"mdsm:carpet":"mdsm:wool");
            values.Add(new("color",DyePalette.Name((DyeColor)metadata.Facing).ToLowerInvariant().Replace(' ','_')));
        }
        else
        {
            if(GlassProcessing.IsGlass(legacy))
            {
                int color=GlassProcessing.ColorIndex(legacy);
                key=BlockKey((BlockType)((int)legacy-color));
                values.Add(new("color",color==0?"clear":DyePalette.Name((DyeColor)(color-1)).ToLowerInvariant().Replace(' ','_')));
            }
            else if(legacy is >=BlockType.StainedGlassWhite and <=BlockType.StainedPaneBlack)
            {
                bool pane=legacy>=BlockType.StainedPaneWhite;
                key=BlockKey(pane?BlockType.GlassPane:BlockType.Glass);
                int color=(int)legacy-(int)(pane?BlockType.StainedPaneWhite:BlockType.StainedGlassWhite);
                values.Add(new("color",DyePalette.Name((DyeColor)color).ToLowerInvariant().Replace(' ','_')));
            }
            if(WoodContent.IsLog(legacy))values.Add(new("axis",metadata.Facing switch{0=>"y",1=>"x",_=>"z"}));
            else if(Worlds.Blocks.HasPlacementOrientation(legacy)||World.OrientedBuilding(legacy)||WoodContent.IsDoor(legacy)||WoodContent.IsFenceGate(legacy)||legacy is BlockType.Torch or BlockType.Bed or BlockType.BedHead||legacy==WildlifeContent.AntlerTrophy)
            {
                values.Add(new("facing",(metadata.Facing&3) switch{0=>"north",1=>"east",2=>"south",_=>"west"}));
                var shape=Worlds.Blocks.Get(legacy).Shape;
                if(shape is BlockShape.Stairs or BlockShape.Slab)values.Add(new("half",(metadata.Facing&4)==0?"bottom":"top"));
                if(WoodContent.IsDoor(legacy)||WoodContent.IsFenceGate(legacy))values.Add(new("hinge",(metadata.Facing&4)==0?"left":"right"));
                if(WoodContent.IsSign(legacy)||legacy==BlockType.Torch||legacy==WildlifeContent.AntlerTrophy||(WildlifeContent.IsRug(legacy)&&metadata.Support.Y==0))
                {
                    values.Add(new("support_x",metadata.Support.X.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    values.Add(new("support_y",metadata.Support.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    values.Add(new("support_z",metadata.Support.Z.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    if(WoodContent.IsSign(legacy))values.Add(new("rotation_extra",(metadata.Facing&8)==0?"false":"true"));
                }
            }
        }
        if(legacy==BlockType.PowerSwitch||WoodContent.IsFenceGate(legacy)||WoodContent.IsDoor(legacy))values.Add(new("open",metadata.Open?"true":"false"));
        return new(key,values);
    }
}
