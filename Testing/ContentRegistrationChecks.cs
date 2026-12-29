using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using MDSM.ContentModel;
using MDSM.Worlds;

namespace MDSM.Testing;

internal static class ContentRegistrationChecks
{
    internal static void Run()
    {
        void C(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        void Bad(Action operation){try{operation();}catch(ArgumentException){return;}throw new Exception("Invalid registration accepted.");}
        Bad(()=>new ContentKey("Stone"));Bad(()=>new ContentKey("mdsm:Stone"));Bad(()=>new ContentKey("mdsm::stone"));
        var a=new ContentRegistryBuilder<int>();var b=new ContentRegistryBuilder<int>();
        for(int i=0;i<70000;i++)a.Add(new("test:entry_"+i),i);
        for(int i=69999;i>=0;i--)b.Add(new("test:entry_"+i),i);
        var ra=a.Build();var rb=b.Build();
        C(ra.Count==70000&&ra.Fingerprint==rb.Fingerprint,"Large registries depend on insertion order.");
        for(int i=0;i<70000;i+=137){var key=new ContentKey("test:entry_"+i);C(ra.Resolve(key)==rb.Resolve(key)&&ra.Get(ra.Resolve(key))==i,"Registry roundtrip.");}
        C(!ra.TryResolve(new("test:missing"),out _),"Unknown key resolved.");
        C(BuiltInContent.Blocks.Count==242&&BuiltInContent.Items.Count==LegacyContentNames.Items.Length,"Legacy manifest missing content.");
        C(BuiltInContent.BlockKey(BlockType.CopperBlock)==new ContentKey("mdsm:copper_block"),"Persistent block name changed.");
        C(BuiltInContent.ItemKey(MDSM.Inventories.Items.FromBlock(BlockType.CopperBlock))==new ContentKey("mdsm:copper_block"),"Independent item identity changed.");
        var properties=new[]{new KeyValuePair<string,string>("color","red"),new KeyValuePair<string,string>("orientation","north")};
        var first=new RegisteredBlockState(new("mdsm:wool"),properties);
        Array.Reverse(properties);var second=new RegisteredBlockState(new("mdsm:wool"),properties);
        C(first.Equals(second)&&first.GetHashCode()==second.GetHashCode(),"Property order changes state identity.");
        for(int color=0;color<16;color++)C(BuiltInContent.Migrate(BlockType.WhiteWool,new(default,(byte)color,false,new(0,-1,0))).Properties["color"]==DyePalette.Name((DyeColor)color).ToLowerInvariant().Replace(' ','_'),"Legacy wool migration lost color.");
        var section=new PaletteSection(70000);C(section.PackedBytes==0,"Uniform section allocates cell storage.");
        for(int i=0;i<PaletteSection.CellCount;i++)section[i]=100000+i;
        for(int i=0;i<PaletteSection.CellCount;i++)C(section[i]==100000+i,"Palette growth corrupted cells.");
        var clone=section.Clone();section[0]=70000;C(clone[0]==100000,"Palette snapshot shares mutable storage.");
        for(int i=0;i<PaletteSection.CellCount;i++)section[i]=90000;
        section.Compact();C(section.PackedBytes==0&&section.PaletteCount==1,"Palette fails to reclaim stale entries.");
        var random=new Random(173);var expected=new int[4096];Array.Fill(expected,90000);
        for(int i=0;i<30000;i++){int cell=random.Next(4096),value=random.Next(100000);section[cell]=value;expected[cell]=value;}
        for(int i=0;i<4096;i++)C(section[i]==expected[i],"Palette churn loses state.");
        var states=new List<RegisteredBlockState>();var ids=new Dictionary<RegisteredBlockState,int>();
        int Intern(RegisteredBlockState state){if(!ids.TryGetValue(state,out int id)){id=states.Count;states.Add(state);ids.Add(state,id);}return id;}
        var unknown=new RegisteredBlockState(new("future:unknown_block"),new[]{new KeyValuePair<string,string>("shape","stairs")});
        var saved=new PaletteSection(Intern(first));saved[4095]=Intern(unknown);
        using var stream=new MemoryStream();RegisteredPaletteCodec.Write(stream,saved,id=>states[id]);
        stream.Position=0;var restored=RegisteredPaletteCodec.Read(stream,Intern);
        C(states[restored[0]].Equals(first)&&states[restored[4095]].Equals(unknown),"Unknown registered state was lost.");
        stream.Position=0;var aliases=RegisteredPaletteCodec.Read(stream,_=>42).Clone();
        C(aliases[0]==42&&aliases[4095]==42,"Normalized palette aliases cannot be cloned.");
        byte[] encoded=stream.ToArray();for(int n=0;n<encoded.Length;n+=Math.Max(1,encoded.Length/19)){
            try{RegisteredPaletteCodec.Read(new MemoryStream(encoded,0,n),Intern);throw new Exception("Truncated palette accepted.");}catch(InvalidDataException){}
        }
        var atlas=new AtlasLayout();int p=atlas.AddPage(1024,512),q=atlas.AddPage(64,64);
        atlas.Add(new("mdsm:test"),p,new(1008,496,16,16));atlas.Add(new("mdsm:alias"),p,new(1008,496,16,16));atlas.Add(new("mdsm:other"),q,new(0,0,16,16));
        var region=atlas.Resolve(new("mdsm:test"));C(region==atlas.Resolve(new("mdsm:alias"))&&Microsoft.Xna.Framework.Vector2.Distance(region.Uv(1,1),new Microsoft.Xna.Framework.Vector2((1024f-TextureRegion.EdgeInset)/1024,(512f-TextureRegion.EdgeInset)/512))<1e-6f&&atlas.Resolve(new("mdsm:other")).Page==q,"Paged atlas coordinates/alias.");
        Bad(()=>atlas.Add(new("mdsm:bad"),p,new(1020,0,16,16)));
        var terrainPage2=TextureRegistries.Terrain.GetPage(TextureRegistries.TerrainPage2Index);
        C(TextureRegistries.Terrain.PageCount>=2 && terrainPage2.Key==new ContentKey("mdsm:terrain-2") && terrainPage2.Asset=="Blocks/terrain-2" && terrainPage2.Width==256 && terrainPage2.Height==256,"Terrain page 2 metadata mismatch.");
        for(int i=0;i<256;i++)
        {
            int handle=TextureRegistries.TerrainPage2FirstTile+i;
            C(TextureRegistries.Terrain.Resolve(new(i<46?"mdsm:terrain-2/slot_"+i:"mdsm:terrain-2/unused_"+i))==handle,"Unexpected terrain-2 handle.");
            var r=TextureRegistries.Terrain.Region(handle);
            var expectedRect=new Microsoft.Xna.Framework.Rectangle(i%16*16,i/16*16,16,16);
            C(r.Page==TextureRegistries.TerrainPage2Index && r.Pixels==expectedRect && r.Width==256 && r.Height==256,"Terrain page 2 region mismatch.");
            C(MDSM.Rendering.TextureAtlas.Source(handle)==expectedRect,"TextureAtlas.Source mismatch for terrain-2.");
            var uv0=MDSM.Rendering.TextureAtlas.Uv(handle,0,0);
            var uv1=MDSM.Rendering.TextureAtlas.Uv(handle,1,1);
            C(Microsoft.Xna.Framework.Vector2.Distance(uv0,r.Uv(0,0))<1e-6f && Microsoft.Xna.Framework.Vector2.Distance(uv1,r.Uv(1,1))<1e-6f,"TextureAtlas.Uv mismatch for terrain-2.");
        }
        var bytes=new byte[PaletteChunk.CellCount];for(int i=0;i<bytes.Length;i++)bytes[i]=(byte)(i/256<50?3:i/256<64?2:0);
        var chunk=PaletteChunk.FromLegacy(bytes);C(chunk.ToLegacy().AsSpan().SequenceEqual(bytes),"Legacy palette conversion changed cells.");
        chunk[32767]=100000;C(chunk[32767]==100000,"Chunk truncates state handles.");
        try{chunk.ToLegacy();throw new Exception("Legacy adapter truncated wide handle.");}catch(OverflowException){}
        chunk[32767]=0;chunk.Compact();
        long checksum=0;var watch=Stopwatch.StartNew();for(int i=0;i<2000000;i++)checksum+=bytes[i&32767];double byteMs=watch.Elapsed.TotalMilliseconds;
        watch.Restart();for(int i=0;i<2000000;i++)checksum+=chunk[i&32767];double paletteMs=watch.Elapsed.TotalMilliseconds;
        Console.WriteLine($"Content storage sample: raw cells={bytes.Length} B, packed cells={chunk.PackedBytes} B (excludes palette objects); 2M reads raw={byteMs:F2} ms palette={paletteMs:F2} ms; checksum={checksum}.");
        byte[] terrain=new MDSM.Worlds.Streaming.BetaDensityGenerator(173).Generate(new(0,0));
        var retained=new PaletteChunk[100];long heapBefore=GC.GetTotalMemory(true);
        for(int i=0;i<retained.Length;i++)retained[i]=PaletteChunk.FromLegacy(terrain);
        long heapAfter=GC.GetTotalMemory(true);
        Console.WriteLine($"Generated terrain storage sample: 100 raw payloads={100L*terrain.Length} B; measured retained palette heap delta={heapAfter-heapBefore} B including palette objects, packed payload per chunk={retained[0].PackedBytes} B. Heap delta is diagnostic, not a threshold.");
        GC.KeepAlive(retained);GC.KeepAlive(terrain);
        Console.WriteLine("PASS: 70,000 registrations, canonical states, unknown-state codec, palette widening/churn/snapshots, legacy migration and paged texture addressing.");
    }
}
