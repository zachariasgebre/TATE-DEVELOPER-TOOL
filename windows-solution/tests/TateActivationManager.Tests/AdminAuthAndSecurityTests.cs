using System;
using Xunit;

namespace TateActivationManager.Tests;

public sealed class AdminAuthAndSecurityTests
{
    [Fact]
    public void OnlyOneAdministratorAccountIsAllowed()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin();

        Assert.Throws<InvalidOperationException>(() =>
            ctx.ManagerService.CompleteInitialSetup(
                "second-admin",
                "AnotherSecurePass2026!",
                100,
                10,
                acknowledgeKeyLossWarning: true
            ));
    }

    [Fact]
    public void SetupRequiresKeyLossWarningAcknowledgement()
    {
        using var ctx = new ActivationTestContext();

        Assert.Throws<ArgumentException>(() =>
            ctx.ManagerService.CompleteInitialSetup(
                "tate-admin",
                "TateSecurePass2026!",
                100,
                10,
                acknowledgeKeyLossWarning: false
            ));
    }

    [Fact]
    public void PasswordAuthentication_RejectsWrongPasswordAndAcceptsValidPassword()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin();
        ctx.SessionService.Lock();

        Assert.False(ctx.SessionService.IsUnlocked);
        Assert.False(ctx.SessionService.Login("tate-admin", "WrongPassword123!"));
        Assert.False(ctx.SessionService.IsUnlocked);

        Assert.True(ctx.SessionService.Login("tate-admin", "TateSecurePass2026!"));
        Assert.True(ctx.SessionService.IsUnlocked);
    }

    [Fact]
    public void ChangePassword_RequiresCurrentPasswordAndInvalidatesOldPassword()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin();

        Assert.Throws<UnauthorizedAccessException>(() =>
            ctx.SessionService.ChangePassword("WrongCurrent123!", "NewValidPass2026!"));

        ctx.SessionService.ChangePassword("TateSecurePass2026!", "UpdatedStrongPass2026!");
        ctx.SessionService.Lock();

        Assert.False(ctx.SessionService.Login("tate-admin", "TateSecurePass2026!"));
        Assert.True(ctx.SessionService.Login("tate-admin", "UpdatedStrongPass2026!"));
    }

    [Fact]
    public void InactivityLock_LocksSessionAndBlocksSigningUntilReauthenticated()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin(lockMinutes: 5);

        var locked = ctx.SessionService.CheckInactivityTimeout(DateTimeOffset.UtcNow.AddMinutes(6));
        Assert.True(locked);
        Assert.False(ctx.SessionService.IsUnlocked);

        Assert.Throws<UnauthorizedAccessException>(() =>
            ctx.ManagerService.IssueAuthorization(Guid.NewGuid().ToString("D"), Core.Models.TargetPlatform.Android));

        Assert.True(ctx.SessionService.Login("tate-admin", "TateSecurePass2026!"));
        var issued = ctx.ManagerService.IssueAuthorization(Guid.NewGuid().ToString("D"), Core.Models.TargetPlatform.Android);
        Assert.NotNull(issued);
    }
}
