using System.Windows;
using TateActivationManager.App.Services;
using TateActivationManager.Core.Models;

namespace TateActivationManager.App.Views;

public partial class InstallationDetailsDialog : Window
{
    private readonly InstallationAuthorizationRecord _record;

    public InstallationDetailsDialog(InstallationAuthorizationRecord record)
    {
        InitializeComponent();
        _record = record;

        SubtitleText.Text = $"{record.Platform} authorization issued {record.IssuedAtUtc:yyyy-MM-dd HH:mm:ss} UTC";
        InstBox.Text = record.InstallationId;
        TokenIdBox.Text = record.TokenId;
        StatusBox.Text = $"{record.Status}  |  Key: {record.KeyId}";
        DatesBox.Text = record.ExpiresAtUtc.HasValue
            ? $"Issued: {record.IssuedAtUtc:yyyy-MM-dd HH:mm}  |  Expires: {record.ExpiresAtUtc:yyyy-MM-dd HH:mm}"
            : $"Issued: {record.IssuedAtUtc:yyyy-MM-dd HH:mm}  |  No Expiry";
        PayloadBox.Text = record.PayloadJson;
        TokenStringBox.Text = record.TokenString;
        QrImage.Source = QrCodeRenderService.GenerateQrBitmapImage(record.TokenString);
    }

    private void OnCopyTokenClick(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_record.TokenString);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
