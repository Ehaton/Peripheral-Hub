using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using PeripheralHub.Core;
using PeripheralHub.Core.Devices;
using PeripheralHub.Core.Via;

namespace PeripheralHub.App.ViewModels;

/// <summary>One drawn keycap.</summary>
public sealed class KeyViewModel(KeyPosition position) : ObservableObject
{
    public const double Unit = 52;   // pixels per key unit
    const double Gap = 4;

    public KeyPosition Position { get; } = position;
    public double Left => Position.X * Unit;
    public double Top => Position.Y * Unit;
    public double PixelWidth => Position.Width * Unit - Gap;
    public double PixelHeight => Unit - Gap;

    public bool IsKnob => Position.Encoder != null;
    public ushort Keycode { get; private set => Set(ref field, value); }
    public string Label { get; private set => Set(ref field, value); } = "";
    public string Description { get; private set => Set(ref field, value); } = "";
    public bool IsTransparent { get; private set => Set(ref field, value); }
    public bool IsSelected { get; set => Set(ref field, value); }

    public void Show(KeycodeInfo info, KeycodeInfo? turnRight = null, KeycodeInfo? turnLeft = null)
    {
        Keycode = info.Code;
        Label = info.Label;
        IsTransparent = info.Code == Keycodes.Transparent;
        Description = turnRight != null && turnLeft != null
            ? $"Knob · press: {info.Description} · turn right: {turnRight.Description} · turn left: {turnLeft.Description}"
            : info.Description;
    }
}

/// <summary>What a knob selection edits.</summary>
public enum KnobAction { Press, TurnRight, TurnLeft }

public sealed record KnobActionOption(KnobAction Action, string Name);

public sealed record CategoryOption(string Name, int Count);

public sealed class KeymapViewModel : ObservableObject
{
    readonly KeyboardWorker worker;
    readonly DeviceProfile profile;
    readonly AppSettings settings;
    readonly MacrosViewModel macros;
    readonly Action<string> notify;
    readonly DeviceNames names;
    readonly Stack<(int Layer, KeyPosition Key, KnobAction Action, ushort Previous)> undo = new();
    ushort[,,]? map;
    ushort[,,]? encoders;   // [layer, encoder, 0 = turn left / 1 = turn right]
    IReadOnlyList<KeycodeInfo> catalog = [];

    public KeymapViewModel(KeyboardWorker worker, DeviceProfile profile, AppSettings settings, MacrosViewModel macros, Action<string> notify)
    {
        this.worker = worker;
        this.profile = profile;
        this.settings = settings;
        this.macros = macros;
        this.notify = notify;
        names = settings.NamesFor(profile.DisplayName);

        SelectKeyCommand = new RelayCommand<KeyViewModel>(key => SelectedKey = key);
        RenameLayerCommand = new RelayCommand(() => IsRenamingLayer = !IsRenamingLayer, () => IsAvailable);
        AssignCommand = new RelayCommand<KeycodeInfo>(info => _ = AssignAsync(info), _ => SelectedKey != null && IsAvailable);
        UndoCommand = new RelayCommand(Undo, () => undo.Count > 0 && IsAvailable);
        RestoreDefaultsCommand = new RelayCommand(() => _ = RestoreDefaultsAsync(), () => IsAvailable);
    }

    /// <summary>Set by the page: shows a yes/no dialog (title, message, confirm button text).</summary>
    public Func<string, string, string, Task<bool>>? Confirm { get; set; }

    public bool IsAvailable { get; private set => Set(ref field, value); }
    public bool IsLoading { get; private set => Set(ref field, value); }
    public string Summary { get; private set => Set(ref field, value); } = "";
    public double BoardWidth { get; private set => Set(ref field, value); }
    public double BoardHeight { get; private set => Set(ref field, value); }

    public ObservableCollection<KeyViewModel> Keys { get; } = [];
    public ObservableCollection<NamedOption> Layers { get; } = [];
    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<KeycodeInfo> VisibleKeycodes { get; } = [];

    public int SelectedLayer
    {
        get;
        set
        {
            if (!Set(ref field, value)) return;
            ShowLayer();
            OnPropertyChanged(nameof(SelectedLayerName));
        }
    }

    // ---- Layer names ----

    public ICommand RenameLayerCommand { get; }

    public bool IsRenamingLayer { get; set => Set(ref field, value); }

    /// <summary>Name of the layer being edited; bound to the rename box.</summary>
    public string SelectedLayerName
    {
        get => LayerName(SelectedLayer);
        set
        {
            if (Layers.ElementAtOrDefault(SelectedLayer) is not { } layer) return;
            layer.Name = value;
            OnPropertyChanged();
        }
    }

    string LayerName(int layer) => Layers.ElementAtOrDefault(layer)?.Name ?? $"Layer {layer}";

    string DefaultLayerName(int layer) =>
        profile.LayerNames?.ElementAtOrDefault(layer) ?? (layer == 0 ? "Base" : $"Layer {layer}");

    void SaveLayerName(NamedOption layer)
    {
        if (layer.IsRenamed) names.Layers[layer.Value] = layer.Name;
        else names.Layers.Remove(layer.Value);
        settings.Save();
        // Layer keys mention the layer by name, so refresh what's shown.
        ShowLayer();
        FilterKeycodes();
    }

    /// <summary>
    /// Keycode text with this keyboard's context: layer keys name their layer and macro keys
    /// preview the macro, so both are recognisable on keycaps' tooltips and in the picker.
    /// </summary>
    KeycodeInfo Describe(ushort code) => Describe(Keycodes.Describe(code));

    KeycodeInfo Describe(KeycodeInfo info)
    {
        if (Keycodes.LayerOf(info.Code) is int layer)
            return info with
            {
                Description = System.Text.RegularExpressions.Regex.Replace(
                    info.Description, $@"\b[Ll]ayer {layer}\b", m => $"{m.Value} ({LayerName(layer)})"),
            };
        if (Keycodes.IsMacro(info.Code, out int index) && macros.Describe(index) is { } preview)
            return info with { Description = $"Macro {index}: {preview}" };
        return info;
    }

    public KeyViewModel? SelectedKey
    {
        get;
        set
        {
            if (field != null) field.IsSelected = false;
            Set(ref field, value);
            if (value != null) value.IsSelected = true;
            KnobAction = KnobAction.Press;
            OnPropertyChanged(nameof(IsKnobSelected));
            OnPropertyChanged(nameof(SelectionTitle));
        }
    }

    public bool IsKnobSelected => SelectedKey?.IsKnob == true;

    public IReadOnlyList<KnobActionOption> KnobActions { get; } =
        [new(KnobAction.Press, "Press"), new(KnobAction.TurnRight, "Turn right ↻"), new(KnobAction.TurnLeft, "Turn left ↺")];

    public KnobAction KnobAction
    {
        get;
        set { if (Set(ref field, value)) OnPropertyChanged(nameof(SelectionTitle)); }
    }

    public string SelectionTitle => SelectedKey switch
    {
        null => "Select a key on the keyboard above",
        { IsKnob: true } knob => $"{LayerName(SelectedLayer)} · Knob {KnobActionName(KnobAction)}: {Describe(Current(SelectedLayer, knob.Position, KnobAction)).Description}",
        var key => $"{LayerName(SelectedLayer)} · {key.Description}",
    };

    static string KnobActionName(KnobAction action) => action switch
    {
        KnobAction.TurnRight => "turn right",
        KnobAction.TurnLeft => "turn left",
        _ => "press",
    };

    ushort Current(int layer, KeyPosition key, KnobAction action) => action switch
    {
        KnobAction.TurnRight => encoders![layer, key.Encoder!.Value, 1],
        KnobAction.TurnLeft => encoders![layer, key.Encoder!.Value, 0],
        _ => map![layer, key.Row, key.Col],
    };

    public CategoryOption? SelectedCategory
    {
        get;
        set { if (Set(ref field, value)) FilterKeycodes(); }
    }

    public string SearchText
    {
        get;
        set { if (Set(ref field, value)) FilterKeycodes(); }
    } = "";

    public ICommand SelectKeyCommand { get; }
    public ICommand AssignCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand RestoreDefaultsCommand { get; }

    public void OnConnectionChanged(bool connected)
    {
        IsAvailable = false;
        undo.Clear();
        if (!connected) return;
        Load();
    }

    void Load()
    {
        IsLoading = true;
        // A layout defined for this device wins; otherwise reuse the one detected on first connection.
        var knownLayout = profile.Layout;
        if (knownLayout == null) settings.Layouts.TryGetValue(profile.DisplayName, out knownLayout);
        worker.Run(via =>
        {
            int layers = via.GetLayerCount();
            int macroCount = via.GetMacroCount();
            var layout = knownLayout;
            if (layout == null)
            {
                var (rows, cols) = KeyboardLayout.DetectMatrix(via)
                    ?? throw new InvalidOperationException("Couldn't work out this keyboard's key matrix.");
                var layer0 = via.GetKeymap(1, rows, cols);
                layout = KeyboardLayout.FromKeycodes(rows, cols, (r, c) => layer0[0, r, c]);
            }
            var knobs = new ushort[layers, layout.EncoderCount, 2];
            for (int l = 0; l < layers; l++)
                for (int e = 0; e < layout.EncoderCount; e++)
                    for (int dir = 0; dir < 2; dir++)
                        knobs[l, e, dir] = via.GetEncoder(l, e, clockwise: dir == 1);
            return (layout, layers, macroCount, map: via.GetKeymap(layers, layout.Rows, layout.Cols), knobs, protocol: via.GetProtocolVersion());
        }, result =>
        {
            if (knownLayout == null)
            {
                settings.Layouts[profile.DisplayName] = result.layout;
                settings.Save();
            }
            map = result.map;
            encoders = result.knobs;
            BuildBoard(result.layout);

            Layers.Clear();
            for (int l = 0; l < result.layers; l++)
                Layers.Add(new NamedOption(l, DefaultLayerName(l), names.Layers.GetValueOrDefault(l), SaveLayerName));

            var inKeymap = result.layout.Keys.SelectMany(k => Enumerable.Range(0, result.layers).Select(l => map[l, k.Row, k.Col]))
                .Concat(encoders.Cast<ushort>());
            catalog = Keycodes.Catalog(result.layers, result.macroCount, inKeymap);
            Categories.Clear();
            foreach (var name in Keycodes.Categories)
            {
                int count = catalog.Count(k => k.Category == name);
                if (count > 0) Categories.Add(new CategoryOption(name, count));
            }
            SelectedCategory = Categories.FirstOrDefault();

            Summary = $"{result.layout.Keys.Count} keys · {result.layers} layers · {result.macroCount} macros · VIA protocol {result.protocol}";
            SelectedLayer = 0;
            ShowLayer();
            OnPropertyChanged(nameof(SelectedLayerName));
            IsAvailable = true;
            IsLoading = false;
        }, _ => IsLoading = false);
    }

    void BuildBoard(KeyboardLayout layout)
    {
        SelectedKey = null;
        Keys.Clear();
        foreach (var key in layout.Keys.OrderBy(k => k.Y).ThenBy(k => k.X)) Keys.Add(new KeyViewModel(key));
        BoardWidth = layout.Keys.Max(k => k.X + k.Width) * KeyViewModel.Unit;
        BoardHeight = (layout.Keys.Max(k => k.Y) + 1) * KeyViewModel.Unit;
    }

    void ShowLayer()
    {
        if (map == null) return;
        foreach (var key in Keys) ShowKey(key);
        OnPropertyChanged(nameof(SelectionTitle));
    }

    void ShowKey(KeyViewModel key)
    {
        var p = key.Position;
        if (p.Encoder is int e)
            key.Show(Describe(map![SelectedLayer, p.Row, p.Col]), Describe(encoders![SelectedLayer, e, 1]), Describe(encoders[SelectedLayer, e, 0]));
        else
            key.Show(Describe(map![SelectedLayer, p.Row, p.Col]));
    }

    void FilterKeycodes()
    {
        VisibleKeycodes.Clear();
        var query = SearchText.Trim();
        var matches = query.Length > 0
            ? catalog.Where(k => k.Label.Contains(query, StringComparison.OrdinalIgnoreCase)
                              || k.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
            : catalog.Where(k => k.Category == SelectedCategory?.Name);
        foreach (var info in matches) VisibleKeycodes.Add(Describe(info));
    }

    async Task AssignAsync(KeycodeInfo info)
    {
        if (SelectedKey is not { } key || map == null) return;
        int layer = SelectedLayer;
        var action = key.IsKnob ? KnobAction : KnobAction.Press;
        ushort previous = Current(layer, key.Position, action);
        if (previous == info.Code) { if (!key.IsKnob) SelectNext(); return; }

        // Replacing the only way into a layer (usually Fn) would lock you out of its keys.
        if (action == KnobAction.Press && Keycodes.IsLayerKey(previous) && !OtherKeyReaches(previous, key, layer) && Confirm != null &&
            !await Confirm("Replace a layer key?",
                $"\"{key.Label}\" is the only key that switches to the {LayerName(Keycodes.LayerOf(previous)!.Value)} layer. " +
                "Without it you can't use that layer's keys until you assign another one.", "Replace"))
            return;

        Write(layer, key.Position, action, info.Code);
        undo.Push((layer, key.Position, action, previous));
        // The knob has three actions to set, so it stays selected.
        if (key.IsKnob) OnPropertyChanged(nameof(SelectionTitle));
        else SelectNext();
    }

    // Layers are entered from the base layer, so only base-layer keys count as a way in.
    bool OtherKeyReaches(ushort layerKey, KeyViewModel replacing, int layer) =>
        Keys.Any(k => (layer != 0 || k != replacing) && map![0, k.Position.Row, k.Position.Col] == layerKey);

    void Write(int layer, KeyPosition position, KnobAction action, ushort keycode)
    {
        ushort previous = Current(layer, position, action);
        Store(layer, position, action, keycode);

        var (row, col) = (position.Row, position.Col);
        worker.Run(via =>
        {
            if (action == KnobAction.Press) via.SetKeycode(layer, row, col, keycode);
            else via.SetEncoder(layer, position.Encoder!.Value, action == KnobAction.TurnRight, keycode);
        }, failed: _ => Store(layer, position, action, previous));
    }

    void Store(int layer, KeyPosition position, KnobAction action, ushort keycode)
    {
        switch (action)
        {
            case KnobAction.TurnRight: encoders![layer, position.Encoder!.Value, 1] = keycode; break;
            case KnobAction.TurnLeft: encoders![layer, position.Encoder!.Value, 0] = keycode; break;
            default: map![layer, position.Row, position.Col] = keycode; break;
        }
        if (layer == SelectedLayer && Keys.FirstOrDefault(k => k.Position == position) is { } key) ShowKey(key);
        OnPropertyChanged(nameof(SelectionTitle));
    }

    // Like VIA: after assigning, move on to the next key so a row can be remapped quickly.
    void SelectNext()
    {
        if (SelectedKey == null) return;
        int index = Keys.IndexOf(SelectedKey);
        SelectedKey = index + 1 < Keys.Count ? Keys[index + 1] : null;
    }

    void Undo()
    {
        if (!undo.TryPop(out var change)) return;
        Write(change.Layer, change.Key, change.Action, change.Previous);
        notify($"Undid change on layer {change.Layer}.");
    }

    async Task RestoreDefaultsAsync()
    {
        if (Confirm != null && !await Confirm("Restore default keymap?",
                "Every key on every layer goes back to Womier's factory keymap. Your macros and lighting aren't affected.",
                "Restore defaults"))
            return;
        worker.Run(via => via.ResetKeymap(), () =>
        {
            notify("Keymap restored to factory defaults.");
            undo.Clear();
            Load();
        });
    }
}
