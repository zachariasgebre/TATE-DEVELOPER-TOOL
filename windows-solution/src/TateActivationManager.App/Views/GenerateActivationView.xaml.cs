using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using TateActivationManager.App.Services;
using TateActivationManager.App.Views.Dialogs;
using TateActivationManager.Core.Models;
using TateActivationManager.Core.Services;

namespace TateActivationManager.App.Views;

public partial class GenerateActivationView : UserControl
{
    private readonly ActivationManagerService _managerService;
    private readonly Action _navigateToInstallations;
    private InstallationAuthorizationRecord? _duplicateRecord;
    private InstallationAuthorizationRecord? _lastIssuedRecord;

    public GenerateActivationView(
        ActivationManagerService managerService,
        string? prefillUuid,
        Action navigateToInstallations)
    {
        InitializeComponent();
        _managerService = managerService;
        _navigateToInstallations = navigateToInstallations;

        if (!string.IsNullOrWhiteSpace(prefillUuid))
        {
            UuidBox.Text = prefillUuid;
        }

        ExpiryDatePicker.SelectedDate = DateTime.UtcNow.AddYears(1).Date;
        RefreshCapacityAndPolicy();
    }

    private void RefreshCapacityAndPolicy()
    {
        var metrics = _managerService.GetDashboardMetrics();
        CapacitySubtitle.Text = $"Remaining Capacity: {metrics.RemainingAuthorizationCapacity:N0} of {metrics.MaxAllowedInstallations:N0} maximum installations";

        var settings = _managerService.GetSettings();
        ReauthPanel.Visibility = settings.RequirePasswordBeforeSigning ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnGenerateUuidClick(object sender, RoutedEventArgs e)
    {
        UuidBox.Text = Guid.NewGuid().ToString("D").ToLowerInvariant();
    }

    private void OnExpiryToggle(object sender, RoutedEventArgs e)
    {
        ExpiryDatePicker.IsEnabled = UseExpiryCheckbox.IsChecked == true;
    }

    private void OnIssueTokenClick(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        DuplicatePanel.Visibility = Visibility.Collapsed;
        _duplicateRecord = null;

        try
        {
            var platform = PlatformCombo.SelectedIndex == 1 ? TargetPlatform.iOS : TargetPlatform.Android;
            DateTimeOffset? expiresAt = null;
            if (UseExpiryCheckbox.IsChecked == true && ExpiryDatePicker.SelectedDate.HasValue)
            {
                var date = ExpiryDatePicker.SelectedDate.Value.Date.AddDays(1).AddSeconds(-1);
                expiresAt = new DateTimeOffset(date, TimeSpan.Zero);
            }

            var reauth = ReauthPasswordBox.Password;
            var record = _managerService.IssueAuthorization(
                UuidBox.Text,
                platform,
                expiresAt,
                NotesBox.Text,
                reauth
            );

            ReauthPasswordBox.Clear();
            DisplayIssuedRecord(record);
            RefreshCapacityAndPolicy();
        }
        catch (DuplicateInstallationException dupEx)
        {
            ReauthPasswordBox.Clear();
            _duplicateRecord = dupEx.ExistingRecord;
            DuplicateMessage.Text = dupEx.Message;
            DuplicatePanel.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ReauthPasswordBox.Clear();
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void OnExplicitReissueClick(object sender, RoutedEventArgs e)
    {
        if (_duplicateRecord is null) return;

        var dialog = new PromptReasonDialog(
            "Confirm Explicit Reissue",
            $"Reissuing will supersede existing Token ID '{_duplicateRecord.TokenId}' for installation '{_duplicateRecord.InstallationId}' and record a local revocation entry for the superseded token. Note that an offline phone holding the old token cannot be contacted remotely.",
            "Reissue Signed Token",
            warningBannerText: "An offline device with the previous token will only stop accepting it if verified against an updated revocation list.",
            isDestructive: false)
        {
            Owner = Window.GetWindow(this)
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var platform = PlatformCombo.SelectedIndex == 1 ? TargetPlatform.iOS : TargetPlatform.Android;
            DateTimeOffset? expiresAt = null;
            if (UseExpiryCheckbox.IsChecked == true && ExpiryDatePicker.SelectedDate.HasValue)
            {
                var date = ExpiryDatePicker.SelectedDate.Value.Date.AddDays(1).AddSeconds(-1);
                expiresAt = new DateTimeOffset(date, TimeSpan.Zero);
            }

            var replacement = _managerService.ReissueAuthorization(
                _duplicateRecord.TokenId,
                platform,
                expiresAt,
                dialog.ReasonText,
                ReauthPasswordBox.Password
            );

            ReauthPasswordBox.Clear();
            DuplicatePanel.Visibility = Visibility.Collapsed;
            _duplicateRecord = null;
            DisplayIssuedRecord(replacement);
            RefreshCapacityAndPolicy();
        }
        catch (Exception ex)
        {
            ReauthPasswordBox.Clear();
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void DisplayIssuedRecord(InstallationAuthorizationRecord record)
    {
        _lastIssuedRecord = record;
        EmptyOutputPanel.Visibility = Visibility.Collapsed;
        TokenOutputPanel.Visibility = Visibility.Visible;
        CopyFeedbackText.Visibility = Visibility.Collapsed;

        OutputTokenId.Text = record.TokenId;
        OutputInstId.Text = record.InstallationId;
        OutputMeta.Text = $"{record.Platform}  |  {record.IssuedAtUtc:yyyy-MM-dd HH:mm:ss} UTC";
        OutputExpiry.Text = record.ExpiresAtUtc.HasValue
            ? $"{record.ExpiresAtUtc.Value:yyyy-MM-dd HH:mm:ss} UTC"
            : "No Expiry Configured";
        OutputTokenString.Text = record.TokenString;

        QrImage.Source = QrCodeRenderService.GenerateQrBitmapImage(record.TokenString);
    }

    private void OnCopyTokenClick(object sender, RoutedEventArgs e)
    {
        if (_lastIssuedRecord is null) return;
        Clipboard.SetText(_lastIssuedRecord.TokenString);
        CopyFeedbackText.Text = "Signed activation token copied to clipboard.";
        CopyFeedbackText.Visibility = Visibility.Visible;
    }

    private void OnSaveQrClick(object sender, RoutedEventArgs e)
    {
        if (_lastIssuedRecord is null) return;
        var sfd = new SaveFileDialog
        {
            Filter = "PNG Image (*.png)|*.png",
            FileName = $"tate-activation-{_lastIssuedRecord.InstallationId[..8]}.png"
        };
        if (sfd.ShowDialog() == true)
        {
            var bytes = QrCodeRenderService.GenerateQrPngBytes(_lastIssuedRecord.TokenString, 12);
            File.WriteAllBytes(sfd.FileName, bytes);
            CopyFeedbackText.Text = $"QR code saved to {sfd.FileName}";
            CopyFeedbackText.Visibility = Visibility.Visible;
        }
    }

    private void OnViewTableClick(object sender, RoutedEventArgs e) => _navigateToInstallations();
}
