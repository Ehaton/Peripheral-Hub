using System;
using PeripheralHub.App.Pages;
using PeripheralHub.App.ViewModels;
using Wpf.Ui;
using Wpf.Ui.Controls;

namespace PeripheralHub.App;

/// <summary>Main window. Closing it leaves the app running in the tray.</summary>
public partial class MainWindow : FluentWindow
{
    readonly ShellViewModel shell;
    readonly SnackbarService snackbars = new();

    public MainWindow(ShellViewModel shell, Type? startPage)
    {
        this.shell = shell;
        DataContext = shell;
        InitializeComponent();

        snackbars.SetSnackbarPresenter(Snackbars);
        shell.Notify += ShowSnackbar;
        Loaded += (_, _) => Navigate(startPage ?? typeof(OverviewPage));
        Closed += (_, _) => shell.Notify -= ShowSnackbar;
    }

    public void Navigate(Type page) => Navigation.Navigate(page);

    void ShowSnackbar(string title, string message, bool isError) =>
        snackbars.Show(title, message,
            isError ? ControlAppearance.Danger : ControlAppearance.Secondary,
            new SymbolIcon(isError ? SymbolRegular.ErrorCircle24 : SymbolRegular.CheckmarkCircle24),
            TimeSpan.FromSeconds(isError ? 6 : 3));
}
