using System.Windows;
using System.Windows.Input;
using TateActivationManager.Core.Services;

namespace TateActivationManager.App.Views;

public partial class LoginWindow : Window
{
    private readonly AdminSessionService _sessionService;

    public LoginWindow(AdminSessionService sessionService, bool isUnlockPrompt)
    {
        InitializeComponent();
        _sessionService = sessionService;

        if (isUnlockPrompt)
        {
            Title = "TATE Developer Activation Manager — Session Locked";
            HeaderTitle.Text = "Session Locked";
            HeaderSubtitle.Text = "The application locked due to inactivity or manual lock. Re-enter administrator credentials to resume.";
        }

        Loaded += (_, _) => UsernameBox.Focus();
    }

    private void OnSignInClick(object sender, RoutedEventArgs e)
    {
        AttemptLogin();
    }

    private void OnPasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AttemptLogin();
        }
    }

    private void AttemptLogin()
    {
        ErrorText.Visibility = Visibility.Collapsed;
        var username = UsernameBox.Text?.Trim() ?? string.Empty;
        var password = PasswordBox.Password;

        if (_sessionService.Login(username, password))
        {
            PasswordBox.Clear();
            DialogResult = true;
            Close();
            return;
        }

        PasswordBox.Clear();
        ErrorText.Text = "Invalid administrator username or password.";
        ErrorText.Visibility = Visibility.Visible;
        PasswordBox.Focus();
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
