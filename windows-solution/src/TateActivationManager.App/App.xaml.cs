using System;
using System.IO;
using System.Runtime.Versioning;
using System.Windows;
using Microsoft.Data.Sqlite;
using TateActivationManager.Core.Crypto;
using TateActivationManager.Core.Data;
using TateActivationManager.Core.Services;
using TateActivationManager.App.Views;

namespace TateActivationManager.App;

[SupportedOSPlatform("windows")]
public partial class App : Application
{
    private SqliteConnection? _databaseKeepAliveLock;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var connectionFactory = new SqliteConnectionFactory();
            var migrator = new DatabaseMigrator(connectionFactory);
            migrator.Migrate();

            // Hold an open shared connection while the application runs to discourage
            // accidental deletion or file-move of the local authorization database.
            _databaseKeepAliveLock = connectionFactory.OpenConnection();

            var repository = new ActivationRepository(connectionFactory);
            var passwordHasher = new PasswordHashingService();
            var keyProtection = new DpapiKeyProtectionService();
            var signingService = new Ed25519SigningService(keyProtection);
            var sessionService = new AdminSessionService(repository, passwordHasher);
            var managerService = new ActivationManagerService(repository, sessionService, passwordHasher, signingService);

            if (!sessionService.IsInitialized)
            {
                var setupWindow = new SetupWizardWindow(managerService);
                var result = setupWindow.ShowDialog();
                if (result != true || !sessionService.IsUnlocked)
                {
                    Shutdown(0);
                    return;
                }
            }
            else
            {
                var loginWindow = new LoginWindow(sessionService, isUnlockPrompt: false);
                var result = loginWindow.ShowDialog();
                if (result != true || !sessionService.IsUnlocked)
                {
                    Shutdown(0);
                    return;
                }
            }

            var mainWindow = new MainWindow(managerService, sessionService, repository.DatabasePath);
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWindow.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"TATE Developer Activation Manager failed to start:\n\n{ex.Message}",
                "Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _databaseKeepAliveLock?.Dispose();
        base.OnExit(e);
    }
}
