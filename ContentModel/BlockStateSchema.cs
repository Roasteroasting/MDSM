using System;
using System.Collections.Generic;
using System.Linq;

namespace MDSM.ContentModel;

/// <summary>Property domains with defaults; combinations are interned only as needed.</summary>
public sealed class BlockStateSchema
{
    private readonly Dictionary<string,HashSet<string>> _domains=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> _defaults=new(StringComparer.Ordinal);
    public BlockStateSchema(IEnumerable<(string Name,string Default,string[] Values)> properties)
    {
        foreach(var p in properties)
        {
            if(p.Values==null||p.Values.Length==0||!p.Values.Contains(p.Default,StringComparer.Ordinal))throw new ArgumentException("Property default must belong to its domain.");
            foreach(string value in p.Values)_=new RegisteredBlockState(new("mdsm:validation"),new[]{new KeyValuePair<string,string>(p.Name,value)});
            _domains.Add(p.Name,new(p.Values,StringComparer.Ordinal));_defaults.Add(p.Name,p.Default);
        }
    }
    internal RegisteredBlockState Normalize(RegisteredBlockState state)
    {
        var values=state.Properties.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        foreach(var domain in _domains)
        {
            if(!values.TryGetValue(domain.Key,out string value))values.Add(domain.Key,_defaults[domain.Key]);
            else if(!domain.Value.Contains(value))throw new ArgumentException("Invalid value for block-state property "+domain.Key);
        }
        return new(state.Block,values);
    }
}
