using System;
using MDSM.ContentModel;
using MDSM.Entities;
namespace MDSM.Inventories;

public static class MeatContent
{
    static MeatContent(){System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(RuntimeContent).TypeHandle);}
    public static ItemId RawBeef {get;private set;}
    public static ItemId Steak {get;private set;}
    public static ItemId RawChicken {get;private set;}
    public static ItemId CookedChicken {get;private set;}
    public static ItemId RawMutton {get;private set;}
    public static ItemId CookedMutton {get;private set;}
    public static bool Raw(ItemId item)=>item==RawBeef||item==RawChicken||item==RawMutton;
    public static bool Cooked(ItemId item)=>item==Steak||item==CookedChicken||item==CookedMutton;
    public static int Healing(ItemId item)=>Raw(item)?2:item==Steak?8:Cooked(item)?6:0;
    public static ItemId Drop(MobSpecies species)=>species switch{MobSpecies.Cow=>RawBeef,MobSpecies.Chicken=>RawChicken,MobSpecies.Sheep=>RawMutton,_=>default};
    internal static void Register()
    {
        ItemId Add(string key,string name,int sprite){TextureRegistries.Items.Alias(new("mdsm:item/"+key),sprite);return RuntimeContent.RegisterItem(new("mdsm:"+key),new(name,StackLimit:1,Sprite:sprite));}
        RawBeef=Add("raw_beef","RAW BEEF",125);Steak=Add("steak","STEAK",126);
        RawChicken=Add("raw_chicken","RAW CHICKEN",127);CookedChicken=Add("cooked_chicken","COOKED CHICKEN",128);
        RawMutton=Add("raw_mutton","RAW MUTTON",129);CookedMutton=Add("cooked_mutton","COOKED MUTTON",130);
    }
}
