using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using TateActivationManager.Core.Models;

namespace TateActivationManager.Core.Data;

public sealed class ActivationRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public ActivationRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public string DatabasePath => _connectionFactory.DatabasePath;

    public bool HasAdminAccount()
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM admin_account;";
        var count = Convert.ToInt32(cmd.ExecuteScalar());
        return count > 0;
    }

    public AdminAccountRecord? GetAdminAccount()
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT username, password_hash_base64, password_salt_base64,
                   argon2_memory_kb, argon2_iterations, argon2_parallelism,
                   created_at_utc, password_updated_at_utc
            FROM admin_account
            WHERE id = 1;
            """;
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        return new AdminAccountRecord(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetInt32(3),
            reader.GetInt32(4),
            reader.GetInt32(5),
            DateTimeOffset.Parse(reader.GetString(6)),
            DateTimeOffset.Parse(reader.GetString(7))
        );
    }

    public void InitializeFirstRunSetup(
        AdminAccountRecord admin,
        AppSettingsRecord settings,
        SigningKeyRecord signingKey)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = conn.BeginTransaction();

        using (var checkCmd = conn.CreateCommand())
        {
            checkCmd.Transaction = tx;
            checkCmd.CommandText = "SELECT COUNT(1) FROM admin_account;";
            if (Convert.ToInt32(checkCmd.ExecuteScalar()) > 0)
            {
                throw new InvalidOperationException("Administrator account has already been initialized.");
            }
        }

        using (var checkKeyCmd = conn.CreateCommand())
        {
            checkKeyCmd.Transaction = tx;
            checkKeyCmd.CommandText = "SELECT COUNT(1) FROM signing_keys;";
            if (Convert.ToInt32(checkKeyCmd.ExecuteScalar()) > 0)
            {
                throw new InvalidOperationException("Signing key already exists and cannot be silently replaced.");
            }
        }

        using (var adminCmd = conn.CreateCommand())
        {
            adminCmd.Transaction = tx;
            adminCmd.CommandText = """
                INSERT INTO admin_account (
                    id, username, password_hash_base64, password_salt_base64,
                    argon2_memory_kb, argon2_iterations, argon2_parallelism,
                    created_at_utc, password_updated_at_utc
                ) VALUES (
                    1, $username, $hash, $salt,
                    $mem, $iter, $par,
                    $created, $updated
                );
                """;
            adminCmd.Parameters.AddWithValue("$username", admin.Username);
            adminCmd.Parameters.AddWithValue("$hash", admin.PasswordHashBase64);
            adminCmd.Parameters.AddWithValue("$salt", admin.PasswordSaltBase64);
            adminCmd.Parameters.AddWithValue("$mem", admin.Argon2MemoryKb);
            adminCmd.Parameters.AddWithValue("$iter", admin.Argon2Iterations);
            adminCmd.Parameters.AddWithValue("$par", admin.Argon2Parallelism);
            adminCmd.Parameters.AddWithValue("$created", admin.CreatedAtUtc.ToString("O"));
            adminCmd.Parameters.AddWithValue("$updated", admin.PasswordUpdatedAtUtc.ToString("O"));
            adminCmd.ExecuteNonQuery();
        }

        using (var settingsCmd = conn.CreateCommand())
        {
            settingsCmd.Transaction = tx;
            settingsCmd.CommandText = """
                INSERT INTO app_settings (
                    id, max_installations, inactivity_lock_minutes,
                    require_password_before_signing, updated_at_utc
                ) VALUES (
                    1, $maxInst, $lockMin, $reauth, $updated
                );
                """;
            settingsCmd.Parameters.AddWithValue("$maxInst", settings.MaxInstallations);
            settingsCmd.Parameters.AddWithValue("$lockMin", settings.InactivityLockMinutes);
            settingsCmd.Parameters.AddWithValue("$reauth", settings.RequirePasswordBeforeSigning ? 1 : 0);
            settingsCmd.Parameters.AddWithValue("$updated", settings.UpdatedAtUtc.ToString("O"));
            settingsCmd.ExecuteNonQuery();
        }

        using (var keyCmd = conn.CreateCommand())
        {
            keyCmd.Transaction = tx;
            keyCmd.CommandText = """
                INSERT INTO signing_keys (
                    id, key_id, algorithm, public_key_base64, public_key_fingerprint,
                    protected_private_key, created_at_utc, recovery_warning_acknowledged_at_utc
                ) VALUES (
                    1, $keyId, $alg, $pub, $fp,
                    $priv, $created, $ack
                );
                """;
            keyCmd.Parameters.AddWithValue("$keyId", signingKey.KeyId);
            keyCmd.Parameters.AddWithValue("$alg", signingKey.Algorithm);
            keyCmd.Parameters.AddWithValue("$pub", signingKey.PublicKeyBase64);
            keyCmd.Parameters.AddWithValue("$fp", signingKey.PublicKeyFingerprint);
            keyCmd.Parameters.AddWithValue("$priv", signingKey.ProtectedPrivateKey);
            keyCmd.Parameters.AddWithValue("$created", signingKey.CreatedAtUtc.ToString("O"));
            keyCmd.Parameters.AddWithValue("$ack", signingKey.RecoveryWarningAcknowledgedAtUtc.ToString("O"));
            keyCmd.ExecuteNonQuery();
        }

        InsertAuditEvent(conn, tx, "SYSTEM_INITIALIZED", admin.Username, signingKey.KeyId,
            $"Initialized single administrator account '{admin.Username}' and DPAPI-protected Ed25519 key '{signingKey.KeyId}'.");

        tx.Commit();
    }

    public void UpdateAdminPassword(
        string username,
        string newHashBase64,
        string newSaltBase64,
        int memoryKb,
        int iterations,
        int parallelism)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE admin_account
            SET password_hash_base64 = $hash,
                password_salt_base64 = $salt,
                argon2_memory_kb = $mem,
                argon2_iterations = $iter,
                argon2_parallelism = $par,
                password_updated_at_utc = $updated
            WHERE id = 1 AND username = $username;
            """;
        cmd.Parameters.AddWithValue("$hash", newHashBase64);
        cmd.Parameters.AddWithValue("$salt", newSaltBase64);
        cmd.Parameters.AddWithValue("$mem", memoryKb);
        cmd.Parameters.AddWithValue("$iter", iterations);
        cmd.Parameters.AddWithValue("$par", parallelism);
        cmd.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$username", username);

        var affected = cmd.ExecuteNonQuery();
        if (affected != 1)
        {
            throw new InvalidOperationException("Failed to update administrator password.");
        }

        InsertAuditEvent(conn, tx, "PASSWORD_CHANGED", username, null, "Administrator password updated.");
        tx.Commit();
    }

    public AppSettingsRecord GetSettings()
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT max_installations, inactivity_lock_minutes, require_password_before_signing, updated_at_utc
            FROM app_settings
            WHERE id = 1;
            """;
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
        {
            return new AppSettingsRecord(100, 10, false, DateTimeOffset.UtcNow);
        }

        return new AppSettingsRecord(
            reader.GetInt32(0),
            reader.GetInt32(1),
            reader.GetInt32(2) == 1,
            DateTimeOffset.Parse(reader.GetString(3))
        );
    }

    public void UpdateSettings(AppSettingsRecord settings, string actorUsername, string auditSummary)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE app_settings
            SET max_installations = $maxInst,
                inactivity_lock_minutes = $lockMin,
                require_password_before_signing = $reauth,
                updated_at_utc = $updated
            WHERE id = 1;
            """;
        cmd.Parameters.AddWithValue("$maxInst", settings.MaxInstallations);
        cmd.Parameters.AddWithValue("$lockMin", settings.InactivityLockMinutes);
        cmd.Parameters.AddWithValue("$reauth", settings.RequirePasswordBeforeSigning ? 1 : 0);
        cmd.Parameters.AddWithValue("$updated", settings.UpdatedAtUtc.ToString("O"));
        cmd.ExecuteNonQuery();

        InsertAuditEvent(conn, tx, "SETTINGS_UPDATED", actorUsername, null, auditSummary);
        tx.Commit();
    }

    public SigningKeyMetadata? GetSigningKeyMetadata()
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT key_id, algorithm, public_key_base64, public_key_fingerprint,
                   created_at_utc, recovery_warning_acknowledged_at_utc
            FROM signing_keys
            WHERE id = 1;
            """;
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        return new SigningKeyMetadata(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            DateTimeOffset.Parse(reader.GetString(4)),
            DateTimeOffset.Parse(reader.GetString(5))
        );
    }

    public SigningKeyRecord? GetSigningKeyRecordForSigning()
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT key_id, algorithm, public_key_base64, public_key_fingerprint,
                   protected_private_key, created_at_utc, recovery_warning_acknowledged_at_utc
            FROM signing_keys
            WHERE id = 1;
            """;
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;

        var protectedBlob = (byte[])reader[4];
        return new SigningKeyRecord(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            protectedBlob,
            DateTimeOffset.Parse(reader.GetString(5)),
            DateTimeOffset.Parse(reader.GetString(6))
        );
    }

    public DashboardMetrics GetDashboardMetrics()
    {
        using var conn = _connectionFactory.OpenConnection();
        var settings = GetSettings();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                COUNT(1) AS total_issued,
                SUM(CASE WHEN status = 'Confirmed' THEN 1 ELSE 0 END) AS confirmed_count,
                SUM(CASE WHEN status = 'PendingConfirmation' THEN 1 ELSE 0 END) AS pending_count,
                SUM(CASE WHEN status = 'Revoked' THEN 1 ELSE 0 END) AS revoked_count,
                SUM(CASE WHEN status = 'Superseded' THEN 1 ELSE 0 END) AS superseded_count
            FROM installation_authorizations;
            """;
        using var reader = cmd.ExecuteReader();
        reader.Read();

        var total = reader.IsDBNull(0) ? 0 : reader.GetInt32(0);
        var confirmed = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
        var pending = reader.IsDBNull(2) ? 0 : reader.GetInt32(2);
        var revoked = reader.IsDBNull(3) ? 0 : reader.GetInt32(3);
        var superseded = reader.IsDBNull(4) ? 0 : reader.GetInt32(4);

        var activeCapacityUsed = confirmed + pending;
        var remaining = Math.Max(0, settings.MaxInstallations - activeCapacityUsed);

        return new DashboardMetrics(
            total,
            settings.MaxInstallations,
            remaining,
            confirmed,
            pending,
            revoked,
            superseded
        );
    }

    public InstallationAuthorizationRecord? GetActiveOrPendingForInstallation(string installationId)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT token_id, installation_id, platform, issued_at_utc, expires_at_utc, status,
                   token_string, payload_json, signature_base64url, key_id,
                   confirmed_at_utc, confirmation_note, supersedes_token_id, notes
            FROM installation_authorizations
            WHERE installation_id = $instId
              AND status IN ('PendingConfirmation', 'Confirmed')
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$instId", installationId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadAuthorization(reader) : null;
    }

    public InstallationAuthorizationRecord? GetAuthorizationByTokenId(string tokenId)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT token_id, installation_id, platform, issued_at_utc, expires_at_utc, status,
                   token_string, payload_json, signature_base64url, key_id,
                   confirmed_at_utc, confirmation_note, supersedes_token_id, notes
            FROM installation_authorizations
            WHERE token_id = $tokenId;
            """;
        cmd.Parameters.AddWithValue("$tokenId", tokenId);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadAuthorization(reader) : null;
    }

    public IReadOnlyList<InstallationAuthorizationRecord> SearchAuthorizations(string? query = null, AuthorizationStatus? statusFilter = null)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();

        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(query))
        {
            clauses.Add("(installation_id LIKE $q OR token_id LIKE $q OR platform LIKE $q)");
            cmd.Parameters.AddWithValue("$q", $"%{query.Trim()}%");
        }

        if (statusFilter.HasValue)
        {
            clauses.Add("status = $status");
            cmd.Parameters.AddWithValue("$status", statusFilter.Value.ToString());
        }

        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : string.Empty;
        cmd.CommandText = $"""
            SELECT token_id, installation_id, platform, issued_at_utc, expires_at_utc, status,
                   token_string, payload_json, signature_base64url, key_id,
                   confirmed_at_utc, confirmation_note, supersedes_token_id, notes
            FROM installation_authorizations
            {where}
            ORDER BY issued_at_utc DESC;
            """;

        var list = new List<InstallationAuthorizationRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadAuthorization(reader));
        }

        return list;
    }

    public void InsertAuthorization(InstallationAuthorizationRecord record, string actorUsername)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = conn.BeginTransaction();

        InsertAuthorizationRow(conn, tx, record);
        InsertAuditEvent(conn, tx, "AUTHORIZATION_ISSUED", actorUsername, record.TokenId,
            $"Issued {record.Platform} authorization for installation {record.InstallationId}.");

        tx.Commit();
    }

    public void ReissueAuthorization(
        InstallationAuthorizationRecord previousRecord,
        InstallationAuthorizationRecord newRecord,
        string actorUsername,
        string reason)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = conn.BeginTransaction();

        using (var updateOld = conn.CreateCommand())
        {
            updateOld.Transaction = tx;
            updateOld.CommandText = """
                UPDATE installation_authorizations
                SET status = 'Superseded'
                WHERE token_id = $oldTokenId
                  AND status IN ('PendingConfirmation', 'Confirmed');
                """;
            updateOld.Parameters.AddWithValue("$oldTokenId", previousRecord.TokenId);
            if (updateOld.ExecuteNonQuery() != 1)
            {
                throw new InvalidOperationException("Prior authorization is no longer active and cannot be superseded.");
            }
        }

        InsertRevocationRow(conn, tx, new RevocationRecord(
            0,
            previousRecord.TokenId,
            previousRecord.InstallationId,
            DateTimeOffset.UtcNow,
            $"Superseded by reissue ({newRecord.TokenId}): {reason}",
            actorUsername
        ));

        InsertAuthorizationRow(conn, tx, newRecord);
        InsertAuditEvent(conn, tx, "AUTHORIZATION_REISSUED", actorUsername, newRecord.TokenId,
            $"Reissued {newRecord.Platform} authorization for {newRecord.InstallationId}; superseded {previousRecord.TokenId}.");

        tx.Commit();
    }

    public void RevokeAuthorization(string tokenId, string reason, string actorUsername)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = conn.BeginTransaction();

        string installationId;
        string currentStatus;
        using (var getCmd = conn.CreateCommand())
        {
            getCmd.Transaction = tx;
            getCmd.CommandText = "SELECT installation_id, status FROM installation_authorizations WHERE token_id = $tokenId;";
            getCmd.Parameters.AddWithValue("$tokenId", tokenId);
            using var reader = getCmd.ExecuteReader();
            if (!reader.Read())
            {
                throw new InvalidOperationException($"Token ID '{tokenId}' was not found.");
            }
            installationId = reader.GetString(0);
            currentStatus = reader.GetString(1);
        }

        if (currentStatus == AuthorizationStatus.Revoked.ToString())
        {
            throw new InvalidOperationException("Authorization is already revoked.");
        }

        using (var updateCmd = conn.CreateCommand())
        {
            updateCmd.Transaction = tx;
            updateCmd.CommandText = """
                UPDATE installation_authorizations
                SET status = 'Revoked'
                WHERE token_id = $tokenId;
                """;
            updateCmd.Parameters.AddWithValue("$tokenId", tokenId);
            updateCmd.ExecuteNonQuery();
        }

        var now = DateTimeOffset.UtcNow;
        InsertRevocationRow(conn, tx, new RevocationRecord(0, tokenId, installationId, now, reason, actorUsername));
        InsertAuditEvent(conn, tx, "AUTHORIZATION_REVOKED", actorUsername, tokenId,
            $"Revoked authorization for installation {installationId}. Reason: {reason}");

        tx.Commit();
    }

    public void MarkConfirmedManually(string tokenId, string note, string actorUsername)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE installation_authorizations
            SET status = 'Confirmed',
                confirmed_at_utc = $confirmedAt,
                confirmation_note = $note
            WHERE token_id = $tokenId
              AND status = 'PendingConfirmation';
            """;
        cmd.Parameters.AddWithValue("$confirmedAt", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$note", note);
        cmd.Parameters.AddWithValue("$tokenId", tokenId);

        if (cmd.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException("Only pending authorizations can be marked confirmed.");
        }

        InsertAuditEvent(conn, tx, "ACTIVATION_CONFIRMED", actorUsername, tokenId,
            $"Marked authorization {tokenId} as confirmed offline. Note: {note}");
        tx.Commit();
    }

    public bool IsTokenRevoked(string tokenId)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM revocation_records WHERE token_id = $tokenId;";
        cmd.Parameters.AddWithValue("$tokenId", tokenId);
        return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
    }

    public IReadOnlyList<RevocationRecord> GetRevocationRecords()
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, token_id, installation_id, revoked_at_utc, reason, revoked_by
            FROM revocation_records
            ORDER BY revoked_at_utc DESC;
            """;
        var list = new List<RevocationRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new RevocationRecord(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                DateTimeOffset.Parse(reader.GetString(3)),
                reader.GetString(4),
                reader.GetString(5)
            ));
        }
        return list;
    }

    public IReadOnlyList<AuditEventRecord> GetRecentAuditEvents(int limit = 100)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, occurred_at_utc, event_type, actor_username, target_id, summary
            FROM audit_events
            ORDER BY id DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", limit);
        var list = new List<AuditEventRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new AuditEventRecord(
                reader.GetInt64(0),
                DateTimeOffset.Parse(reader.GetString(1)),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetString(5)
            ));
        }
        return list;
    }

    public void RecordAuditEvent(string eventType, string actorUsername, string? targetId, string summary)
    {
        using var conn = _connectionFactory.OpenConnection();
        using var tx = conn.BeginTransaction();
        InsertAuditEvent(conn, tx, eventType, actorUsername, targetId, summary);
        tx.Commit();
    }

    public void ExportVerifiedBackup(string destinationFilePath, string actorUsername)
    {
        var fullDest = Path.GetFullPath(destinationFilePath);
        var destDir = Path.GetDirectoryName(fullDest);
        if (!string.IsNullOrWhiteSpace(destDir))
        {
            Directory.CreateDirectory(destDir);
        }

        using var sourceConn = _connectionFactory.OpenConnection();
        using var destConn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = fullDest,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString());

        destConn.Open();
        sourceConn.BackupDatabase(destConn);

        RecordAuditEvent("DATABASE_BACKUP", actorUsername, null, $"Created local SQLite backup at '{fullDest}'.");
    }

    private static void InsertAuthorizationRow(SqliteConnection conn, SqliteTransaction tx, InstallationAuthorizationRecord r)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO installation_authorizations (
                token_id, installation_id, platform, issued_at_utc, expires_at_utc,
                status, token_string, payload_json, signature_base64url, key_id,
                confirmed_at_utc, confirmation_note, supersedes_token_id, notes
            ) VALUES (
                $tokenId, $instId, $platform, $issuedAt, $expiresAt,
                $status, $tokenStr, $payloadJson, $sig, $keyId,
                $confirmedAt, $confNote, $supersedes, $notes
            );
            """;
        cmd.Parameters.AddWithValue("$tokenId", r.TokenId);
        cmd.Parameters.AddWithValue("$instId", r.InstallationId);
        cmd.Parameters.AddWithValue("$platform", r.Platform.ToString());
        cmd.Parameters.AddWithValue("$issuedAt", r.IssuedAtUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$expiresAt", r.ExpiresAtUtc.HasValue ? r.ExpiresAtUtc.Value.ToString("O") : DBNull.Value);
        cmd.Parameters.AddWithValue("$status", r.Status.ToString());
        cmd.Parameters.AddWithValue("$tokenStr", r.TokenString);
        cmd.Parameters.AddWithValue("$payloadJson", r.PayloadJson);
        cmd.Parameters.AddWithValue("$sig", r.SignatureBase64Url);
        cmd.Parameters.AddWithValue("$keyId", r.KeyId);
        cmd.Parameters.AddWithValue("$confirmedAt", r.ConfirmedAtUtc.HasValue ? r.ConfirmedAtUtc.Value.ToString("O") : DBNull.Value);
        cmd.Parameters.AddWithValue("$confNote", (object?)r.ConfirmationNote ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$supersedes", (object?)r.SupersedesTokenId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$notes", (object?)r.Notes ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    private static void InsertRevocationRow(SqliteConnection conn, SqliteTransaction tx, RevocationRecord rec)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT OR IGNORE INTO revocation_records (
                token_id, installation_id, revoked_at_utc, reason, revoked_by
            ) VALUES (
                $tokenId, $instId, $revokedAt, $reason, $revokedBy
            );
            """;
        cmd.Parameters.AddWithValue("$tokenId", rec.TokenId);
        cmd.Parameters.AddWithValue("$instId", rec.InstallationId);
        cmd.Parameters.AddWithValue("$revokedAt", rec.RevokedAtUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$reason", rec.Reason);
        cmd.Parameters.AddWithValue("$revokedBy", rec.RevokedBy);
        cmd.ExecuteNonQuery();
    }

    private static void InsertAuditEvent(
        SqliteConnection conn,
        SqliteTransaction tx,
        string eventType,
        string actorUsername,
        string? targetId,
        string summary)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO audit_events (occurred_at_utc, event_type, actor_username, target_id, summary)
            VALUES ($at, $type, $actor, $target, $summary);
            """;
        cmd.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$type", eventType);
        cmd.Parameters.AddWithValue("$actor", actorUsername);
        cmd.Parameters.AddWithValue("$target", (object?)targetId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$summary", summary);
        cmd.ExecuteNonQuery();
    }

    private static InstallationAuthorizationRecord ReadAuthorization(SqliteDataReader reader)
    {
        return new InstallationAuthorizationRecord(
            reader.GetString(0),
            reader.GetString(1),
            Enum.Parse<TargetPlatform>(reader.GetString(2), ignoreCase: false),
            DateTimeOffset.Parse(reader.GetString(3)),
            reader.IsDBNull(4) ? null : DateTimeOffset.Parse(reader.GetString(4)),
            Enum.Parse<AuthorizationStatus>(reader.GetString(5), ignoreCase: false),
            reader.GetString(6),
            reader.GetString(7),
            reader.GetString(8),
            reader.GetString(9),
            reader.IsDBNull(10) ? null : DateTimeOffset.Parse(reader.GetString(10)),
            reader.IsDBNull(11) ? null : reader.GetString(11),
            reader.IsDBNull(12) ? null : reader.GetString(12),
            reader.IsDBNull(13) ? null : reader.GetString(13)
        );
    }
}
