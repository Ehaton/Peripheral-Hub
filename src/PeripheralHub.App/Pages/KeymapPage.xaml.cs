using System.Threading.Tasks;
using System.Windows.Controls;
using Wpf.Ui.Controls;

namespace PeripheralHub.App.Pages;

public partial class KeymapPage : Page
{
    public KeymapPage()
    {
        InitializeComponent();
        DataContext = App.Shell.Keymap;
        App.Shell.Keymap.Confirm = ConfirmAsync;
    }

    void LayerNameBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is not (System.Windows.Input.Key.Enter or System.Windows.Input.Key.Escape)) return;
        // Escape puts the old name back before the box closes (closing saves whatever it shows).
        if (e.Key == System.Windows.Input.Key.Escape)
            LayerNameBox.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateTarget();
        App.Shell.Keymap.IsRenamingLayer = false;
        e.Handled = true;
    }

    void LayerNameBox_LostKeyboardFocus(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        LayerNameBox.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        App.Shell.Keymap.IsRenamingLayer = false;
    }

    void LayerNameBox_IsVisibleChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;
        // Focus once the box is laid out, with the current name selected for quick replacing.
        Dispatcher.BeginInvoke(() => { LayerNameBox.Focus(); LayerNameBox.SelectAll(); });
    }

    static async Task<bool> ConfirmAsync(string title, string message, string confirm)
    {
        var dialog = new Wpf.Ui.Controls.MessageBox
        {
            Title = title,
            Content = message,
            PrimaryButtonText = confirm,
            CloseButtonText = "Cancel",
        };
        return await dialog.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }
}
