using PeripheralHub.Core.Via;

namespace PeripheralHub.Core.Devices;

/// <summary>Identifiers that tie one physical device together across its connection modes.</summary>
/// <param name="RgbBrightnessWriteMax">
/// Set when the firmware stores VIA brightness writes unscaled (capped at this maximum) but scales reads
/// up to 0-255. Writes are then pre-scaled so both directions use 0-255. Null for upstream QMK behaviour.
/// </param>
/// <param name="Layout">
/// Physical layout, when known. Without it the app detects the matrix and guesses a layout.
/// </param>
/// <param name="LayerNames">Default layer names, when the firmware's layer roles are known.</param>
public sealed record DeviceProfile(
    string DisplayName,
    string BluetoothNamePrefix,
    int UsbVendorId,
    int WiredProductId,
    int DongleProductId,
    int? RgbBrightnessWriteMax = null,
    KeyboardLayout? Layout = null,
    IReadOnlyList<string>? LayerNames = null);

public static class KnownDevices
{
    // IDs observed on the user's keyboard: USB-C reports PID 30CD, the 2.4GHz dongle PID 3002,
    // and Bluetooth pairings advertise as "womierQ61-BT<slot>".
    public static readonly DeviceProfile WomierQ61V2 = new(
        DisplayName: "Womier Q61 V2",
        BluetoothNamePrefix: "womierQ61",
        UsbVendorId: 0x36B0,
        WiredProductId: 0x30CD,
        DongleProductId: 0x3002,
        // Measured: writing 80 reads back 113 and anything >= 180 reads 255, i.e. read = write * 255 / 180.
        RgbBrightnessWriteMax: 180,
        Layout: Q61V2Layout(),
        // From the default keymap: layer 1 swaps Alt/Win into Mac order (Ctrl, Option, Command),
        // Fn on layer 0 is MO(2) and on layer 1 is MO(3), and Fn+A / Fn+S switch to layer 0 / 1.
        LayerNames: ["Windows", "Mac", "Windows Fn", "Mac Fn"]);

    /// <summary>
    /// ANSI 65%, 66 keys + volume knob (Womier's spec). Read from the keyboard's 6x16 matrix: Esc sits
    /// alone in matrix row 0, the number row is matrix row 1, and the right-hand column (knob, Del,
    /// PgUp, PgDn) is wired one matrix row lower than where it sits physically.
    /// </summary>
    static KeyboardLayout Q61V2Layout()
    {
        static (int, int, double, int?)? K(int row, int col, double width = 1, int? encoder = null) => (row, col, width, encoder);
        static IEnumerable<(int, int, double, int?)?> Run(int row, int fromCol, int toCol) =>
            Enumerable.Range(fromCol, toCol - fromCol + 1).Select(c => K(row, c));

        return KeyboardLayout.Define(6, 16,
            [K(0, 0), .. Run(1, 1, 12), K(1, 13, 2), K(2, 15, 1, encoder: 0)],
            [K(2, 0, 1.5), .. Run(2, 1, 12), K(2, 13, 1.5), K(3, 14)],
            [K(3, 0, 1.75), .. Run(3, 1, 11), K(3, 13, 2.25), K(3, 15)],
            [K(4, 0, 2.25), .. Run(4, 2, 11), K(4, 13, 1.75), K(4, 14), K(4, 15)],
            [K(5, 0, 1.25), K(5, 1, 1.25), K(5, 2, 1.25), K(5, 5, 6.25), K(5, 9, 1.25), K(5, 10, 1.25), null, K(5, 13), K(5, 14), K(5, 15)]);
    }
}

public enum ConnectionMode
{
    Disconnected,
    Wired,
    Bluetooth,
    Dongle,
}
