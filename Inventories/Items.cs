using System;

using MDSM.Gameplay;
using MDSM.Worlds;

namespace MDSM.Inventories;

// Inventory deals in item IDs. Only the current item registry maps them to blocks;
// future non-block items can extend this registry without changing stack operations.
public readonly record struct ItemId(int Value);
public enum ToolKind { None, Pickaxe, Axe, Sword, Shovel, Bow, Shears, Hoe, FlintAndSteel, GlassCutter }
public enum ToolTier { None, Wood, Stone, Iron, Diamond, Obsidian, Titanium, HardenedSteel, Tantalum, TungstenCarbide, TantalumHafniumCarbide }
public enum ArmorSlot { None=-1, Helmet, Chestplate, Leggings, Boots, Face }
public enum ArmorMaterial { Leather, Wood, Stone, Iron, Diamond, Obsidian, Titanium, HardenedSteel, Tantalum, TungstenCarbide, TantalumHafniumCarbide }
public readonly record struct ItemDefinition(string Name, int StackLimit = 64, ToolKind Tool = ToolKind.None,
    ToolTier Tier = ToolTier.None, int Durability = 0, int Sprite = -1, ArmorSlot Armor=ArmorSlot.None,int ArmorPoints=0,
    CreativeCategory? Category = null, int FoodHealing = 0, ItemId FoodContainer = default,
    HeatTier HeatTier = HeatTier.None, bool HeatProof = false,
    float MiningSpeed = 0f, int Damage = -1, float AttackCooldown = 0f,
    float MovementSpeedBonus = 0f, bool SetFallDamageImmune = false, float IgniteSeconds = 0f)
{
    public float Efficiency => MiningSpeed > 0f ? MiningSpeed : Tier switch { ToolTier.Wood => 2, ToolTier.Stone => 4, ToolTier.Iron => 6, ToolTier.Diamond => 8, ToolTier.Obsidian=>10, _ => 1 };
    public int AttackDamage => Damage >= 0 ? Damage : Tool == ToolKind.Sword ? Tier==ToolTier.Obsidian?9:3 + (int)Tier : Tool is >= ToolKind.Pickaxe and <= ToolKind.Shovel ? Tier==ToolTier.Obsidian?4:1 + (int)Tier / 2 : 0;
}

public static class Items
{
    public static readonly ItemId RawPorkchop = new(256); // Non-block IDs begin above the byte block range.
    public static readonly ItemId Leather = new(257);
    public static readonly ItemId Feather = new(258);
    public static readonly ItemId IronIngot = new(259), Coal = new(260), Flint = new(261), Diamond = new(262),
        Stick = new(263), Arrow = new(264), String = new(265), Charcoal = new(266), Bow = new(283);
    public static readonly ItemId Sapling = new((byte)BlockType.Sapling), Apple = new(284), Shears = new(285), CookedPorkchop = new(286);
    public static readonly ItemId WheatSeeds=new(287),Wheat=new(288),Bread=new(289),RottenFlesh=new(290),Bone=new(291),
        Bucket=new(292),WaterBucket=new(293),LavaBucket=new(294);
    public static readonly ItemId Egg=new(328),Carrot=new(329),Potato=new(330),BakedPotato=new(331),FlintAndSteel=new(332),Snowball=new(333);
    public static readonly ItemId Lead=new(334);
    public static readonly ItemId RunningBoots=new(335);
    public static readonly ItemId CopperIngot=new(336), ClayBall=new(337), Brick=new(338), CopperWire=new(339),
        MortarAndPestle=new(341), UnfiredPot=new(342), CeramicPot=new(343);
    public static readonly ItemId RoastedCarrot=new(360),FriedEgg=new(361),VegetableStew=new(362);
    public static ItemId Dye(DyeColor color)=>new((ushort)(344+(int)color));
    private static readonly ItemDefinition[] Definitions = CreateDefinitions();
    private static readonly ItemId[] SpriteItems = CreateSprites();
    private static readonly ItemId[] Catalog = CreateCatalog();
    public static ReadOnlySpan<ItemId> Obtainable => MDSM.ContentModel.RuntimeContent.Catalog;
    internal static ItemId[] LegacyCatalog => Catalog;
    private static ItemId[] CreateCatalog()
    {
        var all = new System.Collections.Generic.List<ItemId>();
        for (int id = 1; id < 256 + Definitions.Length; id++)
        { var item = new ItemId((ushort)id); if (LegacyIsDefined(item)) all.Add(item); }
        return all.ToArray();
    }
    private static ItemDefinition[] CreateDefinitions()
    {
        var definitions = new ItemDefinition[122+DyePalette.Count];
        string[] names = { "RAW PORKCHOP", "LEATHER", "FEATHER", "IRON INGOT", "COAL", "FLINT", "DIAMOND", "STICK", "ARROW", "STRING", "CHARCOAL" };
        for (int i=0;i<names.Length;i++) definitions[i] = new(names[i], i==0?1:64, Sprite: i, FoodHealing: i==0?2:0);
        int[] uses = {59,131,250,1561};
        for(int tier=1;tier<=4;tier++)for(int kind=1;kind<=4;kind++)
            definitions[Tool((ToolTier)tier,(ToolKind)kind).Value-256] = new($"{(tier==1?"WOODEN":((ToolTier)tier).ToString())} {(ToolKind)kind}".ToUpperInvariant(),1,(ToolKind)kind,(ToolTier)tier,uses[tier-1],11+(tier-1)*4+kind-1,HeatTier:DepthHeatSystem.FromToolTier((ToolTier)tier));
        definitions[27]=new("BOW",1,ToolKind.Bow,ToolTier.None,384,27);
        definitions[28]=new("APPLE",Sprite:29,FoodHealing:4);
        definitions[29]=new("SHEARS",1,ToolKind.Shears,Durability:238,Sprite:30,HeatTier:HeatTier.Iron);
        definitions[30]=new("COOKED PORKCHOP",1,Sprite:31,FoodHealing:8);
        string[] additions={"WHEAT SEEDS","WHEAT","BREAD","ROTTEN FLESH","BONE","BUCKET","WATER BUCKET","LAVA BUCKET"};
        for(int i=0;i<additions.Length;i++)definitions[31+i]=new(additions[i],i>=6?1:64,Sprite:32+i,FoodHealing:i==2?5:0);
        for(int tier=1;tier<=5;tier++)definitions[Tool((ToolTier)tier,ToolKind.Hoe).Value-256]=new($"{(ToolTier)tier} HOE".ToUpperInvariant(),1,ToolKind.Hoe,(ToolTier)tier,tier==5?10000:uses[tier-1],39+tier,HeatTier:DepthHeatSystem.FromToolTier((ToolTier)tier));
        for(int kind=1;kind<=4;kind++)definitions[Tool(ToolTier.Obsidian,(ToolKind)kind).Value-256]=new($"OBSIDIAN {(ToolKind)kind}".ToUpperInvariant(),1,(ToolKind)kind,ToolTier.Obsidian,10000,44+kind,HeatTier:HeatTier.Obsidian);
        int[,] points={{1,2,2,1},{1,3,3,1},{2,4,3,2},{2,6,5,2},{3,8,6,3},{4,10,8,4}};
        int[,] durability={{55,80,75,50},{80,120,110,75},{150,220,200,140},{180,250,225,165},{380,550,500,350},{2800,4000,3600,2500}};
        for(int material=0;material<6;material++)for(int slot=0;slot<4;slot++)
            definitions[48+material*4+slot]=new($"{(ArmorMaterial)material} {(ArmorSlot)slot}".ToUpperInvariant(),1,Durability:durability[material,slot],Sprite:49+material*4+slot,Armor:(ArmorSlot)slot,ArmorPoints:points[material,slot],HeatTier:DepthHeatSystem.FromArmorMaterial((ArmorMaterial)material));
        definitions[72]=new("EGG",Sprite:74);definitions[73]=new("CARROT",Sprite:75,FoodHealing:3);
        definitions[74]=new("POTATO",Sprite:76,FoodHealing:1);definitions[75]=new("BAKED POTATO",Sprite:77,FoodHealing:5);
        definitions[76]=new("FLINT AND STEEL",1,ToolKind.FlintAndSteel,Durability:64,Sprite:78,HeatTier:HeatTier.Iron);
        definitions[77]=new("SNOWBALL",16,Sprite:79);
        definitions[78]=new("LEAD",Sprite:80);
        definitions[79]=definitions[Armor(ArmorMaterial.Iron,ArmorSlot.Boots).Value-256] with {Name="RUNNING BOOTS",Sprite=81};
        definitions[80]=new("COPPER INGOT",Sprite:82);
        definitions[81]=new("CLAY BALL",Sprite:83);
        definitions[82]=new("BRICK",Sprite:84);
        definitions[83]=new("COPPER WIRE",Sprite:85);
        // Item ID 340 is retired. Atlas tile 86 is unused and available for new artwork.
        definitions[85]=new("MORTAR AND PESTLE",1,Sprite:87);
        definitions[86]=new("UNFIRED CLAY POT",Sprite:88);
        definitions[87]=new("CERAMIC POT",Sprite:89);
        for(int i=0;i<DyePalette.Count;i++)definitions[88+i]=new(DyePalette.Name((DyeColor)i)+" DYE",Sprite:90+i);
        definitions[104]=new("ROASTED CARROT",1,Sprite:106,FoodHealing:4);definitions[105]=new("FRIED EGG",1,Sprite:107,FoodHealing:4);definitions[106]=new("VEGETABLE STEW",1,Sprite:108,FoodHealing:8,FoodContainer:CeramicPot);
        for(int color=1;color<16;color++)definitions[WoolMaterials.Wool(color).Value-256]=new(DyePalette.Name((DyeColor)color)+" WOOL");
        for(int color=0;color<16;color++)definitions[WoolMaterials.Rug(color).Value-256]=new(DyePalette.Name((DyeColor)color)+" CARPET");
        return definitions;
    }
    private static ItemId[] CreateSprites()
    {
        var all=new System.Collections.Generic.List<ItemId>(Definitions.Length+2);
        for(int i=0;i<Definitions.Length;i++)
        {
            if(i==72){all.Add(Sapling);all.Add(new((byte)BlockType.Bed));}
            var item=new ItemId((ushort)(256+i));
            if(LegacyGet(item).Sprite>=0&&LegacyGet(item).Name!=null)all.Add(item);
        }
        return all.ToArray();
    }
    public static ItemId Armor(ArmorMaterial material,ArmorSlot slot)=>material is >=ArmorMaterial.Titanium and <=ArmorMaterial.TantalumHafniumCarbide
        ?DeepContent.Armor(material,slot)
        :material is >=ArmorMaterial.Leather and <=ArmorMaterial.Obsidian && slot is >=ArmorSlot.Helmet and <=ArmorSlot.Boots
        ?new((ushort)(304+(int)material*4+(int)slot)):throw new ArgumentException("Invalid armor.");
    public static bool LavaResistant(ItemId item)=>item.Value==(byte)BlockType.Obsidian || Get(item).Tier==ToolTier.Obsidian || item.Value is >=324 and <=327 || item==SubterraneanContent.ObsidianSack;
    public static ItemId Tool(ToolTier tier,ToolKind kind) => tier is >=ToolTier.Titanium and <=ToolTier.TantalumHafniumCarbide
        ?DeepContent.Tool(tier,kind)
        :kind==ToolKind.Hoe && tier is >=ToolTier.Wood and <=ToolTier.Obsidian
        ?new((ushort)(tier==ToolTier.Obsidian?303:294+(int)tier))
        :tier==ToolTier.Obsidian && kind is >=ToolKind.Pickaxe and <=ToolKind.Shovel?new((ushort)(298+(int)kind))
        :tier is >= ToolTier.Wood and <= ToolTier.Diamond && kind is >= ToolKind.Pickaxe and <= ToolKind.Shovel
        ? new ItemId((ushort)(267+((int)tier-1)*4+(int)kind-1)) : throw new ArgumentException("Invalid tiered tool.");
    internal static ItemDefinition LegacyGet(ItemId item) => item.Value >=256 && item.Value <256+Definitions.Length ? Definitions[item.Value-256]
        : item.Value is >=190 and <=206 ? new(Blocks.Get((BlockType)item.Value).Name) : LegacyTryGetBlock(item,out BlockType block) ? new(Blocks.Get(block).Name,StackLimit:block==BlockType.Bed?1:64,Sprite:block==BlockType.Sapling?28:block==BlockType.Bed?73:-1) : default;
    public static int StackLimit(ItemId item) => Get(item).StackLimit;
    public static ReadOnlySpan<ItemId> Sprites => MDSM.ContentModel.RuntimeContent.Sprites;
    public static bool IsSprite(ItemId item)
    {
        var definition=Get(item);
        return definition.Name!=null && definition.Sprite>=0;
    }
    internal static bool LegacyIsDefined(ItemId item) => LegacyGet(item).Name!=null;
    public static ItemDefinition Get(ItemId item)=>MDSM.ContentModel.RuntimeContent.ItemDefinition(item);
    public static bool IsDefined(ItemId item)=>item.Value>0&&Get(item).Name!=null;
    internal static ItemId LegacyFromBlock(BlockType block) => block==BlockType.Carpet?WoolMaterials.Rug(0):Blocks.IsPlaceable(block)
        ? block==BlockType.CopperWire ? CopperWire : new ItemId((byte)block) : throw new ArgumentException("This block has no item.", nameof(block));
    internal static bool LegacyTryGetBlock(ItemId item, out BlockType block)
    {
        block = WoolMaterials.Item(item)?WoolMaterials.Carpet(item)?BlockType.Carpet:BlockType.WhiteWool:item==CopperWire ? BlockType.CopperWire : item.Value <= byte.MaxValue ? (BlockType)item.Value : BlockType.Air;
        // The existing wire item (339) is canonical; its world block ID has no
        // second inventory identity or duplicate Creative/catalog entry.
        return item.Value != 0 && item.Value!=(byte)BlockType.CopperWire && item.Value!=(byte)BlockType.Carpet && Blocks.IsPlaceable(block);
    }
    public static ItemId FromBlock(BlockType block)=>MDSM.ContentModel.RuntimeContent.FromBlock(block);
    public static bool TryFromBlock(BlockType block,out ItemId item)=>MDSM.ContentModel.RuntimeContent.TryFromBlock(block,out item);
    public static bool TryGetBlock(ItemId item,out BlockType block)=>MDSM.ContentModel.RuntimeContent.TryGetBlock(item,out block);
    public static string Name(ItemId item) => IsDefined(item) ? Get(item).Name : "";
}

public readonly record struct ItemStack
{
    public const int Maximum = 64;
    public ItemId Item { get; }
    public int Count { get; }
    public int Durability { get; }
    public Guid InstanceId { get; }
    public string CustomName { get; }
    public SackContents Sack { get; }
    public Guid PairId { get; }
    public int Limit => IsEmpty ? Maximum : Durability>0?1:Items.StackLimit(Item);
    public bool IsEmpty => Count == 0;
    public ItemStack(ItemId item, int count, int durability = -1, Guid instanceId = default, string customName = null, SackContents sack = null, Guid pairId = default)
    {
        if (!Items.IsDefined(item) || count < 1 || count > Items.StackLimit(item))
            throw new ArgumentException("Invalid item stack quantity.");
        int maximumDurability = Items.Get(item).Durability;
        if(MDSM.ContentModel.RuntimeContent.IsMissing(item))
        {
            durability=Math.Max(0,durability);
            if(durability>0&&(count!=1||instanceId==Guid.Empty)||durability==0&&instanceId!=Guid.Empty)throw new ArgumentException("Invalid unknown equipment metadata.");
            Item=item;Count=count;Durability=durability;InstanceId=instanceId;CustomName=null;Sack=null;PairId=Guid.Empty;return;
        }
        if (maximumDurability > 0)
        {
            if(durability == -1)durability=maximumDurability;
            if(durability<1 || durability>maximumDurability)throw new ArgumentException("Invalid equipment durability.");
            InstanceId=instanceId==Guid.Empty?Guid.NewGuid():instanceId;
        }
        else
        {
            if(durability>0 || instanceId!=Guid.Empty)throw new ArgumentException("Ordinary items cannot carry equipment metadata.");
            durability=0;InstanceId=Guid.Empty;
        }
        Item = item;
        Count = count;
        Durability=durability;
        CustomName=item==WildlifeContent.Nametag?WildlifeContent.SanitizeCustomName(customName):null;
        Sack=item==SubterraneanContent.ObsidianSack && sack is { IsEmpty: false } ? sack : null;
        PairId=item==SubterraneanContent.TeleporterItem ? pairId : Guid.Empty;
    }
    public ItemStack WithCount(int count) => count == 0 ? default : new ItemStack(Item, count, Durability, InstanceId, CustomName, Sack, PairId);
    public ItemStack WithCustomName(string name) => IsEmpty || Item != WildlifeContent.Nametag ? this : new ItemStack(Item, Count, Durability, InstanceId, name, Sack, PairId);
    public ItemStack WithSack(SackContents sack) => IsEmpty || Item != SubterraneanContent.ObsidianSack ? this : new ItemStack(Item, Count, Durability, InstanceId, CustomName, sack, PairId);
    public ItemStack WithPairId(Guid pairId) => IsEmpty || Item != SubterraneanContent.TeleporterItem ? this : new ItemStack(Item, Count, Durability, InstanceId, CustomName, Sack, pairId);
    public ItemStack Wear() => Wear(1);
    public ItemStack Wear(int amount) => MDSM.ContentModel.RuntimeContent.IsMissing(Item)||Durability <= 0||amount <= 0 ? this : Durability <= amount ? default : new(Item,1,Durability-amount,InstanceId,CustomName,Sack,PairId);
    public ItemStack Fresh() => MDSM.ContentModel.RuntimeContent.IsMissing(Item)?this:Durability>0 ? new(Item,1) : Item==SubterraneanContent.TeleporterItem ? new(Item,Count,pairId:Guid.NewGuid()) : this;
    public bool Compatible(ItemStack other) => !IsEmpty && !other.IsEmpty && Item==other.Item && Limit>1 && CustomName==other.CustomName && PairId==other.PairId && Sack==null && other.Sack==null;

    // Only binary compatibility readers may temporarily hold pre-v9 stacked food.
    // It is split into valid stacks before the loaded world is returned to gameplay.
    private ItemStack(ItemId item,int count,bool legacy) { Item=item;Count=count;Durability=0;InstanceId=Guid.Empty; }
    internal static ItemStack ReadLegacyFood(ItemId item,int count) => item==Items.RawPorkchop && count is >=1 and <=64
        ?new ItemStack(item,count,true):throw new ArgumentException("Invalid legacy food stack.");
}
