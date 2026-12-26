using System;
using System.Runtime.CompilerServices;

namespace MDSM.ContentModel;

/// <summary>Vertical sections retain the existing 16x128x16 chunk index order.</summary>
public sealed class PaletteChunk
{
    public const int Height=128,CellCount=16*Height*16;
    private PaletteSection[] _sections;
    private bool _shared;
    private WeakReference<byte[]> _legacyView;
    public int Revision {get;private set;}
    public int SectionCount=>_sections.Length;
    internal bool TryGetSection(int sectionY,out PaletteSection section)
    {if((uint)sectionY<(uint)_sections.Length){section=_sections[sectionY];return true;}section=null;return false;}
    public PaletteChunk(){_sections=new PaletteSection[Height/16];for(int i=0;i<_sections.Length;i++)_sections[i]=new();}
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MDSM.Worlds.BlockType TypeAt(int cell)=>_sections[cell>>12].TypeAt(cell&4095);
    public int PackedBytes {get{int total=0;foreach(var s in _sections)total+=s.PackedBytes;return total;}}
    public bool ContainsAnyInRange(int minimum,int maximum)
    {
        foreach(var section in _sections)if(section.ContainsAnyInRange(minimum,maximum))return true;
        return false;
    }
    internal bool ContainsTypeRange(int minimum,int maximum)
    {
        foreach(var section in _sections)if(section.ContainsTypeRange(minimum,maximum))return true;return false;
    }
    public int this[int cell]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get {Validate(cell);return _sections[cell>>12][cell&4095];}
        set
        {
            Validate(cell);
            int s=cell>>12,local=cell&4095;
            if(_sections[s][local]==value)return;
            if(_shared){_sections=(PaletteSection[])_sections.Clone();_shared=false;}
            if(_sections[s].IsShared)_sections[s]=_sections[s].Clone();
            _sections[s][local]=value;_legacyView=null;Revision++;
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Validate(int cell){if((uint)cell>=CellCount)throw new ArgumentOutOfRangeException(nameof(cell));}
    public static PaletteChunk FromLegacy(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length!=16*64*16&&bytes.Length!=CellCount)throw new ArgumentException("Invalid legacy chunk size.");
        var result=new PaletteChunk();
        for(int i=0;i<bytes.Length/PaletteSection.CellCount;i++)result._sections[i]=PaletteSection.FromLegacy(bytes.Slice(i*PaletteSection.CellCount,PaletteSection.CellCount));
        return result;
    }
    public byte[] ToLegacy()
    {
        var result=new byte[CellCount];for(int i=0;i<result.Length;i++)result[i]=checked((byte)this[i]);return result;
    }
    // Compatibility readers may repeatedly index this view. It is invalidated on
    // edits and weakly held so legacy inspection never permanently doubles residency.
    internal ReadOnlySpan<byte> LegacyView
    {
        get
        {
            if(_legacyView==null||!_legacyView.TryGetTarget(out var bytes)){bytes=ToLegacy();_legacyView=new(bytes);}
            return bytes;
        }
    }
    public void Compact()
    {
        if(_shared){_sections=(PaletteSection[])_sections.Clone();_shared=false;}
        for(int i=0;i<_sections.Length;i++)
        {
            if(_sections[i].IsShared)_sections[i]=_sections[i].Clone();
            _sections[i].Compact();
        }
    }
    internal PaletteSection Section(int index)=>_sections[index];
    private PaletteChunk(bool empty) { _sections = new PaletteSection[Height / 16]; }
    private PaletteChunk(PaletteSection[] sharedSections) { _sections = sharedSections; _shared = true; }
    internal static PaletteChunk Uniform(int state)
    {
        var result=new PaletteChunk(true);
        for(int i=0;i<result._sections.Length;i++)result._sections[i]=new PaletteSection(state);
        return result;
    }
    internal static PaletteChunk FromSections(PaletteSection[] sections)
    {
        if(sections.Length!=Height/16)throw new ArgumentException("Incorrect section count.");
        var result=new PaletteChunk(true);Array.Copy(sections,result._sections,sections.Length);return result;
    }
    public PaletteChunk Clone()
    {
        var result=new PaletteChunk(true);for(int i=0;i<_sections.Length;i++)result._sections[i]=_sections[i].Clone();return result;
    }
    internal PaletteChunk CloneReadOnly()
    {
        _shared = true;
        for(int i=0;i<_sections.Length;i++)_sections[i].MarkShared();
        return new PaletteChunk(_sections);
    }
}
