using System;
using System.IO;
using System.Security.Cryptography;
using TateActivationManager.Core.Crypto;
using TateActivationManager.Core.Data;
using TateActivationManager.Core.Services;

namespace TateActivationManager.Tests;

internal sealed class CrossPlatformTestKeyProtectionService : IKeyProtectionService
{
    private readonly byte[] _ephemeralKey = RandomNumberGenerator.GetBytes(32);

    public string ProviderName => "Test Ephemeral AES-GCM Protector";

    public byte[] Protect(byte[] plaintextSecret)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ciphertext = new byte[plaintextSecret.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_ephemeralKey, 16);
        aes.Encrypt(nonce, plaintextSecret, ciphertext, tag);

        var combined = new byte[nonce.Length + tag.Length + ciphertext.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, combined, nonce.Length, tag.Length);
        Buffer.BlockCopy(ciphertext, 0, combined, nonce.Length + tag.Length, ciphertext.Length);
        return combined;
    }

    public byte[] Unprotect(byte[] protectedBlob)
    {
        var nonce = protectedBlob[..12];
        var tag = protectedBlob[12..28];
        var ciphertext = protectedBlob[28..];
        var plaintext = new byte[ciphertext.Length];
        using var aes = new AesGcm(_ephemeralKey, 16);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return plaintext;
    }
}

public sealed class ActivationTestContext : IDisposable
{
    public string DbPath { get; }
    public SqliteConnectionFactory ConnectionFactory { get; }
    public ActivationRepository Repository { get; }
    public PasswordHashingService PasswordHasher { get; }
    public IKeyProtectionService KeyProtection { get; }
    public Ed25519SigningService SigningService { get; }
    public AdminSessionService SessionService { get; }
    public ActivationManagerService ManagerService { get; }

    public ActivationTestContext()
    {
        DbPath = Path.Combine(Path.GetTempPath(), $"tate_test_{Guid.NewGuid():N}.db");
        ConnectionFactory = new SqliteConnectionFactory(DbPath);
        new DatabaseMigrator(ConnectionFactory).Migrate();

        Repository = new ActivationRepository(ConnectionFactory);
        PasswordHasher = new PasswordHashingService();
        KeyProtection = OperatingSystem.IsWindows()
            ? new DpapiKeyProtectionService()
            : new CrossPlatformTestKeyProtectionService();
        SigningService = new Ed25519SigningService(KeyProtection);
        SessionService = new AdminSessionService(Repository, PasswordHasher);
        ManagerService = new ActivationManagerService(Repository, SessionService, PasswordHasher, SigningService);
    }

    public void InitializeDefaultAdmin(int maxInstallations = 100, int lockMinutes = 10)
    {
        ManagerService.CompleteInitialSetup(
            "tate-admin",
            "TateSecurePass2026!",
            maxInstallations,
            lockMinutes,
            acknowledgeKeyLossWarning: true
        );
    }

    public void Dispose()
    {
        try
        {
            if (File.Exists(DbPath)) File.Delete(DbPath);
            if (File.Exists(DbPath + "-wal")) File.Delete(DbPath + "-wal");
            if (File.Exists(DbPath + "-shm")) File.Delete(DbPath + "-shm");
        }
        catch
        {
            // Ignore temp cleanup race in test runner
        }
    }
}
