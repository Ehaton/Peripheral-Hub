namespace PeripheralHub.Core.Via;

/// <summary>A keycode as shown in the UI: a short keycap label plus a longer description.</summary>
public sealed record KeycodeInfo(ushort Code, string Label, string Description, string Category);

/// <summary>
/// QMK keycodes as used by VIA protocol 12 (QMK 0.19+ numbering). Basic keycodes are HID usages;
/// the 16-bit ranges encode modifiers, layer switching, macros and keyboard-specific functions.
/// </summary>
public static class Keycodes
{
    public const ushort None = 0x0000;
    public const ushort Transparent = 0x0001;
    public const ushort GraveEscape = 0x7C16;
    public const ushort MacroBase = 0x7700;

    const ushort ModsStart = 0x0100, ModsEnd = 0x1FFF;
    const ushort ModTapStart = 0x2000, ModTapEnd = 0x3FFF;
    const ushort LayerTapStart = 0x4000, LayerTapEnd = 0x4FFF;
    const ushort To = 0x5200, Momentary = 0x5220, DefaultLayer = 0x5240, Toggle = 0x5260,
                 OneShotLayer = 0x5280, TapToggle = 0x52C0;
    const ushort KeyboardStart = 0x7E00, UserStart = 0x7E40, UserEnd = 0x7E5F;

    public const string Letters = "Letters & numbers";
    public const string Punctuation = "Punctuation";
    public const string Function = "Function keys";
    public const string Navigation = "Navigation & editing";
    public const string Modifiers = "Modifiers";
    public const string Numpad = "Numpad";
    public const string Media = "Media & system";
    public const string Lighting = "Lighting";
    public const string Layers = "Layers";
    public const string Macros = "Macros";
    public const string Special = "Special";
    public const string Custom = "Keyboard specific";

    static readonly Dictionary<ushort, KeycodeInfo> Known = [];

    static Keycodes()
    {
        Add(None, "", "No action (key disabled)", Special);
        Add(Transparent, "▽", "Transparent: use the key from the layer below", Special);
        Add(GraveEscape, "Esc", "Grave Escape: Esc, or ` with Shift/Win", Special);

        for (int i = 0; i < 26; i++) Add((ushort)(0x04 + i), ((char)('A' + i)).ToString(), $"Letter {(char)('A' + i)}", Letters);
        string[] digits = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0"];
        for (int i = 0; i < 10; i++) Add((ushort)(0x1E + i), digits[i], $"Number {digits[i]}", Letters);

        Add(0x28, "Enter", "Enter", Navigation);
        Add(0x29, "Esc", "Escape", Navigation);
        Add(0x2A, "Bksp", "Backspace", Navigation);
        Add(0x2B, "Tab", "Tab", Navigation);
        Add(0x2C, "Space", "Space", Navigation);
        Add(0x39, "Caps", "Caps Lock", Navigation);
        Add(0x46, "PrtSc", "Print Screen", Navigation);
        Add(0x47, "ScrLk", "Scroll Lock", Navigation);
        Add(0x48, "Pause", "Pause / Break", Navigation);
        Add(0x49, "Ins", "Insert", Navigation);
        Add(0x4A, "Home", "Home", Navigation);
        Add(0x4B, "PgUp", "Page Up", Navigation);
        Add(0x4C, "Del", "Delete", Navigation);
        Add(0x4D, "End", "End", Navigation);
        Add(0x4E, "PgDn", "Page Down", Navigation);
        Add(0x4F, "→", "Right arrow", Navigation);
        Add(0x50, "←", "Left arrow", Navigation);
        Add(0x51, "↓", "Down arrow", Navigation);
        Add(0x52, "↑", "Up arrow", Navigation);
        Add(0x65, "Menu", "Application / context menu", Navigation);

        Add(0x2D, "-", "Minus", Punctuation);
        Add(0x2E, "=", "Equals", Punctuation);
        Add(0x2F, "[", "Left bracket", Punctuation);
        Add(0x30, "]", "Right bracket", Punctuation);
        Add(0x31, "\\", "Backslash", Punctuation);
        Add(0x33, ";", "Semicolon", Punctuation);
        Add(0x34, "'", "Quote", Punctuation);
        Add(0x35, "`", "Grave / tilde", Punctuation);
        Add(0x36, ",", "Comma", Punctuation);
        Add(0x37, ".", "Period", Punctuation);
        Add(0x38, "/", "Slash", Punctuation);
        Add(0x32, "#", "Non-US #", Punctuation);
        Add(0x64, "\\|", "Non-US backslash", Punctuation);

        for (int i = 0; i < 12; i++) Add((ushort)(0x3A + i), $"F{i + 1}", $"F{i + 1}", Function);
        for (int i = 0; i < 12; i++) Add((ushort)(0x68 + i), $"F{i + 13}", $"F{i + 13}", Function);

        string[] mods = ["L Ctrl", "L Shift", "L Alt", "L Win", "R Ctrl", "R Shift", "R Alt", "R Win"];
        for (int i = 0; i < 8; i++) Add((ushort)(0xE0 + i), mods[i], mods[i].Replace("L ", "Left ").Replace("R ", "Right "), Modifiers);

        Add(0x53, "Num", "Num Lock", Numpad);
        Add(0x54, "N/", "Numpad /", Numpad);
        Add(0x55, "N*", "Numpad *", Numpad);
        Add(0x56, "N-", "Numpad -", Numpad);
        Add(0x57, "N+", "Numpad +", Numpad);
        Add(0x58, "NEnt", "Numpad Enter", Numpad);
        for (int i = 0; i < 9; i++) Add((ushort)(0x59 + i), $"N{i + 1}", $"Numpad {i + 1}", Numpad);
        Add(0x62, "N0", "Numpad 0", Numpad);
        Add(0x63, "N.", "Numpad .", Numpad);

        Add(0xA8, "Mute", "Mute", Media);
        Add(0xA9, "Vol+", "Volume up", Media);
        Add(0xAA, "Vol-", "Volume down", Media);
        Add(0xAE, "Play", "Play / pause", Media);
        Add(0xAB, "Next", "Next track", Media);
        Add(0xAC, "Prev", "Previous track", Media);
        Add(0xAD, "Stop", "Stop", Media);
        Add(0xBB, "FFwd", "Fast forward", Media);
        Add(0xBC, "Rwnd", "Rewind", Media);
        Add(0xBD, "Bri+", "Screen brightness up", Media);
        Add(0xBE, "Bri-", "Screen brightness down", Media);
        Add(0xB1, "Mail", "Open mail", Media);
        Add(0xB2, "Calc", "Open calculator", Media);
        Add(0xB3, "PC", "My computer / File Explorer", Media);
        Add(0xB4, "Find", "Browser search", Media);
        Add(0xB5, "Web", "Browser home", Media);
        Add(0xB6, "Back", "Browser back", Media);
        Add(0xB7, "Fwd", "Browser forward", Media);
        Add(0xB9, "Rfsh", "Browser refresh", Media);
        Add(0xA5, "Power", "System power", Media);
        Add(0xA6, "Sleep", "System sleep", Media);

        // Two RGB keycode sets exist: QMK before 0.27 used 0x7820+ for all lighting, newer QMK keeps
        // those for underglow and gives RGB Matrix its own 0x7840+ block. Both are labelled; the picker
        // offers whichever set the keyboard's own default keymap uses (see LightingSetFor).
        string[] legacy = ["Toggle", "Next effect", "Prev effect", "Hue +", "Hue -", "Sat +", "Sat -", "Bright +", "Bright -", "Speed +", "Speed -"];
        string[] legacyCap = ["RGB", "Mode→", "Mode←", "Hue+", "Hue-", "Sat+", "Sat-", "Bri+", "Bri-", "Spd+", "Spd-"];
        for (int i = 0; i < legacy.Length; i++) Add((ushort)(0x7820 + i), legacyCap[i], $"Lighting: {legacy[i]}", Lighting);
        string[] matrix = ["On", "Off", "Toggle", "Next effect", "Prev effect", "Hue +", "Hue -", "Sat +", "Sat -", "Bright +", "Bright -", "Speed +", "Speed -"];
        string[] matrixCap = ["RGB On", "RGB Off", "RGB", "Mode→", "Mode←", "Hue+", "Hue-", "Sat+", "Sat-", "Bri+", "Bri-", "Spd+", "Spd-"];
        for (int i = 0; i < matrix.Length; i++) Add((ushort)(0x7840 + i), matrixCap[i], $"Lighting: {matrix[i]}", Lighting);
    }

    static void Add(ushort code, string label, string description, string category) =>
        Known[code] = new KeycodeInfo(code, label, description, category);

    public static bool IsLayerKey(ushort code) =>
        code is >= LayerTapStart and <= LayerTapEnd || code is >= To and <= 0x52DF;

    /// <summary>The layer a layer key switches to, or null for other keycodes.</summary>
    public static int? LayerOf(ushort code) =>
        code is >= LayerTapStart and <= LayerTapEnd ? (code >> 8) & 0x0F
        : code is >= To and <= 0x52DF ? code & 0x1F
        : null;

    public static bool IsMacro(ushort code, out int index)
    {
        index = code - MacroBase;
        return code is >= MacroBase and <= MacroBase + 0x7F;
    }

    public static ushort Macro(int index) => (ushort)(MacroBase + index);

    /// <summary>Label and description for any keycode, including ones outside the catalog.</summary>
    public static KeycodeInfo Describe(ushort code)
    {
        if (Known.TryGetValue(code, out var known)) return known;

        if (code is >= ModsStart and <= ModsEnd)
        {
            var key = Describe((ushort)(code & 0xFF));
            var mods = ModifierNames((code >> 8) & 0x1F);
            return new(code, $"{mods}+{key.Label}", $"{mods} + {key.Description}", Modifiers);
        }
        if (code is >= ModTapStart and <= ModTapEnd)
        {
            var key = Describe((ushort)(code & 0xFF));
            var mods = ModifierNames((code >> 8) & 0x1F);
            return new(code, $"{key.Label}/{mods}", $"Tap for {key.Description}, hold for {mods}", Modifiers);
        }
        if (code is >= LayerTapStart and <= LayerTapEnd)
        {
            var key = Describe((ushort)(code & 0xFF));
            int layer = (code >> 8) & 0x0F;
            return new(code, $"{key.Label}/L{layer}", $"Tap for {key.Description}, hold for layer {layer}", Layers);
        }
        if (code is >= To and <= 0x52DF)
        {
            int layer = code & 0x1F;
            return (code & 0xFFE0) switch
            {
                Momentary => new(code, $"Fn{(layer == 1 ? "" : layer.ToString())}", $"Layer {layer} while held (MO)", Layers),
                Toggle => new(code, $"TG {layer}", $"Toggle layer {layer} on/off (TG)", Layers),
                To => new(code, $"TO {layer}", $"Switch to layer {layer} (TO)", Layers),
                DefaultLayer => new(code, $"DF {layer}", $"Make layer {layer} the default (DF)", Layers),
                OneShotLayer => new(code, $"OSL {layer}", $"Layer {layer} for the next key only (OSL)", Layers),
                TapToggle => new(code, $"TT {layer}", $"Hold for layer {layer}, tap to toggle (TT)", Layers),
                _ => Unknown(code),
            };
        }
        if (IsMacro(code, out int macro))
            return new(code, $"M{macro}", $"Macro {macro}", Macros);
        if (code is >= KeyboardStart and < UserStart)
            return new(code, $"KB {code - KeyboardStart}", $"Keyboard function {code - KeyboardStart} (defined by Womier's firmware, e.g. wireless or battery keys)", Custom);
        if (code is >= UserStart and <= UserEnd)
            return new(code, $"User {code - UserStart}", $"User function {code - UserStart}", Custom);
        return Unknown(code);
    }

    static KeycodeInfo Unknown(ushort code) => new(code, $"{code:X4}", $"Keycode 0x{code:X4}", Custom);

    static string ModifierNames(int mods)
    {
        var side = (mods & 0x10) != 0 ? "R" : "";
        var names = new List<string>();
        if ((mods & 0x01) != 0) names.Add(side + "Ctrl");
        if ((mods & 0x02) != 0) names.Add(side + "Shift");
        if ((mods & 0x04) != 0) names.Add(side + "Alt");
        if ((mods & 0x08) != 0) names.Add(side + "Win");
        return string.Join("+", names);
    }

    /// <summary>
    /// Every keycode the picker offers, grouped by category. <paramref name="inKeymap"/> lets keycodes
    /// the keyboard already uses (e.g. Womier's wireless keys) be reassigned even if not in the catalog.
    /// </summary>
    public static IReadOnlyList<KeycodeInfo> Catalog(int layerCount, int macroCount, IEnumerable<ushort> inKeymap)
    {
        var codes = inKeymap.ToHashSet();
        bool newLighting = codes.Any(c => c is >= 0x7840 and <= 0x784C);
        var list = Known.Values
            .Where(k => k.Category != Lighting || (k.Code >= 0x7840) == newLighting)
            .ToList();

        for (int layer = 0; layer < layerCount; layer++)
            foreach (var kind in new[] { Momentary, Toggle, To, OneShotLayer, TapToggle, DefaultLayer })
                list.Add(Describe((ushort)(kind | layer)));
        for (int m = 0; m < macroCount; m++)
            list.Add(Describe(Macro(m)));

        // Keep anything already on the keyboard that the catalog doesn't cover (wireless/battery keys etc).
        list.AddRange(codes.Where(c => c > Transparent && !list.Any(k => k.Code == c)).Select(Describe)
            .Where(k => k.Category is Custom or Modifiers or Layers));
        return list;
    }

    public static IReadOnlyList<string> Categories { get; } =
        [Letters, Punctuation, Function, Navigation, Modifiers, Media, Lighting, Layers, Macros, Numpad, Special, Custom];
}
