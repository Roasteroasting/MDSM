using System;
using System.IO;
using System.Security.Cryptography;

namespace MDSM.Persistence;

internal static class RegisteredSaveMigration
{
    internal static void EnsureCurrent(string directory,bool active=false)
    {
        SaveMigrationWorkspace.Recover(directory);string path=Path.Combine(directory,WorldSaveManager.FileName);if(!File.Exists(path))return;
        bool infinite;using(var file=File.OpenRead(path))
        {
            infinite=InfiniteWorldPersistence.IsInfinite(file);
            if(infinite?InfiniteWorldPersistence.Registered(directory):WorldSerializer.ReadMetadata(file).Version==16)return;
        }
        if(active)throw new IOException("Close the active world before converting it.");
        byte[] expected=null;
        SaveMigrationWorkspace.Convert(directory,stage=>
        {
            if(infinite){InfiniteWorldPersistence.ConvertRegisteredCopy(stage);return;}
            string copied=Path.Combine(stage,WorldSaveManager.FileName);WorldSave save;using(var file=File.OpenRead(copied))save=WorldSerializer.Read(file);
            expected=WorldSerializer.RegisteredFingerprint(save);using var output=new FileStream(copied,FileMode.Create,FileAccess.Write,FileShare.None);WorldSerializer.WriteRegistered(output,save);output.Flush(true);
        },stage=>
        {
            if(infinite){InfiniteWorldPersistence.VerifyRegisteredCopy(stage);return;}
            using var file=File.OpenRead(Path.Combine(stage,WorldSaveManager.FileName));var loaded=WorldSerializer.ReadRegistered(file);
            if(!CryptographicOperations.FixedTimeEquals(expected,WorldSerializer.RegisteredFingerprint(loaded)))throw new InvalidDataException("Converted world differs from its canonical source state.");
        });
    }
}
