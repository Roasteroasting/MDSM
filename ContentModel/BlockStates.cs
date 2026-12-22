using System;
using System.Collections.Generic;
using System.Linq;
using MDSM.Worlds;

namespace MDSM.ContentModel;

/// <summary>Interned immutable static states. Chunk cells contain these handles.</summary>
public static class BlockStates
{
    public sealed record Entry(RegisteredBlockState State,BlockType Type,byte Facing,bool Open,Point3 Support,int Color);
    private static readonly object Gate=new();
    private static readonly Dictionary<RegisteredBlockState,int> Handles=new();
    private static readonly Dictionary<BlockType,int> Defaults=new();
    private static Entry[][] _pages=Array.Empty<Entry[]>();
    private static int _count;
    static BlockStates()
    {
        // Byte-era chunk imports retain these default handles, not their on-disk semantics.
        for(int i=0;i<242;i++)
        {
            var type=(BlockType)i;var state=BuiltInContent.Migrate(type,new(default,0,false,new(0,-1,0)));
            int handle=Add(Create(state,type));Defaults.Add(type,handle);
        }
    }
    private static int Add(Entry entry)
    {
        int handle=_count++;
        if(handle/1024>=_pages.Length){var pages=new Entry[_pages.Length+1][];Array.Copy(_pages,pages,_pages.Length);pages[^1]=new Entry[1024];System.Threading.Volatile.Write(ref _pages,pages);}
        _pages[handle/1024][handle%1024]=entry;Handles.TryAdd(entry.State,handle);return handle;
    }
    public static Entry Get(int handle)
    {
        var pages=System.Threading.Volatile.Read(ref _pages);
        if(handle<0||handle/1024>=pages.Length||pages[handle/1024][handle%1024] is not Entry entry)throw new ArgumentOutOfRangeException(nameof(handle));
        return entry;
    }
    public static int Default(BlockType type)
    {
        if((uint)type<242)return (int)type;
        if(!Blocks.IsDefined(type))throw new ArgumentException("Undefined block handle.",nameof(type));
        lock(Gate){if(Defaults.TryGetValue(type,out int handle))return handle;handle=Intern(BuiltInContent.Migrate(type,new(default,0,false,new(0,-1,0))));Defaults.Add(type,handle);return handle;}
    }
    public static int Intern(RegisteredBlockState state)
    {
        lock(Gate)
        {
            // Migrate legacy mdsm:grass into the unified mdsm:dirt[grass=true] state.
            if(state.Block.Value=="mdsm:grass")
            {
                var migrated=state.Properties.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
                migrated["grass"]="true";
                state=new(new("mdsm:dirt"),migrated);
            }
            var type=RuntimeContent.ResolveBlock(state.Block);
            if(type==BlockType.Dirt)
            {
                if(!state.Properties.TryGetValue("grass",out var grassValue))
                {
                    var normalized=state.Properties.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
                    normalized["grass"]="false";
                    state=new(state.Block,normalized);
                    grassValue="false";
                }
                if(grassValue is not ("true" or "false"))throw new ArgumentException("Invalid grass state.");
                if(grassValue=="true")type=BlockType.Grass;
            }
            state=RuntimeContent.Normalize(type,state);
            if(Handles.TryGetValue(state,out int handle))return handle;
            int color=(type is BlockType.Glass or BlockType.GlassPane||GlassProcessing.IsGlass(type))&&state.Properties.TryGetValue("color",out var tint)?Color(tint):-1;
            if(type==BlockType.Glass&&color>=0)type=DyePalette.Glass((DyeColor)color);
            else if(type==BlockType.GlassPane&&color>=0)type=DyePalette.Glass((DyeColor)color,true);
            else if(GlassProcessing.IsGlass(type)&&color>=0)type=(BlockType)((int)type+color+1);
            return Add(Create(state,type));
        }
    }
    private static int Color(string value)
    {
        for(int i=0;i<16;i++)if(DyePalette.Name((DyeColor)i).ToLowerInvariant().Replace(' ','_')==value)return i;
        if(value=="clear")return -1;
        throw new ArgumentException("Unknown built-in color.");
    }
    private static Entry Create(RegisteredBlockState state,BlockType type)
    {
        var p=state.Properties;int facing=0,color=0;bool open=false;Point3 support=new(0,-1,0);
        if(RuntimeContent.IsMissing(type))return new(state,type,0,false,support,0);
        if(p.TryGetValue("facing",out var f))facing=f switch{"north"=>0,"east"=>1,"south"=>2,"west"=>3,_=>throw new ArgumentException("Invalid facing.")};
        if(p.TryGetValue("axis",out var axis))facing=axis switch{"y"=>0,"x"=>1,"z"=>2,_=>throw new ArgumentException("Invalid log axis.")};
        if(p.TryGetValue("half",out var half))facing|=half switch{"bottom"=>0,"top"=>4,_=>throw new ArgumentException("Invalid shape half.")};
        if(p.TryGetValue("hinge",out var hinge))facing|=hinge switch{"left"=>0,"right"=>4,_=>throw new ArgumentException("Invalid hinge.")};
        if(p.TryGetValue("rotation_extra",out var extra))facing|=extra=="true"?8:extra=="false"?0:throw new ArgumentException("Invalid rotation.");
        if(p.TryGetValue("open",out var enabled))open=enabled=="true"?true:enabled=="false"?false:throw new ArgumentException("Invalid open state.");
        if(p.ContainsKey("support_x"))support=new(long.Parse(p["support_x"],System.Globalization.CultureInfo.InvariantCulture),int.Parse(p["support_y"],System.Globalization.CultureInfo.InvariantCulture),long.Parse(p["support_z"],System.Globalization.CultureInfo.InvariantCulture));
        if(p.TryGetValue("color",out var tint)&&(WoolMaterials.Block(type)||type==StoneMaterials.Concrete))color=tint=="undyed"?-1:Color(tint);
        return new(state,type,(byte)facing,open,support,color);
    }
    internal static int WithGeometry(int current,StructureState legacy)
    {
        var prior=Get(current);var translated=BuiltInContent.Migrate(prior.Type,legacy);
        var properties=prior.State.Properties.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        foreach(var pair in translated.Properties)properties[pair.Key]=pair.Value;
        return Intern(new(translated.Block,properties));
    }
}
