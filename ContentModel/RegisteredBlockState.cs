using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace MDSM.ContentModel;

/// <summary>Immutable static properties; inventories and simulation timers do not belong here.</summary>
public sealed class RegisteredBlockState : IEquatable<RegisteredBlockState>
{
    public ContentKey Block {get;}
    public IReadOnlyDictionary<string,string> Properties {get;}
    private readonly string _canonical;
    public RegisteredBlockState(ContentKey block,IEnumerable<KeyValuePair<string,string>> properties=null)
    {
        if(block.Value==null)throw new ArgumentException("Uninitialized block key.");
        Block=block;var values=new SortedDictionary<string,string>(StringComparer.Ordinal);
        foreach(var p in properties??Array.Empty<KeyValuePair<string,string>>())
        {
            Validate(p.Key);Validate(p.Value);values.Add(p.Key,p.Value);
        }
        Properties=new ReadOnlyDictionary<string,string>(values);
        _canonical=block.Value+"["+string.Join(',',values.Select(p=>p.Key+"="+p.Value))+"]";
    }
    private static void Validate(string value)
    {
        if(string.IsNullOrEmpty(value)||value.Any(c=>!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' or '.')))
            throw new ArgumentException("Invalid block-state property.");
    }
    public bool Equals(RegisteredBlockState other)=>other!=null&&_canonical==other._canonical;
    public override bool Equals(object obj)=>obj is RegisteredBlockState state&&Equals(state);
    public override int GetHashCode()=>StringComparer.Ordinal.GetHashCode(_canonical);
    public override string ToString()=>_canonical;
}
