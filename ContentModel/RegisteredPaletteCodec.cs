using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MDSM.ContentModel;

/// <summary>Self-describing section schema. Unknown keys/properties survive without registry lookup.</summary>
public static class RegisteredPaletteCodec
{
    private const int Magic=0x5352444d,Schema=1;
    public static void Write(Stream destination,PaletteSection section,Func<int,RegisteredBlockState> state)
    {
        var palette=new List<RegisteredBlockState>();var indices=new Dictionary<RegisteredBlockState,int>();
        var cells=new int[PaletteSection.CellCount];
        for(int i=0;i<cells.Length;i++)
        {
            var value=state(section[i]);
            if(!indices.TryGetValue(value,out int index)){index=palette.Count;indices.Add(value,index);palette.Add(value);}
            cells[i]=index;
        }
        using var writer=new BinaryWriter(destination,new UTF8Encoding(false,true),true);
        writer.Write(Magic);writer.Write(Schema);writer.Write(palette.Count);
        foreach(var value in palette)
        {
            WriteText(writer,value.Block.Value);writer.Write(value.Properties.Count);
            foreach(var pair in value.Properties.OrderBy(p=>p.Key,StringComparer.Ordinal)){WriteText(writer,pair.Key);WriteText(writer,pair.Value);}
        }
        int bits=palette.Count==1?0:32-System.Numerics.BitOperations.LeadingZeroCount((uint)(palette.Count-1));writer.Write((byte)bits);
        if(bits==0)return;
        int per=64/bits;
        for(int start=0;start<cells.Length;start+=per)
        {
            ulong word=0;for(int j=0;j<per&&start+j<cells.Length;j++)word|=(ulong)cells[start+j]<<(j*bits);writer.Write(word);
        }
    }
    public static PaletteSection Read(Stream source,Func<RegisteredBlockState,int> resolve)
    {
        try
        {
            using var reader=new BinaryReader(source,new UTF8Encoding(false,true),true);
            if(reader.ReadInt32()!=Magic||reader.ReadInt32()!=Schema)throw new InvalidDataException("Unsupported registered section.");
            int count=reader.ReadInt32();if(count<1||count>PaletteSection.CellCount)throw new InvalidDataException("Invalid state palette length.");
            var palette=new RegisteredBlockState[count];var unique=new HashSet<RegisteredBlockState>();
            for(int i=0;i<count;i++)
            {
                var key=new ContentKey(ReadText(reader));int n=reader.ReadInt32();if(n<0||n>64)throw new InvalidDataException("Invalid property count.");
                var props=new KeyValuePair<string,string>[n];for(int j=0;j<n;j++)props[j]=new(ReadText(reader),ReadText(reader));
                palette[i]=new(key,props);if(!unique.Add(palette[i]))throw new InvalidDataException("Duplicate state palette entry.");
            }
            int bits=reader.ReadByte(),expected=count==1?0:32-System.Numerics.BitOperations.LeadingZeroCount((uint)(count-1));
            if(bits!=expected)throw new InvalidDataException("Invalid section index width.");
            // Resolve only after the entire palette has been structurally validated.
            var handles=palette.Select(resolve).ToArray();var section=new PaletteSection(handles[0]);
            if(bits==0)return section;
            int per=64/bits;ulong mask=(1UL<<bits)-1;
            for(int start=0;start<PaletteSection.CellCount;start+=per)
            {
                ulong word=reader.ReadUInt64();int used=Math.Min(per,PaletteSection.CellCount-start);
                for(int j=0;j<used;j++){int index=(int)((word>>(j*bits))&mask);if(index>=count)throw new InvalidDataException("Section index escapes palette.");section[start+j]=handles[index];}
                if(used*bits<64&&(word>>(used*bits))!=0)throw new InvalidDataException("Nonzero section padding.");
            }
            return section;
        }
        catch(Exception e)when(e is EndOfStreamException or ArgumentException or OverflowException or DecoderFallbackException)
        {throw new InvalidDataException("Malformed registered section.",e);}
    }
    private static void WriteText(BinaryWriter writer,string text)
    {
        byte[] bytes=Encoding.UTF8.GetBytes(text);if(bytes.Length<1||bytes.Length>256)throw new InvalidDataException("Content token too long.");writer.Write((ushort)bytes.Length);writer.Write(bytes);
    }
    private static string ReadText(BinaryReader reader)
    {
        int length=reader.ReadUInt16();if(length<1||length>256)throw new InvalidDataException("Content token too long.");
        byte[] bytes=reader.ReadBytes(length);if(bytes.Length!=length)throw new EndOfStreamException();return new UTF8Encoding(false,true).GetString(bytes);
    }
}
