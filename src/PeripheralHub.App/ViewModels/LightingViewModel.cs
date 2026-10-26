using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PeripheralHub.Core;
using PeripheralHub.Core.Devices;
using PeripheralHub.Core.Via;

namespace PeripheralHub.App.ViewModels;

public sealed record ColorPreset(string Name, int Hue, int Saturation)
{
    public Brush Brush => new SolidColorBrush(LightingViewModel.QmkHsvToColor(Hue, Saturation));
}

public sealed class LightingViewModel : ObservableObject
{
    const int FallbackHighestEffect = 45;   // used when the firmware won't report its effect range

    readonly KeyboardWorker worker;
    readonly AppSettings settings;
    readonly DeviceNames names;
    readonly DispatcherTimer applyTimer;
    readonly Dictionary<string, Action<ViaKeyboard>> pendingWrites = [];
    RgbMatrixState savedLighting;
    bool suppressWrites;

    public LightingViewModel(KeyboardWorker worker, DeviceProfile profile, AppSettings settings)
    {
        this.worker = worker;
        this.settings = settings;
        names = settings.NamesFor(profile.DisplayName);
        ResetNamesCommand = new RelayCommand(() => { foreach (var e in Effects) e.Name = ""; }, () => Effects.Any(e => e.IsRenamed));
        // Coalesce slider drags into one write per setting every 60 ms.
        applyTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Background, (_, _) => FlushWrites(), Dispatcher.CurrentDispatcher);
        applyTimer.Stop();

        SaveCommand = new RelayCommand(Save, () => IsAvailable && HasUnsavedChanges);
        RevertCommand = new RelayCommand(Revert, () => IsAvailable && HasUnsavedChanges);
        ApplyPresetCommand = new RelayCommand<ColorPreset>(preset => { Hue = preset.Hue; Saturation = preset.Saturation; }, _ => IsAvailable);
    }

    public bool IsAvailable { get; private set => Set(ref field, value); }
    public bool IsLoading { get; private set => Set(ref field, value); }
    public ObservableCollection<NamedOption> Effects { get; } = [];
    public ICommand ResetNamesCommand { get; }

    public IReadOnlyList<ColorPreset> Presets { get; } =
    [
        new("Red", 0, 255), new("Orange", 21, 255), new("Yellow", 43, 255), new("Green", 85, 255),
        new("Cyan", 128, 255), new("Blue", 170, 255), new("Purple", 191, 255), new("Pink", 234, 200),
        new("White", 0, 0),
    ];

    public int Effect
    {
        get;
        set { if (Set(ref field, value)) QueueWrite(nameof(Effect), via => via.SetEffect((byte)value)); }
    }

    public int Brightness
    {
        get;
        set { if (Set(ref field, value)) { QueueWrite(nameof(Brightness), via => via.SetBrightness((byte)value)); OnPropertyChanged(nameof(BrightnessPercent)); } }
    }

    public int BrightnessPercent => (int)Math.Round(Brightness / 2.55);

    public int Speed
    {
        get;
        set { if (Set(ref field, value)) { QueueWrite(nameof(Speed), via => via.SetSpeed((byte)value)); OnPropertyChanged(nameof(SpeedPercent)); } }
    }

    public int SpeedPercent => (int)Math.Round(Speed / 2.55);

    public int Hue
    {
        get;
        set { if (Set(ref field, value)) ColorChanged(); }
    }

    public int Saturation
    {
        get;
        set { if (Set(ref field, value)) ColorChanged(); }
    }

    public Brush PreviewBrush => new SolidColorBrush(QmkHsvToColor(Hue, Saturation));

    /// <summary>The hue strip at full saturation, for the saturation slider's gradient.</summary>
    public Color PureHueColor => QmkHsvToColor(Hue, 255);

    public Brush SaturationBrush => new LinearGradientBrush(Colors.White, PureHueColor, 0);

    public bool HasUnsavedChanges => IsAvailable && CurrentLighting != savedLighting;

    public ICommand SaveCommand { get; }
    public ICommand RevertCommand { get; }
    public ICommand ApplyPresetCommand { get; }

    RgbMatrixState CurrentLighting => new((byte)Brightness, (byte)Effect, (byte)Speed, (byte)Hue, (byte)Saturation);

    public void OnConnectionChanged(bool connected)
    {
        pendingWrites.Clear();
        IsAvailable = false;
        OnPropertyChanged(nameof(HasUnsavedChanges));
        if (!connected) return;

        IsLoading = true;
        worker.Run(via =>
        {
            int? highest = via.DetectHighestEffect();
            return (state: via.GetRgbMatrix(), highest);
        }, result =>
        {
            LoadEffects(result.highest ?? Math.Max(FallbackHighestEffect, (int)result.state.Effect));
            savedLighting = result.state;
            Show(result.state);
            IsAvailable = true;
            IsLoading = false;
            OnPropertyChanged(nameof(HasUnsavedChanges));
        }, _ => IsLoading = false);
    }

    void LoadEffects(int highest)
    {
        // VIA only reports effect numbers; names depend on which effects Womier compiled in,
        // so the user names them (previewing each on the keyboard) and the names are saved.
        Effects.Clear();
        for (int i = 0; i <= highest; i++)
        {
            string fallback = i switch { 0 => "Off", 1 => "Solid color", _ => $"Effect {i}" };
            Effects.Add(new NamedOption(i, fallback, names.Effects.GetValueOrDefault(i), SaveName));
        }
    }

    void SaveName(NamedOption effect)
    {
        if (effect.IsRenamed) names.Effects[effect.Value] = effect.Name;
        else names.Effects.Remove(effect.Value);
        settings.Save();
    }

    void Show(RgbMatrixState state)
    {
        suppressWrites = true;
        Effect = state.Effect;
        Brightness = state.Brightness;
        Speed = state.Speed;
        Hue = state.Hue;
        Saturation = state.Saturation;
        suppressWrites = false;
    }

    void ColorChanged()
    {
        OnPropertyChanged(nameof(PreviewBrush));
        OnPropertyChanged(nameof(PureHueColor));
        OnPropertyChanged(nameof(SaturationBrush));
        byte hue = (byte)Hue, saturation = (byte)Saturation;
        QueueWrite("Color", via => via.SetColor(hue, saturation));
    }

    void QueueWrite(string key, Action<ViaKeyboard> write)
    {
        OnPropertyChanged(nameof(HasUnsavedChanges));
        if (suppressWrites || !IsAvailable) return;
        pendingWrites[key] = write;
        applyTimer.Start();
    }

    void FlushWrites()
    {
        applyTimer.Stop();
        if (pendingWrites.Count == 0) return;
        var writes = pendingWrites.Values.ToList();
        pendingWrites.Clear();
        worker.Run(via => writes.ForEach(write => write(via)));
    }

    void Save()
    {
        FlushWrites();
        worker.Run(via =>
        {
            via.SaveRgbMatrix();
            return via.GetRgbMatrix();
        }, stored =>
        {
            // Show what the firmware actually stored; it rounds some values (brightness has 181 steps).
            savedLighting = stored;
            Show(stored);
            OnPropertyChanged(nameof(HasUnsavedChanges));
        });
    }

    void Revert()
    {
        pendingWrites.Clear();
        var target = savedLighting;
        Show(target);
        OnPropertyChanged(nameof(HasUnsavedChanges));
        worker.Run(via => via.SetRgbMatrix(target));
    }

    // QMK uses 0-255 for hue and saturation; preview at full value since brightness is separate.
    public static Color QmkHsvToColor(int hue, int saturation)
    {
        double h = hue / 255.0 * 360.0, s = saturation / 255.0;
        double c = s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = 1 - c;
        var (r, g, b) = (h / 60) switch
        {
            < 1 => (c, x, 0.0),
            < 2 => (x, c, 0.0),
            < 3 => (0.0, c, x),
            < 4 => (0.0, x, c),
            < 5 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}
