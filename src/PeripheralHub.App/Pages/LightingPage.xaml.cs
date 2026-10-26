using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PeripheralHub.App.Pages;

public partial class LightingPage : Page
{
    public LightingPage()
    {
        InitializeComponent();
        DataContext = App.Shell.Lighting;
    }

    // Enter saves the name and moves to the next effect, which also previews it on the keyboard,
    // so all the effects can be named in one pass.
    void EffectNames_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.OriginalSource is not System.Windows.Controls.TextBox box) return;
        e.Handled = true;
        box.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();

        int next = EffectNames.SelectedIndex + 1;
        if (next >= EffectNames.Items.Count) return;
        EffectNames.SelectedIndex = next;
        EffectNames.ScrollIntoView(EffectNames.SelectedItem);
        EffectNames.UpdateLayout();
        if (EffectNames.ItemContainerGenerator.ContainerFromIndex(next) is DependencyObject row &&
            FindChild<System.Windows.Controls.TextBox>(row) is { } nextBox)
        {
            nextBox.Focus();
            nextBox.SelectAll();
        }
    }

    static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            if (FindChild<T>(child) is { } nested) return nested;
        }
        return null;
    }
}
