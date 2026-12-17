-- Migration 002: Local audit log and verification exchange log

CREATE TABLE IF NOT EXISTS audit_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    occurred_at_utc TEXT NOT NULL,
    event_type TEXT NOT NULL,
    actor_username TEXT NOT NULL,
    target_id TEXT NULL,
    summary TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS ix_audit_events_occurred_at
    ON audit_events (occurred_at_utc DESC);
