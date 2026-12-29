using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Worlds;

// One registered block per shape; colors/pose are static state, never extra block IDs.
public static class GlassConstruction
{
    static GlassConstruction(){System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);}
    private static readonly string[] ColorNames=new[]{"clear"}.Concat(Enum.GetValues<DyeColor>().Select(c=>DyePalette.Name(c).ToLowerInvariant().Replace(' ','_'))).ToArray();
    public static BlockType Door {get;private set;}
    public static BlockType Trapdoor {get;private set;}
    public static BlockType Railing {get;private set;}
    public static ItemId Cutter {get;private set;}
    private static readonly Dictionary<ItemId,(BlockType Block,int Color)> Products=new();
    private static readonly Dictionary<(BlockType,int),ItemId> ItemsByState=new();
    public static bool Shape(BlockType b)=>Blocks.Get(b).Shape is BlockShape.GlassDoor or BlockShape.GlassTrapdoor or BlockShape.GlassRailing;
    public static bool Fragile(BlockType b)=>Blocks.GlassCube(b)||Blocks.GlassPane(b)||GlassProcessing.IsGlass(b)||Shape(b);
    internal static void Register()
    {
        var colors=ColorNames;
        foreach(var (name,shape) in new[]{("glass_door",BlockShape.GlassDoor),("glass_trapdoor",BlockShape.GlassTrapdoor),("glass_railing",BlockShape.GlassRailing)})
        {
            var schema=new BlockStateSchema(new[]{("color","clear",colors),("facing","north",new[]{"north","east","south","west"}),("open","false",new[]{"false","true"}),("half","bottom",new[]{"bottom","top"}),("hinge","left",new[]{"left","right"})});
            TextureRegistries.Terrain.Alias(new("mdsm:block/"+name+"/side"),18);
            var block=RuntimeContent.RegisterBlock(new("mdsm:"+name),new(name.Replace('_',' ').ToUpperInvariant(),true,false,shape,18,MiningSeconds:.45f),schema);
            if(shape==BlockShape.GlassDoor)Door=block;else if(shape==BlockShape.GlassTrapdoor)Trapdoor=block;else Railing=block;
            for(int c=0;c<colors.Length;c++){
                string key=(c==0?"":colors[c]+"_stained_")+name;
                var item=RuntimeContent.RegisterItem(new("mdsm:"+key),new(key.Replace('_',' ').ToUpperInvariant(),Category:c>0?CreativeCategory.ColoredBlocks:CreativeCategory.BuildingBlocks),block);
                Products[item]=(block,c);ItemsByState[(block,c)]=item;
            }
        }
        TextureRegistries.Items.Alias(new("mdsm:item/glass_cutter"),109);
        Cutter=RuntimeContent.RegisterItem(new("mdsm:glass_cutter"),new("GLASS CUTTER",1,ToolKind.GlassCutter,Durability:256,Sprite:109,HeatTier:HeatTier.Iron));
    }
    public static bool Product(ItemId item,out BlockType block,out int color){if(Products.TryGetValue(item,out var p)){block=p.Block;color=p.Color;return true;}block=default;color=0;return false;}
    public static ItemId Item(BlockType block,int color)=>ItemsByState[(block,color)];
    public static int Color(World w,Point3 p){var state=w.BlockState(p);if(!state.Properties.TryGetValue("color",out var s)||s=="clear")return 0;return Math.Max(0,Array.IndexOf(ColorNames,s));}
    public static Color Tint(int color)=>color==0?Microsoft.Xna.Framework.Color.White:DyePalette.GlassTint(color-1);
    internal static Point3 Partner(World w,Point3 p)=>p+new Point3(0,w.BlockState(p).Properties.TryGetValue("half",out var half)&&half=="top"?-1:1,0);
    internal static RegisteredBlockState State(BlockType block,int color,int facing,bool open=false,bool upper=false,bool hinge=false)
        =>new(RuntimeContent.Key(block),new Dictionary<string,string>{{"color",color==0?"clear":DyePalette.Name((DyeColor)(color-1)).ToLowerInvariant().Replace(' ','_')},{"facing",new[]{"north","east","south","west"}[facing&3]},{"open",open?"true":"false"},{"half",upper?"top":"bottom"},{"hinge",hinge?"right":"left"}});
}

public sealed partial class World
{
    internal bool PlaceGlass(Point3 p,BlockType block,int color,int facing,BoundingBox player,Point3? support=null,bool upper=false)
    {
        bool door=block==GlassConstruction.Door;var up=p+new Point3(0,1,0);
        if(!Contains(p.X,p.Y,p.Z)||door&&!Contains(up.X,up.Y,up.Z)||color<0||color>16)return false;
        if(!IsLoaded(p)||!Blocks.ReplaceableBySolid(GetBlock(p.X,p.Y,p.Z))||door&&(!IsLoaded(up)||!Blocks.ReplaceableBySolid(GetBlock(up.X,up.Y,up.Z))||!SupportsVoxelTop(p+new Point3(0,-1,0))))return false;
        var bounds=new BoundingBox(LocalPosition(p),LocalPosition(p)+new Vector3(1,door?2:1,1));
        if(Overlaps(bounds,player)||MobOverlaps(bounds))return false;
        if(block==GlassConstruction.Railing){Span<BoundingBox> neighbors=stackalloc BoundingBox[9];foreach(var direction in Adjacent){if(direction.Y!=0)continue;var n=p+direction;if(GetBlock(n.X,n.Y,n.Z)!=block)continue;int parts=GlassBoxes(n,block,neighbors,true,changedNeighbor:p,replacement:block);for(int i=0;i<parts;i++)if(Overlaps(neighbors[i],player)||MobOverlaps(neighbors[i]))return false;}}
        upper=!door&&(upper||support.HasValue&&support.Value.Y>0);
        if((block==GlassConstruction.Trapdoor||WoodenTrapdoors.Is(block))&&support is Point3 mount&&mount.Y==0)facing=mount.X<0?3:mount.X>0?1:mount.Z<0?0:2;
        bool hinge=((facing&1)==0?player.Min.X-(p.X-OriginX):player.Min.Z-(p.Z-OriginZ))<.5f;
        if(!SetBlock(p.X,p.Y,p.Z,block))return false;
        SetBlockState(p,GlassConstruction.State(block,color,facing,upper:upper,hinge:hinge));
        if(door){SetBlock(up.X,up.Y,up.Z,block);SetBlockState(up,GlassConstruction.State(block,color,facing,upper:true,hinge:hinge));}
        DirtyDetail(p);return true;
    }
    internal bool ToggleGlass(Point3 p)
    {
        var b=GetBlock(p.X,p.Y,p.Z);if(b!=GlassConstruction.Door&&b!=GlassConstruction.Trapdoor&&!WoodenTrapdoors.Is(b))return false;
        var state=BlockState(p);var values=state.Properties.ToDictionary(x=>x.Key,x=>x.Value);values["open"]=values["open"]=="true"?"false":"true";
        SetBlockState(p,new(state.Block,values));
        if(b==GlassConstruction.Door){var other=GlassConstruction.Partner(this,p);if(GetBlock(other.X,other.Y,other.Z)==b){var v=BlockState(other).Properties.ToDictionary(x=>x.Key,x=>x.Value);v["open"]=values["open"];SetBlockState(other,new(state.Block,v));DirtyDetail(other);}}
        Shelters.Invalidate(MDSM.Worlds.Streaming.ChunkAddress.At(p.X,p.Z));
        bool isGlass=b==GlassConstruction.Door||b==GlassConstruction.Trapdoor;
        bool open=values["open"]=="true";
        Sounds?.At(isGlass?(open?MDSM.Audio.SoundKind.GlassDoorOpen:MDSM.Audio.SoundKind.GlassDoorClose):(open?MDSM.Audio.SoundKind.DoorOpen:MDSM.Audio.SoundKind.DoorClose),Center(p));
        DirtyDetail(p);return true;
    }
    internal int GlassBoxes(Point3 p,BlockType block,Span<BoundingBox> boxes,bool collision,StructureState? proposed=null,Point3? changedNeighbor=null,BlockType replacement=BlockType.Air)
    {
        var o=LocalPosition(p);var state=proposed??Structure(p);int f=state.Facing&3;bool open=state.Open;
        if(block==GlassConstruction.Railing){
            float h=collision?1.5f:.875f;int n=0;bool x=false,z=false;
            foreach(var d in Adjacent){if(d.Y!=0)continue;
                var np=p+d;var neighbor=changedNeighbor==np?replacement:GetBlock(np.X,np.Y,np.Z);if(neighbor!=block&&!Blocks.IsOpaque(neighbor))continue;
                if(d.X!=0){x=true;boxes[n++]=new(o+new Vector3(d.X<0?0:.5f,0,.46875f),o+new Vector3(d.X<0?.5f:1,h,.53125f));}
                else{z=true;boxes[n++]=new(o+new Vector3(.46875f,0,d.Z<0?0:.5f),o+new Vector3(.53125f,h,d.Z<0?.5f:1));}
            }
            if(!x&&!z)boxes[n++]=new(o+new Vector3(0,0,.46875f),o+new Vector3(1,h,.53125f));return n;
        }
        if((block==GlassConstruction.Trapdoor||WoodenTrapdoors.Is(block))&&!open){bool upper=BlockState(p).Properties.TryGetValue("half",out var half)&&half=="top";boxes[0]=new(o+new Vector3(0,upper?.875f:0,0),o+new Vector3(1,upper?1:.125f,1));return 1;}
        bool right=BlockState(p).Properties.TryGetValue("hinge",out var hinge)&&hinge=="right";
        if(open&&block==GlassConstruction.Door)f=(f+(right?1:3))&3;
        boxes[0]=f switch{0=>new(o,o+new Vector3(1,1,.125f)),1=>new(o+new Vector3(.875f,0,0),o+Vector3.One),2=>new(o+new Vector3(0,0,.875f),o+Vector3.One),_=>new(o,o+new Vector3(.125f,1,1))};return 1;
    }
}
