using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using TateActivationManager.Core.Services;

namespace TateActivationManager.App.Views;

public partial class SecurityKeysView : UserControl
{
    private readonly ActivationManagerService _managerService;
    private readonly AdminSessionService _sessionService;
    private readonly string _databasePath;

    public SecurityKeysView(
        ActivationManagerService managerService,
        AdminSessionService sessionService,
        string databasePath)
    {
        InitializeComponent();
        _managerService = managerService;
        _sessionService = sessionService;
        _databasePath = databasePath;

        LoadSecurityInfo();
    }

    private void LoadSecurityInfo()
    {
        var keyMeta = _managerService.GetSigningKeyMetadata();
        if (keyMeta is not null)
        {
            KeyIdBox.Text = keyMeta.KeyId;
            KeyMetaBox.Text = $"{keyMeta.CreatedAtUtc:yyyy-MM-dd HH:mm} UTC  |  Windows DPAPI (CurrentUser)";
            FingerprintBox.Text = keyMeta.PublicKeyFingerprint;
            PublicKeyBox.Text = keyMeta.PublicKeyBase64;
        }

        var settings = _managerService.GetSettings();
        LockMinutesBox.Text = settings.InactivityLockMinutes.ToString();
        ReauthSigningCheckbox.IsChecked = settings.RequirePasswordBeforeSigning;
        DbPathBox.Text = _databasePath;
    }

    private void OnCopyPublicKeyClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(PublicKeyBox.Text))
        {
            Clipboard.SetText(PublicKeyBox.Text);
        }
    }

    private void OnSavePolicyClick(object sender, RoutedEventArgs e)
    {
        PolicyStatusText.Visibility = Visibility.Collapsed;
        if (!int.TryParse(LockMinutesBox.Text?.Trim(), out var lockMin) || lockMin < 1 || lockMin > 240)
        {
            ShowStatus(PolicyStatusText, "Inactivity lock timeout must be between 1 and 240 minutes.", true);
            return;
        }

        try
        {
            var current = _managerService.GetSettings();
            _managerService.UpdateSettings(
                current.MaxInstallations,
                lockMin,
                ReauthSigningCheckbox.IsChecked == true
            );
            ShowStatus(PolicyStatusText, "Security policy updated.", false);
        }
        catch (Exception ex)
        {
            ShowStatus(PolicyStatusText, ex.Message, true);
        }
    }

    private void OnChangePasswordClick(object sender, RoutedEventArgs e)
    {
        PasswordStatusText.Visibility = Visibility.Collapsed;
        var currentPwd = CurrentPasswordBox.Password;
        var newPwd = NewPasswordBox.Password;
        var confirmPwd = ConfirmNewPasswordBox.Password;

        if (!string.Equals(newPwd, confirmPwd, StringComparison.Ordinal))
        {
            ShowStatus(PasswordStatusText, "New password and confirmation do not match.", true);
            return;
        }

        try
        {
            _sessionService.ChangePassword(currentPwd, newPwd);
            CurrentPasswordBox.Clear();
            NewPasswordBox.Clear();
            ConfirmNewPasswordBox.Clear();
            ShowStatus(PasswordStatusText, "Administrator password updated successfully.", false);
        }
        catch (Exception ex)
        {
            CurrentPasswordBox.Clear();
            NewPasswordBox.Clear();
            ConfirmNewPasswordBox.Clear();
            ShowStatus(PasswordStatusText, ex.Message, true);
        }
    }

    private void OnBackupClick(object sender, RoutedEventArgs e)
    {
        var sfd = new SaveFileDialog
        {
            Filter = "SQLite Database Backup (*.db)|*.db",
            FileName = $"tate_activation_backup_{DateTime.UtcNow:yyyyMMdd_HHmmss}.db"
        };

        if (sfd.ShowDialog() == true)
        {
            try
            {
                _managerService.ExportVerifiedBackup(sfd.FileName);
                BackupStatusText.Text = $"Verified backup saved: {sfd.FileName}";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Backup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void ShowStatus(TextBlock target, string message, bool isError)
    {
        target.Text = message;
        target.Foreground = isError
            ? (Brush)FindResource("DangerRedBrush")
            : (Brush)FindResource("SuccessGreenBrush");
        target.Visibility = Visibility.Visible;
    }
}
