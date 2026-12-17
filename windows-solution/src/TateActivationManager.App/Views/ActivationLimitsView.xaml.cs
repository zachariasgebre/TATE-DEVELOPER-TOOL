using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TateActivationManager.Core.Services;

namespace TateActivationManager.App.Views;

public partial class ActivationLimitsView : UserControl
{
    private readonly ActivationManagerService _managerService;

    public ActivationLimitsView(ActivationManagerService managerService)
    {
        InitializeComponent();
        _managerService = managerService;
        LoadState();
    }

    private void LoadState()
    {
        var metrics = _managerService.GetDashboardMetrics();
        CurrentLimitText.Text = metrics.MaxAllowedInstallations.ToString("N0");
        ConsumedText.Text = metrics.CapacityConsumed.ToString("N0");
        RemainingText.Text = metrics.RemainingAuthorizationCapacity.ToString("N0");
        LimitBox.Text = metrics.MaxAllowedInstallations.ToString();
    }

    private void OnPreset100(object sender, RoutedEventArgs e) => LimitBox.Text = "100";
    private void OnPreset500(object sender, RoutedEventArgs e) => LimitBox.Text = "500";
    private void OnPreset1000(object sender, RoutedEventArgs e) => LimitBox.Text = "1000";

    private void OnSaveLimitClick(object sender, RoutedEventArgs e)
    {
        StatusMessage.Visibility = Visibility.Collapsed;
        if (!int.TryParse(LimitBox.Text?.Trim(), out var newLimit) || newLimit < 1)
        {
            ShowStatus("Maximum installation limit must be a positive integer.", isError: true);
            return;
        }

        try
        {
            var settings = _managerService.GetSettings();
            _managerService.UpdateSettings(
                newLimit,
                settings.InactivityLockMinutes,
                settings.RequirePasswordBeforeSigning
            );

            LoadState();
            ShowStatus($"Installation limit updated to {newLimit:N0}. Existing installations remain untouched.", isError: false);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, isError: true);
        }
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusMessage.Text = message;
        StatusMessage.Foreground = isError
            ? (Brush)FindResource("DangerRedBrush")
            : (Brush)FindResource("SuccessGreenBrush");
        StatusMessage.Visibility = Visibility.Visible;
    }
}
