using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace MDSM.ContentModel;

/// <summary>16-cubed cells containing 32-bit state handles, stored as packed local indices.</summary>
public sealed class PaletteSection
{
    public const int CellCount=16*16*16;
    private List<int> _palette=new();
    private Dictionary<int,int> _indices=new();
    private ulong[] _words=Array.Empty<ulong>();
    private MDSM.Worlds.BlockType[] _types;
    private int _perWord=64,_wordShift=6;private ulong _mask;
    private bool _shared;
    internal bool IsShared => _shared;
    internal void MarkShared() => _shared = true;
    private void Width(int bits){BitsPerCell=bits;_perWord=bits==0?64:64/bits;_wordShift=System.Numerics.BitOperations.IsPow2((uint)_perWord)?System.Numerics.BitOperations.TrailingZeroCount((uint)_perWord):-1;_mask=bits==0?0:(1UL<<bits)-1;}
    private static readonly MDSM.Worlds.BlockType[] SingleAir = { MDSM.Worlds.BlockType.Air };
    internal MDSM.Worlds.BlockType TypeAt(int cell)
    {
        var types=Volatile.Read(ref _types);
        if(types==null)
        {
            if(_palette.Count==1 && BlockStates.Get(_palette[0]).Type==MDSM.Worlds.BlockType.Air)types=SingleAir;
            else{types=new MDSM.Worlds.BlockType[_palette.Count];for(int i=0;i<types.Length;i++)types[i]=BlockStates.Get(_palette[i]).Type;}
            Volatile.Write(ref _types,types);
        }
        return types[Index(cell)];
    }
    public int BitsPerCell {get;private set;}
    public int PaletteCount=>_palette.Count;
    internal IReadOnlyList<int> StatePalette=>_palette;
    internal int LocalIndex(int cell)=>Index(cell);
    internal static PaletteSection FromPacked(int[] states,int bits,ulong[] words)
    {
        var result=new PaletteSection(states[0]);result._palette.Clear();result._indices.Clear();
        for(int i=0;i<states.Length;i++){if(states[i]<0)throw new ArgumentException("Invalid state handle.");result._palette.Add(states[i]);result._indices.TryAdd(states[i],i);}
        result.Width(bits);result._words=words;return result;
    }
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
        Span<int> map=stackalloc int[256];
        map.Fill(-1);
        int count=0;
        for(int i=0;i<bytes.Length;i++)
        {
            byte state=bytes[i];
            if(map[state]<0)map[state]=count++;
        }
        var result=new PaletteSection(count,false);
        for(int s=0;s<256;s++)if(map[s]>=0)result._palette.Add(0);
        for(int s=0;s<256;s++)
        {
            int id=map[s];
            if(id<0)continue;
            result._palette[id]=s;
            result._indices.Add(s,id);
        }
        int bits=count<=1?0:32-System.Numerics.BitOperations.LeadingZeroCount((uint)(count-1));
        result.Width(bits);
        if(bits>0)
        {
            int per=64/bits;
            result._words=new ulong[(CellCount+per-1)/per];
            for(int i=0;i<bytes.Length;i++)result.Put(i,map[bytes[i]]);
        }
        return result;
    }
    private int Add(int state)
    {
        if(state<0)throw new ArgumentOutOfRangeException(nameof(state));
        int id=_palette.Count;Volatile.Write(ref _types,null);_palette.Add(state);_indices.Add(state,id);return id;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Index(int cell)
    {
        if((uint)cell>=CellCount)throw new ArgumentOutOfRangeException(nameof(cell));
        if(BitsPerCell==0)return 0;
        int word=_wordShift>=0?cell>>_wordShift:cell/_perWord;
        int offset=cell-word*_perWord;
        return (int)((_words[word]>>(offset*BitsPerCell))&_mask);
    }
    public int this[int cell]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get=>_palette[Index(cell)];
        set
        {
            int current=Index(cell);
            if(_palette[current]==value)return;
            EnsureWritable();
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
        int word=_wordShift>=0?cell>>_wordShift:cell/_perWord;
        int shift=(cell-word*_perWord)*BitsPerCell;
        ulong shiftedMask=_mask<<shift;
        _words[word]=(_words[word]&~shiftedMask)|((ulong)id<<shift);
    }
    private void Repack(int bits)
    {
        var ids=ArrayPool<int>.Shared.Rent(CellCount);
        try
        {
            for(int i=0;i<CellCount;i++)ids[i]=Index(i);
            Width(bits);_words=new ulong[(CellCount+_perWord-1)/_perWord];
            for(int i=0;i<CellCount;i++)Put(i,ids[i]);
        }
        finally{ArrayPool<int>.Shared.Return(ids);}
    }
    public void Compact()
    {
        EnsureWritable();
        var states=ArrayPool<int>.Shared.Rent(CellCount);
        try
        {
            for(int i=0;i<CellCount;i++)states[i]=this[i];
            _palette.Clear();_indices.Clear();Volatile.Write(ref _types,null);_words=Array.Empty<ulong>();Width(0);
            Add(states[0]);for(int i=1;i<CellCount;i++)if(!_indices.ContainsKey(states[i]))Add(states[i]);
            int bits=_palette.Count<=1?0:32-System.Numerics.BitOperations.LeadingZeroCount((uint)(_palette.Count-1));
            Width(bits);if(bits>0)_words=new ulong[(CellCount+_perWord-1)/_perWord];
            for(int i=0;i<CellCount;i++)Put(i,_indices[states[i]]);
        }
        finally{ArrayPool<int>.Shared.Return(states);}
    }
    private PaletteSection(int capacity, bool readOnly)
    {
        _palette = new List<int>(capacity);
        _indices = readOnly ? null : new Dictionary<int, int>(capacity);
    }
    private PaletteSection(List<int> palette, ulong[] words, MDSM.Worlds.BlockType[] types, int bits, int perWord, int wordShift, ulong mask)
    {
        _palette = palette;
        _indices = null;
        _words = words;
        _types = types;
        BitsPerCell = bits;
        _perWord = perWord;
        _wordShift = wordShift;
        _mask = mask;
        _shared = true;
    }
    private void EnsureWritable()
    {
        if (!_shared) return;
        _palette = new List<int>(_palette);
        if (_indices == null)
        {
            _indices = new Dictionary<int, int>(_palette.Count);
            for (int i = 0; i < _palette.Count; i++) _indices.TryAdd(_palette[i], i);
        }
        _words = _words.Length == 0 ? Array.Empty<ulong>() : (ulong[])_words.Clone();
        _shared = false;
    }
    public PaletteSection Clone()
    {
        var copy=new PaletteSection(_palette.Count,false);
        // Distinct saved entries can normalize to one runtime state (e.g. a
        // newly declared default). Preserve their local indices when cloning.
        for(int i=0;i<_palette.Count;i++){copy._palette.Add(_palette[i]);copy._indices.TryAdd(_palette[i],i);}
        copy.Width(BitsPerCell);copy._types=_types;copy._words=_words.Length==0?Array.Empty<ulong>():(ulong[])_words.Clone();return copy;
    }
    internal PaletteSection CloneReadOnly()
    {
        _shared = true;
        return new PaletteSection(_palette, _words, _types, BitsPerCell, _perWord, _wordShift, _mask);
    }
}
