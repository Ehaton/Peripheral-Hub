using System;
using System.Linq;
using System.Threading;
using System.Windows;
using PeripheralHub.App.ViewModels;
using PeripheralHub.Core;
using PeripheralHub.Core.Devices;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace PeripheralHub.App;

public partial class App : Application
{
    Mutex? singleInstance;
    KeyboardMonitor? monitor;
    TrayIcon? tray;
    MainWindow? window;

    /// <summary>Shared by the pages, which are created by the navigation frame.</summary>
    public static ShellViewModel Shell { get; private set; } = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        singleInstance = new Mutex(true, "PeripheralHub.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        var settings = AppSettings.Load();
        monitor = new KeyboardMonitor(KnownDevices.WomierQ61V2);
        Shell = new ShellViewModel(monitor, settings, Dispatcher);
        ApplyTheme(settings.Theme);
        Shell.ThemeChanged += ApplyTheme;
        tray = new TrayIcon(Shell, ShowWindow, ExitApp);

        // Launched at sign-in with --minimized: stay in the tray.
        if (!e.Args.Contains(StartupRegistration.MinimizedArg)) ShowWindow(null);

        await monitor.StartAsync();
    }

    void ShowWindow(Type? page)
    {
        if (window == null)
        {
            window = new MainWindow(Shell, page);
            window.Closed += (_, _) => window = null;
            ApplyTheme(Shell.Theme);
        }
        else if (page != null)
        {
            window.Navigate(page);
        }
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    void ApplyTheme(string theme)
    {
        if (theme == "System")
        {
            ApplicationThemeManager.ApplySystemTheme();
            if (window != null) SystemThemeWatcher.Watch(window, WindowBackdropType.Mica);
        }
        else
        {
            if (window != null) SystemThemeWatcher.UnWatch(window);
            ApplicationThemeManager.Apply(theme == "Light" ? ApplicationTheme.Light : ApplicationTheme.Dark, WindowBackdropType.Mica);
        }
    }

    void ExitApp()
    {
        tray?.Dispose();
        monitor?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        singleInstance?.Dispose();
        base.OnExit(e);
    }
}
