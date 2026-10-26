using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Interop;
using Microsoft.Win32;
using PeripheralHub.App.Pages;
using PeripheralHub.App.ViewModels;
using Wpf.Ui.Controls;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;
using PresentationSource = System.Windows.PresentationSource;

namespace PeripheralHub.App;

/// <summary>
/// Notification-area icon showing the battery percentage, with a Fluent-styled right-click menu.
/// </summary>
sealed class TrayIcon : IDisposable
{
    readonly NotifyIcon notifyIcon;
    readonly ShellViewModel shell;
    readonly Action<Type?> open;
    readonly Action exit;
    Icon? currentIcon;

    public TrayIcon(ShellViewModel shell, Action<Type?> open, Action exit)
    {
        this.shell = shell;
        this.open = open;
        this.exit = exit;

        notifyIcon = new NotifyIcon { Visible = true };
        notifyIcon.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) open(null);
            else if (e.Button == MouseButtons.Right) ShowMenu();
        };

        shell.PropertyChanged += OnShellChanged;
        shell.LowBattery += percent => notifyIcon.ShowBalloonTip(
            5000, "Keyboard battery low", $"{shell.DeviceName} is at {percent}%. Plug in USB-C to charge.", ToolTipIcon.Warning);

        // Redraw when the taskbar switches light/dark or the display scale changes.
        SystemEvents.UserPreferenceChanged += OnSystemChanged;
        SystemEvents.DisplaySettingsChanged += OnSystemChanged;
        Update();
    }

    void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellViewModel.BatteryPercent) or nameof(ShellViewModel.BatteryLevel) or nameof(ShellViewModel.TrayTooltip))
            Update();
    }

    void OnSystemChanged(object? sender, EventArgs e) =>
        System.Windows.Application.Current.Dispatcher.BeginInvoke(Update);

    void Update()
    {
        var previous = currentIcon;
        currentIcon = BatteryIconRenderer.Render(shell.BatteryPercent, shell.BatteryLevel);
        notifyIcon.Icon = currentIcon;
        previous?.Dispose();

        var tooltip = shell.TrayTooltip;
        notifyIcon.Text = tooltip.Length <= 127 ? tooltip : tooltip[..127];   // Windows tooltip limit
    }

    void ShowMenu()
    {
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        menu.Items.Add(new MenuItem
        {
            Header = $"{shell.DeviceName}  ·  {shell.BatteryText}",
            IsEnabled = false,
            Icon = new SymbolIcon(shell.BatteryLevel == BatteryLevel.Charging ? SymbolRegular.BatteryCharge24 : SymbolRegular.Battery1024),
        });
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Open PeripheralHub", SymbolRegular.Home24, () => open(typeof(OverviewPage))));
        menu.Items.Add(Item("Lighting", SymbolRegular.Lightbulb24, () => open(typeof(LightingPage))));
        menu.Items.Add(Item("Keymap", SymbolRegular.Keyboard24, () => open(typeof(KeymapPage))));
        menu.Items.Add(Item("Macros", SymbolRegular.Flash24, () => open(typeof(MacrosPage))));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Exit", SymbolRegular.Power24, exit));

        menu.Opened += (_, _) =>
        {
            // A tray menu must own the foreground, otherwise clicking elsewhere won't close it.
            if (PresentationSource.FromVisual(menu) is HwndSource source) SetForegroundWindow(source.Handle);
        };
        menu.IsOpen = true;
    }

    static MenuItem Item(string text, SymbolRegular icon, Action action)
    {
        var item = new MenuItem { Header = text, Icon = new SymbolIcon(icon) };
        item.Click += (_, _) => action();
        return item;
    }

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hwnd);

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnSystemChanged;
        SystemEvents.DisplaySettingsChanged -= OnSystemChanged;
        shell.PropertyChanged -= OnShellChanged;
        notifyIcon.Visible = false;
        notifyIcon.Dispose();
        currentIcon?.Dispose();
    }
}

/// <summary>
/// Draws the tray icon the way Windows 11's own tray glyphs look: a monochrome number matching the
/// taskbar theme, with a slim charge bar underneath in the battery-state color.
/// </summary>
static class BatteryIconRenderer
{
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
    const int SM_CXSMICON = 49;

    public static Icon Render(int? percent, BatteryLevel level)
    {
        int size = TrayIconSize();
        bool lightTaskbar = IsTaskbarLight();
        var ink = lightTaskbar ? Color.FromArgb(26, 26, 26) : Color.White;

        using var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;   // ClearType smears on a transparent bitmap
            g.Clear(Color.Transparent);

            // Charge bar along the bottom: faint track, colored fill.
            float barHeight = Math.Max(2, size / 7f);
            var track = new RectangleF(1, size - barHeight - 0.5f, size - 2, barHeight);
            using (var trackBrush = new SolidBrush(Color.FromArgb(70, ink)))
                g.FillRoundedRectangle(trackBrush, track, new SizeF(barHeight, barHeight));
            if (percent is int p && p > 0)
            {
                var fill = track with { Width = Math.Max(barHeight, track.Width * p / 100f) };
                using var fillBrush = new SolidBrush(AccentFor(level, lightTaskbar));
                g.FillRoundedRectangle(fillBrush, fill, new SizeF(barHeight, barHeight));
            }

            // Number above the bar; turns the warning color when low.
            string text = percent?.ToString() ?? "–";
            var textArea = new RectangleF(0, 0, size, size - barHeight - 1);
            using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
            format.Alignment = StringAlignment.Center;
            format.LineAlignment = StringAlignment.Center;
            format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            using var font = FitFont(g, text, textArea, format);
            using var textBrush = new SolidBrush(level == BatteryLevel.Low ? AccentFor(level, lightTaskbar) : ink);
            g.DrawString(text, font, textBrush, textArea, format);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    // Windows 11 system fill colors, in their light- and dark-taskbar variants.
    static Color AccentFor(BatteryLevel level, bool light) => level switch
    {
        BatteryLevel.Good => light ? Color.FromArgb(15, 123, 15) : Color.FromArgb(108, 203, 95),
        BatteryLevel.Medium => light ? Color.FromArgb(157, 93, 0) : Color.FromArgb(252, 225, 0),
        BatteryLevel.Low => light ? Color.FromArgb(196, 43, 28) : Color.FromArgb(255, 153, 164),
        BatteryLevel.Charging => light ? Color.FromArgb(0, 95, 184) : Color.FromArgb(96, 205, 255),
        _ => light ? Color.FromArgb(120, 120, 120) : Color.FromArgb(160, 160, 160),
    };

    // Largest bold font that fits, so "7" is big and "100" still fits.
    static Font FitFont(Graphics g, string text, RectangleF area, StringFormat format)
    {
        for (float px = area.Height * 1.05f; ; px -= 0.5f)
        {
            var font = new Font("Segoe UI Variable Display", px, System.Drawing.FontStyle.Bold, GraphicsUnit.Pixel);
            var measured = g.MeasureString(text, font, PointF.Empty, format);
            if (px <= 6 || (measured.Width <= area.Width && measured.Height <= area.Height + 2)) return font;
            font.Dispose();
        }
    }

    // The taskbar may be on a monitor with a different scale than this app.
    static int TrayIconSize()
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        uint dpi = taskbar != IntPtr.Zero ? GetDpiForWindow(taskbar) : 96;
        return GetSystemMetricsForDpi(SM_CXSMICON, dpi == 0 ? 96 : dpi);
    }

    static bool IsTaskbarLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value == 1;
    }
}
