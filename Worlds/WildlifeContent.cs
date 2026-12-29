using System;
using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Worlds;

public static class WildlifeContent
{
    static WildlifeContent() { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle); }

    // Terrain atlas tiles (213..234)
    public const int LavenderTile = 213;
    public const int AntlerTrophyTile = 214;
    public const int BearskinRugTile = 215; // Legacy 1x1
    public const int FoxskinRugTile = 216;  // Legacy 1x1
    public const int WolfskinRugTile = 217; // Legacy 1x1
    public const int CoyoteskinRugTile = 218; // Legacy 1x1
    public const int MarshLanternSideTile = 219;
    public const int MarshLanternTopTile = 220;
    public const int BearskinRugMultiBase = 221;   // 2x3 = 221..226
    public const int WolfskinRugMultiBase = 227;   // 2x2 = 227..230
    public const int CoyoteskinRugMultiBase = 231; // 1x2 = 231..232
    public const int FoxskinRugMultiBase = 233;    // 1x2 = 233..234
    public const int TigerskinRugTile = 235;       // Legacy 1x1
    public const int TigerskinRugMultiBase = 236;  // 2x3 = 236..241

    public static int MultiRugTile(BlockType block, int u, int v)
    {
        if (block == BearskinRug) return BearskinRugMultiBase + v * 2 + u;
        if (block == WolfskinRug) return WolfskinRugMultiBase + v * 2 + u;
        if (block == CoyoteskinRug) return CoyoteskinRugMultiBase + v;
        if (block == FoxskinRug) return FoxskinRugMultiBase + v;
        if (block == TigerskinRug) return TigerskinRugMultiBase + v * 2 + u;
        return BearskinRugTile;
    }

    // Item atlas sprites (171..194)
    public const int RawVenisonSprite = 171;
    public const int CookedVenisonSprite = 172;
    public const int RawBearMeatSprite = 173;
    public const int CookedBearSteakSprite = 174;
    public const int RawChevonSprite = 175;
    public const int CookedChevonSprite = 176;
    public const int RawFrogLegsSprite = 177;
    public const int CookedFrogLegsSprite = 178;
    public const int DeerAntlerSprite = 179;
    public const int BoneMealSprite = 180;
    public const int BearPeltSprite = 181;
    public const int GoatHornSprite = 182;
    public const int FoxPeltSprite = 183;
    public const int CopperNuggetSprite = 184;
    public const int IronNuggetSprite = TextureRegistries.ItemsPage2FirstTile + 54;     // 310
    public const int DiamondNuggetSprite = TextureRegistries.ItemsPage2FirstTile + 55;  // 311
    public const int TungstenNuggetSprite = TextureRegistries.ItemsPage2FirstTile + 56; // 312
    public const int MarshSlimeSprite = 185;
    public const int WolfPeltSprite = 186;
    public const int CoyotePeltSprite = 187;
    public const int FurBootsSprite = 188;
    public const int FurCoatSprite = 189;
    public const int DesertBootsSprite = 190;
    public const int LavenderSprite = 191;
    public const int PaperSprite = 192;
    public const int NametagSprite = 193;
    public const int AntlerTrophyItemSprite = 194;
    public const int BearskinRugSprite = 195;
    public const int FoxskinRugSprite = 196;
    public const int WolfskinRugSprite = 197;
    public const int CoyoteskinRugSprite = 198;
    public const int TigerPeltSprite = 199;
    public const int TigerskinRugSprite = 200;
    public const int TigerFangSprite = 201;
    public const int RawRabbitSprite = 202;
    public const int CookedRabbitSprite = 203;
    public const int RabbitPeltSprite = 204;
    public const int RawPheasantSprite = 205;
    public const int CookedPheasantSprite = 206;
    public const int PheasantFeatherSprite = 207;
    public const int RawTurkeySprite = 208;
    public const int RoastTurkeySprite = 209;
    public const int TurkeyFeatherSprite = 210;
    public const int SongbirdFeatherSprite = 211;
    public const int CrimsonFeatherSprite = 212;
    public const int BlueJayFeatherSprite = 213;
    public const int GoldenFeatherSprite = 214;
    public const int BlackFeatherSprite = 215;
    public const int RavenFeatherSprite = 216;
    public const int OwlFeatherSprite = 217;

    public const int MaxNametagLength = 20;

    // Blocks
    public static BlockType LavenderBlock { get; private set; }
    public static BlockType AntlerTrophy { get; private set; }
    public static BlockType BearskinRug { get; private set; }
    public static BlockType FoxskinRug { get; private set; }
    public static BlockType WolfskinRug { get; private set; }
    public static BlockType CoyoteskinRug { get; private set; }
    public static BlockType TigerskinRug { get; private set; }
    public static BlockType MarshLantern { get; private set; }

    // Items
    public static ItemId RawVenison { get; private set; }
    public static ItemId CookedVenison { get; private set; }
    public static ItemId RawBearMeat { get; private set; }
    public static ItemId CookedBearSteak { get; private set; }
    public static ItemId RawChevon { get; private set; }
    public static ItemId CookedChevon { get; private set; }
    public static ItemId RawFrogLegs { get; private set; }
    public static ItemId CookedFrogLegs { get; private set; }

    public static ItemId DeerAntler { get; private set; }
    public static ItemId BoneMeal { get; private set; }
    public static ItemId BearPelt { get; private set; }
    public static ItemId GoatHorn { get; private set; }
    public static ItemId FoxPelt { get; private set; }
    public static ItemId CopperNugget { get; private set; }
    public static ItemId IronNugget { get; private set; }
    public static ItemId DiamondNugget { get; private set; }
    public static ItemId TungstenNugget { get; private set; }
    public static ItemId MarshSlime { get; private set; }
    public static ItemId WolfPelt { get; private set; }
    public static ItemId CoyotePelt { get; private set; }

    public static ItemId FurBoots { get; private set; }
    public static ItemId FurCoat { get; private set; }
    public static ItemId DesertBoots { get; private set; }

    public static ItemId Lavender { get; private set; }
    public static ItemId Paper { get; private set; }
    public static ItemId Nametag { get; private set; }
    public static ItemId AntlerTrophyItem { get; private set; }

    public static ItemId TigerPelt { get; private set; }
    public static ItemId TigerFang { get; private set; }
    public static ItemId RawRabbit { get; private set; }
    public static ItemId CookedRabbit { get; private set; }
    public static ItemId RabbitPelt { get; private set; }
    public static ItemId RawPheasant { get; private set; }
    public static ItemId CookedPheasant { get; private set; }
    public static ItemId PheasantFeather { get; private set; }
    public static ItemId RawTurkey { get; private set; }
    public static ItemId RoastTurkey { get; private set; }
    public static ItemId TurkeyFeather { get; private set; }
    public static ItemId SongbirdFeather { get; private set; }
    public static ItemId CrimsonFeather { get; private set; }
    public static ItemId BlueJayFeather { get; private set; }
    public static ItemId GoldenFeather { get; private set; }
    public static ItemId BlackFeather { get; private set; }
    public static ItemId RavenFeather { get; private set; }
    public static ItemId OwlFeather { get; private set; }

    public static bool IsRug(BlockType block) =>
        block == BearskinRug || block == FoxskinRug || block == WolfskinRug || block == CoyoteskinRug || block == TigerskinRug;

    public static bool IsAnyFeather(ItemId item) =>
        item == Items.Feather || item == PheasantFeather || item == TurkeyFeather
        || item == SongbirdFeather || item == CrimsonFeather || item == BlueJayFeather
        || item == GoldenFeather || item == BlackFeather || item == RavenFeather || item == OwlFeather;

    public static bool IsWildlifeRawMeat(ItemId item) =>
        item == RawVenison || item == RawBearMeat || item == RawChevon || item == RawFrogLegs
        || item == RawRabbit || item == RawPheasant || item == RawTurkey;

    public static bool IsWildlifeCookedMeat(ItemId item) =>
        item == CookedVenison || item == CookedBearSteak || item == CookedChevon || item == CookedFrogLegs
        || item == CookedRabbit || item == CookedPheasant || item == RoastTurkey;

    public static ItemId CookedVariant(ItemId raw)
    {
        if (raw == RawVenison) return CookedVenison;
        if (raw == RawBearMeat) return CookedBearSteak;
        if (raw == RawChevon) return CookedChevon;
        if (raw == RawFrogLegs) return CookedFrogLegs;
        if (raw == RawRabbit) return CookedRabbit;
        if (raw == RawPheasant) return CookedPheasant;
        if (raw == RawTurkey) return RoastTurkey;
        return default;
    }

    public static string SanitizeCustomName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string trimmed = raw.Trim();
        if (trimmed.Length > MaxNametagLength) trimmed = trimmed[..MaxNametagLength];
        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (c < ' ' || c > '~') return null;
        }
        return trimmed.Length == 0 ? null : trimmed;
    }

    internal static void Register()
    {
        // Terrain aliases
        TextureRegistries.Terrain.Alias(new("mdsm:block/lavender"), LavenderTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/antler_trophy"), AntlerTrophyTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/bearskin_rug"), BearskinRugTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/foxskin_rug"), FoxskinRugTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/wolfskin_rug"), WolfskinRugTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/coyoteskin_rug"), CoyoteskinRugTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/marsh_lantern/side"), MarshLanternSideTile);
        TextureRegistries.Terrain.Alias(new("mdsm:block/marsh_lantern/top"), MarshLanternTopTile);
        for (int i = 0; i < 6; i++) TextureRegistries.Terrain.Alias(new($"mdsm:block/bearskin_rug/{i}"), BearskinRugMultiBase + i);
        for (int i = 0; i < 4; i++) TextureRegistries.Terrain.Alias(new($"mdsm:block/wolfskin_rug/{i}"), WolfskinRugMultiBase + i);
        for (int i = 0; i < 2; i++) TextureRegistries.Terrain.Alias(new($"mdsm:block/coyoteskin_rug/{i}"), CoyoteskinRugMultiBase + i);
        for (int i = 0; i < 2; i++) TextureRegistries.Terrain.Alias(new($"mdsm:block/foxskin_rug/{i}"), FoxskinRugMultiBase + i);
        TextureRegistries.Terrain.Alias(new("mdsm:block/tigerskin_rug"), TigerskinRugTile);
        for (int i = 0; i < 6; i++) TextureRegistries.Terrain.Alias(new($"mdsm:block/tigerskin_rug/{i}"), TigerskinRugMultiBase + i);

        // Blocks
        LavenderBlock = RuntimeContent.RegisterBlock(
            new("mdsm:lavender"),
            new("LAVENDER", false, false, BlockShape.Cross, LavenderTile, MiningSeconds: 0),
            traits: new BlockTraits(Mining: new(MiningCategory.Fragile, 0), Sound: SoundMaterial.Plant));

        AntlerTrophy = RuntimeContent.RegisterBlock(
            new("mdsm:antler_trophy"),
            new("ANTLER TROPHY", false, false, BlockShape.Torch, AntlerTrophyTile, MiningSeconds: 0.4f),
            traits: new BlockTraits(Mining: new(MiningCategory.Wood, 0.4f), Sound: SoundMaterial.Wood));

        BearskinRug = RuntimeContent.RegisterBlock(
            new("mdsm:bearskin_rug"),
            new("BEARSKIN RUG", true, false, BlockShape.Carpet, BearskinRugTile, MiningSeconds: 0.2f),
            traits: new BlockTraits(Mining: new(MiningCategory.Fragile, 0.2f), Sound: SoundMaterial.Wool));
        FoxskinRug = RuntimeContent.RegisterBlock(
            new("mdsm:foxskin_rug"),
            new("FOXSKIN RUG", true, false, BlockShape.Carpet, FoxskinRugTile, MiningSeconds: 0.2f),
            traits: new BlockTraits(Mining: new(MiningCategory.Fragile, 0.2f), Sound: SoundMaterial.Wool));
        WolfskinRug = RuntimeContent.RegisterBlock(
            new("mdsm:wolfskin_rug"),
            new("WOLFSKIN RUG", true, false, BlockShape.Carpet, WolfskinRugTile, MiningSeconds: 0.2f),
            traits: new BlockTraits(Mining: new(MiningCategory.Fragile, 0.2f), Sound: SoundMaterial.Wool));
        CoyoteskinRug = RuntimeContent.RegisterBlock(
            new("mdsm:coyoteskin_rug"),
            new("COYOTESKIN RUG", true, false, BlockShape.Carpet, CoyoteskinRugTile, MiningSeconds: 0.2f),
            traits: new BlockTraits(Mining: new(MiningCategory.Fragile, 0.2f), Sound: SoundMaterial.Wool));
        TigerskinRug = RuntimeContent.RegisterBlock(
            new("mdsm:tigerskin_rug"),
            new("TIGERSKIN RUG", true, false, BlockShape.Carpet, TigerskinRugTile, MiningSeconds: 0.2f),
            traits: new BlockTraits(Mining: new(MiningCategory.Fragile, 0.2f), Sound: SoundMaterial.Wool));

        MarshLantern = RuntimeContent.RegisterBlock(
            new("mdsm:marsh_lantern"),
            new("MARSH LANTERN", true, false, BlockShape.Cube, MarshLanternSideTile, MarshLanternTopTile, MarshLanternTopTile, MiningSeconds: 0.35f),
            traits: new BlockTraits(Mining: new(MiningCategory.Wood, 0.35f), Sound: SoundMaterial.Wood));

        // Linked block items
        TextureRegistries.Items.Alias(new("mdsm:item/lavender"), LavenderSprite);
        Lavender = RuntimeContent.RegisterItem(
            new("mdsm:lavender"),
            new("LAVENDER", Sprite: LavenderSprite, Category: CreativeCategory.NaturalBlocks),
            LavenderBlock);

        TextureRegistries.Items.Alias(new("mdsm:item/antler_trophy"), AntlerTrophyItemSprite);
        AntlerTrophyItem = RuntimeContent.RegisterItem(
            new("mdsm:antler_trophy"),
            new("ANTLER TROPHY", Sprite: AntlerTrophyItemSprite, Category: CreativeCategory.FunctionalBlocks),
            AntlerTrophy);

        TextureRegistries.Items.Alias(new("mdsm:item/bearskin_rug"), BearskinRugSprite);
        RuntimeContent.RegisterItem(new("mdsm:bearskin_rug"), new("BEARSKIN RUG", Sprite: BearskinRugSprite, Category: CreativeCategory.ColoredBlocks), BearskinRug);
        TextureRegistries.Items.Alias(new("mdsm:item/foxskin_rug"), FoxskinRugSprite);
        RuntimeContent.RegisterItem(new("mdsm:foxskin_rug"), new("FOXSKIN RUG", Sprite: FoxskinRugSprite, Category: CreativeCategory.ColoredBlocks), FoxskinRug);
        TextureRegistries.Items.Alias(new("mdsm:item/wolfskin_rug"), WolfskinRugSprite);
        RuntimeContent.RegisterItem(new("mdsm:wolfskin_rug"), new("WOLFSKIN RUG", Sprite: WolfskinRugSprite, Category: CreativeCategory.ColoredBlocks), WolfskinRug);
        TextureRegistries.Items.Alias(new("mdsm:item/coyoteskin_rug"), CoyoteskinRugSprite);
        RuntimeContent.RegisterItem(new("mdsm:coyoteskin_rug"), new("COYOTESKIN RUG", Sprite: CoyoteskinRugSprite, Category: CreativeCategory.ColoredBlocks), CoyoteskinRug);
        TextureRegistries.Items.Alias(new("mdsm:item/tigerskin_rug"), TigerskinRugSprite);
        RuntimeContent.RegisterItem(new("mdsm:tigerskin_rug"), new("TIGERSKIN RUG", Sprite: TigerskinRugSprite, Category: CreativeCategory.ColoredBlocks), TigerskinRug);
        RuntimeContent.RegisterItem(new("mdsm:marsh_lantern"), new("MARSH LANTERN", Category: CreativeCategory.FunctionalBlocks), MarshLantern);

        // Helper for standalone items
        ItemId Food(string key, string name, int sprite, int healing)
        {
            TextureRegistries.Items.Alias(new("mdsm:item/" + key), sprite);
            return RuntimeContent.RegisterItem(new("mdsm:" + key), new(name, StackLimit: 1, Sprite: sprite, Category: CreativeCategory.Food, FoodHealing: healing));
        }
        ItemId Mat(string key, string name, int sprite, CreativeCategory cat = CreativeCategory.Ingredients)
        {
            TextureRegistries.Items.Alias(new("mdsm:item/" + key), sprite);
            return RuntimeContent.RegisterItem(new("mdsm:" + key), new(name, StackLimit: 64, Sprite: sprite, Category: cat));
        }

        // Wildlife meats
        RawVenison = Food("raw_venison", "RAW VENISON", RawVenisonSprite, 2);
        CookedVenison = Food("cooked_venison", "COOKED VENISON", CookedVenisonSprite, 8);
        RawBearMeat = Food("raw_bear_meat", "RAW BEAR MEAT", RawBearMeatSprite, 2);
        CookedBearSteak = Food("cooked_bear_steak", "COOKED BEAR STEAK", CookedBearSteakSprite, 9);
        RawChevon = Food("raw_chevon", "RAW CHEVON", RawChevonSprite, 2);
        CookedChevon = Food("cooked_chevon", "COOKED CHEVON", CookedChevonSprite, 7);
        RawFrogLegs = Food("raw_frog_legs", "RAW FROG LEGS", RawFrogLegsSprite, 1);
        CookedFrogLegs = Food("cooked_frog_legs", "COOKED FROG LEGS", CookedFrogLegsSprite, 5);

        // Drops & materials
        DeerAntler = Mat("deer_antler", "DEER ANTLER", DeerAntlerSprite);
        BoneMeal = Mat("bone_meal", "BONE MEAL", BoneMealSprite);
        BearPelt = Mat("bear_pelt", "BEAR PELT", BearPeltSprite);
        FoxPelt = Mat("fox_pelt", "FOX PELT", FoxPeltSprite);
        CopperNugget = Mat("copper_nugget", "COPPER NUGGET", CopperNuggetSprite);
        IronNugget = Mat("iron_nugget", "IRON NUGGET", IronNuggetSprite);
        DiamondNugget = Mat("diamond_nugget", "DIAMOND NUGGET", DiamondNuggetSprite);
        TungstenNugget = Mat("tungsten_nugget", "TUNGSTEN NUGGET", TungstenNuggetSprite);
        MarshSlime = Mat("marsh_slime", "MARSH SLIME", MarshSlimeSprite);
        WolfPelt = Mat("wolf_pelt", "WOLF PELT", WolfPeltSprite);
        CoyotePelt = Mat("coyote_pelt", "COYOTE PELT", CoyotePeltSprite);
        Paper = Mat("paper", "PAPER", PaperSprite);

        // Tools / utility
        TextureRegistries.Items.Alias(new("mdsm:item/goat_horn"), GoatHornSprite);
        GoatHorn = RuntimeContent.RegisterItem(new("mdsm:goat_horn"), new("GOAT HORN", StackLimit: 1, Sprite: GoatHornSprite, Category: CreativeCategory.Tools));
        TextureRegistries.Items.Alias(new("mdsm:item/nametag"), NametagSprite);
        Nametag = RuntimeContent.RegisterItem(new("mdsm:nametag"), new("NAMETAG", StackLimit: 1, Sprite: NametagSprite, Category: CreativeCategory.Tools));

        // Footwear & winter gear
        TextureRegistries.Items.Alias(new("mdsm:item/fur_boots"), FurBootsSprite);
        FurBoots = RuntimeContent.RegisterItem(new("mdsm:fur_boots"), new("FUR-LINED BOOTS", StackLimit: 1, Durability: 210, Sprite: FurBootsSprite, Armor: ArmorSlot.Boots, ArmorPoints: 2, Category: CreativeCategory.Combat));
        TextureRegistries.Items.Alias(new("mdsm:item/fur_coat"), FurCoatSprite);
        FurCoat = RuntimeContent.RegisterItem(new("mdsm:fur_coat"), new("FUR-LINED COAT", StackLimit: 1, Durability: 260, Sprite: FurCoatSprite, Armor: ArmorSlot.Chestplate, ArmorPoints: 5, Category: CreativeCategory.Combat));
        TextureRegistries.Items.Alias(new("mdsm:item/desert_boots"), DesertBootsSprite);
        DesertBoots = RuntimeContent.RegisterItem(new("mdsm:desert_boots"), new("DESERT BOOTS", StackLimit: 1, Durability: 190, Sprite: DesertBootsSprite, Armor: ArmorSlot.Boots, ArmorPoints: 2, Category: CreativeCategory.Combat));

        // Ecosystem expansion items (199..217)
        TigerPelt = Mat("tiger_pelt", "TIGER PELT", TigerPeltSprite);
        TigerFang = Mat("tiger_fang", "TIGER FANG", TigerFangSprite);
        RawRabbit = Food("raw_rabbit", "RAW RABBIT", RawRabbitSprite, 2);
        CookedRabbit = Food("cooked_rabbit", "COOKED RABBIT", CookedRabbitSprite, 6);
        RabbitPelt = Mat("rabbit_pelt", "RABBIT PELT", RabbitPeltSprite);
        RawPheasant = Food("raw_pheasant", "RAW PHEASANT", RawPheasantSprite, 2);
        CookedPheasant = Food("cooked_pheasant", "COOKED PHEASANT", CookedPheasantSprite, 7);
        PheasantFeather = Mat("pheasant_feather", "PHEASANT FEATHER", PheasantFeatherSprite);
        RawTurkey = Food("raw_turkey", "RAW TURKEY", RawTurkeySprite, 3);
        RoastTurkey = Food("roast_turkey", "ROAST TURKEY", RoastTurkeySprite, 10);
        TurkeyFeather = Mat("turkey_feather", "TURKEY FEATHER", TurkeyFeatherSprite);
        SongbirdFeather = Mat("songbird_feather", "SONGBIRD FEATHER", SongbirdFeatherSprite);
        CrimsonFeather = Mat("crimson_feather", "CRIMSON FEATHER", CrimsonFeatherSprite);
        BlueJayFeather = Mat("blue_jay_feather", "BLUE JAY FEATHER", BlueJayFeatherSprite);
        GoldenFeather = Mat("golden_feather", "GOLDEN FEATHER", GoldenFeatherSprite);
        BlackFeather = Mat("black_feather", "BLACK FEATHER", BlackFeatherSprite);
        RavenFeather = Mat("raven_feather", "RAVEN FEATHER", RavenFeatherSprite);
        OwlFeather = Mat("owl_feather", "OWL FEATHER", OwlFeatherSprite);
    }
}
