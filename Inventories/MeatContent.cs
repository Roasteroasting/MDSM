using System;
using MDSM.ContentModel;
using MDSM.Entities;
using MDSM.Worlds;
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
    public static bool Raw(ItemId item)=>item==RawBeef||item==RawChicken||item==RawMutton||WildlifeContent.IsWildlifeRawMeat(item);
    public static bool Cooked(ItemId item)=>item==Steak||item==CookedChicken||item==CookedMutton||WildlifeContent.IsWildlifeCookedMeat(item);
    public static int Healing(ItemId item)=>Raw(item)||Cooked(item)?Items.Get(item).FoodHealing:0;
    public static ItemId Drop(MobSpecies species)=>species switch{MobSpecies.Cow=>RawBeef,MobSpecies.Chicken=>RawChicken,MobSpecies.Sheep=>RawMutton,MobSpecies.Deer=>WildlifeContent.RawVenison,MobSpecies.GrizzlyBear=>WildlifeContent.RawBearMeat,MobSpecies.MountainGoat=>WildlifeContent.RawChevon,MobSpecies.MarshFrog=>WildlifeContent.RawFrogLegs,MobSpecies.Rabbit=>WildlifeContent.RawRabbit,MobSpecies.Pheasant=>WildlifeContent.RawPheasant,MobSpecies.Turkey=>WildlifeContent.RawTurkey,_=>default};
    internal static void Register()
    {
        ItemId Add(string key,string name,int sprite,int healing){TextureRegistries.Items.Alias(new("mdsm:item/"+key),sprite);return RuntimeContent.RegisterItem(new("mdsm:"+key),new(name,StackLimit:1,Sprite:sprite,Category:CreativeCategory.Food,FoodHealing:healing));}
        RawBeef=Add("raw_beef","RAW BEEF",125,2);Steak=Add("steak","STEAK",126,8);
        RawChicken=Add("raw_chicken","RAW CHICKEN",127,2);CookedChicken=Add("cooked_chicken","COOKED CHICKEN",128,6);
        RawMutton=Add("raw_mutton","RAW MUTTON",129,2);CookedMutton=Add("cooked_mutton","COOKED MUTTON",130,6);
    }
}
