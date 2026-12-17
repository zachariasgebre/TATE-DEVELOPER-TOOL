using System;
using TateActivationManager.Core.Crypto;
using TateActivationManager.Core.Data;
using TateActivationManager.Core.Models;

namespace TateActivationManager.Core.Services;

public sealed class AdminSessionService
{
    private readonly ActivationRepository _repository;
    private readonly PasswordHashingService _passwordHasher;

    public AdminSessionService(ActivationRepository repository, PasswordHashingService passwordHasher)
    {
        _repository = repository;
        _passwordHasher = passwordHasher;
    }

    public bool IsInitialized => _repository.HasAdminAccount();
    public bool IsUnlocked { get; private set; }
    public string? AuthenticatedUsername { get; private set; }
    public DateTimeOffset LastActivityUtc { get; private set; } = DateTimeOffset.UtcNow;

    public event EventHandler? SessionStateChanged;

    public bool Login(string username, string password)
    {
        var admin = _repository.GetAdminAccount();
        if (admin is null)
        {
            return false;
        }

        if (!string.Equals(admin.Username, username.Trim(), StringComparison.Ordinal))
        {
            return false;
        }

        var valid = _passwordHasher.VerifyPassword(
            password,
            admin.PasswordHashBase64,
            admin.PasswordSaltBase64,
            admin.Argon2MemoryKb,
            admin.Argon2Iterations,
            admin.Argon2Parallelism
        );

        if (!valid)
        {
            _repository.RecordAuditEvent("LOGIN_FAILED", username.Trim(), null, "Failed administrator authentication attempt.");
            return false;
        }

        IsUnlocked = true;
        AuthenticatedUsername = admin.Username;
        LastActivityUtc = DateTimeOffset.UtcNow;
        _repository.RecordAuditEvent("LOGIN_SUCCEEDED", admin.Username, null, "Administrator unlocked session.");
        SessionStateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool VerifyCurrentPassword(string candidatePassword)
    {
        EnsureUnlocked();
        var admin = _repository.GetAdminAccount()
            ?? throw new InvalidOperationException("Administrator account is not initialized.");

        return _passwordHasher.VerifyPassword(
            candidatePassword,
            admin.PasswordHashBase64,
            admin.PasswordSaltBase64,
            admin.Argon2MemoryKb,
            admin.Argon2Iterations,
            admin.Argon2Parallelism
        );
    }

    public void ChangePassword(string currentPassword, string newPassword)
    {
        EnsureUnlocked();
        var admin = _repository.GetAdminAccount()
            ?? throw new InvalidOperationException("Administrator account is not initialized.");

        var currentValid = _passwordHasher.VerifyPassword(
            currentPassword,
            admin.PasswordHashBase64,
            admin.PasswordSaltBase64,
            admin.Argon2MemoryKb,
            admin.Argon2Iterations,
            admin.Argon2Parallelism
        );

        if (!currentValid)
        {
            throw new UnauthorizedAccessException("Current administrator password is incorrect.");
        }

        if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
        {
            throw new ArgumentException("New password must differ from the current password.");
        }

        var newHash = _passwordHasher.HashPassword(newPassword);
        _repository.UpdateAdminPassword(
            admin.Username,
            newHash.HashBase64,
            newHash.SaltBase64,
            newHash.MemoryKb,
            newHash.Iterations,
            newHash.Parallelism
        );
        TouchActivity();
    }

    public void TouchActivity()
    {
        if (IsUnlocked)
        {
            LastActivityUtc = DateTimeOffset.UtcNow;
        }
    }

    public bool CheckInactivityTimeout(DateTimeOffset? nowUtc = null)
    {
        if (!IsUnlocked) return false;
        var settings = _repository.GetSettings();
        var now = nowUtc ?? DateTimeOffset.UtcNow;
        if (now - LastActivityUtc >= TimeSpan.FromMinutes(settings.InactivityLockMinutes))
        {
            Lock("Locked automatically after inactivity timeout.");
            return true;
        }
        return false;
    }

    public void Lock(string reason = "Administrator locked the application.")
    {
        if (!IsUnlocked) return;
        var actor = AuthenticatedUsername ?? "admin";
        IsUnlocked = false;
        AuthenticatedUsername = null;
        _repository.RecordAuditEvent("SESSION_LOCKED", actor, null, reason);
        SessionStateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void EnsureUnlocked()
    {
        if (!IsUnlocked || string.IsNullOrWhiteSpace(AuthenticatedUsername))
        {
            throw new UnauthorizedAccessException("Administrator authentication is required before performing this operation.");
        }
    }

    internal void MarkUnlockedAfterInitialSetup(string username)
    {
        IsUnlocked = true;
        AuthenticatedUsername = username;
        LastActivityUtc = DateTimeOffset.UtcNow;
        SessionStateChanged?.Invoke(this, EventArgs.Empty);
    }
}
