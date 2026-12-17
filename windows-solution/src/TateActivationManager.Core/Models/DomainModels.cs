using System;

namespace TateActivationManager.Core.Models;

public enum TargetPlatform
{
    Android,
    iOS
}

public enum AuthorizationStatus
{
    PendingConfirmation,
    Confirmed,
    Revoked,
    Superseded
}

public sealed record AdminAccountRecord(
    string Username,
    string PasswordHashBase64,
    string PasswordSaltBase64,
    int Argon2MemoryKb,
    int Argon2Iterations,
    int Argon2Parallelism,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset PasswordUpdatedAtUtc
);

public sealed record AppSettingsRecord(
    int MaxInstallations,
    int InactivityLockMinutes,
    bool RequirePasswordBeforeSigning,
    DateTimeOffset UpdatedAtUtc
);

public sealed record SigningKeyMetadata(
    string KeyId,
    string Algorithm,
    string PublicKeyBase64,
    string PublicKeyFingerprint,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset RecoveryWarningAcknowledgedAtUtc
);

public sealed record SigningKeyRecord(
    string KeyId,
    string Algorithm,
    string PublicKeyBase64,
    string PublicKeyFingerprint,
    byte[] ProtectedPrivateKey,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset RecoveryWarningAcknowledgedAtUtc
);

public sealed record ActivationTokenPayload(
    int SchemaVersion,
    string TokenId,
    string InstallationId,
    string Platform,
    string IssuedAtUtc,
    string? ExpiresAtUtc,
    string Status,
    string KeyId
);

public sealed record InstallationAuthorizationRecord(
    string TokenId,
    string InstallationId,
    TargetPlatform Platform,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    AuthorizationStatus Status,
    string TokenString,
    string PayloadJson,
    string SignatureBase64Url,
    string KeyId,
    DateTimeOffset? ConfirmedAtUtc,
    string? ConfirmationNote,
    string? SupersedesTokenId,
    string? Notes
);

public sealed record RevocationRecord(
    long Id,
    string TokenId,
    string InstallationId,
    DateTimeOffset RevokedAtUtc,
    string Reason,
    string RevokedBy
);

public sealed record AuditEventRecord(
    long Id,
    DateTimeOffset OccurredAtUtc,
    string EventType,
    string ActorUsername,
    string? TargetId,
    string Summary
);

public sealed record DashboardMetrics(
    int TotalAuthorizationsIssued,
    int MaxAllowedInstallations,
    int RemainingAuthorizationCapacity,
    int ActiveConfirmedCount,
    int PendingConfirmationCount,
    int RevokedCount,
    int SupersededCount
)
{
    public int CapacityConsumed => ActiveConfirmedCount + PendingConfirmationCount;
}

public sealed record TokenVerificationResult(
    bool IsValid,
    string Message,
    ActivationTokenPayload? Payload,
    bool IsRevokedLocally,
    bool IsExpired
);
