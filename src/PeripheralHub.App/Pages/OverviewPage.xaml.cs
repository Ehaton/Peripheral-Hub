using System.Windows.Controls;

namespace PeripheralHub.App.Pages;

public partial class OverviewPage : Page
{
    public OverviewPage()
    {
        InitializeComponent();
        DataContext = App.Shell;
    }
}
