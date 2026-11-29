using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MDSM.ContentModel;

/// <summary>Build once, then publish immutable lookup tables to workers.</summary>
public sealed class ContentRegistry<T>
{
    private readonly Dictionary<ContentKey,int> _handles;
    private readonly ContentKey[] _keys;
    private readonly T[] _definitions;
    public int Count=>_keys.Length;
    public string Fingerprint {get;}
    internal ContentRegistry(IEnumerable<KeyValuePair<ContentKey,T>> entries)
    {
        var sorted=entries.OrderBy(e=>e.Key.Value,StringComparer.Ordinal).ToArray();
        _handles=new();_keys=new ContentKey[sorted.Length];_definitions=new T[sorted.Length];
        for(int i=0;i<sorted.Length;i++)
        {
            _handles.Add(sorted[i].Key,i);_keys[i]=sorted[i].Key;_definitions[i]=sorted[i].Value;
        }
        Fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n',_keys.Select(k=>k.Value)))));
    }
    public bool TryResolve(ContentKey key,out int handle)=>_handles.TryGetValue(key,out handle);
    public int Resolve(ContentKey key)=>_handles.TryGetValue(key,out int handle)?handle:throw new KeyNotFoundException(key.Value);
    public ContentKey Key(int handle)=>_keys[handle];
    public T Get(int handle)=>_definitions[handle];
}

public sealed class ContentRegistryBuilder<T>
{
    private readonly Dictionary<ContentKey,T> _entries=new();
    private bool _built;
    public void Add(ContentKey key,T definition)
    {
        if(_built)throw new InvalidOperationException("Registry already published.");
        if(key.Value==null)throw new ArgumentException("Uninitialized content key.");
        _entries.Add(key,definition);
    }
    public ContentRegistry<T> Build()
    {
        if(_built)throw new InvalidOperationException("Registry already published.");
        _built=true;return new(_entries);
    }
}
