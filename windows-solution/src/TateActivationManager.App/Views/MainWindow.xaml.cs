using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using TateActivationManager.Core.Services;

namespace TateActivationManager.App.Views;

public partial class MainWindow : Window
{
    private readonly ActivationManagerService _managerService;
    private readonly AdminSessionService _sessionService;
    private readonly string _databasePath;
    private readonly DispatcherTimer _inactivityTimer;
    private bool _isShowingUnlockDialog;

    public MainWindow(
        ActivationManagerService managerService,
        AdminSessionService sessionService,
        string databasePath)
    {
        InitializeComponent();
        _managerService = managerService;
        _sessionService = sessionService;
        _databasePath = databasePath;

        AdminNameLabel.Text = _sessionService.AuthenticatedUsername ?? "admin";
        DbPathIndicator.Text = $"Local DB: {Path.GetFileName(_databasePath)}";

        InputManager.Current.PreProcessInput += OnGlobalInputActivity;

        _inactivityTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(15)
        };
        _inactivityTimer.Tick += OnInactivityCheckTick;
        _inactivityTimer.Start();

        Closed += (_, _) =>
        {
            _inactivityTimer.Stop();
            InputManager.Current.PreProcessInput -= OnGlobalInputActivity;
        };

        NavigateToDashboard();
    }

    private void OnGlobalInputActivity(object sender, PreProcessInputEventArgs e)
    {
        if (e.StagingItem.Input is MouseEventArgs or KeyboardEventArgs)
        {
            _sessionService.TouchActivity();
        }
    }

    private void OnInactivityCheckTick(object? sender, EventArgs e)
    {
        if (_isShowingUnlockDialog) return;
        if (_sessionService.CheckInactivityTimeout())
        {
            PromptUnlock();
        }
    }

    private void OnLockClick(object sender, RoutedEventArgs e)
    {
        _sessionService.Lock("Administrator manually locked the application.");
        PromptUnlock();
    }

    private void PromptUnlock()
    {
        if (_isShowingUnlockDialog) return;
        _isShowingUnlockDialog = true;
        try
        {
            ContentHost.Visibility = Visibility.Hidden;
            var unlockDialog = new LoginWindow(_sessionService, isUnlockPrompt: true)
            {
                Owner = this
            };
            var unlocked = unlockDialog.ShowDialog() == true && _sessionService.IsUnlocked;
            if (!unlocked)
            {
                Close();
                return;
            }

            AdminNameLabel.Text = _sessionService.AuthenticatedUsername ?? "admin";
            ContentHost.Visibility = Visibility.Visible;
        }
        finally
        {
            _isShowingUnlockDialog = false;
        }
    }

    public void NavigateToDashboard()
    {
        PageTitleBlock.Text = "Developer Dashboard";
        ContentHost.Content = new DashboardView(_managerService, NavigateToGenerate, NavigateToInstallations);
    }

    public void NavigateToGenerate(string? prefillUuid = null)
    {
        PageTitleBlock.Text = "Generate Installation Activation";
        ContentHost.Content = new GenerateActivationView(_managerService, prefillUuid, NavigateToInstallations);
    }

    public void NavigateToInstallations()
    {
        PageTitleBlock.Text = "Installation Authorizations";
        ContentHost.Content = new InstallationsView(_managerService, NavigateToGenerate, NavigateToLimits);
    }

    public void NavigateToLimits()
    {
        PageTitleBlock.Text = "Activation Limits & Capacity";
        ContentHost.Content = new ActivationLimitsView(_managerService);
    }

    public void NavigateToSecurity()
    {
        PageTitleBlock.Text = "Cryptographic Security & Key Management";
        ContentHost.Content = new SecurityKeysView(_managerService, _sessionService, _databasePath);
    }

    public void NavigateToAbout()
    {
        PageTitleBlock.Text = "About & Offline Verification Specification";
        ContentHost.Content = new AboutView(_managerService, _databasePath);
    }

    private void OnNavDashboard(object sender, RoutedEventArgs e) => NavigateToDashboard();
    private void OnNavGenerate(object sender, RoutedEventArgs e) => NavigateToGenerate();
    private void OnNavInstallations(object sender, RoutedEventArgs e) => NavigateToInstallations();
    private void OnNavLimits(object sender, RoutedEventArgs e) => NavigateToLimits();
    private void OnNavSecurity(object sender, RoutedEventArgs e) => NavigateToSecurity();
    private void OnNavAbout(object sender, RoutedEventArgs e) => NavigateToAbout();
}
