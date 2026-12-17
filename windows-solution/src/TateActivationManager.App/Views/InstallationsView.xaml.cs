using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using TateActivationManager.App.Views.Dialogs;
using TateActivationManager.Core.Models;
using TateActivationManager.Core.Services;

namespace TateActivationManager.App.Views;

public partial class InstallationsView : UserControl
{
    private readonly ActivationManagerService _managerService;
    private readonly Action<string?> _navigateToGenerate;
    private readonly Action _navigateToLimits;
    private IReadOnlyList<InstallationAuthorizationRecord> _currentRecords = Array.Empty<InstallationAuthorizationRecord>();

    public InstallationsView(
        ActivationManagerService managerService,
        Action<string?> navigateToGenerate,
        Action navigateToLimits)
    {
        InitializeComponent();
        _managerService = managerService;
        _navigateToGenerate = navigateToGenerate;
        _navigateToLimits = navigateToLimits;
        LoadRows();
    }

    private void LoadRows()
    {
        AuthorizationStatus? statusFilter = StatusFilterCombo.SelectedIndex switch
        {
            1 => AuthorizationStatus.PendingConfirmation,
            2 => AuthorizationStatus.Confirmed,
            3 => AuthorizationStatus.Revoked,
            4 => AuthorizationStatus.Superseded,
            _ => null
        };

        _currentRecords = _managerService.SearchAuthorizations(SearchBox.Text, statusFilter);
        var rows = _currentRecords.Select(r => new InstallationRowView(r)).ToList();
        InstallationsGrid.ItemsSource = rows;
        UpdateActionButtons(null);
    }

    private void OnFilterChanged(object sender, EventArgs e)
    {
        if (!IsLoaded) return;
        LoadRows();
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => LoadRows();
    private void OnIssueNewClick(object sender, RoutedEventArgs e) => _navigateToGenerate(null);
    private void OnLimitsClick(object sender, RoutedEventArgs e) => _navigateToLimits();

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var row = InstallationsGrid.SelectedItem as InstallationRowView;
        UpdateActionButtons(row?.Record);
    }

    private void UpdateActionButtons(InstallationAuthorizationRecord? record)
    {
        if (record is null)
        {
            DetailsBtn.IsEnabled = false;
            ConfirmBtn.IsEnabled = false;
            ReissueBtn.IsEnabled = false;
            RevokeBtn.IsEnabled = false;
            SelectionSummary.Text = "Select an installation record to inspect or manage.";
            return;
        }

        DetailsBtn.IsEnabled = true;
        var isActiveOrPending = record.Status is AuthorizationStatus.PendingConfirmation or AuthorizationStatus.Confirmed;
        ConfirmBtn.IsEnabled = record.Status == AuthorizationStatus.PendingConfirmation;
        ReissueBtn.IsEnabled = isActiveOrPending;
        RevokeBtn.IsEnabled = record.Status != AuthorizationStatus.Revoked;
        SelectionSummary.Text = $"Selected {record.Platform} installation {record.InstallationId} ({record.Status})";
    }

    private InstallationAuthorizationRecord? SelectedRecord =>
        (InstallationsGrid.SelectedItem as InstallationRowView)?.Record;

    private void OnViewDetailsClick(object sender, RoutedEventArgs e)
    {
        if (SelectedRecord is null) return;
        var dialog = new InstallationDetailsDialog(SelectedRecord)
        {
            Owner = Window.GetWindow(this)
        };
        dialog.ShowDialog();
    }

    private void OnConfirmOfflineClick(object sender, RoutedEventArgs e)
    {
        var record = SelectedRecord;
        if (record is null) return;

        var dialog = new PromptReasonDialog(
            "Confirm Offline Activation",
            $"Record that driver installation '{record.InstallationId}' successfully entered and verified Token '{record.TokenId}' offline.",
            "Mark Confirmed",
            reasonLabel: "Verification Exchange Note",
            isDestructive: false)
        {
            Owner = Window.GetWindow(this)
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            _managerService.ConfirmActivationManually(record.TokenId, dialog.ReasonText);
            LoadRows();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Confirmation Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnReissueClick(object sender, RoutedEventArgs e)
    {
        var record = SelectedRecord;
        if (record is null) return;

        var dialog = new PromptReasonDialog(
            "Confirm Authorization Reissue",
            $"Issue a new signed token for installation '{record.InstallationId}' and mark current Token '{record.TokenId}' as Superseded + Revoked locally.",
            "Reissue Token",
            warningBannerText: "An offline phone holding the superseded token cannot be remotely deactivated without connectivity.",
            isDestructive: false)
        {
            Owner = Window.GetWindow(this)
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var newRecord = _managerService.ReissueAuthorization(record.TokenId, reason: dialog.ReasonText);
            LoadRows();
            var details = new InstallationDetailsDialog(newRecord)
            {
                Owner = Window.GetWindow(this)
            };
            details.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Reissue Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnRevokeClick(object sender, RoutedEventArgs e)
    {
        var record = SelectedRecord;
        if (record is null) return;

        var dialog = new PromptReasonDialog(
            "Confirm Authorization Revocation",
            $"Revoke Token '{record.TokenId}' for installation '{record.InstallationId}'?",
            "Revoke Authorization",
            warningBannerText: "IMPORTANT: An offline phone cannot receive an immediate revocation command. This revocation is stored in the local developer database and enforced during future authorization issuance or local verification exchanges.",
            isDestructive: true)
        {
            Owner = Window.GetWindow(this)
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            _managerService.RevokeAuthorization(record.TokenId, dialog.ReasonText);
            LoadRows();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Revocation Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private sealed class InstallationRowView
    {
        public InstallationAuthorizationRecord Record { get; }
        public string InstallationId => Record.InstallationId;
        public string Platform => Record.Platform.ToString();
        public string IssuedAtDisplay => Record.IssuedAtUtc.ToString("yyyy-MM-dd HH:mm");
        public string TokenId => Record.TokenId;
        public string ExpiryDisplay => Record.ExpiresAtUtc?.ToString("yyyy-MM-dd") ?? "None";
        public string StatusDisplay => Record.Status switch
        {
            AuthorizationStatus.PendingConfirmation => "Pending Confirmation",
            AuthorizationStatus.Confirmed => "Confirmed (Offline)",
            AuthorizationStatus.Revoked => "Revoked",
            AuthorizationStatus.Superseded => "Superseded",
            _ => Record.Status.ToString()
        };

        public InstallationRowView(InstallationAuthorizationRecord record)
        {
            Record = record;
        }
    }
}
