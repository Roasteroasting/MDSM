using System;
using System.Collections.Concurrent;
using System.Threading;
using MDSM.ContentModel;

namespace MDSM.Worlds.Streaming;

// Generators return owned snapshots, including registered palette data; the
// historical Beta byte generator is one adapter, not a storage constraint.
internal interface IChunkGenerator
{
    ContentKey Key {get;}
    int GenerationVersion {get;}
    ChunkSnapshot GenerateComplete(ChunkAddress address,CancellationToken token,Season? season);
}
internal static class WorldGeneratorRegistry
{
    internal static readonly ContentKey Beta=new("mdsm:beta");
    private static readonly ConcurrentDictionary<ContentKey,Func<int,int,IChunkGenerator>> Factories=new();
    static WorldGeneratorRegistry(){Factories[Beta]=(seed,version)=>new BetaDensityGenerator(seed,version);}
    internal static void Register(ContentKey key,Func<int,int,IChunkGenerator> factory)
    {if(key.Value==null||factory==null||!Factories.TryAdd(key,factory))throw new ArgumentException("Invalid or duplicate generator registration.");}
    internal static IChunkGenerator Create(ContentKey key,int seed,int version)=>Factories.TryGetValue(key,out var factory)?factory(seed,version):throw new System.IO.InvalidDataException("Missing world generator: "+key);
}
