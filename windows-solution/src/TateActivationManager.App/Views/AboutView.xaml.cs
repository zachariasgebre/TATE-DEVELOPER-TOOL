using System.Windows.Controls;
using TateActivationManager.Core.Services;

namespace TateActivationManager.App.Views;

public partial class AboutView : UserControl
{
    public AboutView(ActivationManagerService managerService, string databasePath)
    {
        InitializeComponent();
        _ = managerService;
        DbLocationBox.Text = databasePath;
    }
}
