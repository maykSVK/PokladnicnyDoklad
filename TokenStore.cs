using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PosFilter;

public sealed class TokenStore
{
    private readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PosFilter", "token.dat");

    public string? Read()
    {
        if (!File.Exists(path)) return null;
        var encrypted = File.ReadAllBytes(path);
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser));
    }

    public void Save(string token)
    {
        var encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, encrypted);
    }

    public void Delete()
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
