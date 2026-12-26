using System;
using System.Collections.Generic;
using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Inventories;

namespace MDSM.Worlds;

public static class DesertFloraContent
{
    static DesertFloraContent() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    public const int BrittlebushTile = 129;
    public const int DesertMarigoldTile = 130;
    public const int PricklyPearBareTile = 131;
    public const int PricklyPearFruitingTile = 132;
    public const int TunaSprite = 131;

    public const double PricklyPearMinimumGrowth = 300;
    public const double PricklyPearMaximumGrowth = 600;

    public static BlockType Brittlebush { get; private set; }
    public static BlockType DesertMarigold { get; private set; }
    public static BlockType PricklyPear { get; private set; }
    public static ItemId BrittlebushItem { get; private set; }
    public static ItemId DesertMarigoldItem { get; private set; }
    public static ItemId PricklyPearItem { get; private set; }
    public static ItemId Tuna { get; private set; }

    internal static RegisteredBlockState BareState { get; private set; }
    internal static RegisteredBlockState FruitingState { get; private set; }
    internal static int BareHandle { get; private set; }
    internal static int FruitingHandle { get; private set; }

    public static bool IsPlant(BlockType block)
        => block == Brittlebush || block == DesertMarigold || block == PricklyPear;

    public static bool IsFruiting(World world, Point3 cell)
        => world != null && world.GetBlock(cell.X, cell.Y, cell.Z) == PricklyPear && world.StateHandle(cell) == FruitingHandle;

    internal static int CrossTile(World world, Point3 cell, BlockType block, int fallback)
        => block == PricklyPear && IsFruiting(world, cell) ? PricklyPearFruitingTile : fallback;

    public static bool SetFruiting(World world, Point3 cell, bool fruiting)
    {
        if (world == null || world.GetBlock(cell.X, cell.Y, cell.Z) != PricklyPear) return false;
        if (!world.SetBlockState(cell, fruiting ? FruitingState : BareState)) return false;
        world.Vegetation.PricklyPearChanged(cell);
        return true;
    }

    public static bool TryHarvest(World world, Point3 cell, Inventory inventory, DroppedItems drops, bool creative, Random random = null)
    {
        if (!IsFruiting(world, cell)) return false;
        if (!SetFruiting(world, cell, false)) return false;
        int count = 1 + ((random?.Next(2)) ?? Math.Abs((int)((cell.X * 73856093L) ^ (cell.Z * 19349663L) ^ Environment.TickCount)) % 2);
        ItemStack harvested = new(Tuna, count);
        ItemStack remainder = inventory != null ? inventory.Add(harvested) : harvested;
        if (!remainder.IsEmpty && drops != null) drops.TrySpawn(remainder, world.Center(cell), 0.25f);
        world.Sounds?.At(SoundKind.Pickup, world.Center(cell));
        return true;
    }

    internal static void Register()
    {
        TextureRegistries.Terrain.Alias(new("mdsm:block/brittlebush/side"), BrittlebushTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/desert_marigold/side"), DesertMarigoldTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/prickly_pear/bare"), PricklyPearBareTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/prickly_pear/fruiting"), PricklyPearFruitingTile);
        TextureRegistries.Items.Alias(new("mdsm:item/tuna"), TunaSprite);

        Brittlebush = RuntimeContent.RegisterBlock(
            new("mdsm:brittlebush"),
            new("BRITTLEBUSH", false, false, BlockShape.Cross, BrittlebushTile, MiningSeconds: 0),
            traits: new BlockTraits(Sound: MDSM.Audio.SoundMaterial.Plant));
        BrittlebushItem = RuntimeContent.RegisterItem(
            new("mdsm:brittlebush"),
            new("BRITTLEBUSH", Category: CreativeCategory.NaturalBlocks),
            Brittlebush);

        DesertMarigold = RuntimeContent.RegisterBlock(
            new("mdsm:desert_marigold"),
            new("DESERT MARIGOLD", false, false, BlockShape.Cross, DesertMarigoldTile, MiningSeconds: 0),
            traits: new BlockTraits(Sound: MDSM.Audio.SoundMaterial.Plant));
        DesertMarigoldItem = RuntimeContent.RegisterItem(
            new("mdsm:desert_marigold"),
            new("DESERT MARIGOLD", Category: CreativeCategory.NaturalBlocks),
            DesertMarigold);

        var pearKey = new ContentKey("mdsm:prickly_pear");
        PricklyPear = RuntimeContent.RegisterBlock(
            pearKey,
            new("PRICKLY PEAR", false, false, BlockShape.Cross, PricklyPearBareTile, MiningSeconds: 0),
            new BlockStateSchema(new[] { ("fruiting", "false", new[] { "false", "true" }) }),
            traits: new BlockTraits(Sound: MDSM.Audio.SoundMaterial.Plant));
        PricklyPearItem = RuntimeContent.RegisterItem(
            pearKey,
            new("PRICKLY PEAR", Category: CreativeCategory.NaturalBlocks),
            PricklyPear);

        BareState = new RegisteredBlockState(pearKey, new[] { new KeyValuePair<string, string>("fruiting", "false") });
        FruitingState = new RegisteredBlockState(pearKey, new[] { new KeyValuePair<string, string>("fruiting", "true") });
        BareHandle = BlockStates.Intern(BareState);
        FruitingHandle = BlockStates.Intern(FruitingState);

        Tuna = RuntimeContent.RegisterItem(
            new("mdsm:tuna"),
            new("TUNA", StackLimit: 64, Sprite: TunaSprite, Category: CreativeCategory.Food, FoodHealing: 3));
    }
}
