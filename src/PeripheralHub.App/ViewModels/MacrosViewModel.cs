using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using PeripheralHub.Core.Via;

namespace PeripheralHub.App.ViewModels;

public enum MacroStepKind { Text, Tap, Down, Up, Delay, Raw }

/// <summary>An editable macro step. Changes bubble up through <see cref="Changed"/>.</summary>
public sealed class MacroStepViewModel : ObservableObject
{
    readonly byte[] raw = [];

    public MacroStepViewModel(MacroStepKind kind) => Kind = kind;

    public MacroStepViewModel(MacroStep step)
    {
        switch (step)
        {
            case TextStep t: Kind = MacroStepKind.Text; Text = t.Text; break;
            case TapStep t: Kind = MacroStepKind.Tap; Key = MacrosViewModel.KeyOptionFor(t.Keycode); break;
            case KeyDownStep d: Kind = MacroStepKind.Down; Key = MacrosViewModel.KeyOptionFor(d.Keycode); break;
            case KeyUpStep u: Kind = MacroStepKind.Up; Key = MacrosViewModel.KeyOptionFor(u.Keycode); break;
            case DelayStep d: Kind = MacroStepKind.Delay; Delay = d.Milliseconds; break;
            case RawStep r: Kind = MacroStepKind.Raw; raw = r.Bytes; break;
        }
    }

    public event Action? Changed;

    public MacroStepKind Kind { get; }
    public bool IsText => Kind == MacroStepKind.Text;
    public bool IsKey => Kind is MacroStepKind.Tap or MacroStepKind.Down or MacroStepKind.Up;
    public bool IsDelay => Kind == MacroStepKind.Delay;
    public bool IsRaw => Kind == MacroStepKind.Raw;

    public string KindLabel => Kind switch
    {
        MacroStepKind.Text => "Type text",
        MacroStepKind.Tap => "Press",
        MacroStepKind.Down => "Hold down",
        MacroStepKind.Up => "Release",
        MacroStepKind.Delay => "Wait",
        _ => "Unrecognised",
    };

    public string Text
    {
        get;
        set { if (Set(ref field, value)) Changed?.Invoke(); }
    } = "";

    public KeycodeInfo? Key
    {
        get;
        set { if (Set(ref field, value)) Changed?.Invoke(); }
    }

    public double Delay
    {
        get;
        set { if (Set(ref field, Math.Clamp(Math.Round(value), 0, 60000))) Changed?.Invoke(); }
    } = 100;

    public string RawText => string.Join(" ", raw.Select(b => b.ToString("X2")));

    public MacroStep ToStep() => Kind switch
    {
        MacroStepKind.Text => new TextStep(Text),
        MacroStepKind.Tap => new TapStep((byte)(Key?.Code ?? 0x2C)),
        MacroStepKind.Down => new KeyDownStep((byte)(Key?.Code ?? 0xE0)),
        MacroStepKind.Up => new KeyUpStep((byte)(Key?.Code ?? 0xE0)),
        MacroStepKind.Delay => new DelayStep((int)Delay),
        _ => new RawStep(raw),
    };

    /// <summary>Short human-readable form, used in the macro list and key tooltips.</summary>
    public string Preview => Kind switch
    {
        MacroStepKind.Text => $"\"{Text}\"",
        MacroStepKind.Tap => Key?.Label ?? "?",
        MacroStepKind.Down => $"{Key?.Label}↓",
        MacroStepKind.Up => $"{Key?.Label}↑",
        MacroStepKind.Delay => $"{Delay} ms",
        _ => "…",
    };
}

public sealed class MacroViewModel : ObservableObject
{
    public MacroViewModel(int index, IEnumerable<MacroStep> steps)
    {
        Index = index;
        foreach (var step in steps) Add(new MacroStepViewModel(step));
        Steps.CollectionChanged += (_, _) => Touch();
    }

    public event Action? Changed;

    public int Index { get; }
    public string Name => $"M{Index}";
    public ObservableCollection<MacroStepViewModel> Steps { get; } = [];
    public bool IsEmpty => Steps.Count == 0;
    public string Summary => IsEmpty ? "Empty" : string.Join(" ", Steps.Select(s => s.Preview));

    public void Add(MacroStepViewModel step, int at = -1)
    {
        step.Changed += Touch;
        if (at < 0) Steps.Add(step);
        else Steps.Insert(at, step);
    }

    void Touch()
    {
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(IsEmpty));
        Changed?.Invoke();
    }
}

public sealed class MacrosViewModel : ObservableObject
{
    readonly KeyboardWorker worker;
    readonly Action<string> notify;
    byte[] savedBuffer = [];

    public MacrosViewModel(KeyboardWorker worker, Action<string> notify)
    {
        this.worker = worker;
        this.notify = notify;

        AddStepCommand = new RelayCommand<string>(kind => AddStep(Enum.Parse<MacroStepKind>(kind)), _ => SelectedMacro != null);
        RemoveStepCommand = new RelayCommand<MacroStepViewModel>(step => SelectedMacro?.Steps.Remove(step));
        MoveUpCommand = new RelayCommand<MacroStepViewModel>(step => Move(step, -1));
        MoveDownCommand = new RelayCommand<MacroStepViewModel>(step => Move(step, +1));
        ClearCommand = new RelayCommand(() => SelectedMacro?.Steps.Clear(), () => SelectedMacro is { IsEmpty: false });
        SaveCommand = new RelayCommand(Save, () => IsAvailable && HasUnsavedChanges && !IsOverCapacity);
        RevertCommand = new RelayCommand(() => { IsRecording = false; Show(savedBuffer); }, () => IsAvailable && HasUnsavedChanges);
    }

    /// <summary>Keys a macro step can press: VIA macros only carry 8-bit (basic) keycodes.</summary>
    public static IReadOnlyList<KeycodeInfo> KeyOptions { get; } =
        Keycodes.Categories
            .SelectMany(c => Keycodes.Catalog(0, 0, []).Where(k => k.Category == c))
            .Where(k => k.Code is > 0x03 and <= 0xFF)
            .ToList();

    public static KeycodeInfo KeyOptionFor(byte keycode) =>
        KeyOptions.FirstOrDefault(k => k.Code == keycode) ?? Keycodes.Describe(keycode);

    public bool IsAvailable { get; private set => Set(ref field, value); }
    public bool IsLoading { get; private set => Set(ref field, value); }
    public ObservableCollection<MacroViewModel> Macros { get; } = [];

    public MacroViewModel? SelectedMacro
    {
        get;
        set { Set(ref field, value); IsRecording = false; }
    }

    public int Capacity { get; private set => Set(ref field, value); }
    public int UsedBytes { get; private set => Set(ref field, value); }
    public bool IsOverCapacity => UsedBytes > Capacity;
    public string UsageText => $"{UsedBytes} of {Capacity} bytes used";
    public bool HasUnsavedChanges { get; private set => Set(ref field, value); }

    public bool IsRecording
    {
        get;
        set => Set(ref field, value && SelectedMacro != null);
    }

    public ICommand AddStepCommand { get; }
    public ICommand RemoveStepCommand { get; }
    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand RevertCommand { get; }

    /// <summary>Preview text for a macro, for the keymap picker; null when empty or unknown.</summary>
    public string? Describe(int index) =>
        index < Macros.Count && !Macros[index].IsEmpty ? Macros[index].Summary : null;

    public void OnConnectionChanged(bool connected)
    {
        IsAvailable = false;
        IsRecording = false;
        if (!connected) return;

        IsLoading = true;
        worker.Run(via =>
        {
            int size = via.GetMacroBufferSize();
            return (count: via.GetMacroCount(), buffer: via.GetMacroBuffer(size));
        }, result =>
        {
            Capacity = result.buffer.Length;
            macroCount = result.count;
            Show(result.buffer);
            IsAvailable = true;
            IsLoading = false;
        }, _ => IsLoading = false);
    }

    int macroCount;

    void Show(byte[] buffer)
    {
        int selected = SelectedMacro?.Index ?? 0;
        Macros.Clear();
        var parsed = MacroCodec.Parse(buffer, macroCount);
        // Compare against the re-encoded form: bytes past the last macro may hold old junk.
        savedBuffer = MacroCodec.Serialize(parsed, buffer.Length) ?? buffer;
        for (int i = 0; i < parsed.Count; i++)
        {
            var macro = new MacroViewModel(i, parsed[i]);
            macro.Changed += Recalculate;
            Macros.Add(macro);
        }
        SelectedMacro = Macros.ElementAtOrDefault(selected) ?? Macros.FirstOrDefault();
        Recalculate();
    }

    void Recalculate()
    {
        UsedBytes = Macros.Sum(m => MacroCodec.SizeOf(m.Steps.Select(s => s.ToStep())));
        OnPropertyChanged(nameof(IsOverCapacity));
        OnPropertyChanged(nameof(UsageText));
        var current = MacroCodec.Serialize(Macros.Select(m => m.Steps.Select(s => s.ToStep())), Math.Max(Capacity, UsedBytes));
        HasUnsavedChanges = current == null || !current.AsSpan(0, Math.Min(current.Length, savedBuffer.Length)).SequenceEqual(savedBuffer);
    }

    void AddStep(MacroStepKind kind)
    {
        var step = new MacroStepViewModel(kind);
        if (step.IsKey) step.Key = KeyOptionFor(kind == MacroStepKind.Tap ? (byte)0x28 : (byte)0xE0);
        SelectedMacro?.Add(step);
    }

    /// <summary>Called by the page while recording: appends what was typed.</summary>
    public void RecordKey(byte keycode, bool isDown, char? typed)
    {
        if (SelectedMacro is not { } macro) return;
        bool isModifier = keycode is >= 0xE0 and <= 0xE7;

        if (isModifier)
        {
            // Shift alone is folded into typed characters below; other modifiers become hold/release.
            if (keycode is 0xE1 or 0xE5) return;
            macro.Add(new MacroStepViewModel(isDown ? MacroStepKind.Down : MacroStepKind.Up) { Key = KeyOptionFor(keycode) });
            return;
        }
        if (!isDown) return;

        if (typed is char c && MacroCodec.IsTypeable(c))
        {
            if (macro.Steps.LastOrDefault() is { IsText: true } text) text.Text += c;
            else macro.Add(new MacroStepViewModel(MacroStepKind.Text) { Text = c.ToString() });
        }
        else
        {
            macro.Add(new MacroStepViewModel(MacroStepKind.Tap) { Key = KeyOptionFor(keycode) });
        }
    }

    void Move(MacroStepViewModel step, int by)
    {
        if (SelectedMacro is not { } macro) return;
        int from = macro.Steps.IndexOf(step), to = from + by;
        if (from < 0 || to < 0 || to >= macro.Steps.Count) return;
        macro.Steps.Move(from, to);
    }

    void Save()
    {
        var data = MacroCodec.Serialize(Macros.Select(m => m.Steps.Select(s => s.ToStep())), Capacity);
        if (data == null) return;
        IsRecording = false;
        worker.Run(via =>
        {
            via.SetMacroBuffer(data);
            return via.GetMacroBuffer(data.Length);
        }, stored =>
        {
            Show(stored);
            notify(stored.AsSpan().SequenceEqual(data) ? "Macros saved to the keyboard." : "Saved, but the keyboard stored something different. Check your macros.");
        });
    }
}
