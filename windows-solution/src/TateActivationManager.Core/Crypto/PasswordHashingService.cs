using System;
using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;

namespace TateActivationManager.Core.Crypto;

public sealed record PasswordHashResult(
    string HashBase64,
    string SaltBase64,
    int MemoryKb,
    int Iterations,
    int Parallelism
);

public sealed class PasswordHashingService
{
    public const int DefaultMemoryKb = 65536; // 64 MiB
    public const int DefaultIterations = 3;
    public const int DefaultParallelism = 1;
    private const int SaltLengthBytes = 16;
    private const int HashLengthBytes = 32;

    public PasswordHashResult HashPassword(string password)
    {
        ValidatePasswordPolicy(password);

        var salt = RandomNumberGenerator.GetBytes(SaltLengthBytes);
        var passwordBytes = Encoding.UTF8.GetBytes(password);
        var derived = new byte[HashLengthBytes];

        try
        {
            ComputeArgon2Id(passwordBytes, salt, DefaultMemoryKb, DefaultIterations, DefaultParallelism, derived);
            return new PasswordHashResult(
                Convert.ToBase64String(derived),
                Convert.ToBase64String(salt),
                DefaultMemoryKb,
                DefaultIterations,
                DefaultParallelism
            );
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(derived);
        }
    }

    public bool VerifyPassword(
        string candidatePassword,
        string storedHashBase64,
        string storedSaltBase64,
        int memoryKb,
        int iterations,
        int parallelism)
    {
        if (string.IsNullOrEmpty(candidatePassword) ||
            string.IsNullOrWhiteSpace(storedHashBase64) ||
            string.IsNullOrWhiteSpace(storedSaltBase64))
        {
            return false;
        }

        byte[] expectedHash;
        byte[] salt;
        try
        {
            expectedHash = Convert.FromBase64String(storedHashBase64);
            salt = Convert.FromBase64String(storedSaltBase64);
        }
        catch (FormatException)
        {
            return false;
        }

        var passwordBytes = Encoding.UTF8.GetBytes(candidatePassword);
        var candidateHash = new byte[expectedHash.Length];

        try
        {
            ComputeArgon2Id(passwordBytes, salt, memoryKb, iterations, parallelism, candidateHash);
            return CryptographicOperations.FixedTimeEquals(candidateHash, expectedHash);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
            CryptographicOperations.ZeroMemory(candidateHash);
        }
    }

    public static void ValidatePasswordPolicy(string password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new ArgumentException("Administrator password is required.");
        }

        if (password.Length < 12)
        {
            throw new ArgumentException("Administrator password must be at least 12 characters long.");
        }

        var hasUpper = false;
        var hasLower = false;
        var hasDigit = false;
        foreach (var ch in password)
        {
            if (char.IsUpper(ch)) hasUpper = true;
            else if (char.IsLower(ch)) hasLower = true;
            else if (char.IsDigit(ch)) hasDigit = true;
        }

        if (!hasUpper || !hasLower || !hasDigit)
        {
            throw new ArgumentException("Administrator password must include uppercase, lowercase, and numeric characters.");
        }
    }

    private static void ComputeArgon2Id(
        byte[] passwordBytes,
        byte[] salt,
        int memoryKb,
        int iterations,
        int parallelism,
        byte[] output)
    {
        var builder = new Argon2Parameters.Builder(Argon2Parameters.Argon2id)
            .WithVersion(Argon2Parameters.Version13)
            .WithSalt(salt)
            .WithMemoryAsKB(memoryKb)
            .WithIterations(iterations)
            .WithParallelism(parallelism);

        var generator = new Argon2BytesGenerator();
        generator.Init(builder.Build());
        generator.GenerateBytes(passwordBytes, output, 0, output.Length);
    }
}
