using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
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
using MDSM.Audio;

namespace MDSM.Testing;

internal static class LightingChecks
{
    internal static readonly (string Name,Action Check)[] All=
    {
        ("Packed sunlight/block lighting, attenuation, opacity, sources, removal and seams",Propagation),
        ("Twenty-minute clock, sky/celestial alignment, sleep, visual-only brightness and no remeshing",TimeAndBrightness),
        ("Beds: four orientations, recipe, paired geometry/collision, support and exact drops",Beds),
        ("Versioned compressed environment, legacy compatibility, Bed metadata and corruption",Persistence),
        ("Exactly-zero hostile spawning on surfaces/structures, artificial light, Peaceful and settings",SpawningAndSettings),
        ("Daytime surface-spawn guard: streamed Infinite lighting, dense forests, overhangs, caves and night",DaytimeSurfaceSpawnGuard),
        ("Overlapping trees and low logs stay lit and block daytime hostiles",OverlappingTreesAndLowLogs),
        ("Bounded light-cache eviction, distant edits, local invalidation and allocation-free clocks",Budgets)
    };
    private static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    private static int Block(World w,int x,int y,int z)=>w.Lighting.Packed(new(x,y,z))&15;
    private static int Sky(World w,int x,int y,int z)=>w.Lighting.Packed(new(x,y,z))>>4;
    private static World Chamber()
    {
        var w=new World(173,WorldSize.Small,false);
        for(int z=0;z<80;z++)for(int x=0;x<80;x++)
        {w.SetGeneratedBlock(x,0,z,BlockType.Stone);w.SetGeneratedBlock(x,30,z,BlockType.Stone);}
        return w;
    }
    public static void Propagation()
    {
        var w=Chamber();Check(Sky(w,31,5,31)==0 && Sky(w,31,31,31)==14,"Roof/exposed sunlight failed.");
        w.SetBlock(31,5,31,BlockType.Torch);
        Check(Block(w,31,5,31)==14 && Block(w,32,5,31)==13 && Block(w,44,5,31)==1 && Block(w,45,5,31)==0,"Torch/seam attenuation failed.");
        Check(w.Lighting.CachedChunks<20,"A local query scanned every world chunk.");
        w.SetBlock(31,5,31,BlockType.Air);Check(Block(w,32,5,31)==0,"Removed Torch left ghost light.");
        w.SetBlock(31,5,31,BlockType.LavaSource);Check(Block(w,32,5,31)==13,"Lava emission failed.");
        w.SetBlock(31,5,31,BlockType.Air);
        for(int z=0;z<80;z++)for(int y=1;y<30;y++)w.SetBlock(32,y,z,BlockType.Stone);
        w.SetBlock(31,5,31,BlockType.Torch);Check(Block(w,33,5,31)==0,"Opaque barrier transmitted light.");
        w.SetBlock(32,5,31,BlockType.Glass);Check(Block(w,33,5,31)==12,"Glass did not transmit light.");
        w.SetBlock(32,5,31,BlockType.Leaves);Check(Block(w,33,5,31)==12,"Leaf attenuation failed.");
        w.SetBlock(31,5,31,BlockType.Air);w.SetBlock(31,30,31,BlockType.Air);
        Check(Sky(w,31,5,31)==14 && Sky(w,30,5,31)==13,"Vertical sunlight shaft/lateral attenuation failed.");
        w.SetBlock(31,30,31,BlockType.Leaves);Check(Sky(w,31,30,31)==13 && Sky(w,31,29,31)==13 && Sky(w,30,29,31)==12,"Leaves did not attenuate direct sky cleanly without decaying air.");
        w.SetBlock(31,29,31,BlockType.Leaves);Check(Sky(w,31,29,31)==12,"Stacked leaves did not attenuate cumulatively.");
        w.SetBlock(31,29,31,BlockType.Air);
        w.SetBlock(31,30,31,BlockType.WaterSource);Check(Sky(w,31,30,31)==13 && Sky(w,31,29,31)==13 && Sky(w,30,29,31)==12,"Water did not attenuate direct sky cleanly without decaying air.");
        w.SetBlock(31,29,31,BlockType.WaterSource);Check(Sky(w,31,29,31)==12,"Stacked water did not attenuate cumulatively.");
        w.SetBlock(31,29,31,BlockType.Air);
        w.SetBlock(31,30,31,BlockType.Glass);Check(Sky(w,31,29,31)==14,"Glass incorrectly blocks direct sky.");
        w.SetBlock(31,30,31,BlockType.Stone);Check(Sky(w,31,5,31)==0,"Closing sunlight shaft left stale sky.");
        w.SetBlock(50,5,50,BlockType.Furnace);var f=w.Containers.Get(new(50,5,50));
        f.SetSlot(0,new(Items.FromBlock(BlockType.Sand),1));f.SetSlot(1,new(Items.Coal,1));w.Containers.Update(.1);
        Check(Block(w,51,5,50)==12,"Burning Furnace failed to emit level thirteen.");
        w.Containers.Update(90);Check(Block(w,51,5,50)==0,"Extinguished Furnace left stale light.");
        w.SetBlock(255,127,255,BlockType.Torch);Check(Block(w,254,127,255)==13,"Finite upper/outer boundary failed.");
        var mesh=new ChunkMeshBuilder();mesh.Build(w,w.GetChunk(1,1));
        Check(mesh.Vertices.AsSpan(0,mesh.VertexCount).ToArray().All(v=>v.Color.G<=14 && v.Color.B<=14 && v.Color.A==255),"Terrain light encoding corrupted alpha/range.");
    }
    public static void TimeAndBrightness()
    {
        var w=Chamber();var t=w.Time;Check(t.Daylight==14 && !t.IsNight && !t.Sleep(),"New-world daytime/sleep failed.");
        double original=t.Seconds;foreach(int fps in new[]{30,60,144,360})
        {t.Restore(original);for(int i=0;i<fps*20;i++)t.Advance(1d/fps);Check(Math.Abs(t.Seconds-original-20)<1e-7,"Clock depends on frames.");}
        t.Restore(300);Check(t.SunDirection.Y>.99f && t.MoonDirection.Y<-.99f,"Noon celestial position failed.");
        t.Restore(900);Check(t.Daylight==0 && t.SunDirection.Y<-.99f && t.MoonDirection.Y>.99f,"Midnight alignment failed.");
        int pages=w.Lighting.BuiltPages;int[] revisions=w.Chunks.ToArray().Select(c=>c.Revision).ToArray();
        for(int i=0;i<12000;i++)t.Advance(.1);
        Check(Math.Abs(t.Seconds-900)<1e-7 && w.Lighting.BuiltPages==pages && w.Chunks.ToArray().Select(c=>c.Revision).SequenceEqual(revisions),"Day/night recalculated lighting or geometry.");
        Check(t.Sleep() && t.Seconds==WorldTime.Morning && t.Daylight==14 && !t.Sleep(),"Night skip failed.");
        foreach(float b in new[]{0,.5f,1})
        {Check(BlockLighting.Visibility(0,b)>0 && BlockLighting.Visibility(0,b)<.2f && BlockLighting.Visibility(14,b)==1,"Brightness erased darkness or made black voids.");}
        var settings=new GameSettings();settings.Brightness=9;Check(settings.Brightness==1,"Brightness upper bound failed.");settings.Brightness=float.NaN;Check(settings.Brightness==.5f,"Invalid brightness failed fallback.");
        t.Restore(600);Color dusk=t.Sky;t.Restore(300);Color day=t.Sky;t.Restore(900);Check(dusk!=day && t.Sky!=day && t.Sky!=dusk,"Sky palette is static.");
    }
    public static void Beds()
    {
        var grid=new CraftingGrid(3);for(int i=0;i<3;i++){grid.SetSlot(i+3,new(Items.FromBlock(BlockType.WhiteWool),1));grid.SetSlot(i+6,new(Items.FromBlock(BlockType.WoodenPlanks),1));}
        Check(grid.Preview.Item==Items.FromBlock(BlockType.Bed),"Translated Bed recipe failed.");
        var interaction=new InventoryInteraction(new Inventory());Check(grid.TryCraft(interaction) && interaction.Cursor.Count==1 && grid.Preview.IsEmpty,"Bed crafting accounting failed.");
        Span<BoundingBox> boxes=stackalloc BoundingBox[9];
        for(byte facing=0;facing<4;facing++)for(int half=0;half<2;half++)
        {
            var w=PigChecks.Flat();var session=new GameSession("bed",new(w,"Bed",new(30,1,30),0,0));Point3 p=new(15,1,15),q=p+World.BedDirection(facing);
            Check(w.PlaceBed(p,facing,session.Player.Bounds),"Bed placement failed.");
            Check(session.Sounds.Count==1,"Bed placement must make exactly one sound.");session.Sounds.Clear();
            Check(w.BlockBoxes(p,boxes,true)==1 && boxes[0].Max.Y==1+9f/16,"Bed collision height wrong.");
            var builder=new ChunkMeshBuilder();builder.Build(w,w.GetChunk(p.X/16,p.Z/16));
            Rectangle top=TextureAtlas.Source(54);Check(builder.Vertices.AsSpan(0,builder.VertexCount).ToArray().Any(v=>v.Position.Y==1+9f/16 && v.TextureCoordinate.Y>top.Y/256f && v.TextureCoordinate.Y<(top.Y+16)/256f),"Bed top geometry/UVs missing.");
            var mining=new MiningController(1);Point3 target=half==0?p:q;
            Check(mining.Update(w,session.Items,new(target,default,1),true,1,session.Inventory),"Bed mining failed.");
            Check(w.GetBlock(p.X,p.Y,p.Z)==BlockType.Air && w.GetBlock(q.X,q.Y,q.Z)==BlockType.Air && session.Items.Entities.Sum(i=>i.Count)==1 && session.Items.Entities[0].Item==Items.FromBlock(BlockType.Bed),"Paired Bed duplicated/lost drops.");
            int hits=0,breaks=0;while(session.Sounds.TryDequeue(out var sound))
            {SoundKind kind=SoundCatalog.Groups[sound.Group].Kind;if(kind==SoundKind.Hit)hits++;if(kind==SoundKind.Break)breaks++;}
            Check(hits==1 && breaks==1,"Paired Bed emitted duplicate hit/break sounds.");
            Check(w.PlaceBed(p,facing,session.Player.Bounds),"Bed replacement failed.");w.SetBlock(p.X,p.Y-1,p.Z,BlockType.Air);
            Check(w.GetBlock(q.X,q.Y,q.Z)==BlockType.Air && session.Items.Entities.Sum(i=>i.Count)==2,"Support loss lost/duplicated Bed.");
        }
        var blocked=PigChecks.Flat();Point3 foot=new(20,1,20),head=foot+World.BedDirection(0);
        blocked.SetBlock(head.X,head.Y,head.Z,BlockType.Stone);Check(!blocked.PlaceBed(foot,0,new Player(new(40,1,40)).Bounds) && blocked.GetBlock(20,1,20)==BlockType.Air,"Partial obstructed Bed placement modified world.");
        blocked.SetBlock(head.X,head.Y,head.Z,BlockType.Air);Check(!blocked.PlaceBed(foot,0,new Player(new(20.5f,1,20.5f)).Bounds),"Bed placed through player.");
        var creative=new GameSession("creative",new(PigChecks.Flat(),"Creative",new(30,1,30),0,0));creative.ApplySettings(new(){GameMode=GameMode.Creative});
        creative.World.PlaceBed(foot,0,creative.Player.Bounds);creative.Mining.Update(creative.World,creative.Items,new(foot,default,1),true,0,creative.Inventory,true);
        Check(creative.Items.Entities.Count==0 && creative.World.Structures.Count==0,"Creative Bed produced loot/orphan state.");
        creative.World.PlaceBed(foot,0,creative.Player.Bounds);creative.World.Time.Restore(900);
        Check(SurvivalInteractions.Use(creative,new BlockHit(foot,default,1)) && creative.Sleep.IsSleeping && creative.World.Time.Daylight==0,"Bed interaction skipped the sleep transition.");
        creative.Sleep.Update(creative,BedSleepController.FadeSeconds);
        Check(!creative.Sleep.IsSleeping && creative.World.Time.Daylight==14,"Completed Bed transition did not skip to morning.");
        double morning=creative.World.Time.Seconds;Check(SurvivalInteractions.Use(creative,new BlockHit(foot,default,1)) && creative.World.Time.Seconds==morning,"Daytime Bed interaction skipped time.");
    }
    public static void Persistence()
    {
        var w=PigChecks.Flat();w.Time.Restore(873.125);w.SavedGameMode=GameMode.Creative;
        for(byte i=0;i<4;i++)Check(w.PlaceBed(new(30+i*4,1,30),i,new Player(new(50,1,50)).Bounds),"Bed save fixture failed.");
        Check(w.PlaceStructure(new(31,1,31),BlockType.Torch,0,new(0,-1,0),new Player(new(50,1,50)).Bounds),"Torch save fixture failed.");
        var save=new WorldSave(w,"Environment",new(50,1,50),0,0);byte[] before=CompressionChecks.RawHash(save);
        using var stream=new MemoryStream();WorldSerializer.Write(stream,save);stream.Position=0;var loaded=WorldSerializer.Read(stream);
        Check(loaded.World.Time.Seconds==873.125 && loaded.World.SavedGameMode==GameMode.Creative && before.AsSpan().SequenceEqual(CompressionChecks.RawHash(loaded)),"Environment/Bed state changed.");
        Check(loaded.World.Lighting.CachedChunks==0 && loaded.World.Lighting.Effective(new Point3(32,1,31))==13 && loaded.World.Lighting.Effective(new Point3(32,1,31))==w.Lighting.Effective(new Point3(32,1,31)),"Loaded lights are missing or stored redundantly.");
        var session=new GameSession("loaded",loaded);Check(session.Player.Creative,"Saved mode not restored.");
        // Build an actual v11 container by removing only the v12 environment record.
        var legacyWorld=PigChecks.Flat();legacyWorld.SetBlock(31,1,31,BlockType.Torch);
        var legacySave=new WorldSave(legacyWorld,"Legacy environment",new(50,1,50),0,0);
        using var legacyContainer=new MemoryStream();WorldSerializer.WriteCompressed(legacyContainer,legacySave,SaveCodec.Zstandard);
        byte[] bytes=legacyContainer.ToArray();int start=52+BitConverter.ToInt32(bytes,24)+48,at=start;
        while(BitConverter.ToUInt32(bytes,at)!=WorldSerializer.EnvironmentRecord)at+=56+BitConverter.ToInt32(bytes,at+20);
        Check(bytes[at+8]==0,"Environment corruption fixture requires stored scalar payload.");
        void RejectEnvironment(Action<byte[]> corrupt)
        {
            var bad=(byte[])bytes.Clone();corrupt(bad);
            SHA256.HashData(bad.AsSpan(at+56,BitConverter.ToInt32(bad,at+16))).CopyTo(bad.AsSpan(at+24,32));SHA256.HashData(bad.AsSpan(0,bad.Length-32)).CopyTo(bad.AsSpan(bad.Length-32));
            bool invalid=false;try{WorldSerializer.Read(new MemoryStream(bad));}catch(InvalidDataException){invalid=true;}Check(invalid,"Invalid environment state was accepted after repaired checksums.");
        }
        RejectEnvironment(b=>BitConverter.GetBytes(double.NaN).CopyTo(b,at+56));
        RejectEnvironment(b=>b[at+56+8]=3);RejectEnvironment(b=>b[at+56+9]=2);
        int length=56+BitConverter.ToInt32(bytes,at+20);byte[] v11=bytes[..at].Concat(bytes[(at+length)..]).ToArray();BitConverter.GetBytes(11).CopyTo(v11,4);
        v11=OvernightChecks.WithoutFeatures(v11);SHA256.HashData(v11.AsSpan(0,start-32)).CopyTo(v11.AsSpan(start-32,32));SHA256.HashData(v11.AsSpan(0,v11.Length-32)).CopyTo(v11.AsSpan(v11.Length-32));
        var old=WorldSerializer.Read(new MemoryStream(v11));Check(old.World.Time.Seconds==WorldTime.Morning && old.World.SavedGameMode==GameMode.Survival && old.World.SavedDifficulty==Difficulty.Normal && old.World.AllowCheats,"v11 default world-rule migration failed.");
        using(var resaved=new MemoryStream())
        {WorldSerializer.Write(resaved,old with{Name="Renamed legacy"});resaved.Position=0;Check(WorldSerializer.Read(resaved).World.SavedGameMode==GameMode.Survival,"Renaming an old world lost its migrated mode.");}
        var migratedSession=new GameSession("old",old);migratedSession.ApplySettings(new(){GameMode=GameMode.Creative});
        using(var played=new MemoryStream())
        {WorldSerializer.Write(played,migratedSession.Capture());played.Position=0;Check(WorldSerializer.Read(played).World.SavedGameMode==GameMode.Creative,"Migrated active mode failed to persist.");}
        using var raw=new MemoryStream();WorldSerializer.WriteLegacy(raw,legacySave);raw.Position=0;Check(WorldSerializer.Read(raw).World.Time.Seconds==WorldTime.Morning,"v10 load failed.");
        // Missing required environment cannot silently reset a modern world's time.
        BitConverter.GetBytes(12).CopyTo(v11,4);SHA256.HashData(v11.AsSpan(0,start-32)).CopyTo(v11.AsSpan(start-32,32));SHA256.HashData(v11.AsSpan(0,v11.Length-32)).CopyTo(v11.AsSpan(v11.Length-32));
        bool rejected=false;try{WorldSerializer.Read(new MemoryStream(v11));}catch(InvalidDataException){rejected=true;}Check(rejected,"v12 missing world time accepted.");
    }
    public static void SpawningAndSettings()
    {
        var w=new World(1,WorldSize.Small,false);for(int z=60;z<110;z++)for(int x=60;x<110;x++)w.SetGeneratedBlock(x,79,z,BlockType.Grass);
        var mobs=new HostilePopulation(w);Vector3 feet=new(80.5f,80,80.5f),player=new(110.5f,80,80.5f);
        Check(!mobs.Suitable(MobSpecies.Zombie,feet,player),"Daylight surface spawn accepted.");
        w.Weather.SetRain(new(80.5,80,80.5));
        Check(!mobs.Suitable(MobSpecies.Zombie,feet,player),"Daytime rain surface spawn accepted.");
        w.Time.Restore(800);
        Check(mobs.Suitable(MobSpecies.Zombie,feet,player),"Nighttime rain surface spawn rejected.");
        w.Weather.SetClear();
        Check(mobs.Suitable(MobSpecies.Zombie,feet,player),"Dark high-Y surface spawn rejected.");
        w.SetBlock(93,80,80,BlockType.Torch);Check(w.Lighting.Effective(feet)==1 && !mobs.Suitable(MobSpecies.Zombie,feet,player),"Light one allowed hostile spawn.");
        w.SetBlock(93,80,80,BlockType.Air);Check(mobs.Suitable(MobSpecies.Zombie,feet,player),"Light zero rejected after Torch removal.");
        w.SetGeneratedBlock(80,0,80,BlockType.Stone);
        Check(mobs.Suitable(MobSpecies.Zombie,new(80.5f,1,80.5f),new(110.5f,1,80.5f)),"Suitable dark ground at the lowest standing cell was rejected.");
        // Tall forest canopy (y=95..96 above ground y=79) must keep ground lit during daytime (clear and raining).
        w.Time.Restore(300);
        BlockType sycamoreLeaves=WoodContent.Family(WoodSpecies.Sycamore).Leaves;
        for(int z=65;z<=95;z++)for(int x=65;x<=95;x++)
        {
            w.SetBlock(x,95,z,BlockType.Leaves);
            w.SetBlock(x,96,z,sycamoreLeaves);
        }
        Check(Sky(w,80,80,80)>=10 && !mobs.Suitable(MobSpecies.Zombie,feet,player),"Tall canopy made daytime ground dark enough for hostile spawns.");
        w.Weather.SetRain(new(80.5,80,80.5));
        Check(Sky(w,80,80,80)>=10 && !mobs.Suitable(MobSpecies.Zombie,feet,player),"Tall canopy allowed daytime rain hostile spawns.");
        for(int z=60;z<110;z++)for(int x=60;x<110;x++)w.SetBlock(x,83,z,BlockType.Stone);
        Check(mobs.Suitable(MobSpecies.Zombie,feet,player),"Daytime enclosed dark structure spawn rejected during rain.");
        w.Weather.SetClear();
        Check(mobs.Suitable(MobSpecies.Zombie,feet,player),"Daytime enclosed dark structure spawn rejected.");
        var populated=new HostilePopulation(w,new[]{new MobState(MobSpecies.Zombie,feet,0,20)});populated.ApplySettings(new(){Difficulty=Difficulty.Peaceful});Check(populated.Entities.Count==0,"Peaceful failed immediate removal.");
        foreach(Point size in new[]{new Point(320,240),new(640,480),new(1280,720)})
        {
            var v=new Viewport(0,0,size.X,size.Y);
            Rectangle[][] screens={
                new[]{SettingsLayout.HubButton(v,0),SettingsLayout.HubButton(v,1),SettingsLayout.HubButton(v,2),SettingsLayout.HubButton(v,3),SettingsLayout.HubButton(v,4),SettingsLayout.HubButton(v,5)},
                new[]{SettingsLayout.RenderDistance(v),SettingsLayout.FieldOfView(v),SettingsLayout.Brightness(v),SettingsLayout.Slider(v),SettingsLayout.GraphicsQuality(v),SettingsLayout.SmoothLighting(v),SettingsLayout.Toggle(v),SettingsLayout.VSync(v),SettingsLayout.Bobbing(v),SettingsLayout.VideoBack(v)},
                new[]{SettingsLayout.Volume(v,0),SettingsLayout.Volume(v,4),SettingsLayout.Volume(v,1),SettingsLayout.Volume(v,2),SettingsLayout.Volume(v,3),SettingsLayout.SoundBack(v)},
                new[]{SettingsLayout.Sensitivity(v),SettingsLayout.Choice(v,0),SettingsLayout.Choice(v,1),SettingsLayout.GameplayBack(v)}
            };
            foreach(var controls in screens)
                for(int i=0;i<controls.Length;i++){Check(controls[i].Top>=30 && controls[i].Bottom<=v.Height && controls[i].Left>=0 && controls[i].Right<=v.Width,"Settings leaves viewport.");for(int j=0;j<i;j++)Check(!controls[i].Intersects(controls[j]),"Settings sub-menu overlaps.");}
        }
        Check(new GameSettings().GameMode==GameMode.Survival,"Default mode is not Survival.");
        string path=Path.Combine(AppContext.BaseDirectory,".lighting-settings-"+Guid.NewGuid().ToString("N")+".json");
        try{var store=new SettingsStore(path);store.Save(new(){Brightness=.85f,MasterVolume=.2f,FpsCap=240});var settings=store.Load();Check(settings.Brightness==.85f && settings.MasterVolume==.2f && settings.FpsCap==240,"New settings reset existing preferences.");}finally{if(File.Exists(path))File.Delete(path);}
    }
    public static void DaytimeSurfaceSpawnGuard()
    {
        // 1. Newly streamed / incomplete / dirty Infinite chunk lighting pages must never default to dark 0.
        string parent=Path.GetFullPath(AppContext.BaseDirectory);
        string root=Path.Combine(parent,".daytime-guard-"+Guid.NewGuid().ToString("N"));
        World inf=null;
        try
        {
            inf=World.OpenStreamed(173,root,loaded:2,render:0,simulation:0);
            inf.UpdateStreaming(new(0,0));
            var timer=Stopwatch.StartNew();
            while(!inf.TryGetChunkAt(0,0,out _))
            {
                if(inf.ChunkLifecycle.Error!=null)throw inf.ChunkLifecycle.Error;
                if(timer.Elapsed.TotalSeconds>20)throw new TimeoutException("Timed out waiting for chunk (0,0).");
                inf.UpdateStreaming(new(0,0));
                Thread.Sleep(1);
            }
            var infMobs=new HostilePopulation(inf);
            int sy0=inf.SurfaceY(8,8);
            Point3 surfCell=new(8,Math.Clamp(sy0+1,1,World.Height-2),8);
            Vector3 surfFeet=new(surfCell.X+.5f,surfCell.Y,surfCell.Z+.5f);
            Vector3 farPlayer=new(surfFeet.X+32,surfFeet.Y,surfFeet.Z);
            inf.Time.Restore(300);
            Check(!inf.Lighting.TryPacked(surfCell,out _),"Missing Infinite lighting page reported ready.");
            Check(!infMobs.Suitable(MobSpecies.Zombie,surfFeet,farPlayer),"Missing Infinite lighting page allowed hostile spawn.");

            // Accepting a worker page marked incomplete must remain unspawnable.
            byte[] darkPage=new byte[BlockLighting.PageSide*BlockLighting.PageSide*World.Height];
            inf.Lighting.AcceptPage(0,0,darkPage,complete:false);
            Check(!inf.Lighting.TryPacked(surfCell,out _),"Incomplete Infinite lighting page reported ready.");
            Check(!infMobs.Suitable(MobSpecies.Zombie,surfFeet,farPlayer),"Incomplete Infinite lighting page allowed hostile spawn.");

            // Wait for full loaded=2 ring (-2..2) so (0,0) has all 9 halo neighbors while corner (2,2) lacks (3,2).
            while(true)
            {
                bool allReady=true;
                for(long cz=-2;cz<=2;cz++)for(long cx=-2;cx<=2;cx++)
                    if(!inf.TryGetChunkAt(cx*16,cz*16,out _)){allReady=false;break;}
                if(allReady)break;
                if(inf.ChunkLifecycle.Error!=null)throw inf.ChunkLifecycle.Error;
                if(timer.Elapsed.TotalSeconds>30)throw new TimeoutException("Timed out waiting for streamed Infinite window.");
                inf.UpdateStreaming(new(0,0));
                Thread.Sleep(1);
            }
            // Corner chunk (2,2) snapshot misses neighbor (3,2): HasMissingNeighbors must keep its light unspawnable.
            Chunk corner=inf.GetChunk(2,2);
            var cornerSnap=inf.MeshSnapshot(corner,false);
            Check(cornerSnap.HasMissingNeighbors,"Corner chunk snapshot unexpectedly had full neighbor halo.");
            byte[] cornerLight=cornerSnap.Lighting.GetPage(0,0).Data;
            cornerSnap.Lighting.ReleaseWorkerScratch();
            inf.Lighting.AcceptPage(2,2,cornerLight,complete:!cornerSnap.HasMissingNeighbors);
            Point3 cornerCell=new(corner.OriginX+8,Math.Clamp(inf.SurfaceY(corner.OriginX+8,corner.OriginZ+8)+1,1,World.Height-2),corner.OriginZ+8);
            Vector3 cornerFeet=new(cornerCell.X+.5f,cornerCell.Y,cornerCell.Z+.5f);
            Check(!inf.Lighting.TryPacked(cornerCell,out _),"Worker light page with missing halo reported ready.");
            Check(!infMobs.Suitable(MobSpecies.Zombie,cornerFeet,new(cornerFeet.X-32,cornerFeet.Y,cornerFeet.Z)),"Worker light page with missing halo allowed hostile spawn.");

            // Build complete lighting for chunk (0,0), then test dirty invalidation, daytime surface, rain, night, and cave.
            int prepSteps=0;
            while(!inf.Lighting.PreparePage(0,0,5000))Check(++prepSteps<200,"PreparePage failed to finish chunk (0,0).");
            Check(inf.Lighting.TryPacked(surfCell,out byte surfPacked) && (surfPacked>>4)>0,"Complete daytime Infinite surface had zero skylight.");
            Check(!infMobs.Suitable(MobSpecies.Zombie,surfFeet,farPlayer),"Complete daytime Infinite surface allowed spawn.");
            inf.Weather.SetRain(new(surfFeet.X,surfFeet.Y,surfFeet.Z));
            Check(!infMobs.Suitable(MobSpecies.Zombie,surfFeet,farPlayer),"Complete daytime rainy Infinite surface allowed spawn.");
            inf.Time.Restore(800);
            Check(infMobs.Suitable(MobSpecies.Zombie,surfFeet,farPlayer),"Nighttime Infinite surface spawn rejected.");
            inf.Weather.SetClear();
            inf.Time.Restore(300);

            // Dirty invalidation must immediately block spawning until re-prepared.
            inf.Lighting.Invalidate(surfCell);
            Check(!inf.Lighting.TryPacked(surfCell,out _),"Dirty Infinite lighting page reported ready.");
            Check(!infMobs.Suitable(MobSpecies.Zombie,surfFeet,farPlayer),"Dirty Infinite lighting page allowed spawn.");

            // Underground dark cave inside chunk (0,0) must still spawn during daytime.
            for(int z=4;z<=11;z++)for(int x=4;x<=11;x++)
            {
                inf.SetBlock(x,19,z,BlockType.Stone);
                for(int y=20;y<=22;y++)inf.SetBlock(x,y,z,BlockType.Air);
                for(int y=23;y<=26;y++)inf.SetBlock(x,y,z,BlockType.Stone);
            }
            prepSteps=0;
            while(!inf.Lighting.PreparePage(0,0,5000))Check(++prepSteps<200,"PreparePage failed after carving cave.");
            Vector3 caveFeet=new(8.5f,20,8.5f);
            Vector3 cavePlayer=new(40.5f,20,8.5f);
            Check(infMobs.Suitable(MobSpecies.Zombie,caveFeet,cavePlayer),"Daytime enclosed cave in Infinite world rejected spawn.");
            Check(!infMobs.Suitable(MobSpecies.Zombie,surfFeet,farPlayer),"Daytime surface above Infinite cave allowed spawn.");
        }
        finally
        {
            inf?.ChunkLifecycle?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            if(Path.GetDirectoryName(Path.GetFullPath(root))==Path.TrimEndingDirectorySeparator(parent) && Directory.Exists(root))
                Directory.Delete(root,true);
        }

        // 2. Dense overlapping multi-layer forests (Sycamore/Willow/Spruce/Fir) & shallow overhangs during daytime.
        var w=new World(173,WorldSize.Small,false);
        for(int z=20;z<160;z++)for(int x=20;x<160;x++)w.SetGeneratedBlock(x,60,z,BlockType.Grass);
        BlockType sycamoreLeaves=WoodContent.Family(WoodSpecies.Sycamore).Leaves;
        BlockType sycamoreLog=WoodContent.Family(WoodSpecies.Sycamore).Log;
        BlockType willowLeaves=WoodContent.Family(WoodSpecies.Willow).Leaves;
        BlockType willowLog=WoodContent.Family(WoodSpecies.Willow).Log;
        BlockType spruceLeaves=WoodContent.Family(WoodSpecies.Spruce).Leaves;
        BlockType firLeaves=WoodContent.Family(WoodSpecies.Fir).Leaves;
        BlockType[] canopyLeaves={sycamoreLeaves,willowLeaves,spruceLeaves,firLeaves};
        for(int z=60;z<=99;z++)for(int x=60;x<=99;x++)
        {
            for(int y=64;y<=79;y++)
                w.SetGeneratedBlock(x,y,z,canopyLeaves[(y+x+z)&3]);
            // Dense hanging willow curtains & opaque horizontal log branches to push sky light to 0.
            if((x%3==0 && z%3==0) || (x>=72 && x<=88 && z>=72 && z<=88 && yEven(x,z)))
                w.SetGeneratedBlock(x,63,z,willowLeaves);
            if(x>=72 && x<=88 && z>=72 && z<=88)
            {
                w.SetGeneratedBlock(x,64,z,sycamoreLog);
                w.SetGeneratedBlock(x,65,z,willowLog);
                if(x==72 || x==88) for(int y=61;y<=64;y++) w.SetGeneratedBlock(x,y,z,sycamoreLog);
            }
        }
        static bool yEven(int x,int z)=>((x+z)&1)==0;
        // Shallow 2-block-wide stone overhang surrounded by dense canopy.
        for(int z=70;z<=73;z++)for(int x=70;x<=71;x++)w.SetGeneratedBlock(x,63,z,BlockType.Stone);

        var mobs=new HostilePopulation(w);
        var arrows=new Projectiles(w);
        int zeroSkyUnderForest=0;
        double[] dayTimes={300,620};
        foreach(double time in dayTimes)
        {
            w.Time.Restore(time);
            Check(w.Time.SunlightLevel>0,$"Expected daytime sunlight at t={time}.");
            foreach(bool rain in new[]{false,true})
            {
                if(rain)w.Weather.SetRain(new(80.5,61,80.5));else w.Weather.SetClear();
                for(int z=65;z<=94;z++)for(int x=65;x<=94;x++)
                {
                    if(w.IsSolid(x,61,z))continue;
                    if(time==300 && !rain && Sky(w,x,61,z)==0)zeroSkyUnderForest++;
                    Vector3 f=new(x+.5f,61,z+.5f);
                    Check(!mobs.Suitable(MobSpecies.Zombie,f,new(x+30.5f,61,z+.5f)),
                        $"Forest/overhang allowed daytime spawn at ({x},61,{z}), t={time}, rain={rain}, sky={Sky(w,x,61,z)}.");
                }
            }
        }
        Check(zeroSkyUnderForest>0,"Dense forest fixture did not produce any sky==0 floor cells to stress geometric cover guard.");
        // Verify Update spawns 0 mobs under dense forest during daytime (clear & rain).
        var forestPlayer=new Player(new(115.5f,61,80.5f)){Settings=new(){GameMode=GameMode.Creative}};
        w.Time.Restore(300);w.Weather.SetClear();
        for(int i=0;i<20;i++)mobs.Update(4.01f,forestPlayer,arrows);
        w.Weather.SetRain(new(80.5,61,80.5));
        for(int i=0;i<20;i++)mobs.Update(4.01f,forestPlayer,arrows);
        Check(mobs.Entities.Count==0,$"Daytime forest/surface spawned {mobs.Entities.Count} hostiles.");

        // 3. True enclosed dark stone rooms (normal & cornerless) and underground cave during daytime.
        void BuildStoneRoom(int ox,int oz,bool corners)
        {
            for(int z=oz;z<=oz+4;z++)for(int x=ox;x<=ox+4;x++)
            {
                w.SetBlock(x,60,z,BlockType.Stone);
                w.SetBlock(x,64,z,BlockType.Stone);
                bool isEdge=x==ox || x==ox+4 || z==oz || z==oz+4;
                bool isCorner=(x==ox || x==ox+4) && (z==oz || z==oz+4);
                for(int y=61;y<=63;y++)
                    w.SetBlock(x,y,z,isEdge && (corners || !isCorner)?BlockType.Stone:BlockType.Air);
            }
        }
        BuildStoneRoom(130,60,corners:true);
        BuildStoneRoom(130,75,corners:false);
        for(int z=90;z<=100;z++)for(int x=125;x<=135;x++)
        {
            w.SetBlock(x,19,z,BlockType.Stone);
            for(int y=20;y<=22;y++)w.SetBlock(x,y,z,BlockType.Air);
            for(int y=23;y<=50;y++)w.SetBlock(x,y,z,BlockType.Stone);
        }
        Vector3[] indoorSpots={new(132.5f,61,62.5f),new(132.5f,61,77.5f),new(130.5f,20,95.5f)};
        foreach(double time in dayTimes)
        {
            w.Time.Restore(time);
            foreach(bool rain in new[]{false,true})
            {
                if(rain)w.Weather.SetRain(new(132.5,61,62.5));else w.Weather.SetClear();
                foreach(var spot in indoorSpots)
                    Check(mobs.Suitable(MobSpecies.Zombie,spot,new(spot.X-30,spot.Y,spot.Z)),
                        $"Daytime enclosed dark room/cave rejected spawn at {spot}, t={time}, rain={rain}.");
            }
        }

        // Verify daytime Update spawns inside an underground cave chamber covering the full spawn annulus.
        var caveWorld=new World(173,WorldSize.Small,false);
        for(int z=15;z<=145;z++)for(int x=15;x<=145;x++)
        {
            caveWorld.SetGeneratedBlock(x,19,z,BlockType.Stone);
            for(int y=23;y<=50;y++)caveWorld.SetGeneratedBlock(x,y,z,BlockType.Stone);
        }
        caveWorld.Time.Restore(300);
        var caveMobs=new HostilePopulation(caveWorld);
        var caveHostPlayer=new Player(new(80.5f,20,80.5f)){Settings=new(){GameMode=GameMode.Creative}};
        caveMobs.Update(5.01f,caveHostPlayer,new Projectiles(caveWorld));
        Check(caveMobs.Entities.Count>=1 && caveMobs.Entities[0].Position.Y==20,"Daytime Update failed to spawn inside underground cave.");

        // 4. Nighttime surface spawning (clear & rain) still works normally on open grass and under dense forest.
        w.Time.Restore(800);
        Vector3 openGrass=new(40.5f,61,40.5f);
        Vector3 forestFloor=new(80.5f,61,80.5f);
        foreach(bool rain in new[]{false,true})
        {
            if(rain)w.Weather.SetRain(new(80.5,61,80.5));else w.Weather.SetClear();
            Check(mobs.Suitable(MobSpecies.Zombie,openGrass,new(70.5f,61,40.5f)),$"Nighttime open grass spawn rejected (rain={rain}).");
            Check(mobs.Suitable(MobSpecies.Zombie,forestFloor,new(110.5f,61,80.5f)),$"Nighttime forest floor spawn rejected (rain={rain}).");
        }
        w.Weather.SetClear();
        var nightMobs=new HostilePopulation(w);
        nightMobs.Update(5.01f,new Player(new(80.5f,61,80.5f)){Settings=new(){GameMode=GameMode.Creative}},new Projectiles(w));
        Check(nightMobs.Entities.Count>=1,"Nighttime surface Update failed to spawn hostiles.");

        // 5. Sheltered cave hostiles must not wander up sloped cave ramps into daytime sunlight,
        // while still being allowed to exit at night.
        var slopeWorld=new World(173,WorldSize.Small,false);
        for(int z=20;z<=80;z++)for(int x=20;x<=80;x++)
        {
            for(int y=59;y<=65;y++)slopeWorld.SetGeneratedBlock(x,y,z,y==65?BlockType.Grass:BlockType.Stone);
        }
        // Carve a dark cave pocket at x=30..52, z=48..52, y=60..62 with a 1-block-step ramp east to x=58.
        for(int z=48;z<=52;z++)
        {
            for(int x=30;x<=52;x++)for(int y=60;y<=62;y++)slopeWorld.SetGeneratedBlock(x,y,z,BlockType.Air);
            // Ramp rising from y=60 at x=52 -> y=66 (sunlit surface) at x=58.
            for(int step=1;step<=6;step++)
            {
                int rx=52+step;
                int floorY=60+step;
                for(int y=floorY;y<=65;y++)slopeWorld.SetGeneratedBlock(rx,y,z,BlockType.Air);
            }
        }
        slopeWorld.Time.Restore(300);
        var slopePop=new HostilePopulation(slopeWorld,new[]
        {
            new MobState(MobSpecies.Skeleton,new(44.5f,60,50.5f),-MathHelper.PiOver2,20),
            new MobState(MobSpecies.Zombie,new(45.5f,60,49.5f),-MathHelper.PiOver2,20)
        });
        foreach(var mob in slopePop.Entities)
        {
            Point3 startCell=slopeWorld.GlobalCell(mob.Position);
            Check(Sky(slopeWorld,(int)startCell.X,startCell.Y,(int)startCell.Z)<8,
                $"Slope test fixture must start {mob.Species} inside dark cave, got sky={Sky(slopeWorld,(int)startCell.X,startCell.Y,(int)startCell.Z)} at {startCell}.");
        }
        var slopePlayer=new Player(new(45.5f,66,50.5f)){Settings=new(){GameMode=GameMode.Creative}};
        var slopeArrows=new Projectiles(slopeWorld);
        for(int i=0;i<2400;i++)
        {
            slopePop.Update(1f/120,slopePlayer,slopeArrows);
            foreach(var mob in slopePop.Entities)
            {
                Point3 mc=slopeWorld.GlobalCell(mob.Position);
                Check(Sky(slopeWorld,(int)mc.X,mc.Y,(int)mc.Z)<8 && slopeWorld.SurfaceY(mc.X,mc.Z)>mc.Y,
                    $"Idle {mob.Species} wandered out of cave into daytime sunlight at {mc} (sky={Sky(slopeWorld,(int)mc.X,mc.Y,(int)mc.Z)}, surfY={slopeWorld.SurfaceY(mc.X,mc.Z)}).");
            }
        }
        // Verify direct cave-mouth direction is blocked by daytime avoidance, and allowed at night.
        var mouthMob=new PassiveMob(new(MobSpecies.Skeleton,new(52.5f,60,50.5f),-MathHelper.PiOver2,20),1);
        slopeWorld.Time.Restore(300);
        Check(!mouthMob.IsDirectionSafe(slopeWorld,Vector3.UnitX,1.5f,allowDeepWater:false,avoidDaylight:true),
            "Daytime avoidDaylight allowed stepping up cave ramp toward sunlight.");
        Check(mouthMob.IsDirectionSafe(slopeWorld,Vector3.UnitX,1.5f,allowDeepWater:false,avoidDaylight:false),
            "Nighttime (avoidDaylight=false) blocked stepping out of cave mouth.");
    }
    public static int Run()
    {int fail=0;foreach(var test in All)try{test.Check();Console.WriteLine("PASS: "+test.Name);}catch(Exception e){fail++;Console.Error.WriteLine("FAIL: "+test.Name+": "+e);}Console.WriteLine($"{All.Length-fail}/{All.Length} lighting checks passed.");return fail==0?0:1;}
    public static void OverlappingTreesAndLowLogs()
    {
        BlockType willowLog=WoodContent.Family(WoodSpecies.Willow).Log;
        BlockType willowLeaves=WoodContent.Family(WoodSpecies.Willow).Leaves;
        BlockType oakLog=WoodContent.Family(WoodSpecies.Oak).Log;
        BlockType oakLeaves=WoodContent.Family(WoodSpecies.Oak).Leaves;

        // 1. Finite world: overlapping Willow/Oak canopies (y=64..69) and low horizontal log beam (y=63)
        // crossing chunk border x=15..16 over open grass (y=60, air at y=61..62).
        var fw=new World(173,WorldSize.Small,false);
        for(int z=0;z<64;z++)for(int x=0;x<64;x++)
        {
            fw.SetGeneratedBlock(x,59,z,BlockType.Stone);
            fw.SetGeneratedBlock(x,60,z,BlockType.Grass);
        }
        for(int z=13;z<=18;z++)for(int x=12;x<=19;x++)
            for(int y=64;y<=69;y++)
                fw.SetGeneratedBlock(x,y,z,((x+y+z)&1)==0?willowLeaves:oakLeaves);
        for(int x=14;x<=17;x++)
            fw.SetGeneratedBlock(x,63,15,x<=15?willowLog:oakLog);
        fw.Time.Restore(50.0);

        for(int z=13;z<=18;z++)for(int x=12;x<=19;x++)for(int y=61;y<=62;y++)
        {
            int sky=Sky(fw,x,y,z);
            int renderLight=fw.Lighting.ForRendering(new Vector3(x+.5f,y+.5f,z+.5f));
            int renderSky=fw.Lighting.PackedForRendering(new Vector3(x+.5f,y+.5f,z+.5f))>>4;
            Check(sky>=10,$"Finite tree air cell ({x},{y},{z}) had skyLight={sky} (<10).");
            Check(renderLight>=10 && renderSky>=10,$"Finite tree render light ({x},{y},{z}) was light={renderLight}, sky={renderSky} (<10).");
        }
        // Opaque log cell adjacent to sunlit air must not return pitch-black 0 for hands/mobs.
        Check(fw.Lighting.ForRendering(new Vector3(15.5f,63.5f,15.5f))>=10,
            "Finite opaque log cell adjacent to sunlit air returned <10 for rendering.");

        // 2. HostilePopulation.Suitable & Update must reject all daytime tree-shaded surface cells.
        var fwMobs=new HostilePopulation(fw);
        var fwArrows=new Projectiles(fw);
        foreach(var species in new[]{MobSpecies.Zombie,MobSpecies.Skeleton,MobSpecies.Spider})
        {
            for(int z=13;z<=18;z++)for(int x=12;x<=19;x++)
                Check(!fwMobs.Suitable(species,new(x+.5f,61,z+.5f),new(x+30.5f,61,z+.5f)),
                    $"Daytime {species} allowed to spawn under overlapping trees/log at ({x},61,{z}).");
        }
        var fwPlayer=new Player(new(46.5f,61,15.5f)){Settings=new(){GameMode=GameMode.Creative}};
        for(int i=0;i<20;i++)fwMobs.Update(4.01f,fwPlayer,fwArrows);
        Check(fwMobs.Entities.Count==0,$"Daytime Update spawned {fwMobs.Entities.Count} surface hostiles under trees.");

        // 3. Cave mouth opening onto tree-shaded grass (SurfaceY > y) must be treated as daylit by avoidDaylight.
        for(int z=14;z<=16;z++)
        {
            for(int x=25;x<=35;x++)
            {
                fw.SetGeneratedBlock(x,64,z,BlockType.Stone);
                fw.SetGeneratedBlock(x,65,z,BlockType.Stone);
            }
            for(int y=61;y<=63;y++)
            {
                fw.SetGeneratedBlock(25,y,z,BlockType.Stone);
                fw.SetGeneratedBlock(z==15?35:35,y,z,BlockType.Air);
            }
        }
        for(int z=13;z<=17;z++)for(int x=36;x<=39;x++)
        {
            fw.SetGeneratedBlock(x,64,z,willowLeaves);
            fw.SetGeneratedBlock(x,65,z,oakLeaves);
        }
        fw.SetGeneratedBlock(36,63,15,willowLog);
        fw.Lighting.FlushChanges();
        var mouthMob=new PassiveMob(new(MobSpecies.Skeleton,new(35.5f,61,15.5f),-MathHelper.PiOver2,20),1);
        Check(!mouthMob.IsDirectionSafe(fw,Vector3.UnitX,1.5f,allowDeepWater:false,avoidDaylight:true),
            "Daytime avoidDaylight allowed cave hostile to step onto tree-shaded grass where SurfaceY > y.");

        // 4. Infinite world: streamed MeshSnapshot + AcceptPage, uncached fallback, opaque log edge, LRU, and AttachChunk.
        var inf=World.OpenRemote(173,render:4);
        inf.Time.Restore(50.0);
        for(int cz=-1;cz<=2;cz++)for(int cx=-1;cx<=2;cx++)
        {
            var storage=new MDSM.ContentModel.PaletteChunk();
            for(int z=0;z<16;z++)for(int x=0;x<16;x++)
            {
                storage[(59*16+z)*16+x]=MDSM.ContentModel.BlockStates.Default(BlockType.Stone);
                storage[(60*16+z)*16+x]=MDSM.ContentModel.BlockStates.Default(BlockType.Grass);
            }
            inf.ApplyRemoteChunk(new(cx,cz),storage);
        }
        // Build overlapping canopy & low cross-border log in chunks (0,0) and (1,0), plus a lighter canopy in (0,1).
        for(int z=13;z<=18;z++)for(int x=12;x<=19;x++)
            for(int y=64;y<=69;y++)
                inf.SetBlock(x,y,z,((x+y+z)&1)==0?willowLeaves:oakLeaves);
        for(int x=14;x<=17;x++)
            inf.SetBlock(x,63,15,x<=15?willowLog:oakLog);
        // Lighter 2-layer canopy + low log in (0,1) for uncached FallbackSkyLevel check.
        for(int z=20;z<=24;z++)for(int x=6;x<=10;x++)
            for(int y=64;y<=65;y++)
                inf.SetBlock(x,y,z,oakLeaves);
        inf.SetBlock(8,63,22,oakLog);
        // Enclosed stone cave in (0,1) at y=20..22 under stone roof y=23..26.
        for(int z=20;z<=26;z++)for(int x=5;x<=11;x++)
        {
            inf.SetBlock(x,19,z,BlockType.Stone);
            for(int y=23;y<=26;y++)inf.SetBlock(x,y,z,BlockType.Stone);
            bool wall=x==5||x==11||z==20||z==26;
            for(int y=20;y<=22;y++)inf.SetBlock(x,y,z,wall?BlockType.Stone:BlockType.Air);
        }

        // Uncached fallback BEFORE AcceptPage: tree-shaded grass stays >= 10 while enclosed stone cave is 0.
        Check(inf.Lighting.ForRendering(new Vector3(8.5f,61.5f,22.5f))>=10,
            "Uncached Infinite ForRendering fallback under tree canopy+log returned <10.");
        Check(inf.Lighting.ForRendering(new Vector3(8.5f,63.5f,22.5f))>=10,
            "Uncached Infinite ForRendering fallback on opaque log adjacent to sunlit air returned <10.");
        Check(inf.Lighting.ForRendering(new Vector3(8.5f,21.5f,23.5f))==0,
            "Uncached Infinite ForRendering fallback inside enclosed stone cave returned >0.");

        // Streamed MeshSnapshot + AcceptPage for (0,0), (1,0), (0,1) and (1,1).
        foreach(var (cx,cz) in new[]{(0L,0L),(1L,0L),(0L,1L),(1L,1L)})
        {
            var snap=inf.MeshSnapshot(inf.GetChunk(cx,cz),false);
            try
            {
                byte[] data=snap.Lighting.GetPage(0,0).Data;
                inf.Lighting.AcceptPage(cx,cz,data,!snap.HasMissingNeighbors);
            }
            finally{snap.Lighting.ReleaseWorkerScratch();}
        }
        for(int z=13;z<=18;z++)for(int x=12;x<=19;x++)for(int y=61;y<=62;y++)
        {
            Check(inf.Lighting.TryPacked(new(x,y,z),out byte p) && (p>>4)>=10,
                $"Streamed Infinite tree air cell ({x},{y},{z}) had skyLight={(p>>4)} (<10).");
            Check(inf.Lighting.ForRendering(new Vector3(x+.5f,y+.5f,z+.5f))>=10,
                $"Streamed Infinite ForRendering ({x},{y},{z}) returned <10.");
        }
        Check(inf.Lighting.ForRendering(new Vector3(15.5f,63.5f,15.5f))>=10,
            "Cached Infinite opaque log cell adjacent to sunlit air returned <10.");

        // LRU protection: interleaved ForRendering on (0,0) must keep it cached across >MaximumCachedChunks evictions.
        byte[] dummyPage=new byte[BlockLighting.PageLength];
        for(int i=0;i<BlockLighting.MaximumCachedChunks+32;i++)
        {
            inf.Lighting.AcceptPage(100+i,0,dummyPage,true);
            if((i&15)==0)Check(inf.Lighting.ForRendering(new Vector3(15.5f,61.5f,15.5f))>=10,"Active tree chunk lost light during LRU pressure.");
        }
        Check(inf.Lighting.HasPage(0,0),"Active chunk (0,0) was evicted despite repeated ForRendering access.");
        Check(inf.Lighting.ForRendering(new Vector3(15.5f,61.5f,15.5f))>=10,"Active chunk (0,0) dropped below sky 10 after LRU pressure.");

        // AttachChunk must NOT resurrect roofless surface Spider/Skeleton under trees during daytime,
        // while keeping cave Skeletons (stone roof above) in daytime and surface hostiles at night.
        var infMobs=new HostilePopulation(inf);
        LocatedMob[] savedDay={
            new(new MobState(MobSpecies.Spider,Vector3.Zero,0,MobDefinitions.Get(MobSpecies.Spider).MaximumHealth),new(15.5,61,15.5)),
            new(new MobState(MobSpecies.Skeleton,Vector3.Zero,0,MobDefinitions.Get(MobSpecies.Skeleton).MaximumHealth),new(14.5,61,15.5)),
            new(new MobState(MobSpecies.Skeleton,Vector3.Zero,0,MobDefinitions.Get(MobSpecies.Skeleton).MaximumHealth),new(8.5,20,23.5))
        };
        inf.Time.Restore(50.0);
        infMobs.AttachChunk(savedDay);
        Check(infMobs.Entities.Count==1 && infMobs.Entities[0].Species==MobSpecies.Skeleton && Math.Abs(infMobs.Entities[0].Position.Y-20)<0.01f,
            $"Daytime AttachChunk resurrected wrong hostiles: count={infMobs.Entities.Count}.");

        var nightMobs=new HostilePopulation(inf);
        inf.Time.Restore(800.0);
        nightMobs.AttachChunk(savedDay);
        Check(nightMobs.Entities.Count==3,
            $"Nighttime AttachChunk failed to restore all saved hostiles: count={nightMobs.Entities.Count}.");
    }
    public static void Budgets()
    {
        var cache=new World(173,WorldSize.Infinite,false).Lighting;
        byte[] packed=new byte[Chunk.BlockCount];
        cache.AcceptPage(0,0,packed);
        var original=cache.GetPage(0,0);
        for(int i=1;i<BlockLighting.MaximumCachedChunks+32;i++)cache.AcceptPage(i,0,packed);
        Check(ReferenceEquals(original,cache.GetPage(BlockLighting.MaximumCachedChunks,0)),"Evicted light-page storage was allocated again rather than recycled.");
        Check(cache.CachedChunks==BlockLighting.MaximumCachedChunks && cache.CachedBytes<64*1048576L,"Light cache scales with world dimensions.");

        var w=PigChecks.Flat();w.Time.Restore(900);w.SetBlock(1,5,1,BlockType.Torch);
        Check(Block(w,2,5,1)==13,"Cache fixture failed.");
        w.SetBlock(1,5,1,BlockType.Air);Check(Block(w,2,5,1)==0,"Invalidated page reconstructed stale source.");
        int[] revisions=w.Chunks.ToArray().Select(c=>c.Revision).ToArray();w.SetBlock(31,50,31,BlockType.Stone);
        Check(w.Chunks.ToArray().Where((c,i)=>c.Revision!=revisions[i]).Count()<=9,"Local edit invalidated the entire world.");
        var p=new Point3(2,5,1);w.Lighting.Effective(p);int pages=w.Lighting.BuiltPages;
        long allocated=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<10000;i++){w.Time.Advance(1d/120);w.Lighting.Effective(p);}
        Check(GC.GetAllocatedBytesForCurrentThread()==allocated && w.Lighting.BuiltPages==pages,"Idle lighting/time queries allocate or rebuild each tick.");
    }
    public static int Performance(WorldSize size)
    {
        var watch=Stopwatch.StartNew();var w=World.CreateNew(173,size);double generation=watch.Elapsed.TotalSeconds;long allocated=GC.GetAllocatedBytesForCurrentThread();watch.Restart();
        int cx=w.ChunksX/2,cz=w.ChunksZ/2;
        for(int z=cz-4;z<cz+4;z++)for(int x=cx-4;x<cx+4;x++)w.Lighting.GetPage(x,z);
        double initial=watch.Elapsed.TotalMilliseconds;int built=w.Lighting.BuiltPages;watch.Restart();
        for(int i=0;i<120000;i++)w.Time.Advance(1d/120);
        Check(w.Lighting.BuiltPages==built,"Time change rebuilt lighting.");
        double clock=watch.Elapsed.TotalMilliseconds;watch.Restart();var torch=new Point3(w.Width/2,w.SurfaceY(w.Width/2,w.Depth/2)+1,w.Depth/2);w.SetBlock(torch.X,torch.Y,torch.Z,BlockType.Torch);
        int changed=w.Lighting.Effective(torch);for(int z=cz-1;z<=cz+1;z++)for(int x=cx-1;x<=cx+1;x++)w.Lighting.GetPage(x,z);
        Console.WriteLine($"LIGHTING {size}: generation={generation:F2}s; 64 light pages={initial:F2}ms; local Torch relight={watch.Elapsed.TotalMilliseconds:F2}ms; 1000s clock={clock:F2}ms; cache={w.Lighting.CachedChunks} pages/{w.Lighting.CachedBytes/1048576d:F2}MiB; incremental allocations={(GC.GetAllocatedBytesForCurrentThread()-allocated)/1048576d:F2}MiB; process WS={Process.GetCurrentProcess().WorkingSet64/1048576d:F1}MiB; emitted={changed}.");return 0;
    }
}
