using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;
using TateActivationManager.Core.Models;

namespace TateActivationManager.Core.Crypto;

public sealed record GeneratedSigningKeyMaterial(
    string KeyId,
    string PublicKeyBase64,
    string PublicKeyFingerprint,
    byte[] ProtectedPrivateKeyBlob
);

public sealed record SignedTokenArtifacts(
    string TokenString,
    string PayloadJson,
    string SignatureBase64Url
);

/// <summary>
/// Implements RFC 8032 Ed25519 key generation, ephemeral DPAPI-unwrapped signing,
/// and offline signature + installation UUID verification.
/// </summary>
public sealed class Ed25519SigningService
{
    public const string TokenPrefix = "TATE1";

    private static readonly JsonSerializerOptions CanonicalJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false
    };

    private readonly IKeyProtectionService _keyProtection;

    public Ed25519SigningService(IKeyProtectionService keyProtection)
    {
        _keyProtection = keyProtection;
    }

    public GeneratedSigningKeyMaterial GenerateAndProtectKeyPair()
    {
        var generator = new Ed25519KeyPairGenerator();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var keyPair = generator.GenerateKeyPair();

        var privateParams = (Ed25519PrivateKeyParameters)keyPair.Private;
        var publicParams = (Ed25519PublicKeyParameters)keyPair.Public;

        var rawPrivateKey = privateParams.GetEncoded();
        var rawPublicKey = publicParams.GetEncoded();

        try
        {
            var protectedPrivate = _keyProtection.Protect(rawPrivateKey);
            var publicBase64 = Convert.ToBase64String(rawPublicKey);
            var fingerprint = ComputeFingerprint(rawPublicKey);
            var keyId = $"tate-ed25519-{fingerprint[..12].ToLowerInvariant()}";

            return new GeneratedSigningKeyMaterial(
                keyId,
                publicBase64,
                fingerprint,
                protectedPrivate
            );
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rawPrivateKey);
        }
    }

    public SignedTokenArtifacts SignPayload(
        ActivationTokenPayload payload,
        byte[] protectedPrivateKeyBlob)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(protectedPrivateKeyBlob);

        var payloadJson = JsonSerializer.Serialize(payload, CanonicalJsonOptions);
        var payloadBytes = Encoding.UTF8.GetBytes(payloadJson);
        var payloadBase64Url = Base64UrlEncode(payloadBytes);
        var signingInput = Encoding.ASCII.GetBytes($"{TokenPrefix}.{payloadBase64Url}");

        var rawPrivateKey = _keyProtection.Unprotect(protectedPrivateKeyBlob);
        try
        {
            var privateParams = new Ed25519PrivateKeyParameters(rawPrivateKey, 0);
            var signer = new Ed25519Signer();
            signer.Init(true, privateParams);
            signer.BlockUpdate(signingInput, 0, signingInput.Length);
            var signatureBytes = signer.GenerateSignature();
            var signatureBase64Url = Base64UrlEncode(signatureBytes);
            var tokenString = $"{TokenPrefix}.{payloadBase64Url}.{signatureBase64Url}";

            return new SignedTokenArtifacts(tokenString, payloadJson, signatureBase64Url);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(rawPrivateKey);
        }
    }

    /// <summary>
    /// Verifies an offline activation token against the embedded Ed25519 public key
    /// and an expected installation UUID. Mirrors the verification logic embedded in
    /// the Android and iOS driver applications.
    /// </summary>
    public static TokenVerificationResult VerifyTokenOffline(
        string tokenString,
        string publicKeyBase64,
        string expectedInstallationId,
        DateTimeOffset? evaluationTimeUtc = null,
        Func<string, bool>? isTokenRevokedLocally = null)
    {
        if (string.IsNullOrWhiteSpace(tokenString))
        {
            return new TokenVerificationResult(false, "Token string is empty.", null, false, false);
        }

        var parts = tokenString.Trim().Split('.');
        if (parts.Length != 3 || !string.Equals(parts[0], TokenPrefix, StringComparison.Ordinal))
        {
            return new TokenVerificationResult(false, "Invalid token envelope format. Expected TATE1.<payload>.<signature>.", null, false, false);
        }

        byte[] publicKeyBytes;
        byte[] payloadBytes;
        byte[] signatureBytes;
        try
        {
            publicKeyBytes = Convert.FromBase64String(publicKeyBase64);
            payloadBytes = Base64UrlDecode(parts[1]);
            signatureBytes = Base64UrlDecode(parts[2]);
        }
        catch (Exception)
        {
            return new TokenVerificationResult(false, "Malformed Base64/Base64Url encoding in token or public key.", null, false, false);
        }

        if (publicKeyBytes.Length != Ed25519PublicKeyParameters.KeySize ||
            signatureBytes.Length != Ed25519SignerExtensions.SignatureSize)
        {
            return new TokenVerificationResult(false, "Invalid Ed25519 public key or signature length.", null, false, false);
        }

        var signingInput = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        var publicParams = new Ed25519PublicKeyParameters(publicKeyBytes, 0);
        var verifier = new Ed25519Signer();
        verifier.Init(false, publicParams);
        verifier.BlockUpdate(signingInput, 0, signingInput.Length);

        if (!verifier.VerifySignature(signatureBytes))
        {
            return new TokenVerificationResult(false, "Ed25519 digital signature verification failed.", null, false, false);
        }

        ActivationTokenPayload? payload;
        try
        {
            var payloadJson = Encoding.UTF8.GetString(payloadBytes);
            payload = JsonSerializer.Deserialize<ActivationTokenPayload>(payloadJson, CanonicalJsonOptions);
        }
        catch (JsonException)
        {
            return new TokenVerificationResult(false, "Token payload JSON is malformed.", null, false, false);
        }

        if (payload is null)
        {
            return new TokenVerificationResult(false, "Token payload deserialized to null.", null, false, false);
        }

        if (!Guid.TryParse(expectedInstallationId, out var expectedGuid) ||
            !Guid.TryParse(payload.InstallationId, out var payloadGuid) ||
            expectedGuid != payloadGuid)
        {
            return new TokenVerificationResult(
                false,
                "Installation UUID mismatch: token is bound to a different installation.",
                payload,
                false,
                false
            );
        }

        var nowUtc = evaluationTimeUtc ?? DateTimeOffset.UtcNow;
        var isExpired = false;
        if (!string.IsNullOrWhiteSpace(payload.ExpiresAtUtc) &&
            DateTimeOffset.TryParse(payload.ExpiresAtUtc, out var expiresAt) &&
            nowUtc > expiresAt)
        {
            isExpired = true;
            return new TokenVerificationResult(
                false,
                $"Activation token expired at {expiresAt:yyyy-MM-dd HH:mm:ss} UTC.",
                payload,
                false,
                true
            );
        }

        var isRevoked = isTokenRevokedLocally?.Invoke(payload.TokenId) ?? false;
        if (isRevoked)
        {
            return new TokenVerificationResult(
                false,
                "Token ID is present in local revocation records.",
                payload,
                true,
                isExpired
            );
        }

        return new TokenVerificationResult(true, "Valid Ed25519 activation token.", payload, false, false);
    }

    public static string ComputeFingerprint(byte[] rawPublicKey)
    {
        var hash = SHA256.HashData(rawPublicKey);
        return Convert.ToHexString(hash);
    }

    public static string Base64UrlEncode(byte[] data)
    {
        return Convert.ToBase64String(data)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static byte[] Base64UrlDecode(string input)
    {
        var padded = input
            .Replace('-', '+')
            .Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
            case 0: break;
            default: throw new FormatException("Invalid Base64Url length.");
        }
        return Convert.FromBase64String(padded);
    }
}

internal static class Ed25519SignerExtensions
{
    public const int SignatureSize = 64;
}
