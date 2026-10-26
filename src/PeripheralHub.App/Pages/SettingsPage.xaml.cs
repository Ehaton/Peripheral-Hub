using System.Windows.Controls;

namespace PeripheralHub.App.Pages;

public partial class SettingsPage : Page
{
    public SettingsPage()
    {
        InitializeComponent();
        DataContext = App.Shell;
    }
}
