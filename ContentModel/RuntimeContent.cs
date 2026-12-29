using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using MDSM.Audio;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Worlds;

namespace MDSM.ContentModel;

public readonly record struct BlockTraits(MiningProfile? Mining = null, SoundMaterial? Sound = null);

/// <summary>Process-local handles and independent placement links. Persist Keys, not handles.</summary>
public static class RuntimeContent
{
    private static readonly object Gate=new();
    private static readonly ConcurrentDictionary<BlockType,BlockDefinition> ExtendedBlocks=new();
    private static volatile BlockDefinition[] _blockDefinitions=new BlockDefinition[512];
    private static readonly ConcurrentDictionary<BlockType,BlockTraits> BlockTraitMap=new();
    private static readonly ConcurrentDictionary<BlockType,ContentKey> BlockNames=new();
    private static readonly ConcurrentDictionary<ContentKey,BlockType> BlockHandles=new();
    private static readonly ConcurrentDictionary<ItemId,ItemDefinition> ItemDefinitions=new();
    private static readonly ConcurrentDictionary<ItemId,ContentKey> ItemNames=new();
    private static readonly ConcurrentDictionary<ContentKey,ItemId> ItemHandles=new();
    private static readonly ConcurrentDictionary<ItemId,BlockType> Placements=new();
    private static readonly ConcurrentDictionary<BlockType,ItemId> BlockItems=new();
    private static readonly ConcurrentDictionary<BlockType,byte> MissingBlocks=new();
    private static readonly ConcurrentDictionary<BlockType,BlockStateSchema> Schemas=new();
    internal static RegisteredBlockState Normalize(BlockType type,RegisteredBlockState state)=>Schemas.TryGetValue(type,out var schema)?schema.Normalize(state):state;
    internal static bool IsMissing(BlockType type)=>MissingBlocks.ContainsKey(type);
    private static readonly HashSet<ItemId> HiddenItems=new();
    private static readonly ConcurrentDictionary<ItemId,byte> MissingItems=new();
    internal static bool IsMissing(ItemId item)=>MissingItems.ContainsKey(item);
    private static int _nextBlock=242,_nextItem=394;
    private static ItemId[] _catalog,_sprites;
    static RuntimeContent()
    {
        foreach(var row in LegacyContentNames.Blocks){var block=(BlockType)row.Id;var key=new ContentKey(row.Key);BlockNames[block]=key;BlockHandles[key]=block;}
        foreach(var row in LegacyContentNames.Items)
        {
            var item=new ItemId(row.Id);var key=new ContentKey(row.Key);
            ItemDefinitions[item]=Items.LegacyGet(item);ItemNames[item]=key;ItemHandles[key]=item;
            if(row.Id is >=190 and <=206)HiddenItems.Add(item);
            var retired=row.Id is >=190 and <=206;
            var block=retired?(BlockType)row.Id:default;
            if(retired||Items.LegacyTryGetBlock(item,out block)){Placements[item]=block;BlockItems.TryAdd(block,item);}
        }
        // Canonical placement links are explicit; colored aliases do not replace white/default items.
        foreach(var row in LegacyContentNames.Blocks)
        {
            var block=(BlockType)row.Id;
            if(Blocks.IsPlaceable(block))BlockItems[block]=Items.LegacyFromBlock(block);
        }
        GlassConstruction.Register();
        HouseholdElectrical.Register();
        MaterialBlocks.Register();
        WoodenTrapdoors.Register();
        IndustrialContent.Register();
        CoastalContent.Register();
        StoneMaterials.Register();
        RockContent.Register();
        DeepContent.Register();
        SubterraneanContent.Register();
        MeatContent.Register();
        DesertFloraContent.Register();
        IceContent.Register();
        CherryContent.Register();
        WoodContent.Register();
        TextureRegistries.Terrain.Alias(new("mdsm:block/grass_side_overlay"),Blocks.GrassSideOverlayTile);
        MDSM.Entities.BoatContent.Register();
        PowderContent.Register();
        PotatoContent.Register();
        MDSM.Entities.TntContent.Register();
        WildlifeContent.Register();
        PortableBlockSprites.Register();
        RebuildCatalog();
    }
    private static void RebuildCatalog()
    {
        _catalog=ItemDefinitions.Keys.Where(i=>!HiddenItems.Contains(i)).OrderBy(i=>i.Value).ToArray();
        _sprites=_catalog.Where(i=>ItemDefinitions[i].Sprite>=0).ToArray();
    }
    public static ReadOnlySpan<ItemId> Catalog {get{lock(Gate){if(_catalog==null)RebuildCatalog();return _catalog;}}}
    public static ReadOnlySpan<ItemId> Sprites {get{lock(Gate){if(_sprites==null)RebuildCatalog();return _sprites;}}}
    public static int MaximumBlockHandle=>_nextBlock-1;
    internal static bool HasBlock(BlockType block)=>ExtendedBlocks.ContainsKey(block);
    internal static void SetSprite(ItemId item,int sprite)
    {lock(Gate){ItemDefinitions[item]=ItemDefinitions[item] with{Sprite=sprite};_sprites=null;}}
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static BlockDefinition BlockDefinition(BlockType block)
    {
        var table=_blockDefinitions;
        int id=(int)block;
        return (uint)id<(uint)table.Length?table[id]:default;
    }
    internal static BlockTraits Traits(BlockType block)=>BlockTraitMap.TryGetValue(block,out var value)?value:default;
    internal static ItemDefinition ItemDefinition(ItemId item)=>ItemDefinitions.TryGetValue(item,out var value)?value:default;
    public static ContentKey Key(BlockType block)=>BlockNames[block];
    public static ContentKey Key(ItemId item)=>ItemNames[item];
    public static bool TryBlock(ContentKey key,out BlockType block)=>BlockHandles.TryGetValue(key,out block);
    public static bool TryItem(ContentKey key,out ItemId item)=>ItemHandles.TryGetValue(key,out item);
    public static BlockType RegisterBlock(ContentKey key,BlockDefinition definition,BlockStateSchema schema=null,BlockTraits traits=default)
    {
        lock(Gate)
        {
            if(key.Value==null||definition.Name==null||BlockHandles.ContainsKey(key))throw new ArgumentException("Invalid or duplicate block registration.");
            var block=(BlockType)checked(_nextBlock++);ExtendedBlocks[block]=definition;BlockNames[block]=key;BlockHandles[key]=block;
            int id=(int)block;
            var table=_blockDefinitions;
            if(id>=table.Length)
            {
                int nextLen=table.Length;
                while(nextLen<=id)nextLen*=2;
                var grown=new BlockDefinition[nextLen];
                Array.Copy(table,grown,table.Length);
                grown[id]=definition;
                _blockDefinitions=grown;
            }
            else table[id]=definition;
            if(schema!=null)Schemas[block]=schema;
            if(traits!=default)BlockTraitMap[block]=traits;
            return block;
        }
    }
    public static ItemId RegisterItem(ContentKey key,ItemDefinition definition,BlockType? placement=null,bool hidden=false)
    {
        lock(Gate)
        {
            if(key.Value==null||definition.Name==null||definition.StackLimit<1||definition.StackLimit>ItemStack.Maximum||ItemHandles.ContainsKey(key))throw new ArgumentException("Invalid or duplicate item registration.");
            if(placement.HasValue&&!Blocks.IsDefined(placement.Value))throw new ArgumentException("Undefined placement block.");
            var item=new ItemId(checked(_nextItem++));ItemDefinitions[item]=definition;ItemNames[item]=key;ItemHandles[key]=item;
            if(placement.HasValue){Placements[item]=placement.Value;BlockItems.TryAdd(placement.Value,item);}
            if(hidden)HiddenItems.Add(item);_catalog=_sprites=null;return item;
        }
    }
    public static BlockType ResolveBlock(ContentKey key)
    {
        lock(Gate)
        {
            if(TryBlock(key,out var block))return block;
            // Unknown content remains a named solid cell, with no invented obtainable item.
            block=RegisterBlock(key,new("MISSING: "+key.Value,true,true,BlockShape.Cube,17,Placeable:false,MiningSeconds:-1));MissingBlocks[block]=0;return block;
        }
    }
    public static ItemId ResolveItem(ContentKey key)
    {
        lock(Gate){if(TryItem(key,out var item))return item;item=RegisterItem(key,new("MISSING: "+key.Value),hidden:true);MissingItems[item]=0;return item;}
    }
    internal static ItemId FromBlock(BlockType block)=>BlockItems.TryGetValue(block,out var item)?item:throw new ArgumentException("Block has no registered item.");
    internal static bool TryFromBlock(BlockType block,out ItemId item)=>BlockItems.TryGetValue(block,out item);
    internal static bool TryGetBlock(ItemId item,out BlockType block)=>Placements.TryGetValue(item,out block);
}
