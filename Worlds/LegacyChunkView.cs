using System;
using MDSM.ContentModel;

namespace MDSM.Worlds;

public sealed partial class Chunk
{
    private WeakReference<byte[]> _legacyBlocks;
    private PaletteChunk _legacyStorage;
    private int _legacyRevision=-1;
    private ReadOnlySpan<byte> LegacyBlockView()
    {
        if(!ReferenceEquals(Storage,_legacyStorage)||_legacyRevision!=Storage.Revision||_legacyBlocks==null||!_legacyBlocks.TryGetTarget(out var bytes))
        {
            bytes=new byte[BlockCount];for(int i=0;i<bytes.Length;i++)bytes[i]=checked((byte)BlockStates.Get(Storage[i]).Type);
            _legacyBlocks=new(bytes);_legacyStorage=Storage;_legacyRevision=Storage.Revision;
        }
        return bytes;
    }
}
