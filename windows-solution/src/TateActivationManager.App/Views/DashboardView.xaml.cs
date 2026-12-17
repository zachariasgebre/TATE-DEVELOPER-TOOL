using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using TateActivationManager.Core.Services;

namespace TateActivationManager.App.Views;

public partial class DashboardView : UserControl
{
    private readonly ActivationManagerService _managerService;
    private readonly Action<string?> _navigateToGenerate;
    private readonly Action _navigateToInstallations;

    public DashboardView(
        ActivationManagerService managerService,
        Action<string?> navigateToGenerate,
        Action navigateToInstallations)
    {
        InitializeComponent();
        _managerService = managerService;
        _navigateToGenerate = navigateToGenerate;
        _navigateToInstallations = navigateToInstallations;
        LoadData();
    }

    private void LoadData()
    {
        var metrics = _managerService.GetDashboardMetrics();
        TotalIssuedText.Text = metrics.TotalAuthorizationsIssued.ToString("N0");
        MaxAllowedText.Text = metrics.MaxAllowedInstallations.ToString("N0");
        RemainingCapacityText.Text = metrics.RemainingAuthorizationCapacity.ToString("N0");
        ConfirmedCountText.Text = metrics.ActiveConfirmedCount.ToString("N0");
        PendingCountText.Text = metrics.PendingConfirmationCount.ToString("N0");
        RevokedCountText.Text = metrics.RevokedCount.ToString("N0");
        CapacityFormulaText.Text = $"{metrics.CapacityConsumed:N0} active/pending seats counted against {metrics.MaxAllowedInstallations:N0} cap";

        var auditRows = _managerService.GetRecentAuditEvents(25)
            .Select(e => new
            {
                OccurredAtDisplay = e.OccurredAtUtc.ToString("yyyy-MM-dd HH:mm:ss"),
                e.EventType,
                e.ActorUsername,
                e.Summary
            })
            .ToList();
        AuditGrid.ItemsSource = auditRows;
    }

    private void OnIssueClick(object sender, RoutedEventArgs e) => _navigateToGenerate(null);
    private void OnManageClick(object sender, RoutedEventArgs e) => _navigateToInstallations();
}
