using System;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace TateActivationManager.Core.Crypto;

public interface IKeyProtectionService
{
    string ProviderName { get; }
    byte[] Protect(byte[] plaintextSecret);
    byte[] Unprotect(byte[] protectedBlob);
}

/// <summary>
/// Protects Ed25519 private key material using Windows DPAPI bound to the current Windows user.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiKeyProtectionService : IKeyProtectionService
{
    private static readonly byte[] AppEntropy =
        Encoding.UTF8.GetBytes("TATE.DeveloperActivationManager.Ed25519.SigningKey.v1");

    public string ProviderName => "Windows DPAPI (CurrentUser)";

    public byte[] Protect(byte[] plaintextSecret)
    {
        ArgumentNullException.ThrowIfNull(plaintextSecret);
        if (plaintextSecret.Length == 0)
        {
            throw new ArgumentException("Secret material cannot be empty.", nameof(plaintextSecret));
        }

        return ProtectedData.Protect(plaintextSecret, AppEntropy, DataProtectionScope.CurrentUser);
    }

    public byte[] Unprotect(byte[] protectedBlob)
    {
        ArgumentNullException.ThrowIfNull(protectedBlob);
        if (protectedBlob.Length == 0)
        {
            throw new ArgumentException("Protected blob cannot be empty.", nameof(protectedBlob));
        }

        return ProtectedData.Unprotect(protectedBlob, AppEntropy, DataProtectionScope.CurrentUser);
    }
}
