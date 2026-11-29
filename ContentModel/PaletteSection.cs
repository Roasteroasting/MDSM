using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace MDSM.ContentModel;

/// <summary>16-cubed cells containing 32-bit state handles, stored as packed local indices.</summary>
public sealed class PaletteSection
{
    public const int CellCount=16*16*16;
    private readonly List<int> _palette=new();
    private readonly Dictionary<int,int> _indices=new();
    private ulong[] _words=Array.Empty<ulong>();
    public int BitsPerCell {get;private set;}
    public int PaletteCount=>_palette.Count;
    public int PackedBytes=>_words.Length*sizeof(ulong);
    public bool ContainsAnyInRange(int minimum,int maximum)
    {
        foreach(int state in _palette)if(state>=minimum&&state<=maximum)return true;
        return false;
    }
    internal bool ContainsTypeRange(int minimum,int maximum)
    {
        foreach(int state in _palette){int type=(int)BlockStates.Get(state).Type;if(type>=minimum&&type<=maximum)return true;}return false;
    }
    public PaletteSection(int initialState=0){Add(initialState);}
    internal static PaletteSection FromLegacy(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length!=CellCount)throw new ArgumentException("Invalid section length.");
        var result=new PaletteSection(bytes[0]);
        foreach(byte state in bytes)if(!result._indices.ContainsKey(state))result.Add(state);
        int bits=result._palette.Count==1?0:32-System.Numerics.BitOperations.LeadingZeroCount((uint)(result._palette.Count-1));
        result.BitsPerCell=bits;
        if(bits>0){int per=64/bits;result._words=new ulong[(CellCount+per-1)/per];}
        for(int i=0;i<bytes.Length;i++)result.Put(i,result._indices[bytes[i]]);
        return result;
    }
    private int Add(int state)
    {
        if(state<0)throw new ArgumentOutOfRangeException(nameof(state));
        int id=_palette.Count;_palette.Add(state);_indices.Add(state,id);return id;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Index(int cell)
    {
        if((uint)cell>=CellCount)throw new ArgumentOutOfRangeException(nameof(cell));
        if(BitsPerCell==0)return 0;
        int per=64/BitsPerCell;
        return (int)((_words[cell/per]>>(cell%per*BitsPerCell))&((1UL<<BitsPerCell)-1));
    }
    public int this[int cell]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get=>_palette[Index(cell)];
        set
        {
            _=Index(cell);
            if(!_indices.TryGetValue(value,out int id))
            {
                // Compact stale entries before the local palette can grow without bound.
                if(_palette.Count>=CellCount)Compact();
                if(!_indices.TryGetValue(value,out id))id=Add(value);
            }
            int needed=_palette.Count<=1?0:32-System.Numerics.BitOperations.LeadingZeroCount((uint)(_palette.Count-1));
            if(needed>BitsPerCell)Repack(needed);
            Put(cell,id);
        }
    }
    private void Put(int cell,int id)
    {
        if(BitsPerCell==0)return;
        int per=64/BitsPerCell,shift=cell%per*BitsPerCell;ulong mask=((1UL<<BitsPerCell)-1)<<shift;
        _words[cell/per]=(_words[cell/per]&~mask)|((ulong)id<<shift);
    }
    private void Repack(int bits)
    {
        var ids=new int[CellCount];for(int i=0;i<ids.Length;i++)ids[i]=Index(i);
        BitsPerCell=bits;int per=64/bits;_words=new ulong[(CellCount+per-1)/per];
        for(int i=0;i<ids.Length;i++)Put(i,ids[i]);
    }
    public void Compact()
    {
        var states=new int[CellCount];for(int i=0;i<states.Length;i++)states[i]=this[i];
        _palette.Clear();_indices.Clear();_words=Array.Empty<ulong>();BitsPerCell=0;
        Add(states[0]);for(int i=1;i<states.Length;i++)if(!_indices.ContainsKey(states[i]))Add(states[i]);
        int bits=_palette.Count<=1?0:32-System.Numerics.BitOperations.LeadingZeroCount((uint)(_palette.Count-1));
        BitsPerCell=bits;if(bits>0){int per=64/bits;_words=new ulong[(CellCount+per-1)/per];}
        for(int i=0;i<states.Length;i++)Put(i,_indices[states[i]]);
    }
    public PaletteSection Clone()
    {
        var copy=new PaletteSection();copy._palette.Clear();copy._indices.Clear();
        for(int i=0;i<_palette.Count;i++)copy.Add(_palette[i]);
        copy.BitsPerCell=BitsPerCell;copy._words=(ulong[])_words.Clone();return copy;
    }
}
