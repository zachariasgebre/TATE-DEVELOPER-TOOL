using System;
using System.Text;
using TateActivationManager.Core.Crypto;
using TateActivationManager.Core.Models;
using Xunit;

namespace TateActivationManager.Tests;

public sealed class Ed25519SignatureTests
{
    [Fact]
    public void ValidSignedToken_VerifiesOfflineWithPublicKeyAndMatchingUuid()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin();
        var keyMeta = ctx.ManagerService.GetSigningKeyMetadata()!;
        var installationId = Guid.NewGuid().ToString("D");

        var record = ctx.ManagerService.IssueAuthorization(
            installationId,
            TargetPlatform.Android,
            DateTimeOffset.UtcNow.AddDays(30)
        );

        var result = Ed25519SigningService.VerifyTokenOffline(
            record.TokenString,
            keyMeta.PublicKeyBase64,
            installationId
        );

        Assert.True(result.IsValid);
        Assert.NotNull(result.Payload);
        Assert.Equal(record.TokenId, result.Payload!.TokenId);
        Assert.Equal(installationId.ToLowerInvariant(), result.Payload.InstallationId);
        Assert.Equal("android", result.Payload.Platform);
        Assert.False(result.IsExpired);
        Assert.False(result.IsRevokedLocally);
    }

    [Fact]
    public void TamperedSignature_FailsOfflineVerification()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin();
        var keyMeta = ctx.ManagerService.GetSigningKeyMetadata()!;
        var installationId = Guid.NewGuid().ToString("D");

        var record = ctx.ManagerService.IssueAuthorization(installationId, TargetPlatform.iOS);
        var parts = record.TokenString.Split('.');
        var sigChars = parts[2].ToCharArray();
        sigChars[0] = sigChars[0] == 'A' ? 'B' : 'A';
        var tamperedToken = $"{parts[0]}.{parts[1]}.{new string(sigChars)}";

        var result = Ed25519SigningService.VerifyTokenOffline(
            tamperedToken,
            keyMeta.PublicKeyBase64,
            installationId
        );

        Assert.False(result.IsValid);
        Assert.Contains("signature verification failed", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TamperedPayload_FailsOfflineVerification()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin();
        var keyMeta = ctx.ManagerService.GetSigningKeyMetadata()!;
        var installationId = Guid.NewGuid().ToString("D");
        var attackerUuid = Guid.NewGuid().ToString("D");

        var record = ctx.ManagerService.IssueAuthorization(installationId, TargetPlatform.Android);
        var parts = record.TokenString.Split('.');
        var tamperedPayloadJson = record.PayloadJson.Replace(installationId.ToLowerInvariant(), attackerUuid.ToLowerInvariant());
        var tamperedPayloadB64Url = Ed25519SigningService.Base64UrlEncode(Encoding.UTF8.GetBytes(tamperedPayloadJson));
        var forgedToken = $"{parts[0]}.{tamperedPayloadB64Url}.{parts[2]}";

        var result = Ed25519SigningService.VerifyTokenOffline(
            forgedToken,
            keyMeta.PublicKeyBase64,
            attackerUuid
        );

        Assert.False(result.IsValid);
        Assert.Contains("signature verification failed", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void InstallationUuidMismatch_FailsVerificationEvenWithValidSignature()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin();
        var keyMeta = ctx.ManagerService.GetSigningKeyMetadata()!;
        var authorizedUuid = Guid.NewGuid().ToString("D");
        var differentDeviceUuid = Guid.NewGuid().ToString("D");

        var record = ctx.ManagerService.IssueAuthorization(authorizedUuid, TargetPlatform.iOS);

        var result = Ed25519SigningService.VerifyTokenOffline(
            record.TokenString,
            keyMeta.PublicKeyBase64,
            differentDeviceUuid
        );

        Assert.False(result.IsValid);
        Assert.Contains("mismatch", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExpiredToken_FailsVerificationAfterExpiryTimestamp()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin();
        var keyMeta = ctx.ManagerService.GetSigningKeyMetadata()!;
        var installationId = Guid.NewGuid().ToString("D");
        var expiry = DateTimeOffset.UtcNow.AddDays(7);

        var record = ctx.ManagerService.IssueAuthorization(installationId, TargetPlatform.Android, expiry);

        var futureCheck = Ed25519SigningService.VerifyTokenOffline(
            record.TokenString,
            keyMeta.PublicKeyBase64,
            installationId,
            evaluationTimeUtc: expiry.AddMinutes(1)
        );

        Assert.False(futureCheck.IsValid);
        Assert.True(futureCheck.IsExpired);
    }
}
