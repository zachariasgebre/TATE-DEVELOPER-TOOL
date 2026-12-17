using System.Windows;

namespace TateActivationManager.App.Views.Dialogs;

public partial class PromptReasonDialog : Window
{
    public string ReasonText { get; private set; } = string.Empty;

    public PromptReasonDialog(
        string title,
        string message,
        string confirmButtonText,
        string? warningBannerText = null,
        string reasonLabel = "Audit Reason (Required)",
        bool isDestructive = true)
    {
        InitializeComponent();
        Title = title;
        TitleBlock.Text = title;
        MessageBlock.Text = message;
        ConfirmButton.Content = confirmButtonText;
        ReasonLabel.Text = reasonLabel;

        if (!isDestructive)
        {
            ConfirmButton.Style = (Style)FindResource("PrimaryButtonStyle");
        }

        if (!string.IsNullOrWhiteSpace(warningBannerText))
        {
            WarningBanner.Visibility = Visibility.Visible;
            WarningTextBlock.Text = warningBannerText;
        }
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        var text = ReasonBox.Text?.Trim() ?? string.Empty;
        if (text.Length < 4)
        {
            ErrorBlock.Text = "Please enter a brief reason (at least 4 characters) for the local audit log.";
            ErrorBlock.Visibility = Visibility.Visible;
            return;
        }

        ReasonText = text;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
