using System;
using System.Windows;
using TateActivationManager.Core.Services;

namespace TateActivationManager.App.Views;

public partial class SetupWizardWindow : Window
{
    private readonly ActivationManagerService _managerService;

    public SetupWizardWindow(ActivationManagerService managerService)
    {
        InitializeComponent();
        _managerService = managerService;
    }

    private void OnInitializeClick(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        var username = UsernameBox.Text?.Trim() ?? string.Empty;
        var password = PasswordBox.Password;
        var confirm = ConfirmPasswordBox.Password;

        if (!string.Equals(password, confirm, StringComparison.Ordinal))
        {
            ShowError("Passwords do not match.");
            return;
        }

        if (!int.TryParse(MaxLimitBox.Text?.Trim(), out var maxLimit) || maxLimit < 1)
        {
            ShowError("Initial maximum installation limit must be a positive whole number.");
            return;
        }

        if (!int.TryParse(LockMinutesBox.Text?.Trim(), out var lockMinutes) || lockMinutes < 1 || lockMinutes > 240)
        {
            ShowError("Inactivity lock timeout must be between 1 and 240 minutes.");
            return;
        }

        try
        {
            var keyMeta = _managerService.CompleteInitialSetup(
                username,
                password,
                maxLimit,
                lockMinutes,
                AcknowledgeCheckbox.IsChecked == true
            );

            PasswordBox.Clear();
            ConfirmPasswordBox.Clear();

            SetupFormPanel.Visibility = Visibility.Collapsed;
            KeySummaryPanel.Visibility = Visibility.Visible;
            FingerprintBox.Text = $"{keyMeta.KeyId}  |  SHA-256: {keyMeta.PublicKeyFingerprint}";
            PublicKeyBox.Text = keyMeta.PublicKeyBase64;
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    private void OnCopyPublicKeyClick(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(PublicKeyBox.Text);
    }

    private void OnContinueClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
