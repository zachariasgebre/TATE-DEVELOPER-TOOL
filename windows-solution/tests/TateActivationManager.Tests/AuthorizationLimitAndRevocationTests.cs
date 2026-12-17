using System;
using TateActivationManager.Core.Models;
using TateActivationManager.Core.Services;
using Xunit;

namespace TateActivationManager.Tests;

public sealed class AuthorizationLimitAndRevocationTests
{
    [Fact]
    public void DuplicateAuthorization_IsRejectedUnlessExplicitlyReissued()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin();
        var installationId = Guid.NewGuid().ToString("D");

        var first = ctx.ManagerService.IssueAuthorization(installationId, TargetPlatform.Android);

        var dupEx = Assert.Throws<DuplicateInstallationException>(() =>
            ctx.ManagerService.IssueAuthorization(installationId, TargetPlatform.Android));
        Assert.Equal(first.TokenId, dupEx.ExistingRecord.TokenId);

        var reissued = ctx.ManagerService.ReissueAuthorization(
            first.TokenId,
            TargetPlatform.Android,
            reason: "Driver replaced phone hardware"
        );

        Assert.NotEqual(first.TokenId, reissued.TokenId);
        Assert.Equal(first.TokenId, reissued.SupersedesTokenId);

        var oldVerify = ctx.ManagerService.VerifyTokenAgainstLocalDatabase(first.TokenString, installationId);
        Assert.False(oldVerify.IsValid);
        Assert.True(oldVerify.IsRevokedLocally);

        var newVerify = ctx.ManagerService.VerifyTokenAgainstLocalDatabase(reissued.TokenString, installationId);
        Assert.True(newVerify.IsValid);
    }

    [Fact]
    public void InstallationLimit_EnforcesCapAndDoesNotDeactivateExistingWhenReduced()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin(maxInstallations: 2);

        var id1 = Guid.NewGuid().ToString("D");
        var id2 = Guid.NewGuid().ToString("D");
        var id3 = Guid.NewGuid().ToString("D");

        var r1 = ctx.ManagerService.IssueAuthorization(id1, TargetPlatform.Android);
        var r2 = ctx.ManagerService.IssueAuthorization(id2, TargetPlatform.iOS);

        Assert.Throws<InstallationLimitExceededException>(() =>
            ctx.ManagerService.IssueAuthorization(id3, TargetPlatform.Android));

        // Reduce limit below current active count (2 -> 1)
        ctx.ManagerService.UpdateSettings(maxInstallations: 1, inactivityLockMinutes: 10, requirePasswordBeforeSigning: false);

        var metricsAfterReduction = ctx.ManagerService.GetDashboardMetrics();
        Assert.Equal(1, metricsAfterReduction.MaxAllowedInstallations);
        Assert.Equal(2, metricsAfterReduction.CapacityConsumed);
        Assert.Equal(0, metricsAfterReduction.RemainingAuthorizationCapacity);

        // Existing authorizations must remain active/valid and NOT deactivated
        Assert.True(ctx.ManagerService.VerifyTokenAgainstLocalDatabase(r1.TokenString, id1).IsValid);
        Assert.True(ctx.ManagerService.VerifyTokenAgainstLocalDatabase(r2.TokenString, id2).IsValid);

        // Increasing limit immediately allows new issuance without rebuilding anything
        ctx.ManagerService.UpdateSettings(maxInstallations: 5, inactivityLockMinutes: 10, requirePasswordBeforeSigning: false);
        var r3 = ctx.ManagerService.IssueAuthorization(id3, TargetPlatform.Android);
        Assert.Equal(3, ctx.ManagerService.GetDashboardMetrics().CapacityConsumed);
        Assert.Equal(2, ctx.ManagerService.GetDashboardMetrics().RemainingAuthorizationCapacity);
        Assert.True(ctx.ManagerService.VerifyTokenAgainstLocalDatabase(r3.TokenString, id3).IsValid);
    }

    [Fact]
    public void RevocationRecord_PersistsLocallyAndDistinguishesPendingConfirmedAndRevoked()
    {
        using var ctx = new ActivationTestContext();
        ctx.InitializeDefaultAdmin(maxInstallations: 10);

        var id1 = Guid.NewGuid().ToString("D");
        var id2 = Guid.NewGuid().ToString("D");

        var r1 = ctx.ManagerService.IssueAuthorization(id1, TargetPlatform.Android);
        var r2 = ctx.ManagerService.IssueAuthorization(id2, TargetPlatform.iOS);

        var metricsBefore = ctx.ManagerService.GetDashboardMetrics();
        Assert.Equal(2, metricsBefore.PendingConfirmationCount);
        Assert.Equal(0, metricsBefore.ActiveConfirmedCount);
        Assert.Equal(0, metricsBefore.RevokedCount);

        ctx.ManagerService.ConfirmActivationManually(r1.TokenId, "Verified in depot");
        ctx.ManagerService.RevokeAuthorization(r2.TokenId, "Device decommissioned");

        var metricsAfter = ctx.ManagerService.GetDashboardMetrics();
        Assert.Equal(2, metricsAfter.TotalAuthorizationsIssued);
        Assert.Equal(1, metricsAfter.ActiveConfirmedCount);
        Assert.Equal(0, metricsAfter.PendingConfirmationCount);
        Assert.Equal(1, metricsAfter.RevokedCount);
        Assert.Equal(9, metricsAfter.RemainingAuthorizationCapacity);

        var revocations = ctx.ManagerService.GetRevocationRecords();
        Assert.Single(revocations);
        Assert.Equal(r2.TokenId, revocations[0].TokenId);
        Assert.Equal("Device decommissioned", revocations[0].Reason);

        var verifyRevoked = ctx.ManagerService.VerifyTokenAgainstLocalDatabase(r2.TokenString, id2);
        Assert.False(verifyRevoked.IsValid);
        Assert.True(verifyRevoked.IsRevokedLocally);
    }
}
