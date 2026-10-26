using System;
using System.Collections.Generic;
using System.Windows.Threading;
using PeripheralHub.Core;
using PeripheralHub.Core.Devices;

namespace PeripheralHub.App.ViewModels;

public enum BatteryLevel { Unknown, Good, Medium, Low, Charging }

/// <summary>Root state: connection, battery and app settings, plus the per-page view models.</summary>
public sealed class ShellViewModel : ObservableObject
{
    readonly KeyboardMonitor monitor;
    readonly AppSettings settings;
    bool lowBatteryAlerted;

    public ShellViewModel(KeyboardMonitor monitor, AppSettings settings, Dispatcher dispatcher)
    {
        this.monitor = monitor;
        this.settings = settings;

        Worker.Failed += message => Notify?.Invoke("Keyboard error", message, true);
        Lighting = new LightingViewModel(Worker, monitor.Profile, settings);
        Macros = new MacrosViewModel(Worker, message => Notify?.Invoke("Macros", message, false));
        Keymap = new KeymapViewModel(Worker, monitor.Profile, settings, Macros, message => Notify?.Invoke("Keymap", message, false));

        // Keeps the "last reading 5 min ago" text current.
        new DispatcherTimer(TimeSpan.FromMinutes(1), DispatcherPriority.Background, (_, _) => Refresh(), dispatcher).Start();

        monitor.Changed += (_, _) => dispatcher.BeginInvoke(Refresh);
        Refresh();
    }

    public KeyboardWorker Worker { get; } = new();
    public LightingViewModel Lighting { get; }
    public KeymapViewModel Keymap { get; }
    public MacrosViewModel Macros { get; }

    /// <summary>Title, message, isError. The window shows these as snackbars.</summary>
    public event Action<string, string, bool>? Notify;
    public event Action<int>? LowBattery;

    public string DeviceName => monitor.Profile.DisplayName;

    // ---- Connection ----

    public ConnectionMode Mode { get; private set => Set(ref field, value); }
    public bool IsWired => Mode == ConnectionMode.Wired;
    public bool IsBluetooth => Mode == ConnectionMode.Bluetooth;
    public bool IsDongle => Mode == ConnectionMode.Dongle;
    public bool IsConnected => Mode != ConnectionMode.Disconnected;
    public string ConnectionText { get; private set => Set(ref field, value); } = "";

    // ---- Battery ----

    public int? BatteryPercent { get; private set => Set(ref field, value); }
    public string BatteryText { get; private set => Set(ref field, value); } = "";
    public string BatteryDetail { get; private set => Set(ref field, value); } = "";
    public double BatteryFraction { get; private set => Set(ref field, value); }
    public BatteryLevel BatteryLevel { get; private set => Set(ref field, value); }
    public bool IsBatteryLive { get; private set => Set(ref field, value); }
    public string TrayTooltip { get; private set => Set(ref field, value); } = "";

    void Refresh()
    {
        var bluetooth = monitor.Bluetooth;
        Mode = monitor.Mode;
        OnPropertyChanged(nameof(IsWired));
        OnPropertyChanged(nameof(IsBluetooth));
        OnPropertyChanged(nameof(IsDongle));
        OnPropertyChanged(nameof(IsConnected));

        int? live = bluetooth.IsConnected ? bluetooth.BatteryPercent : null;
        if (live is int reading && reading != settings.LastBatteryPercent)
        {
            settings.LastBatteryPercent = reading;
            settings.LastBatteryTime = bluetooth.BatteryUpdated;
            settings.Save();
        }
        int? shown = live ?? settings.LastBatteryPercent;
        string lastSeen = settings.LastBatteryTime is { } t ? $"Last reading {Ago(t)}" : "";

        ConnectionText = Mode switch
        {
            ConnectionMode.Wired => "USB-C",
            ConnectionMode.Bluetooth => "Bluetooth",
            ConnectionMode.Dongle => "2.4GHz dongle",
            _ => "Not connected",
        };

        IsBatteryLive = live != null;
        BatteryPercent = shown;
        BatteryText = shown is int p ? $"{p}%" : "—";
        BatteryFraction = (shown ?? 0) / 100.0;
        BatteryDetail = Mode switch
        {
            ConnectionMode.Wired => Join("Charging over USB-C", lastSeen),
            ConnectionMode.Bluetooth when live != null => "Live over Bluetooth",
            ConnectionMode.Bluetooth => "Reading battery…",
            ConnectionMode.Dongle => Join("The dongle doesn't report battery", lastSeen),
            _ => Join("Keyboard not connected", lastSeen),
        };
        BatteryLevel = Mode == ConnectionMode.Wired ? BatteryLevel.Charging
            : shown is not int level ? BatteryLevel.Unknown
            : level <= settings.LowBatteryThreshold ? BatteryLevel.Low
            : level <= 50 ? BatteryLevel.Medium
            : BatteryLevel.Good;
        TrayTooltip = $"{DeviceName} · {ConnectionText}\n" +
            (shown is int s ? $"Battery {s}%{(Mode == ConnectionMode.Wired ? ", charging" : live == null ? " (last reading)" : "")}" : "Battery unknown");

        CheckLowBattery(live);

        if (monitor.Via != Worker.Via)
        {
            Worker.Via = monitor.Via;
            Lighting.OnConnectionChanged(Worker.Via != null);
            Keymap.OnConnectionChanged(Worker.Via != null);
            Macros.OnConnectionChanged(Worker.Via != null);
        }
    }

    void CheckLowBattery(int? live)
    {
        // One alert per discharge: re-arm once charging or comfortably above the threshold.
        if (Mode == ConnectionMode.Wired || live > settings.LowBatteryThreshold + 5) lowBatteryAlerted = false;
        if (live is int level && level <= settings.LowBatteryThreshold && !lowBatteryAlerted)
        {
            lowBatteryAlerted = true;
            LowBattery?.Invoke(level);
        }
    }

    // ---- App settings ----

    public bool StartWithWindows
    {
        get => StartupRegistration.IsEnabled;
        set { StartupRegistration.IsEnabled = value; OnPropertyChanged(); }
    }

    public IReadOnlyList<int> ThresholdOptions { get; } = [10, 15, 20, 25, 30];

    public int LowBatteryThreshold
    {
        get => settings.LowBatteryThreshold;
        set
        {
            settings.LowBatteryThreshold = value;
            settings.Save();
            OnPropertyChanged();
            Refresh();
        }
    }

    public IReadOnlyList<string> ThemeOptions { get; } = ["System", "Light", "Dark"];

    public string Theme
    {
        get => settings.Theme;
        set
        {
            settings.Theme = value;
            settings.Save();
            OnPropertyChanged();
            ThemeChanged?.Invoke(value);
        }
    }

    public event Action<string>? ThemeChanged;

    static string Join(string a, string b) => b.Length == 0 ? a : $"{a} · {b}";

    static string Ago(DateTimeOffset time)
    {
        var age = DateTimeOffset.Now - time;
        return age.TotalMinutes < 1 ? "just now"
            : age.TotalHours < 1 ? $"{(int)age.TotalMinutes} min ago"
            : age.TotalDays < 1 ? $"{(int)age.TotalHours} h ago"
            : $"on {time.LocalDateTime:d}";
    }
}
