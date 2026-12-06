using System;

namespace MDSM.ContentModel;

/// <summary>A persistent content identity. Numeric handles are process-local only.</summary>
public readonly record struct ContentKey
{
    public string Value { get; }
    public ContentKey(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!IsValid(value, out string error))
            throw new ArgumentException(error, nameof(value));
        Value = value;
    }

    public static bool TryCreate(string value, out ContentKey key)
    {
        if (value != null && IsValid(value, out _))
        {
            key = new ContentKey(value, validated: true);
            return true;
        }
        key = default;
        return false;
    }

    private ContentKey(string value, bool validated) => Value = value;

    private static bool IsValid(string value, out string error)
    {
        int colon = value.IndexOf(':');
        if (colon < 1 || colon == value.Length - 1 || value.LastIndexOf(':') != colon)
        {
            error = "Content keys require namespace:path.";
            return false;
        }
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (i == colon) continue;
            if (!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' or '.' || i > colon && c == '/'))
            {
                error = "Content keys use lowercase ASCII identifiers.";
                return false;
            }
        }
        error = null;
        return true;
    }
    public override string ToString()=>Value??"";
}
