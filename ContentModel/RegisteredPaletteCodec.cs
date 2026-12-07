using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MDSM.ContentModel;

/// <summary>Self-describing section schema. Unknown keys/properties survive without registry lookup.</summary>
public static class RegisteredPaletteCodec
{
    private const int Magic=0x5352444d,Schema=1;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    public static void Write(Stream destination,PaletteSection section,Func<int,RegisteredBlockState> state)
    {
        var palette=new List<RegisteredBlockState>(section.PaletteCount);
        var indices=new Dictionary<RegisteredBlockState,int>(section.PaletteCount);
        int pCount=section.PaletteCount;
        Span<int> stackRemap=stackalloc int[256];
        Span<int> remap=pCount<=256?stackRemap[..pCount]:new int[pCount];
        remap.Fill(-1);
        int[] cells=section.BitsPerCell==0?null:ArrayPool<int>.Shared.Rent(PaletteSection.CellCount);
        try
        {
            int length=cells==null?1:PaletteSection.CellCount;
            for(int i=0;i<length;i++)
            {
                int local=section.LocalIndex(i),mapped=remap[local];
                if(mapped<0)
                {
                    var value=state(section.StatePalette[local]);
                    if(!indices.TryGetValue(value,out mapped)){mapped=palette.Count;indices.Add(value,mapped);palette.Add(value);}
                    remap[local]=mapped;
                }
                if(cells!=null)cells[i]=mapped;
            }
            using var writer=new BinaryWriter(destination,StrictUtf8,true);
            writer.Write(Magic);writer.Write(Schema);writer.Write(palette.Count);
            foreach(var value in palette)
            {
                WriteText(writer,value.Block.Value);writer.Write(value.Properties.Count);
                if(value.Properties.Count==1)
                {
                    foreach(var pair in value.Properties){WriteText(writer,pair.Key);WriteText(writer,pair.Value);}
                }
                else if(value.Properties.Count>1)
                {
                    foreach(var pair in value.Properties.OrderBy(p=>p.Key,StringComparer.Ordinal)){WriteText(writer,pair.Key);WriteText(writer,pair.Value);}
                }
            }
            int bits=palette.Count==1?0:32-System.Numerics.BitOperations.LeadingZeroCount((uint)(palette.Count-1));writer.Write((byte)bits);
            if(bits==0)return;
            int per=64/bits;
            for(int start=0;start<PaletteSection.CellCount;start+=per)
            {
                ulong word=0;for(int j=0;j<per&&start+j<PaletteSection.CellCount;j++)word|=(ulong)cells[start+j]<<(j*bits);writer.Write(word);
            }
        }
        finally
        {
            if(cells!=null)ArrayPool<int>.Shared.Return(cells);
        }
    }
    public static PaletteSection Read(Stream source,Func<RegisteredBlockState,int> resolve)
    {
        try
        {
            using var reader=new BinaryReader(source,StrictUtf8,true);
            if(reader.ReadInt32()!=Magic||reader.ReadInt32()!=Schema)throw new InvalidDataException("Unsupported registered section.");
            int count=reader.ReadInt32();if(count<1||count>PaletteSection.CellCount)throw new InvalidDataException("Invalid state palette length.");
            var palette=new RegisteredBlockState[count];var unique=new HashSet<RegisteredBlockState>(count);
            for(int i=0;i<count;i++)
            {
                var key=new ContentKey(ReadText(reader));int n=reader.ReadInt32();if(n<0||n>64)throw new InvalidDataException("Invalid property count.");
                var props=n==0?Array.Empty<KeyValuePair<string,string>>():new KeyValuePair<string,string>[n];
                for(int j=0;j<n;j++)props[j]=new(ReadText(reader),ReadText(reader));
                palette[i]=new(key,props);if(!unique.Add(palette[i]))throw new InvalidDataException("Duplicate state palette entry.");
            }
            int bits=reader.ReadByte(),expected=count==1?0:32-System.Numerics.BitOperations.LeadingZeroCount((uint)(count-1));
            if(bits!=expected)throw new InvalidDataException("Invalid section index width.");
            // Resolve only after the entire palette has been structurally validated.
            var handles=new int[count];
            for(int i=0;i<count;i++)handles[i]=resolve(palette[i]);
            if(bits==0)return new PaletteSection(handles[0]);
            int per=64/bits;ulong mask=(1UL<<bits)-1;
            var words=new ulong[(PaletteSection.CellCount+per-1)/per];
            for(int n=0;n<words.Length;n++)
            {
                ulong word=reader.ReadUInt64();words[n]=word;int used=Math.Min(per,PaletteSection.CellCount-n*per);
                for(int j=0;j<used;j++)if(((word>>(j*bits))&mask)>=(ulong)count)throw new InvalidDataException("Section index escapes palette.");
                if(used*bits<64&&(word>>(used*bits))!=0)throw new InvalidDataException("Nonzero section padding.");
            }
            return PaletteSection.FromPacked(handles,bits,words);
        }
        catch(Exception e)when(e is EndOfStreamException or ArgumentException or OverflowException or DecoderFallbackException)
        {throw new InvalidDataException("Malformed registered section.",e);}
    }
    private static void WriteText(BinaryWriter writer,string text)
    {
        int byteCount=StrictUtf8.GetByteCount(text);
        if(byteCount<1||byteCount>256)throw new InvalidDataException("Content token too long.");
        Span<byte> buf=stackalloc byte[byteCount];
        StrictUtf8.GetBytes(text,buf);
        writer.Write((ushort)byteCount);
        writer.Write(buf);
    }
    private static string ReadText(BinaryReader reader)
    {
        int length=reader.ReadUInt16();if(length<1||length>256)throw new InvalidDataException("Content token too long.");
        Span<byte> buf=stackalloc byte[length];
        int read=reader.BaseStream.Read(buf);
        while(read<length){int r=reader.BaseStream.Read(buf[read..]);if(r==0)throw new EndOfStreamException();read+=r;}
        return StrictUtf8.GetString(buf);
    }
}
