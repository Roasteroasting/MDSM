using System;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MDSM.Core;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;
using MDSM.Persistence;
using MDSM.Rendering;
using MDSM.UI;
using MDSM.Worlds;
using MDSM.Worlds.Streaming;

namespace MDSM.Testing;

internal static class SeasonLeadChecks
{
    internal static readonly (string Name,Action Check)[] All=
    {
            ("Seeded broad-scale biomes, far coordinates and unchanged base density",Biomes),
            ("Calendar boundaries, creation layout, seasonal generation and save compatibility",Seasons),
            ("Cached enclosed glass and artificial light, winter crop timing and yields",Greenhouses),
            ("Winter livestock outdoors and in enclosed barns",Livestock),
            ("Authored seasonal atlas artwork matches original RGBA pixels",Artwork),
            ("Snow-responsive mesh tiles and original flowers",SnowAndFlowers),
            ("Spring generation and immutable streamed season metadata",StreamedSeasons),
            ("Seasonal sun arcs, atmosphere palettes, and multi-tone autumn foliage",SeasonalAtmosphereAndFoliage),
            ("Wild Winter trees, Cherry Blossom trees, content, and petals",CherryBlossomAndWinterTrees),
            ("Lead crafting, movement, attachment, breakage, death and persistence",Leashes)
    };

    internal static int Run()
    {
        int failed=0;
        foreach(var test in All)
        {
            try{test.Check();Console.WriteLine("PASS: "+test.Name);}
            catch(Exception e){failed++;Console.Error.WriteLine("FAIL: "+test.Name+" - "+e);}
        }
        return failed==0?0:1;
    }

    private static void Require(bool condition,string message)
    {if(!condition)throw new InvalidOperationException(message);}

    // Tiles 84-86 use the unified 16x16 pixel-art pass (binary cutout alpha on 85/86).
    // Hash raw RGBA, including every transparent pixel, rather than PNG encoding.
    private static readonly string[] ArtworkHashes={
        "F1A763D5920D5DD2AC7945ACE0277865C0A932CA1C602D41A3CC1603350321F9",
        "FD9E416D53DEBFB9220E707E47DD29C8DD74B749656389801D1BE99C02B6FFD6",
        "656805EA995C119000D5E8EAE9784303B8CFF565F5EAB6D4364D7F523626B858"};
    private static void VerifyArtwork(int tile,byte[] rgba)
        =>Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rgba))==ArtworkHashes[tile-84],
            $"Seasonal atlas tile {tile} differs from its original runtime pixels.");
    private static void Artwork()
    {
        string root=AppContext.BaseDirectory;
        while(!File.Exists(Path.Combine(root,"MDSM.csproj")))root=Directory.GetParent(root)?.FullName??throw new Exception("Missing source atlas.");
        var atlas=ItemAtlasChecks.Read(Path.Combine(root,"Content/Blocks/terrain.png"));
        for(int tile=84;tile<=86;tile++)
        {
            var bounds=TextureAtlas.Source(tile);var rgba=new byte[1024];
            for(int y=0;y<16;y++)Array.Copy(atlas.Pixels,((bounds.Y+y)*atlas.Width+bounds.X)*4,rgba,y*64,64);
            VerifyArtwork(tile,rgba);
        }
    }
    private static void VerifyRuntimeArtwork(Texture2D atlas)
    {
        for(int tile=84;tile<=86;tile++)
        {
            var colors=new Color[256];atlas.GetData(0,TextureAtlas.Source(tile),colors,0,256);
            var rgba=new byte[1024];
            for(int i=0;i<colors.Length;i++){rgba[i*4]=colors[i].R;rgba[i*4+1]=colors[i].G;rgba[i*4+2]=colors[i].B;rgba[i*4+3]=colors[i].A;}
            string expected=ArtworkHashes[tile-84];
            Require(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rgba))==expected,"Premultiplied flower artwork differs at tile "+tile);
        }
    }

    private static void Biomes()
    {
        foreach(int seed in new[]{173,-907,16,int.MinValue})
        foreach(long offset in new[]{0L,12550824L,-1000000000016L})
        {
            var climate=new Climate(seed){VariedGeneration=true,NoiseBiomes=true,OriginX=offset,OriginZ=-offset};
            var twin=new Climate(seed){VariedGeneration=true,NoiseBiomes=true};
            int[] total=new int[8];int nearby=0;
            for(int z=-6000;z<6000;z+=149)for(int x=-6000;x<6000;x+=167)
            {
                Biome b=climate.At(x,z);total[(int)b]++;
                Require(b==twin.At(offset+x,-offset+z),"Relative and absolute climate coordinates disagreed.");
                if(climate.At(x+1,z)==b)nearby++;
            }
            int sum=total.Sum();
            int tempFamily=total[(int)Biome.Temperate]+total[(int)Biome.WildflowerMeadows]+total[(int)Biome.WillowFen];
            Require(total.All(n=>n>sum/50) && tempFamily>sum/3 && nearby>sum*.96,
                $"Biome mix or continuity failed for seed {seed} at {offset}: {string.Join('/',total)}.");
            Console.WriteLine($"Biome sample seed {seed} at {offset}: {string.Join('/',total)}.");
        }
        var previous=new BetaDensityGenerator(173,4);var current=new BetaDensityGenerator(173,5);
        foreach(var chunk in new[]{new ChunkAddress(0,0),new(-36,32),new(784426,-784427)})
            Require(previous.Generate(chunk).SequenceEqual(current.Generate(chunk)),"Biome update changed base density or the Far Lands.");
    }

    private static void Seasons()
    {
        (int Month,int Day,Season Expected)[] dates=
        {
            (3,19,Season.Winter),(3,20,Season.Spring),(6,19,Season.Spring),(6,20,Season.Summer),
            (9,19,Season.Summer),(9,20,Season.Autumn),(12,19,Season.Autumn),(12,20,Season.Winter),(1,1,Season.Winter)
        };
        foreach(var (month,day,expected) in dates)
        {
            DateTime date=new(2024,month,day);
            Require(SeasonManager.Resolve(SeasonsMode.On,date)==expected,"Calendar boundary changed.");
            Require(SeasonManager.Resolve(SeasonsMode.Off,date)==Season.Summer &&
                SeasonManager.Resolve(SeasonsMode.NuclearWinter,date)==Season.Winter,"Fixed season resolved incorrectly.");
        }
        var world=Flat(SeasonsMode.On);
        world.Climate.VariedGeneration=true;world.Climate.NoiseBiomes=true;
        world.Seasons.Refresh(new(2024,12,19));
        Require(world.Seasons.Current==Season.Autumn,"Calendar did not refresh the displayed season.");
        var root=new Point3(12,0,12);
        world.SetGeneratedBlock(12,0,12,BlockType.Grass);
        world.Seasons.Refresh(new(2024,12,20));
        Require(world.Seasons.Current==Season.Winter && world.GetBlock(12,1,12)==BlockType.Air,"Seasonal transition altered an existing chunk.");
        Require(WinterTree.TryPlace(root,40563421,world.GetBlock,world.SetGeneratedBlock),"Winter tree was rejected on open ground.");
        int logs=0,leaves=0;bool branch=false;
        for(int x=9;x<=15;x++)for(int z=9;z<=15;z++)for(int y=1;y<=9;y++)
        {
            var block=world.GetBlock(x,y,z);
            if(block==BlockType.WoodLog){logs++;branch|=x!=12||z!=12;}
            if(block==BlockType.Leaves)leaves++;
        }
        Require(logs>=12 && branch && leaves<=4,"Winter tree lacks branches or has a full canopy.");
        world.SetGeneratedBlock(21,0,21,BlockType.Grass);world.SetGeneratedBlock(21,1,21,BlockType.Sapling);
        Require(WorldDecorator.TryTree(world,21,0,21,5,2,17,growing:true)
            && world.GetBlock(21,5,21)==BlockType.WoodLog && world.GetBlock(22,4,21)==BlockType.Leaves,"Planted tree inherited the winter generation shape.");

        var save=new WorldSave(world,"Seasons",new(20.5f,1,20.5f),0,0);
        using var modern=new MemoryStream();WorldSerializer.Write(modern,save);modern.Position=0;
        var restored=WorldSerializer.Read(modern).World;
        Require(restored.Seasons.Mode==SeasonsMode.On && restored.Climate.NoiseBiomes,"Finite save lost season or biome selection.");
        world.AllowCheats=true;
        var session=new GameSession("season-rule",save);
        Require(!new WorldCommands().Execute("/seasons off",session,new GameSettings()).Success &&
            world.Seasons.Mode==SeasonsMode.On,"A cheat changed the locked season setting.");
        using var legacy=new MemoryStream();WorldSerializer.WriteLegacy(legacy,save);legacy.Position=0;
        var old=WorldSerializer.Read(legacy).World;
        Require(old.Seasons.Mode==SeasonsMode.Off && !old.Climate.NoiseBiomes,"Legacy finite save was upgraded to new seasons or biomes.");
        Require(StreamingJson.Decode<InfiniteManifest>(System.Text.Encoding.UTF8.GetBytes("{}")).Seasons==SeasonsMode.Off,"Older Infinite manifest defaults to seasons on.");
    }

    private static World Flat(SeasonsMode mode)
    {
        var world=new World(173,WorldSize.Small,false,mode);
        for(int z=0;z<56;z++)for(int x=0;x<56;x++)world.SetGeneratedBlock(x,0,z,BlockType.Stone);
        return world;
    }

    private static Point3 Room(World world,bool glass)
    {
        for(int z=14;z<=18;z++)for(int x=14;x<=18;x++)
        {
            world.SetBlock(x,1,z,BlockType.Stone);
            world.SetBlock(x,6,z,glass?BlockType.Glass:BlockType.Stone);
            if(x is not (14 or 18) && z is not (14 or 18))continue;
            for(int y=2;y<6;y++)if(x!=14 || z!=16 || y>3)world.SetBlock(x,y,z,BlockType.Stone);
        }
        var door=new Point3(14,2,16);
        Require(world.PlaceStructure(door,BlockType.Door,1,new(0,-1,0),new Player(new(22,1,22)).Bounds),"Shelter door fixture failed.");
        return door;
    }

    private static void Greenhouses()
    {
        var world=Flat(SeasonsMode.NuclearWinter);
        var door=Room(world,true);Point3 crop=new(16,2,16),outdoor=new(22,2,16);
        world.SetGeneratedBlock(22,6,16,BlockType.Glass);
        foreach(var p in new[]{crop,outdoor})
        {
            world.SetGeneratedBlock(p.X,1,p.Z,BlockType.FarmlandWet);
            world.SetGeneratedBlock(p.X,p.Y,p.Z,BlockType.Carrot1);
        }
        Require(world.Shelters.At(crop)==ShelterKind.Glasshouse &&
            !world.Shelters.ShelteredCrop(crop) && world.Shelters.At(outdoor)==ShelterKind.Outdoors,"Skylight or one suspended glass block counted as a protected crop.");
        Point3 torch=new(17,2,16);
        Require(world.PlaceStructure(torch,BlockType.Torch,0,new(0,-1,0),new Player(new(22,1,22)).Bounds)
            && world.Shelters.ShelteredCrop(crop),"Artificial block light did not enable greenhouse growth.");
        world.Toggle(door);
        Require(!world.Shelters.ShelteredCrop(crop),"An open door failed to invalidate a greenhouse across a chunk boundary.");
        world.Toggle(door);
        world.SetBlock(15,6,15,BlockType.Air);
        Require(!world.Shelters.ShelteredCrop(crop),"A hole in the glass roof did not invalidate the enclosure.");
        world.SetBlock(15,6,15,BlockType.Glass);
        Require(world.Shelters.ShelteredCrop(crop),"Repaired roof did not restore greenhouse protection.");
        world.SetBlock(17,2,16,BlockType.Air);
        Require(!world.Shelters.ShelteredCrop(crop),"Light removal failed to update greenhouse protection.");
        Require(world.PlaceStructure(torch,BlockType.Torch,0,new(0,-1,0),new Player(new(22,1,22)).Bounds),"Torch replacement failed.");

        world.Farming.Restore(new[]{new CropState(crop,100,100),new CropState(outdoor,100,100)});
        world.Farming.Update(101);
        Require(world.GetBlock(16,2,16)==BlockType.Carrot2 && world.GetBlock(22,2,16)==BlockType.Carrot1,"Winter growth rate or greenhouse growth was incorrect.");
        world.Farming.Update(300);
        Require(world.GetBlock(22,2,16)==BlockType.Carrot2,"Outdoor crop did not grow at quarter speed.");
        Span<ItemId> loot=stackalloc ItemId[5];
        int protectedYield=MiningRules.Drops(BlockType.Potato7,default,new(173),loot,world.WinterCrop(crop));
        int reducedYield=MiningRules.Drops(BlockType.Potato7,default,new(173),loot,world.WinterCrop(outdoor));
        Require(reducedYield<protectedYield && reducedYield>0,"Winter yield did not distinguish sheltered and outdoor crops.");
    }

    private static void Livestock()
    {
        var world=Flat(SeasonsMode.NuclearWinter);Room(world,false);
        var inventory=new Inventory();
        inventory.SetSlot(0,new(Items.Wheat,64));
        var population=new PassiveMobPopulation(world,new[]{new MobState(MobSpecies.Cow,new(16.1f,2,16.4f),0,10),
            new MobState(MobSpecies.Cow,new(17.1f,2,16.4f),0,10)});
        Require(population.Feed(population.Entities[0],inventory)&&population.Feed(population.Entities[1],inventory),"Sheltered cows refused food.");
        population.Update(.51f,new(16,2,16));
        Require(population.Entities.Count==3,"Sheltered winter animals failed to reproduce.");
        int refused=0,unsuccessful=0;
        for(int seed=0;seed<32;seed++)
        {
            var outside=new World(seed,WorldSize.Small,false,SeasonsMode.NuclearWinter);
            var animals=new PassiveMobPopulation(outside,new[]{new MobState(MobSpecies.Cow,new(20,1,20),0,10),
                new MobState(MobSpecies.Cow,new(21,1,20),0,10)});
            bool first=animals.Feed(animals.Entities[0],inventory),second=animals.Feed(animals.Entities[1],inventory);
            if(!first || !second)refused++;
            else
            {
                animals.Update(.51f,new(20,1,20));
                if(animals.Entities.Count==2)unsuccessful++;
            }
        }
        Require(refused>0 && unsuccessful>0,"Winter did not hinder feeding and mating outdoors.");
    }

    private static void SnowAndFlowers()
    {
        var world=Flat(SeasonsMode.Off);
        var grass=new Point3(15,1,15);
        world.SetBlock(15,1,15,BlockType.Grass);
        var mesh=new ChunkMeshBuilder();
        bool Tile(int tile)
        {
            var bounds=TextureAtlas.Source(tile);
            return mesh.Vertices.Take(mesh.VertexCount).Any(v=>bounds.Contains((int)(v.TextureCoordinate.X*256),(int)(v.TextureCoordinate.Y*256)));
        }
        mesh.BuildBlock(world,grass);Require(Tile(1) && !Tile(Blocks.SnowyGrassTile),"Ordinary grass selected snowy sides.");
        int edgeRevision=world.GetChunk(1,0).Revision;
        world.SetBlock(15,2,15,BlockType.Snow);
        mesh.BuildBlock(world,grass);Require(Tile(Blocks.SnowyGrassTile) && Tile(0) && !Tile(1),"Snowy grass did not update only its sides.");
        Require(world.GetChunk(1,0).Revision>edgeRevision,"Snow at a chunk boundary did not dirty the neighboring mesh.");
        world.SetBlock(15,2,15,BlockType.Air);
        mesh.BuildBlock(world,grass);Require(!Tile(Blocks.SnowyGrassTile),"Snow removal left snowy grass sides behind.");
        foreach(var flower in new[]{BlockType.Peony,BlockType.Violet})
        {
            Require(Items.IsDefined(Items.FromBlock(flower)) && Blocks.SupportsPlant(BlockType.Grass,flower)
                && !Blocks.IsSolid(flower) && Blocks.RejectsUnderside(flower)
                && MiningRules.Drop(flower,default,new(1))==Items.FromBlock(flower),"Spring flower missed normal flower integration.");
        }
        ItemAtlasChecks.LayoutAndTiles();
    }

    private static void StreamedSeasons()
    {
        var gen=new BetaDensityGenerator(173);
        int peonies=0,violets=0;
        for(int z=-1;z<=1;z++)for(int x=0;x<=3;x++)
        {
            var address=new ChunkAddress(x,z);
            var spring=gen.GenerateComplete(address,season:Season.Spring);
            var summer=gen.GenerateComplete(address,season:Season.Summer);
            peonies+=spring.Blocks.Count(b=>b==(byte)BlockType.Peony);
            violets+=spring.Blocks.Count(b=>b==(byte)BlockType.Violet);
            Require(!summer.Blocks.Any(b=>b==(byte)BlockType.Peony || b==(byte)BlockType.Violet),"Spring flowers generated in summer.");
        }
        Require(peonies>0 && violets>0,"Spring generation did not place both new flowers.");

        string parent=Path.GetFullPath(AppContext.BaseDirectory);
        var directory=Path.Combine(parent,".season-"+Guid.NewGuid().ToString("N"));
        World world=null,loaded=null;
        try
        {
            world=World.OpenStreamed(173,Path.Combine(directory,"regions"),2,0,0,seasons:SeasonsMode.NuclearWinter);
            InfiniteWorldPersistence.Save(directory,new(world,"Winter",world.Spawn,0,0,ExactPosition:world.InfiniteSpawn));
            loaded=InfiniteWorldPersistence.Load(directory).World;
            Require(loaded.Seasons.Mode==SeasonsMode.NuclearWinter && loaded.Seasons.Winter
                && loaded.Climate.NoiseBiomes,"Infinite save lost its season or biome version.");
        }
        finally
        {
            world?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            loaded?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            if(Directory.Exists(directory) && Path.GetDirectoryName(directory)==Path.TrimEndingDirectorySeparator(parent))
                Directory.Delete(directory,true);
        }
    }

    private static void SeasonalAtmosphereAndFoliage()
    {
        var offWorld = Flat(SeasonsMode.Off);
        var summerWorld = Flat(SeasonsMode.On);
        summerWorld.Seasons.TryOverride(Season.Summer);
        offWorld.Time.Restore(300);
        summerWorld.Time.Restore(300);
        Require(offWorld.Time.ActiveSeason == SeasonProfile.Summer && summerWorld.Time.ActiveSeason == SeasonProfile.Summer,
            "SeasonsMode.Off and Summer should share the exact Summer profile.");
        Require(offWorld.Time.SunDirection == summerWorld.Time.SunDirection,
            "SeasonsMode.Off and Summer sun directions differed.");
        var offAtmo = WorldAtmosphere.Evaluate(offWorld.Time);
        var summerAtmo = WorldAtmosphere.Evaluate(summerWorld.Time);
        Require(offAtmo == summerAtmo && offAtmo.OutdoorTintStrength == 0f,
            "SeasonsMode.Off and Summer atmosphere should be identical passthrough.");

        // Noon sun elevation strictly orders: NuclearWinter < Winter < Autumn < Spring < Summer.
        float PeakY(SeasonProfile profile) => Vector3.Normalize(WorldTime.Direction(0.25, profile)).Y;
        float yNuc = PeakY(SeasonProfile.NuclearWinter);
        float yWin = PeakY(SeasonProfile.Winter);
        float yAut = PeakY(SeasonProfile.Autumn);
        float ySpr = PeakY(SeasonProfile.Spring);
        float ySum = PeakY(SeasonProfile.Summer);
        Require(yNuc < yWin && yWin < yAut && yAut < ySpr && ySpr < ySum,
            $"Unexpected seasonal noon sun order: nuc={yNuc:F3} win={yWin:F3} aut={yAut:F3} spr={ySpr:F3} sum={ySum:F3}");
        foreach (SeasonProfile p in Enum.GetValues<SeasonProfile>())
        {
            Require(MathF.Abs(WorldTime.Direction(0.0, p).Y) < 1e-4f
                && MathF.Abs(WorldTime.Direction(0.5, p).Y) < 1e-4f,
                $"Sunrise/sunset Y shifted away from 0 in {p}.");
        }

        // /season command updates ActiveSeason & atmosphere immediately.
        summerWorld.AllowCheats = true;
        var session = new GameSession("season-cmd", new WorldSave(summerWorld, "SeasonCmd", new(20, 1, 20), 0, 0));
        var cmds = new WorldCommands();
        var cam = new Camera { Position = new(20, 2, 20) };
        Require(cmds.Execute("/season spring", session, new GameSettings()).Success
            && summerWorld.Time.ActiveSeason == SeasonProfile.Spring,
            "/season spring did not update ActiveSeason.");
        summerWorld.Time.Restore(0.045 * WorldTime.DaySeconds);
        float springMistEnd = WorldAtmosphere.Evaluate(summerWorld.Time).FogEnd(cam);
        summerWorld.Time.Restore(300);
        float springNoonEnd = WorldAtmosphere.Evaluate(summerWorld.Time).FogEnd(cam);
        Require(springMistEnd < springNoonEnd,
            $"Expected Spring sunrise mist ({springMistEnd:F1}) closer than Spring noon ({springNoonEnd:F1}).");

        Require(cmds.Execute("/season autumn", session, new GameSettings()).Success
            && summerWorld.Time.ActiveSeason == SeasonProfile.Autumn,
            "/season autumn did not update ActiveSeason.");
        Require(cmds.Execute("/season winter", session, new GameSettings()).Success
            && summerWorld.Time.ActiveSeason == SeasonProfile.Winter,
            "/season winter did not update ActiveSeason.");
        var winterAtmo = WorldAtmosphere.Evaluate(summerWorld.Time);
        Require(winterAtmo.FogEnd(cam) < summerAtmo.FogEnd(cam) && winterAtmo.SunShadowScale < 0.85f,
            "Expected Winter clear-day mist closer and shadows softer than Summer.");

        // NuclearWinter atmosphere is bleak, heavily desaturated, foggy, and obscures the sun.
        var nucWorld = Flat(SeasonsMode.NuclearWinter);
        nucWorld.Time.Restore(300);
        var nucAtmo = WorldAtmosphere.Evaluate(nucWorld.Time);
        Require(nucWorld.Time.ActiveSeason == SeasonProfile.NuclearWinter
            && nucAtmo.OutdoorDesat >= 0.55f
            && nucAtmo.FogEnd(cam) < summerAtmo.FogEnd(cam) * 0.55f
            && nucAtmo.SunObscure > 0.75f
            && nucAtmo.SunShadowScale < 0.30f,
            "NuclearWinter atmosphere did not match bleak haze/desat/obscure contract.");

        // Multi-tone autumn foliage encodes recolor bits with distinct crimson/orange/golden RGBs,
        // while Summer and Spring remain un-recolored.
        var leafWorld = Flat(SeasonsMode.On);
        leafWorld.Climate.VariedGeneration = true;
        leafWorld.Climate.NoiseBiomes = true;
        for (int z = 8; z < 48; z++)
        for (int x = 8; x < 48; x++)
        {
            if (leafWorld.Climate.At(x, z) != Biome.SnowyForest)
                leafWorld.SetGeneratedBlock(x, 6, z, BlockType.Leaves);
        }
        leafWorld.Seasons.TryOverride(Season.Summer);
        var builder = new ChunkMeshBuilder();
        builder.Build(leafWorld, leafWorld.GetChunk(1, 1));
        Require(builder.VertexCount > 0 && !builder.Vertices.Take(builder.VertexCount).Any(v => v.TextureCoordinate.X >= 1f && ((int)MathF.Floor(v.TextureCoordinate.Y / 32f) & 3) != 0),
            "Summer temperate leaves should not emit foliage recolor UVs.");

        leafWorld.Seasons.TryOverride(Season.Autumn);
        builder.Build(leafWorld, leafWorld.GetChunk(1, 1));
        Require(builder.VertexCount > 0 && builder.Vertices.Take(builder.VertexCount).Any(v => v.TextureCoordinate.X >= 1f && ((int)MathF.Floor(v.TextureCoordinate.Y / 32f) & 3) == 1),
            "Autumn temperate leaves should emit foliage recolor UVs.");

        // Sample AutumnLeafColor across wide world coordinates to confirm crimson, orange, and gold variety.
        bool sawCrimson = false, sawOrange = false, sawGold = false;
        for (int z = -200; z <= 200; z += 8)
        for (int x = -200; x <= 200; x += 8)
        {
            Color c = ChunkMeshBuilder.AutumnLeafColor(173, x, 70, z);
            if (c.G < 80 && c.R > 180) sawCrimson = true;
            else if (c.G >= 95 && c.G <= 145 && c.R > 210) sawOrange = true;
            else if (c.G > 175 && c.R > 220) sawGold = true;
        }
        Require(sawCrimson && sawOrange && sawGold,
            $"Autumn foliage palette missing hues: crimson={sawCrimson}, orange={sawOrange}, gold={sawGold}");

        // Subtle per-leaf variation on a single tree canopy (multiple distinct RGBs, cohesive hue band).
        var canopyColors = new System.Collections.Generic.HashSet<Color>();
        int minR = 255, maxR = 0, minG = 255, maxG = 0;
        for (int dy = 0; dy <= 2; dy++)
        for (int dz = -2; dz <= 2; dz++)
        for (int dx = -2; dx <= 2; dx++)
        {
            Color c = ChunkMeshBuilder.AutumnLeafColor(173, 120 + dx, 70 + dy, 120 + dz);
            canopyColors.Add(c);
            minR = Math.Min(minR, c.R); maxR = Math.Max(maxR, c.R);
            minG = Math.Min(minG, c.G); maxG = Math.Max(maxG, c.G);
        }
        Require(canopyColors.Count >= 4, $"Expected dappled per-leaf variation on one canopy, got {canopyColors.Count} unique colors.");
        Require((maxR - minR) < 120 && (maxG - minG) < 120,
            $"Per-leaf variation drifted too widely on one canopy: R={minR}..{maxR}, G={minG}..{maxG}");

        // Winter frost-muted flowers emit multiplicative tint (Y < 32, X >= 1); Nuclear Winter flowers/leaves emit recolor (Y >= 32).
        var floraWorld = Flat(SeasonsMode.On);
        floraWorld.SetGeneratedBlock(20, 1, 20, BlockType.Grass);
        floraWorld.SetGeneratedBlock(20, 2, 20, BlockType.RedFlower);
        floraWorld.SetGeneratedBlock(22, 5, 22, BlockType.Leaves);
        floraWorld.Seasons.TryOverride(Season.Winter);
        builder.Build(floraWorld, floraWorld.GetChunk(1, 1));
        Require(builder.Vertices.Take(builder.VertexCount).Any(v => v.TextureCoordinate.X >= 1f && v.TextureCoordinate.Y < 32f),
            "Winter flowers should emit multiplicative frost-muted tint.");

        var nwFloraWorld = Flat(SeasonsMode.NuclearWinter);
        nwFloraWorld.SetGeneratedBlock(20, 1, 20, BlockType.Grass);
        nwFloraWorld.SetGeneratedBlock(20, 2, 20, BlockType.RedFlower);
        nwFloraWorld.SetGeneratedBlock(22, 5, 22, BlockType.Leaves);
        builder.Build(nwFloraWorld, nwFloraWorld.GetChunk(1, 1));
        Require(builder.Vertices.Take(builder.VertexCount).All(v => v.Position.Y <= 2.01f || v.TextureCoordinate.Y >= 32f),
            "Nuclear Winter flowers and leaves should emit withered recolor UVs.");

        // /season override persistence (finite modern + Infinite streamed) and /season auto / reset.
        var finiteSave = new WorldSave(summerWorld, "SeasonPersist", new(20.5f, 1, 20.5f), 0, 0);
        summerWorld.Seasons.TryOverride(Season.Autumn);
        using (var ms = new MemoryStream())
        {
            WorldSerializer.Write(ms, finiteSave);
            ms.Position = 0;
            var loaded = WorldSerializer.Read(ms).World;
            Require(loaded.Seasons.Override == Season.Autumn
                && loaded.Seasons.Current == Season.Autumn
                && loaded.Time.ActiveSeason == SeasonProfile.Autumn,
                "Finite save lost manual /season override.");
        }
        Require(cmds.Execute("/season auto", session, new GameSettings()).Success
            && summerWorld.Seasons.Override == null
            && summerWorld.Seasons.Current == SeasonManager.Resolve(SeasonsMode.On, DateTime.Today),
            "/season auto did not clear override and restore calendar season.");
        Require(cmds.Execute("/season spring", session, new GameSettings()).Success
            && summerWorld.Seasons.Override == Season.Spring,
            "/season spring did not set override.");
        Require(cmds.Execute("/season reset", session, new GameSettings()).Success
            && summerWorld.Seasons.Override == null,
            "/season reset did not clear override.");

        // Infinite manifest /season persistence + auto.
        string infParent = Path.GetFullPath(AppContext.BaseDirectory);
        string infDir = Path.Combine(infParent, ".season-override-" + Guid.NewGuid().ToString("N"));
        World infWorld = null, infLoaded = null, infAutoLoaded = null;
        try
        {
            infWorld = World.OpenStreamed(173, Path.Combine(infDir, "regions"), 2, 0, 0, seasons: SeasonsMode.On);
            infWorld.AllowCheats = true;
            infWorld.Seasons.TryOverride(Season.Winter);
            InfiniteWorldPersistence.Save(infDir, new(infWorld, "SeasonInf", infWorld.Spawn, 0, 0, ExactPosition: infWorld.InfiniteSpawn));
            infLoaded = InfiniteWorldPersistence.Load(infDir).World;
            Require(infLoaded.Seasons.Override == Season.Winter
                && infLoaded.Seasons.Current == Season.Winter
                && infLoaded.Time.ActiveSeason == SeasonProfile.Winter,
                "Infinite manifest lost manual /season override.");
            infWorld.Seasons.ClearOverride();
            InfiniteWorldPersistence.Save(infDir, new(infWorld, "SeasonInf", infWorld.Spawn, 0, 0, ExactPosition: infWorld.InfiniteSpawn));
            infAutoLoaded = InfiniteWorldPersistence.Load(infDir).World;
            Require(infAutoLoaded.Seasons.Override == null,
                "Infinite manifest failed to persist cleared /season auto state.");
        }
        finally
        {
            infWorld?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            infLoaded?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            infAutoLoaded?.ChunkLifecycle.DisposeAsync().AsTask().GetAwaiter().GetResult();
            if (Directory.Exists(infDir) && Path.GetDirectoryName(infDir) == Path.TrimEndingDirectorySeparator(infParent))
                Directory.Delete(infDir, true);
        }
    }

    private static void CherryBlossomAndWinterTrees()
    {
        // WinterTree: taller varied heights (8..12), flared grounded roots, leaning trunks, forked boughs, sparse leaves <= 4.
        var heights = new System.Collections.Generic.HashSet<int>();
        bool sawSnowCap = false;
        for (int i = 0; i < 10; i++)
        {
            var w = Flat(SeasonsMode.On);
            for (int z = 14; z <= 34; z++) for (int x = 14; x <= 34; x++) w.SetGeneratedBlock(x, 1, z, BlockType.Grass);
            var root = new Point3(24, 1, 24);
            ulong shape = unchecked((ulong)(i + 1) * 0x9e3779b97f4a7c15UL ^ 0x12345678UL);
            Require(WinterTree.TryPlace(root, shape, w.GetBlock, w.SetGeneratedBlock), $"WinterTree failed on open ground for shape {i}.");
            int logs = 0, leaves = 0, maxY = 0, baseLogs = 0;
            bool farBranch = false;
            for (int z = 19; z <= 29; z++) for (int x = 19; x <= 29; x++) for (int y = 2; y <= 20; y++)
            {
                BlockType b = w.GetBlock(x, y, z);
                if (b == BlockType.WoodLog)
                {
                    logs++;
                    if (y > maxY) maxY = y;
                    if (y == 2) baseLogs++;
                    if (Math.Abs(x - 24) >= 2 || Math.Abs(z - 24) >= 2) farBranch = true;
                }
                else if (b == BlockType.Leaves) leaves++;
                else if (b == BlockType.Snow && y >= 5 && w.GetBlock(x, y - 1, z) == BlockType.WoodLog) sawSnowCap = true;
            }
            heights.Add(maxY);
            Require(logs >= 15 && maxY >= 9 && baseLogs >= 2 && farBranch && leaves <= 4,
                $"WinterTree shape {i} unexpected: logs={logs}, maxY={maxY}, baseLogs={baseLogs}, farBranch={farBranch}, leaves={leaves}");
        }
        Require(heights.Count >= 2 && sawSnowCap, $"Expected varied WinterTree heights and snow-capped boughs: heights={heights.Count}, sawSnowCap={sawSnowCap}");

        // CherryLeaves content integration.
        Require(MDSM.ContentModel.RuntimeContent.TryBlock(new("mdsm:cherry_leaves"), out var cherryBlock) && cherryBlock == CherryContent.Leaves
            && CherryContent.IsLeaves(cherryBlock) && CherryContent.IsAnyLeaves(cherryBlock) && CherryContent.IsAnyLeaves(BlockType.Leaves),
            "CherryLeaves content registration or predicates failed.");
        Require(BlockLighting.Transmission(cherryBlock) == 1 && FireSimulation.Flammable(cherryBlock),
            "CherryLeaves must transmit sky light like leaves (cost 1) and be flammable.");
        Require(MathF.Abs(MiningRules.Seconds(cherryBlock, new(Items.Shears, 1)) - 0.10f) < 0.001f,
            "Shears must harvest CherryLeaves in 0.10s.");
        Span<ItemId> drops = stackalloc ItemId[5];
        Require(MiningRules.Drops(cherryBlock, new(Items.Shears, 1), new(173), drops) == 1 && drops[0] == CherryContent.LeavesItem,
            "Shears must drop CherryLeavesItem.");
        Require(MiningRules.Drop(cherryBlock, default, new(173)) == null,
            "Hand-breaking CherryLeaves must not drop raw block item.");

        // CherryTree: large asymmetric landmark tree with flared roots, visible spreading branches, lush draping canopy.
        var cw = Flat(SeasonsMode.On);
        for (int z = 14; z <= 34; z++) for (int x = 14; x <= 34; x++) cw.SetGeneratedBlock(x, 1, z, BlockType.Grass);
        Require(CherryTree.TryPlace(new(24, 1, 24), 0x45ab12cd34ef5678UL, cw.GetBlock, cw.SetGeneratedBlock),
            "CherryTree failed on open ground.");
        int cLogs = 0, cLeaves = 0, cRootLogs = 0;
        bool cWideBranch = false;
        for (int z = 18; z <= 30; z++) for (int x = 18; x <= 30; x++) for (int y = 1; y <= 22; y++)
        {
            BlockType b = cw.GetBlock(x, y, z);
            if (b == WoodContent.Family(WoodSpecies.Cherry).Log)
            {
                cLogs++;
                if (y == 2) cRootLogs++;
                if (Math.Abs(x - 24) >= 2 || Math.Abs(z - 24) >= 2) cWideBranch = true;
            }
            else if (CherryContent.IsLeaves(b)) cLeaves++;
        }
        Require(cLogs >= 18 && cLeaves >= 50 && cRootLogs >= 3 && cWideBranch,
            $"CherryTree geometry too small: logs={cLogs}, leaves={cLeaves}, roots={cRootLogs}, wideBranch={cWideBranch}");

        // Natural CherryLeaves decay when trunk/branch logs are removed.
        var decayWorld = Flat(SeasonsMode.On);
        decayWorld.SetBlock(24, 2, 24, CherryContent.Leaves);
        decayWorld.Vegetation.MarkNatural(new(24, 2, 24));
        Require(!decayWorld.Vegetation.Supported(new(24, 2, 24)), "Isolated CherryLeaves must be unsupported.");
        decayWorld.SetBlock(25, 2, 24, BlockType.WoodLog);
        Require(decayWorld.Vegetation.Supported(new(24, 2, 24)), "Adjacent WoodLog must support CherryLeaves.");

        // Obstructed CherryTree rejects cleanly with zero writes.
        var obsWorld = Flat(SeasonsMode.On);
        for (int z = 14; z <= 34; z++) for (int x = 14; x <= 34; x++) obsWorld.SetGeneratedBlock(x, 1, z, BlockType.Grass);
        obsWorld.SetGeneratedBlock(24, 3, 24, BlockType.Stone);
        Require(!CherryTree.TryPlace(new(24, 1, 24), 123456UL, obsWorld.GetBlock, obsWorld.SetGeneratedBlock)
            && obsWorld.GetBlock(24, 2, 24) == BlockType.Air,
            "Obstructed CherryTree must reject without partial writes.");

        // Spring Infinite generation produces CherryLeaves landmark trees alongside normal Leaves; Summer produces 0 CherryLeaves.
        int tempSeed = 173;
        var tempClimate = new Climate(tempSeed) { VariedGeneration = true, NoiseBiomes = true };
        var gen = new BetaDensityGenerator(tempSeed);
        int springCherry = 0, springNormal = 0, summerCherry = 0, landChunks = 0;
        for (int gz = -16; gz <= 16 && landChunks < 120 && (springCherry == 0 || springNormal == 0 || landChunks < 40); gz++)
        for (int gx = -16; gx <= 16 && landChunks < 120 && (springCherry == 0 || springNormal == 0 || landChunks < 40); gx++)
        {
            if (tempClimate.At(gx * 16 + 8, gz * 16 + 8) != Biome.Temperate) continue;
            var addr = new ChunkAddress(gx, gz);
            var sp = gen.GenerateComplete(addr, season: Season.Spring);
            if (sp.StateData == null) continue;
            int chunkCherry = 0, chunkNormal = 0;
            for (int i = 0; i < Chunk.BlockCount; i++)
            {
                BlockType bt = sp.StateData.TypeAt(i);
                if (CherryContent.IsLeaves(bt)) chunkCherry++;
                else if (bt == BlockType.Leaves) chunkNormal++;
            }
            if (chunkCherry == 0 && chunkNormal == 0) continue;
            landChunks++;
            springCherry += chunkCherry;
            springNormal += chunkNormal;
            if (chunkCherry > 0)
            {
                var su = gen.GenerateComplete(addr, season: Season.Summer);
                if (su.StateData != null)
                    for (int i = 0; i < Chunk.BlockCount; i++)
                        if (CherryContent.IsLeaves(su.StateData.TypeAt(i))) summerCherry++;
            }
        }
        Require(springCherry > 0 && springNormal > 0 && summerCherry == 0,
            $"Expected rare Spring cherry trees alongside normal trees and zero in Summer: springCherry={springCherry}, springNormal={springNormal}, summerCherry={summerCherry}, landChunks={landChunks}");

        // ChunkMeshBuilder: subtle per-leaf sakura variation in Spring, withered ash-rose recolor in NuclearWinter.
        var pinkSet = new System.Collections.Generic.HashSet<Color>();
        for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++)
            pinkSet.Add(ChunkMeshBuilder.CherryLeafColor(173, 10 + dx, 70, 10 + dz));
        Require(pinkSet.Count >= 4, $"Expected subtle per-leaf variation on CherryLeaves, got {pinkSet.Count} unique colors.");

        var builder = new ChunkMeshBuilder();
        var cherryMeshWorld = Flat(SeasonsMode.On);
        cherryMeshWorld.SetGeneratedBlock(20, 5, 20, CherryContent.Leaves);
        cherryMeshWorld.Seasons.TryOverride(Season.Spring);
        builder.Build(cherryMeshWorld, cherryMeshWorld.GetChunk(1, 1));
        Require(builder.VertexCount > 0 && builder.Vertices.Take(builder.VertexCount).Any(v => v.TextureCoordinate.X >= 1f && ((int)MathF.Floor(v.TextureCoordinate.Y / 32f) & 3) == 0 && ((int)MathF.Floor(v.TextureCoordinate.Y / 32f) & 4) != 0),
            "Spring CherryLeaves should emit multiplicative sakura tint UVs.");

        var nwCherry = Flat(SeasonsMode.NuclearWinter);
        nwCherry.SetGeneratedBlock(20, 5, 20, CherryContent.Leaves);
        builder.Build(nwCherry, nwCherry.GetChunk(1, 1));
        Require(builder.VertexCount > 0 && builder.Vertices.Take(builder.VertexCount).Any(v => v.TextureCoordinate.X >= 1f && ((int)MathF.Floor(v.TextureCoordinate.Y / 32f) & 3) == 1),
            "NuclearWinter CherryLeaves should emit withered recolor UVs.");
    }

    private static void Leashes()
    {
        var grid=new CraftingGrid(3);
        foreach(int index in new[]{0,1,3})grid.SetSlot(index,new(Items.Leather,1));
        grid.SetSlot(4,new(Items.String,1));grid.SetSlot(8,new(Items.String,1));
        Require(grid.Preview.Item==Items.Lead && grid.Preview.Count==1,"Requested lead recipe did not match.");
        grid.SetSlot(8,default);grid.SetSlot(7,new(Items.String,1));
        Require(grid.Preview.IsEmpty,"Lead accepted an incorrect shape.");

        var world=Flat(SeasonsMode.NuclearWinter);var inventory=new Inventory();
        inventory.SetSlot(0,new(Items.Lead,2));
        var population=new PassiveMobPopulation(world,new[]{new MobState(MobSpecies.Pig,new(30,1,32),0,10),
            new MobState(MobSpecies.Chicken,new(33,1,32),0,6)});
        var pig=population.Entities[0];var chicken=population.Entities[1];var drops=new DroppedItems(world);
        world.LiveMobs=population;
        Require(population.TryLeash(pig,inventory) && !population.TryLeash(pig,inventory) &&
            population.TryLeash(chicken,inventory) && inventory.Selected.IsEmpty && pig.Id!=chicken.Id,"Leashes did not consume one item per animal.");
        inventory.SelectedSlot=2;inventory.SetSlot(2,new(Items.Wheat,1));
        Vector3 player=new(38,1,32);
        for(int z=29;z<=35;z++)for(int y=1;y<=3;y++)world.SetBlock(32,y,z,BlockType.Stone);
        for(int i=0;i<200;i++)population.Update(1f/120,player,items:drops);
        Require(pig.Bounds.Max.X<=32.001f && pig.Leash.Active,"Taut leash pulled a mob through a wall.");
        for(int z=29;z<=35;z++)for(int y=1;y<=3;y++)world.SetBlock(32,y,z,BlockType.Air);
        for(int i=0;i<200;i++)population.Update(1f/120,player,items:drops,heldItem:inventory.Selected.Item);
        Require(pig.Position.X>31.5f && pig.Leash.Anchor==LeashAnchor.Player && inventory.Selected.Count==1,"A taut leash did not steer or survive a slot change.");
        Point3 fence=new(36,1,32);
        world.SetBlock(36,1,32,BlockType.Fence);
        Require(population.InteractFence(fence,inventory,drops) && pig.Leash.Fence==fence && chicken.Leash.Fence==fence,"Leashes did not transfer together.");
        Require(LeashRenderer.RopePoint(Vector3.Zero,new(3,0,0),.5f).Y<0,"The rope has no sag.");
        var save=new WorldSave(world,"Leashes",player,0,0,inventory,Pigs:population.CapturePigs(),Mobs:population.CaptureOthers(),Population:population.CapturePopulation());
        using var file=new MemoryStream();WorldSerializer.Write(file,save);file.Position=0;
        var restored=WorldSerializer.Read(file);var other=new PassiveMobPopulation(restored.World,restored.Pigs,restored.Mobs,restored.Population);
        Require(other.Entities[0].Id==pig.Id && other.Entities[0].Leash==pig.Leash &&
            other.Entities[1].Id==chicken.Id && other.Entities[1].Leash==chicken.Leash && restored.World.Seasons.Winter,"Leashed mob identities or coordinates changed on reload.");
        using var playerFile=new MemoryStream();
        WorldSerializer.Write(playerFile,save with{Pigs=new[]{save.Pigs[0] with{Leash=new(LeashAnchor.Player)}}});playerFile.Position=0;
        var playerBound=WorldSerializer.Read(playerFile).Pigs[0];
        Require(playerBound.Id==pig.Id && playerBound.Leash==new LeashState(LeashAnchor.Player),"Player anchor failed to survive reload.");
        Require(population.InteractFence(fence,inventory,drops) &&
            population.Entities.All(m=>!m.Leash.Active),"Fence interaction did not release its animals.");
        int leadSlot=Enumerable.Range(0,Inventory.SlotCount).Single(i=>inventory[i].Item==Items.Lead);
        Require(inventory[leadSlot].Count==2 && drops.Entities.Count==0,"Unleashing duplicated or lost a lead.");
        inventory.SelectedSlot=leadSlot;
        Require(population.TryLeash(pig,inventory),"Lead could not be used again.");
        population.Update(1f/120,new(53,1,32),items:drops);
        Require(!pig.Leash.Active && drops.Entities.Count(i=>i.Item==Items.Lead)==1,"Overstretch did not break and return exactly one lead.");
        Require(population.TryLeash(chicken,inventory) && population.InteractFence(fence,inventory,drops),"Fence reattachment failed.");
        world.SetBlock(36,1,32,BlockType.Air);
        world.SetBlock(36,1,32,BlockType.Fence);
        population.Update(1f/120,player,items:drops);
        Require(!chicken.Leash.Active && drops.Entities.Count(i=>i.Item==Items.Lead)==2,"Breaking and replacing an anchor did not release its leash.");
        inventory.SetSlot(0,new(Items.Lead,1));inventory.SelectedSlot=0;
        Require(population.TryLeash(chicken,inventory) && population.Hit(chicken,chicken.Health,player,drops)
            && drops.Entities.Count(i=>i.Item==Items.Lead)==3,"Leashed animal death lost or duplicated the lead.");
    }

    internal static int RunGraphics()
    {
        try{using var game=new Preview();game.Run();return 0;}
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }

    private sealed class Preview : Game1
    {
        protected override void Update(GameTime time) {}
        protected override void Draw(GameTime time)
        {
            using var atlas=new TextureAtlas(Content);
            VerifyRuntimeArtwork(atlas.Texture);
            foreach(var season in new[]{Season.Spring,Season.Autumn,Season.Winter})
            {
                var variant=atlas.Terrain(season);
                Require(!Pixels(variant,0).SequenceEqual(Pixels(atlas.Texture,0)) &&
                    !Pixels(variant,6).SequenceEqual(Pixels(atlas.Texture,6)),"Seasonal grass or foliage color is missing.");
                Require(Pixels(variant,Blocks.SnowyGrassTile).SequenceEqual(Pixels(atlas.Texture,Blocks.SnowyGrassTile)),
                    "Seasonal tint colored white snow on the grass side.");
                Require(Pixels(variant,2).SequenceEqual(Pixels(atlas.Texture,2)),"Seasonal tint affected dirt.");
            }
            foreach(var block in new[]{BlockType.Peony,BlockType.Violet})
                Require(Pixels(atlas.Texture,Blocks.Get(block).SideTile).Any(p=>p.A>=128),"A spring flower texture is missing.");
            var lead=new Color[256];atlas.ItemAtlas.GetData(0,TextureAtlas.ItemTileSource(Items.Get(Items.Lead).Sprite),lead,0,256);
            Require(lead.Any(p=>p.A==255) && lead.Any(p=>p.A==0),"Lead sprite is missing or lacks transparency.");

            var world=Flat(SeasonsMode.Off);
            var post=new Point3(23,1,20);world.SetBlock(23,1,20,BlockType.Fence);
            var mob=new MobState(MobSpecies.Cow,new(19,1,20.5f),0,10);
            var population=new PassiveMobPopulation(world,new[]{mob});
            var linked=new PassiveMobPopulation(world,new[]{mob with{Id=Guid.NewGuid(),Leash=new(LeashAnchor.Fence,post)}});
            using var renderer=new PassiveMobRenderer(GraphicsDevice,Content);
            using var target=new RenderTarget2D(GraphicsDevice,480,270,false,SurfaceFormat.Color,DepthFormat.Depth24);
            var camera=new Camera{Position=new(21,2.55f,27)};
            camera.RestoreOrientation(0,-.13f);
            var plain=DrawMobs(population);
            var rope=DrawMobs(linked);
            Require(plain.Zip(rope).Count(p=>p.First!=p.Second)>40,"Fence rope or knot was not visible in the composed frame.");
            world.SetBlock(23,1,20,BlockType.Air);
            Require(plain.SequenceEqual(DrawMobs(linked)),"Broken fence left a visible rope or orphaned knot.");
            Console.WriteLine("PASS: Seasonal atlas uploads, snow-white preservation, rendered leash and knot, and graphics state.");
            Exit();

            Color[] DrawMobs(PassiveMobPopulation animals)
            {
                GraphicsDevice.SetRenderTarget(target);GraphicsDevice.Clear(Color.CornflowerBlue);
                Texture before=GraphicsDevice.Textures[0];
                renderer.Draw(camera,animals,world:world);
                Require(GraphicsDevice.Textures[0]==before,"Rope draw did not restore the shared texture slot.");
                GraphicsDevice.SetRenderTarget(null);
                var pixels=new Color[target.Width*target.Height];target.GetData(pixels);return pixels;
            }
            static Color[] Pixels(Texture2D texture,int tile)
            {var pixels=new Color[256];texture.GetData(0,TextureAtlas.Source(tile),pixels,0,256);return pixels;}
        }
    }
}
