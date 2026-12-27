using System;
using System.Collections.Generic;
using MDSM.Entities;
using MDSM.Gameplay;
using MDSM.Inventories;

namespace MDSM.Input;

internal static class CommandCompletion
{
    // Completion is an input-time operation, never a simulation/update scan.
    public static string[] Candidates(string text,int caret,out int start,out int end)
    {
        caret=Math.Clamp(caret,0,text.Length);start=caret;end=caret;
        bool inQuotes=false;
        int tokenStart=0;
        for(int i=0;i<caret;i++)
        {
            char c=text[i];
            if(inQuotes)
            {
                if(c=='\\'&&i+1<caret&&text[i+1] is '"' or '\\'){i++;continue;}
                if(c=='"')inQuotes=false;
            }
            else if(char.IsWhiteSpace(c))tokenStart=i+1;
            else if(c=='"')inQuotes=true;
        }
        start=tokenStart;
        if(inQuotes)
        {
            while(end<text.Length)
            {
                char c=text[end];
                if(c=='\\'&&end+1<text.Length&&text[end+1] is '"' or '\\'){end+=2;continue;}
                if(c=='"'){end++;break;}
                end++;
            }
        }
        else while(end<text.Length&&!char.IsWhiteSpace(text[end]))end++;
        string prefix=text[start..caret];
        if(prefix.StartsWith('"'))prefix=prefix[1..];
        string beforeText=text[..start];
        if(!WorldCommands.TryTokenize(beforeText,out string[] before,out _))before=beforeText.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        var options=new List<string>();
        if(before.Length==0)options.AddRange(new[]{"/give","/spawn","/kill","/time","/weather","/season","/gamemode","/help","/locate","/tp","/precision","/fullbright","/gottadigfast","/noclip","/gottagofast","/fill","/chunkborders","/op","/deop"});
        else switch(before[0].ToLowerInvariant())
        {
            case "/precision":if(before.Length==1)options.AddRange(new[]{"modern","legacy"});break;
            case "/fullbright":
            case "/gottadigfast":
            case "/noclip":
            case "/chunkborders":
                if(before.Length==1)options.AddRange(new[]{"on","off"});break;
            case "/gottagofast":
                if(before.Length==1)options.AddRange(new[]{"default","0.5","1","2","5","10"});break;
            case "/fill":
                if(before.Length>=1&&before.Length<=6)options.Add("~");
                else if(before.Length==7)
                {
                    options.AddRange(new[]{"air","water","lava","stone","bedrock","snow_block"});
                    foreach(var item in Items.Obtainable)
                        if(Items.TryGetBlock(item,out _))options.Add(WorldCommands.Key(Items.Name(item)));
                }
                break;
            case "/locate":
                if(before.Length==1)options.AddRange(new[]{"biome","structure"});
                else if(before.Length==2 && before[1].Equals("biome",StringComparison.OrdinalIgnoreCase))options.AddRange(MDSM.Worlds.Climate.BiomeKeys);
                else if(before.Length==2 && before[1].Equals("structure",StringComparison.OrdinalIgnoreCase))options.AddRange(MDSM.Worlds.Generation.Structures.StructureRegistry.LocateStructureKeys);
                break;
            case "/tp":if(before.Length==1)options.AddRange(new[]{"@p","@s","@a"});if(before.Length>=1&&before.Length<=(before.Length>1&&before[1] is "@p" or "@s" or "@a"?4:3))options.Add("~");break;
            case "/give":
                if(before.Length==1)options.AddRange(new[]{"@p","@s","@a"});
                else if(before.Length==2)foreach(var item in Items.Obtainable)options.Add(WorldCommands.Key(Items.Name(item)));
                break;
            case "/spawn": if(before.Length==1)foreach(var species in Enum.GetValues<MobSpecies>())options.Add(species.ToString().ToLowerInvariant());break;
            case "/kill":
                if(before.Length==1)options.AddRange(new[]{"@p","@s","@a","@e"});
                else if(before.Length==2 && before[1].Equals("@e",StringComparison.OrdinalIgnoreCase))
                {options.AddRange(new[]{"type=mob","type=passive","type=hostile","type=player","type=item","type=arrow","type=snowball","type=falling_block","type=tnt","type=boat"});foreach(var species in Enum.GetValues<MobSpecies>())options.Add("type="+species.ToString().ToLowerInvariant());}
                break;
            case "/time":
                if(before.Length==1)options.AddRange(new[]{"set","query"});
                else if(before.Length==2 && before[1].Equals("set",StringComparison.OrdinalIgnoreCase))options.AddRange(new[]{"sunrise","day","noon","sunset","night","midnight"});break;
            case "/weather":if(before.Length==1)options.AddRange(new[]{"clear","rain"});break;
            case "/season":if(before.Length==1)options.AddRange(new[]{"spring","summer","autumn","winter","auto"});break;
            case "/gamemode":
                if(before.Length==1)options.AddRange(new[]{"survival","creative"});
                else if(before.Length==2)options.AddRange(new[]{"@p","@s","@a"});
                break;
            case "/help":if(before.Length==1)options.AddRange(new[]{"give","spawn","kill","time","weather","season","gamemode","locate","tp","precision","fullbright","gottadigfast","noclip","gottagofast","fill","chunkborders","op","deop","items","mobs"});break;
        }
        options.RemoveAll(s=>!s.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));options.Sort(StringComparer.Ordinal);return options.ToArray();
    }
}
