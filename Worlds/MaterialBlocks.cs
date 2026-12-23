using MDSM.Audio;
using MDSM.ContentModel;
using MDSM.Gameplay;
using MDSM.Inventories;
namespace MDSM.Worlds;

public static class MaterialBlocks
{
    static MaterialBlocks(){System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);}
    public static BlockType Iron {get;private set;}
    public static BlockType Coal {get;private set;}
    public static BlockType Diamond {get;private set;}
    internal static void Register()
    {
        var entries=new[]{("iron_block",ToolTier.Stone),("coal_block",ToolTier.Wood),("diamond_block",ToolTier.Iron)};
        for(int i=0;i<entries.Length;i++){
            var (name,tier)=entries[i];
            TextureRegistries.Terrain.Alias(new("mdsm:block/"+name+"/side"),142+i);
            var b=RuntimeContent.RegisterBlock(new("mdsm:"+name),new(name.Replace('_',' ').ToUpperInvariant(),true,true,BlockShape.Cube,142+i,MiningSeconds:5),
                traits:new(Mining:new(MiningCategory.Mineral,5,tier),Sound:name=="iron_block"?SoundMaterial.Metal:SoundMaterial.Stone));
            RuntimeContent.RegisterItem(new("mdsm:"+name),new(name.Replace('_',' ').ToUpperInvariant(),Category:CreativeCategory.BuildingBlocks),b);
            if(i==0)Iron=b;else if(i==1)Coal=b;else Diamond=b;
        }
    }
}
