using System;

namespace MDSM.ContentModel;

/// <summary>A persistent content identity. Numeric handles are process-local only.</summary>
public readonly record struct ContentKey
{
    public string Value { get; }
    public ContentKey(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        int colon=value.IndexOf(':');
        if(colon<1 || colon==value.Length-1 || value.LastIndexOf(':')!=colon)
            throw new ArgumentException("Content keys require namespace:path.",nameof(value));
        for(int i=0;i<value.Length;i++)
        {
            char c=value[i];
            if(i==colon)continue;
            if(!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' or '.' || i>colon&&c=='/'))
                throw new ArgumentException("Content keys use lowercase ASCII identifiers.",nameof(value));
        }
        Value=value;
    }
    public override string ToString()=>Value??"";
}
