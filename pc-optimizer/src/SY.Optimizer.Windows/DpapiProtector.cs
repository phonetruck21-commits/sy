using System.Security.Cryptography;
using System.Text;
using SY.Optimizer.Data;

namespace SY.Optimizer.Windows;

/// <summary>Encrypts secrets (AI API keys) with Windows DPAPI for the current user. A copied database cannot be decrypted on another account or PC.</summary>
public sealed class DpapiProtector : ISecretProtector
{
    static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SY.Optimizer.v1");

    public string Protect(string plain) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser));

    public string? Unprotect(string protectedValue)
    {
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedValue), Entropy, DataProtectionScope.CurrentUser)); }
        catch { return null; }
    }
}
