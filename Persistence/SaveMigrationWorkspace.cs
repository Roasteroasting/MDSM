using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace MDSM.Persistence;

/// <summary>Convert a copy, verify it, then switch directories while retaining the complete original.</summary>
internal static class SaveMigrationWorkspace
{
    private sealed record Plan(string Source,string Stage,string Backup);
    internal static string Convert(string directory,Action<string> convert,Action<string> verify)
    {
        directory=Path.GetFullPath(directory);Recover(directory);RejectLink(directory);
        string parent=Path.GetDirectoryName(directory),name=Path.GetFileName(directory),token=Guid.NewGuid().ToString("N");
        string stage=Path.Combine(parent,name+".migration-"+token),backup=Path.Combine(parent,name+".pre-registry-"+token);
        var before=Fingerprint(directory);Copy(directory,stage);convert(stage);verify(stage);
        var after=Fingerprint(directory);
        if(before.Count!=after.Count||before.Any(p=>!after.TryGetValue(p.Key,out var hash)||hash!=p.Value))throw new IOException("Original world changed during conversion. Converted copy was not activated.");
        // Intent is durable only after conversion and verification have both succeeded.
        string journal=Journal(directory);byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(new Plan(name,Path.GetFileName(stage),Path.GetFileName(backup)));
        using(var file=new FileStream(journal,FileMode.CreateNew,FileAccess.Write,FileShare.None)){file.Write(bytes);file.Flush(true);}
        Directory.Move(directory,backup);
        try{Directory.Move(stage,directory);}catch{if(!Directory.Exists(directory))Directory.Move(backup,directory);throw;}
        File.Delete(journal);return backup;
    }
    internal static void Recover(string directory)
    {
        directory=Path.GetFullPath(directory);string journal=Journal(directory);if(!File.Exists(journal))return;
        RejectLink(journal);if(new FileInfo(journal).Length>4096)throw new InvalidDataException("Oversized migration journal.");var plan=JsonSerializer.Deserialize<Plan>(File.ReadAllBytes(journal))??throw new InvalidDataException("Invalid migration journal.");
        string parent=Path.GetDirectoryName(directory),name=Path.GetFileName(directory);
        if(plan.Source!=name||Path.GetFileName(plan.Stage)!=plan.Stage||Path.GetFileName(plan.Backup)!=plan.Backup||!plan.Stage.StartsWith(name+".migration-",StringComparison.Ordinal)||!plan.Backup.StartsWith(name+".pre-registry-",StringComparison.Ordinal))throw new InvalidDataException("Migration journal escapes its world directory.");
        string stage=Path.Combine(parent,plan.Stage),backup=Path.Combine(parent,plan.Backup);RejectLink(stage);RejectLink(backup);
        if(!Directory.Exists(directory))
        {
            if(Directory.Exists(stage))Directory.Move(stage,directory);
            else if(Directory.Exists(backup))Directory.Move(backup,directory);
            else throw new IOException("Migration recovery is missing both the converted world and original backup.");
        }
        // Before the first rename the original is still active. Leave the verified
        // stage available for inspection rather than replacing an existing directory.
        File.Delete(journal);
    }
    private static string Journal(string directory)=>directory+".migration.json";
    private static void RejectLink(string path){if((File.Exists(path)||Directory.Exists(path))&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Save migration does not follow links.");}
    private static void Copy(string source,string destination)
    {
        RejectLink(source);Directory.CreateDirectory(destination);
        foreach(string path in Directory.EnumerateFileSystemEntries(source))
        {
            RejectLink(path);string target=Path.Combine(destination,Path.GetFileName(path));
            if(Directory.Exists(path)){Copy(path,target);continue;}
            using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);using var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);input.CopyTo(output);output.Flush(true);
        }
    }
    private static Dictionary<string,string> Fingerprint(string directory)
    {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);Walk(directory);return result;
        void Walk(string root)
        {
            RejectLink(root);foreach(string path in Directory.EnumerateFileSystemEntries(root))
            {
                RejectLink(path);if(Directory.Exists(path)){Walk(path);continue;}
                using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);result.Add(Path.GetRelativePath(directory,path),ConvertHash(file));
            }
        }
    }
    private static string ConvertHash(Stream stream)=>System.Convert.ToHexString(SHA256.HashData(stream));
}
