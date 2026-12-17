using System;
using System.Collections.Generic;
using TateActivationManager.Core.Crypto;
using TateActivationManager.Core.Data;
using TateActivationManager.Core.Models;

namespace TateActivationManager.Core.Services;

public sealed class DuplicateInstallationException : InvalidOperationException
{
    public InstallationAuthorizationRecord ExistingRecord { get; }

    public DuplicateInstallationException(string message, InstallationAuthorizationRecord existingRecord)
        : base(message)
    {
        ExistingRecord = existingRecord;
    }
}

public sealed class InstallationLimitExceededException : InvalidOperationException
{
    public int CurrentConsumed { get; }
    public int MaxAllowed { get; }

    public InstallationLimitExceededException(int currentConsumed, int maxAllowed)
        : base($"Authorization limit reached ({currentConsumed} of {maxAllowed} seats used). Increase the limit or revoke an authorization before issuing new tokens.")
    {
        CurrentConsumed = currentConsumed;
        MaxAllowed = maxAllowed;
    }
}

public sealed class ActivationManagerService
{
    private readonly ActivationRepository _repository;
    private readonly AdminSessionService _session;
    private readonly PasswordHashingService _passwordHasher;
    private readonly Ed25519SigningService _signingService;

    public ActivationManagerService(
        ActivationRepository repository,
        AdminSessionService session,
        PasswordHashingService passwordHasher,
        Ed25519SigningService signingService)
    {
        _repository = repository;
        _session = session;
        _passwordHasher = passwordHasher;
        _signingService = signingService;
    }

    public SigningKeyMetadata CompleteInitialSetup(
        string username,
        string password,
        int initialMaxInstallations,
        int inactivityLockMinutes,
        bool acknowledgeKeyLossWarning)
    {
        if (_repository.HasAdminAccount())
        {
            throw new InvalidOperationException("Initial setup has already been completed. Only one administrator account is allowed.");
        }

        if (!acknowledgeKeyLossWarning)
        {
            throw new ArgumentException("You must acknowledge the cryptographic key-loss and recovery warning before generating the signing key.");
        }

        var cleanUser = username.Trim();
        if (cleanUser.Length < 3 || cleanUser.Length > 64)
        {
            throw new ArgumentException("Administrator username must be between 3 and 64 characters.");
        }

        if (initialMaxInstallations < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(initialMaxInstallations), "Maximum installations must be at least 1.");
        }

        if (inactivityLockMinutes < 1 || inactivityLockMinutes > 240)
        {
            throw new ArgumentOutOfRangeException(nameof(inactivityLockMinutes), "Inactivity lock must be between 1 and 240 minutes.");
        }

        var hash = _passwordHasher.HashPassword(password);
        var now = DateTimeOffset.UtcNow;
        var admin = new AdminAccountRecord(
            cleanUser,
            hash.HashBase64,
            hash.SaltBase64,
            hash.MemoryKb,
            hash.Iterations,
            hash.Parallelism,
            now,
            now
        );

        var settings = new AppSettingsRecord(
            initialMaxInstallations,
            inactivityLockMinutes,
            RequirePasswordBeforeSigning: false,
            now
        );

        var keyMaterial = _signingService.GenerateAndProtectKeyPair();
        var keyRecord = new SigningKeyRecord(
            keyMaterial.KeyId,
            "Ed25519",
            keyMaterial.PublicKeyBase64,
            keyMaterial.PublicKeyFingerprint,
            keyMaterial.ProtectedPrivateKeyBlob,
            now,
            now
        );

        _repository.InitializeFirstRunSetup(admin, settings, keyRecord);
        _session.MarkUnlockedAfterInitialSetup(cleanUser);

        return new SigningKeyMetadata(
            keyRecord.KeyId,
            keyRecord.Algorithm,
            keyRecord.PublicKeyBase64,
            keyRecord.PublicKeyFingerprint,
            keyRecord.CreatedAtUtc,
            keyRecord.RecoveryWarningAcknowledgedAtUtc
        );
    }

    public DashboardMetrics GetDashboardMetrics()
    {
        _session.EnsureUnlocked();
        return _repository.GetDashboardMetrics();
    }

    public SigningKeyMetadata? GetSigningKeyMetadata()
    {
        return _repository.GetSigningKeyMetadata();
    }

    public AppSettingsRecord GetSettings()
    {
        _session.EnsureUnlocked();
        return _repository.GetSettings();
    }

    public void UpdateSettings(int maxInstallations, int inactivityLockMinutes, bool requirePasswordBeforeSigning)
    {
        _session.EnsureUnlocked();

        if (maxInstallations < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxInstallations), "Maximum installation limit must be at least 1.");
        }

        if (inactivityLockMinutes < 1 || inactivityLockMinutes > 240)
        {
            throw new ArgumentOutOfRangeException(nameof(inactivityLockMinutes), "Inactivity timeout must be between 1 and 240 minutes.");
        }

        // Explicitly preserves existing installations even when maxInstallations is reduced
        // below the current active/pending authorization count.
        var updated = new AppSettingsRecord(
            maxInstallations,
            inactivityLockMinutes,
            requirePasswordBeforeSigning,
            DateTimeOffset.UtcNow
        );

        _repository.UpdateSettings(
            updated,
            _session.AuthenticatedUsername!,
            $"Updated limits/security: MaxInstallations={maxInstallations}, LockMinutes={inactivityLockMinutes}, ReauthBeforeSign={requirePasswordBeforeSigning}."
        );
        _session.TouchActivity();
    }

    public InstallationAuthorizationRecord IssueAuthorization(
        string installationUuidInput,
        TargetPlatform platform,
        DateTimeOffset? expiresAtUtc = null,
        string? notes = null,
        string? reauthPassword = null)
    {
        _session.EnsureUnlocked();
        EnforceSigningReauthIfConfigured(reauthPassword);

        var normalizedUuid = NormalizeAndValidateUuid(installationUuidInput);
        var existing = _repository.GetActiveOrPendingForInstallation(normalizedUuid);
        if (existing is not null)
        {
            throw new DuplicateInstallationException(
                $"Installation '{normalizedUuid}' already has an active/pending authorization (Token ID: {existing.TokenId}). Use Reissue to supersede it.",
                existing
            );
        }

        var metrics = _repository.GetDashboardMetrics();
        if (metrics.CapacityConsumed >= metrics.MaxAllowedInstallations)
        {
            throw new InstallationLimitExceededException(metrics.CapacityConsumed, metrics.MaxAllowedInstallations);
        }

        var record = BuildSignedAuthorizationRecord(
            normalizedUuid,
            platform,
            expiresAtUtc,
            supersedesTokenId: null,
            notes: notes
        );

        _repository.InsertAuthorization(record, _session.AuthenticatedUsername!);
        _session.TouchActivity();
        return record;
    }

    public InstallationAuthorizationRecord ReissueAuthorization(
        string previousTokenId,
        TargetPlatform? overridePlatform = null,
        DateTimeOffset? expiresAtUtc = null,
        string reason = "Administrative reissue",
        string? reauthPassword = null)
    {
        _session.EnsureUnlocked();
        EnforceSigningReauthIfConfigured(reauthPassword);

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("A reason is required when reissuing an authorization.", nameof(reason));
        }

        var previous = _repository.GetAuthorizationByTokenId(previousTokenId)
            ?? throw new InvalidOperationException($"Authorization token '{previousTokenId}' was not found.");

        if (previous.Status is not (AuthorizationStatus.PendingConfirmation or AuthorizationStatus.Confirmed))
        {
            throw new InvalidOperationException("Only active or pending authorizations can be reissued directly. Create a new authorization for revoked entries.");
        }

        // Reissuing replaces an existing active seat, so it does not consume an additional seat.
        var platform = overridePlatform ?? previous.Platform;
        var replacement = BuildSignedAuthorizationRecord(
            previous.InstallationId,
            platform,
            expiresAtUtc,
            supersedesTokenId: previous.TokenId,
            notes: previous.Notes
        );

        _repository.ReissueAuthorization(previous, replacement, _session.AuthenticatedUsername!, reason.Trim());
        _session.TouchActivity();
        return replacement;
    }

    public void RevokeAuthorization(string tokenId, string reason)
    {
        _session.EnsureUnlocked();
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("A revocation reason is required for audit records.", nameof(reason));
        }

        _repository.RevokeAuthorization(tokenId, reason.Trim(), _session.AuthenticatedUsername!);
        _session.TouchActivity();
    }

    public void ConfirmActivationManually(string tokenId, string note)
    {
        _session.EnsureUnlocked();
        var cleanNote = string.IsNullOrWhiteSpace(note)
            ? "Confirmed via offline driver verification exchange."
            : note.Trim();
        _repository.MarkConfirmedManually(tokenId, cleanNote, _session.AuthenticatedUsername!);
        _session.TouchActivity();
    }

    public IReadOnlyList<InstallationAuthorizationRecord> SearchAuthorizations(string? query = null, AuthorizationStatus? statusFilter = null)
    {
        _session.EnsureUnlocked();
        return _repository.SearchAuthorizations(query, statusFilter);
    }

    public IReadOnlyList<RevocationRecord> GetRevocationRecords()
    {
        _session.EnsureUnlocked();
        return _repository.GetRevocationRecords();
    }

    public IReadOnlyList<AuditEventRecord> GetRecentAuditEvents(int limit = 100)
    {
        _session.EnsureUnlocked();
        return _repository.GetRecentAuditEvents(limit);
    }

    public TokenVerificationResult VerifyTokenAgainstLocalDatabase(
        string tokenString,
        string expectedInstallationId,
        DateTimeOffset? evaluationTimeUtc = null)
    {
        var keyMeta = _repository.GetSigningKeyMetadata()
            ?? throw new InvalidOperationException("No signing key has been initialized.");

        return Ed25519SigningService.VerifyTokenOffline(
            tokenString,
            keyMeta.PublicKeyBase64,
            expectedInstallationId,
            evaluationTimeUtc,
            tokenId => _repository.IsTokenRevoked(tokenId)
        );
    }

    public void ExportVerifiedBackup(string destinationPath)
    {
        _session.EnsureUnlocked();
        _repository.ExportVerifiedBackup(destinationPath, _session.AuthenticatedUsername!);
        _session.TouchActivity();
    }

    public static string NormalizeAndValidateUuid(string installationUuidInput)
    {
        if (!Guid.TryParse(installationUuidInput?.Trim(), out var parsed) || parsed == Guid.Empty)
        {
            throw new ArgumentException("Please enter a valid non-empty TATE installation UUID (RFC 4122 format).");
        }

        return parsed.ToString("D").ToLowerInvariant();
    }

    private void EnforceSigningReauthIfConfigured(string? reauthPassword)
    {
        var settings = _repository.GetSettings();
        if (!settings.RequirePasswordBeforeSigning) return;

        if (string.IsNullOrEmpty(reauthPassword) || !_session.VerifyCurrentPassword(reauthPassword))
        {
            throw new UnauthorizedAccessException("Administrator password re-verification failed before signing.");
        }
    }

    private InstallationAuthorizationRecord BuildSignedAuthorizationRecord(
        string normalizedUuid,
        TargetPlatform platform,
        DateTimeOffset? expiresAtUtc,
        string? supersedesTokenId,
        string? notes)
    {
        var now = DateTimeOffset.UtcNow;
        if (expiresAtUtc.HasValue && expiresAtUtc.Value <= now)
        {
            throw new ArgumentException("Optional expiry date must be in the future.");
        }

        var keyRecord = _repository.GetSigningKeyRecordForSigning()
            ?? throw new InvalidOperationException("Signing key is missing. Cannot sign activation token.");

        var tokenId = Guid.NewGuid().ToString("D").ToLowerInvariant();
        var payload = new ActivationTokenPayload(
            SchemaVersion: 1,
            TokenId: tokenId,
            InstallationId: normalizedUuid,
            Platform: platform.ToString().ToLowerInvariant(),
            IssuedAtUtc: now.ToString("O"),
            ExpiresAtUtc: expiresAtUtc?.ToUniversalTime().ToString("O"),
            Status: "authorized",
            KeyId: keyRecord.KeyId
        );

        var signed = _signingService.SignPayload(payload, keyRecord.ProtectedPrivateKey);

        return new InstallationAuthorizationRecord(
            TokenId: tokenId,
            InstallationId: normalizedUuid,
            Platform: platform,
            IssuedAtUtc: now,
            ExpiresAtUtc: expiresAtUtc?.ToUniversalTime(),
            Status: AuthorizationStatus.PendingConfirmation,
            TokenString: signed.TokenString,
            PayloadJson: signed.PayloadJson,
            SignatureBase64Url: signed.SignatureBase64Url,
            KeyId: keyRecord.KeyId,
            ConfirmedAtUtc: null,
            ConfirmationNote: null,
            SupersedesTokenId: supersedesTokenId,
            Notes: string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        );
    }
}
