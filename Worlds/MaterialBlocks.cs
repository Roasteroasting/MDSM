using MDSM.ContentModel;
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
        var names=new[]{"iron_block","coal_block","diamond_block"};
        for(int i=0;i<names.Length;i++){
            TextureRegistries.Terrain.Alias(new("mdsm:block/"+names[i]+"/side"),142+i);
            var b=RuntimeContent.RegisterBlock(new("mdsm:"+names[i]),new(names[i].Replace('_',' ').ToUpperInvariant(),true,true,BlockShape.Cube,142+i,MiningSeconds:5));
            RuntimeContent.RegisterItem(new("mdsm:"+names[i]),new(names[i].Replace('_',' ').ToUpperInvariant()),b);
            if(i==0)Iron=b;else if(i==1)Coal=b;else Diamond=b;
        }
    }
}
