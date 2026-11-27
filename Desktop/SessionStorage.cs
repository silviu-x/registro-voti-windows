using System.Text.Json;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.DataProtection;

namespace RegistroVoti;

internal sealed partial class FirebaseAccount
{
    private record SavedSession(string Email,string Uid,string Refresh,bool Google);

    private FirebaseAccount(SavedSession saved)
    {
        Email=saved.Email;
        uid=saved.Uid;
        refresh=saved.Refresh;
        Google=saved.Google;
        token="";
    }

    internal async Task Remember(string path)
    {
        var provider=new DataProtectionProvider("LOCAL=user");
        var payload=JsonSerializer.Serialize(new SavedSession(Email,uid,refresh,Google));
        var encrypted=await provider.ProtectAsync(CryptographicBuffer.ConvertStringToBinary(payload,BinaryStringEncoding.Utf8));
        CryptographicBuffer.CopyToByteArray(encrypted,out byte[] bytes);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path,bytes);
    }

    internal static async Task<FirebaseAccount> Resume(string path)
    {
        var provider=new DataProtectionProvider();
        var encrypted=CryptographicBuffer.CreateFromByteArray(await File.ReadAllBytesAsync(path));
        var plain=await provider.UnprotectAsync(encrypted);
        var saved=JsonSerializer.Deserialize<SavedSession>(
            CryptographicBuffer.ConvertBinaryToString(BinaryStringEncoding.Utf8,plain))??throw new InvalidDataException();
        var session=new FirebaseAccount(saved);
        await session.Reload();
        return session;
    }
}
