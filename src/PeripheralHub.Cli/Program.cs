// Command-line access to the same Core code the tray app uses; handy for testing a device directly.
using PeripheralHub.Core.Devices;
using PeripheralHub.Core.Via;

var profile = KnownDevices.WomierQ61V2;

switch (args.ElementAtOrDefault(0))
{
    case "status":
    {
        using var monitor = new KeyboardMonitor(profile);
        await monitor.StartAsync();
        Console.WriteLine($"{profile.DisplayName}: {monitor.Mode}");
        Console.WriteLine($"  Bluetooth paired={monitor.Bluetooth.IsPaired} connected={monitor.Bluetooth.IsConnected} battery={monitor.Bluetooth.BatteryPercent?.ToString() ?? "unknown"}");
        if (monitor.Via is { } via)
            Console.WriteLine($"  VIA protocol {via.GetProtocolVersion()}, {via.GetLayerCount()} layers, {via.GetMacroCount()} macros");
        return 0;
    }
    case "rgb":
        return RunRgb(args[1..]);
    case "keymap":
    {
        using var via = ViaKeyboard.TryOpen(profile);
        if (via == null) { Console.Error.WriteLine("Keyboard not found on USB (wired mode needed)."); return 2; }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (KeyboardLayout.DetectMatrix(via) is not var (rows, cols)) { Console.Error.WriteLine("Couldn't detect the matrix size."); return 3; }
        Console.WriteLine($"Matrix {rows} rows x {cols} cols (detected in {sw.ElapsedMilliseconds} ms)");
        int layers = via.GetLayerCount();
        var map = via.GetKeymap(layers, rows, cols);
        var layout = KeyboardLayout.FromKeycodes(rows, cols, (r, c) => map[0, r, c]);
        Console.WriteLine($"{layout.Keys.Count} keys");
        for (int l = 0; l < layers; l++)
        {
            Console.WriteLine($"--- Layer {l}");
            foreach (var row in layout.Keys.GroupBy(k => k.Y))
                Console.WriteLine("  " + string.Join(" ", row.Select(k => $"[{Keycodes.Describe(map[l, k.Row, k.Col]).Label}]")));
        }
        Console.WriteLine("--- Codes outside the catalog: " + string.Join(", ",
            Enumerable.Range(0, layers).SelectMany(l => layout.Keys.Select(k => map[l, k.Row, k.Col]))
                .Distinct().Where(c => Keycodes.Describe(c).Category == Keycodes.Custom).Select(c => $"0x{c:X4}")));
        return 0;
    }
    case "macros":
    {
        using var via = ViaKeyboard.TryOpen(profile);
        if (via == null) { Console.Error.WriteLine("Keyboard not found on USB (wired mode needed)."); return 2; }
        int size = via.GetMacroBufferSize();
        var macros = MacroCodec.Parse(via.GetMacroBuffer(size), via.GetMacroCount());
        Console.WriteLine($"{macros.Count} macros, {size}-byte store");
        for (int i = 0; i < macros.Count; i++)
            Console.WriteLine($"  M{i}: {(macros[i].Count == 0 ? "(empty)" : string.Join(" ", macros[i]))}");
        return 0;
    }
    default:
        Console.WriteLine("""
            Usage:
              phub status                      connection mode, battery, VIA info
              phub rgb get                     current lighting (wired mode)
              phub rgb effects                 detect how many effects the firmware has
              phub rgb set brightness <0-255>
              phub rgb set effect <0-255>      0 turns lighting off
              phub rgb set speed <0-255>
              phub rgb set color <hue> <sat>   QMK hue/saturation, 0-255 each
              phub rgb save                    keep current lighting after power-off
              phub keymap                      detect the matrix and print every layer (read-only)
              phub macros                      print the stored macros (read-only)
            """);
        return 1;
}

int RunRgb(string[] rgbArgs)
{
    using var via = ViaKeyboard.TryOpen(profile);
    if (via == null)
    {
        Console.Error.WriteLine("Keyboard not found on USB. Connect USB-C and switch it to wired mode.");
        return 2;
    }

    switch (rgbArgs.ElementAtOrDefault(0))
    {
        case "get":
            Console.WriteLine(via.GetRgbMatrix());
            return 0;
        case "effects":
            Console.WriteLine(via.DetectHighestEffect() is { } highest
                ? $"Effects 1-{highest} available (0 = off)"
                : "Firmware did not report its effect range");
            return 0;
        case "save":
            via.SaveRgbMatrix();
            Console.WriteLine("Saved.");
            return 0;
        case "set" when rgbArgs.Length >= 3:
            byte value = byte.Parse(rgbArgs[2]);
            switch (rgbArgs[1])
            {
                case "brightness": via.SetBrightness(value); break;
                case "effect": via.SetEffect(value); break;
                case "speed": via.SetSpeed(value); break;
                case "color" when rgbArgs.Length >= 4: via.SetColor(value, byte.Parse(rgbArgs[3])); break;
                default: Console.Error.WriteLine("Unknown setting."); return 1;
            }
            Console.WriteLine(via.GetRgbMatrix());
            return 0;
        default:
            Console.Error.WriteLine("Unknown rgb command.");
            return 1;
    }
}
