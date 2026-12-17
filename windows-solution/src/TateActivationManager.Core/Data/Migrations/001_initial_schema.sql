-- Migration 001: Initial schema for TATE Developer Activation Manager
-- Enforces single administrator account, single active Ed25519 signing key,
-- duplicate installation protection, and local revocation records.

CREATE TABLE IF NOT EXISTS schema_migrations (
    version INTEGER PRIMARY KEY,
    name TEXT NOT NULL,
    applied_at_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS admin_account (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    username TEXT NOT NULL UNIQUE,
    password_hash_base64 TEXT NOT NULL,
    password_salt_base64 TEXT NOT NULL,
    argon2_memory_kb INTEGER NOT NULL,
    argon2_iterations INTEGER NOT NULL,
    argon2_parallelism INTEGER NOT NULL,
    created_at_utc TEXT NOT NULL,
    password_updated_at_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS app_settings (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    max_installations INTEGER NOT NULL CHECK (max_installations >= 1),
    inactivity_lock_minutes INTEGER NOT NULL CHECK (inactivity_lock_minutes >= 1 AND inactivity_lock_minutes <= 240),
    require_password_before_signing INTEGER NOT NULL DEFAULT 0 CHECK (require_password_before_signing IN (0, 1)),
    updated_at_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS signing_keys (
    id INTEGER PRIMARY KEY CHECK (id = 1),
    key_id TEXT NOT NULL UNIQUE,
    algorithm TEXT NOT NULL CHECK (algorithm = 'Ed25519'),
    public_key_base64 TEXT NOT NULL,
    public_key_fingerprint TEXT NOT NULL,
    protected_private_key BLOB NOT NULL,
    created_at_utc TEXT NOT NULL,
    recovery_warning_acknowledged_at_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS installation_authorizations (
    token_id TEXT PRIMARY KEY,
    installation_id TEXT NOT NULL,
    platform TEXT NOT NULL CHECK (platform IN ('Android', 'iOS')),
    issued_at_utc TEXT NOT NULL,
    expires_at_utc TEXT NULL,
    status TEXT NOT NULL CHECK (status IN ('PendingConfirmation', 'Confirmed', 'Revoked', 'Superseded')),
    token_string TEXT NOT NULL,
    payload_json TEXT NOT NULL,
    signature_base64url TEXT NOT NULL,
    key_id TEXT NOT NULL,
    confirmed_at_utc TEXT NULL,
    confirmation_note TEXT NULL,
    supersedes_token_id TEXT NULL,
    notes TEXT NULL
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_installation_active_auth
    ON installation_authorizations (installation_id)
    WHERE status IN ('PendingConfirmation', 'Confirmed');

CREATE INDEX IF NOT EXISTS ix_installation_authorizations_installation_id
    ON installation_authorizations (installation_id);

CREATE INDEX IF NOT EXISTS ix_installation_authorizations_status
    ON installation_authorizations (status);

CREATE TABLE IF NOT EXISTS revocation_records (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    token_id TEXT NOT NULL UNIQUE,
    installation_id TEXT NOT NULL,
    revoked_at_utc TEXT NOT NULL,
    reason TEXT NOT NULL,
    revoked_by TEXT NOT NULL,
    FOREIGN KEY (token_id) REFERENCES installation_authorizations (token_id) ON DELETE RESTRICT
);

CREATE INDEX IF NOT EXISTS ix_revocation_records_installation_id
    ON revocation_records (installation_id);
