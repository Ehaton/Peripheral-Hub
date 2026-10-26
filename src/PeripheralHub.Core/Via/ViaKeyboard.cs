using HidSharp;
using PeripheralHub.Core.Devices;

namespace PeripheralHub.Core.Via;

/// <summary>
/// Talks to QMK/VIA firmware over its raw-HID interface (usage page 0xFF60, usage 0x61).
/// Every request and reply is a 32-byte packet; the reply echoes the command ID, or 0xFF if unsupported.
/// </summary>
public sealed class ViaKeyboard : IDisposable
{
    const uint ViaUsage = 0xFF600061;
    const int PacketLength = 32;

    readonly HidStream stream;
    readonly int outputLength;
    readonly int inputLength;
    readonly int? brightnessWriteMax;
    readonly Lock gate = new();

    ViaKeyboard(HidStream stream, int outputLength, int inputLength, int? brightnessWriteMax)
    {
        this.stream = stream;
        this.outputLength = outputLength;
        this.inputLength = inputLength;
        this.brightnessWriteMax = brightnessWriteMax;
    }

    public static ViaKeyboard? TryOpen(DeviceProfile profile)
    {
        foreach (var device in DeviceList.Local.GetHidDevices(profile.UsbVendorId, profile.WiredProductId))
        {
            if (!IsViaInterface(device) || !device.TryOpen(out HidStream stream)) continue;
            stream.ReadTimeout = 1000;
            stream.WriteTimeout = 1000;
            return new ViaKeyboard(stream, device.GetMaxOutputReportLength(), device.GetMaxInputReportLength(),
                profile.RgbBrightnessWriteMax);
        }
        return null;
    }

    static bool IsViaInterface(HidDevice device)
    {
        try
        {
            return device.GetReportDescriptor().DeviceItems.Any(item => item.Usages.GetAllValues().Contains(ViaUsage));
        }
        catch (Exception)
        {
            return false;   // interfaces Windows won't let us inspect (keyboard/mouse collections)
        }
    }

    public int GetProtocolVersion()
    {
        var reply = Transfer(ViaCommand.GetProtocolVersion);
        return reply[1] << 8 | reply[2];
    }

    public int GetLayerCount() => Transfer(ViaCommand.DynamicKeymapGetLayerCount)[1];

    public int GetMacroCount() => Transfer(ViaCommand.MacroGetCount)[1];

    public RgbMatrixState GetRgbMatrix()
    {
        var color = GetValue(RgbMatrixValue.Color);
        return new RgbMatrixState(
            Brightness: GetValue(RgbMatrixValue.Brightness)[0],
            Effect: GetValue(RgbMatrixValue.Effect)[0],
            Speed: GetValue(RgbMatrixValue.EffectSpeed)[0],
            Hue: color[0],
            Saturation: color[1]);
    }

    // Set commands change the running state only; call SaveRgbMatrix to keep them after power-off.
    public void SetBrightness(byte value) => SetValue(RgbMatrixValue.Brightness, ScaleBrightnessForWrite(value));
    public void SetEffect(byte value) => SetValue(RgbMatrixValue.Effect, value);
    public void SetSpeed(byte value) => SetValue(RgbMatrixValue.EffectSpeed, value);
    public void SetColor(byte hue, byte saturation) => SetValue(RgbMatrixValue.Color, hue, saturation);

    public void SetRgbMatrix(RgbMatrixState state)
    {
        SetEffect(state.Effect);
        SetBrightness(state.Brightness);
        SetSpeed(state.Speed);
        SetColor(state.Hue, state.Saturation);
    }

    public void SaveRgbMatrix() => Transfer(ViaCommand.CustomSave, ViaChannel.RgbMatrix);

    // ---- Keymap (dynamic keymap writes go straight to the keyboard's EEPROM) ----

    public ushort GetKeycode(int layer, int row, int col)
    {
        var reply = Transfer(ViaCommand.DynamicKeymapGetKeycode, (byte)layer, (byte)row, (byte)col);
        return (ushort)(reply[4] << 8 | reply[5]);
    }

    public void SetKeycode(int layer, int row, int col, ushort keycode) =>
        Transfer(ViaCommand.DynamicKeymapSetKeycode, (byte)layer, (byte)row, (byte)col, (byte)(keycode >> 8), (byte)keycode);

    /// <summary>Keycode sent when a rotary encoder (knob) turns one step.</summary>
    public ushort GetEncoder(int layer, int encoder, bool clockwise)
    {
        var reply = Transfer(ViaCommand.DynamicKeymapGetEncoder, (byte)layer, (byte)encoder, (byte)(clockwise ? 1 : 0));
        return (ushort)(reply[4] << 8 | reply[5]);
    }

    public void SetEncoder(int layer, int encoder, bool clockwise, ushort keycode) =>
        Transfer(ViaCommand.DynamicKeymapSetEncoder, (byte)layer, (byte)encoder, (byte)(clockwise ? 1 : 0), (byte)(keycode >> 8), (byte)keycode);

    /// <summary>Restores every layer to the firmware's default keymap.</summary>
    public void ResetKeymap() => Transfer(ViaCommand.DynamicKeymapReset);

    /// <summary>
    /// Reads the flat keymap store (layer-major, then row, then column; big-endian 16-bit keycodes).
    /// QMK returns zeros past the end, so over-reading is safe.
    /// </summary>
    public byte[] GetKeymapBuffer(int offset, int length) => ReadChunked(ViaCommand.DynamicKeymapGetBuffer, offset, length);

    /// <summary>Reads all keycodes for every layer once the matrix size is known: [layer, row, col].</summary>
    public ushort[,,] GetKeymap(int layers, int rows, int cols)
    {
        var bytes = GetKeymapBuffer(0, layers * rows * cols * 2);
        var map = new ushort[layers, rows, cols];
        for (int l = 0, i = 0; l < layers; l++)
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++, i += 2)
                    map[l, r, c] = (ushort)(bytes[i] << 8 | bytes[i + 1]);
        return map;
    }

    // ---- Macros ----

    public int GetMacroBufferSize()
    {
        var reply = Transfer(ViaCommand.MacroGetBufferSize);
        return reply[1] << 8 | reply[2];
    }

    public byte[] GetMacroBuffer(int size) => ReadChunked(ViaCommand.MacroGetBuffer, 0, size);

    /// <summary>Writes the whole macro store; pass exactly <see cref="GetMacroBufferSize"/> bytes.</summary>
    public void SetMacroBuffer(byte[] data)
    {
        for (int offset = 0; offset < data.Length; offset += ViaCommand.MaxChunk)
        {
            int size = Math.Min(ViaCommand.MaxChunk, data.Length - offset);
            Transfer([ViaCommand.MacroSetBuffer, (byte)(offset >> 8), (byte)offset, (byte)size, .. data.AsSpan(offset, size)]);
        }
    }

    byte[] ReadChunked(byte command, int offset, int length)
    {
        var result = new byte[length];
        for (int done = 0; done < length; done += ViaCommand.MaxChunk)
        {
            int size = Math.Min(ViaCommand.MaxChunk, length - done);
            int at = offset + done;
            var reply = Transfer(command, (byte)(at >> 8), (byte)at, (byte)size);
            Array.Copy(reply, 4, result, done, size);
        }
        return result;
    }

    // Rounds up so the value read back is never below what was asked for.
    byte ScaleBrightnessForWrite(byte value) =>
        brightnessWriteMax is int max ? (byte)Math.Ceiling(value * max / 255.0) : value;

    /// <summary>
    /// QMK clamps an out-of-range effect to the last compiled-in one, so setting 255 and reading it back
    /// reveals the highest effect number. Uses the non-persistent set and restores the original effect.
    /// Returns null if the firmware does not clamp as expected.
    /// </summary>
    public int? DetectHighestEffect()
    {
        byte original = GetValue(RgbMatrixValue.Effect)[0];
        try
        {
            SetEffect(0xFF);
            byte highest = GetValue(RgbMatrixValue.Effect)[0];
            return highest is >= 1 and < 0xFF ? highest : null;
        }
        finally
        {
            SetEffect(original);
        }
    }

    byte[] GetValue(RgbMatrixValue value) =>
        Transfer(ViaCommand.CustomGetValue, ViaChannel.RgbMatrix, (byte)value)[3..];

    void SetValue(RgbMatrixValue value, params byte[] data) =>
        Transfer([ViaCommand.CustomSetValue, ViaChannel.RgbMatrix, (byte)value, .. data]);

    /// <summary>Sends one packet and returns the 32-byte reply (report ID stripped).</summary>
    byte[] Transfer(params byte[] command)
    {
        lock (gate)
        {
            var reply = new byte[inputLength];
            DiscardQueuedReports(reply);

            var report = new byte[outputLength];   // byte 0 is report ID 0
            command.CopyTo(report, 1);
            stream.Write(report);

            // Replies echo the request header; custom-value commands echo channel and value ID too.
            int echoLength = command[0] is ViaCommand.CustomGetValue or ViaCommand.CustomSetValue or ViaCommand.CustomSave
                ? Math.Min(command.Length, 3)
                : 1;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                stream.Read(reply);
                if (reply[1] == ViaCommand.Unhandled)
                    throw new NotSupportedException($"Keyboard does not support VIA command 0x{command[0]:X2}.");
                if (reply.AsSpan(1, echoLength).SequenceEqual(command.AsSpan(0, echoLength)))
                    return reply[1..(PacketLength + 1)];
            }
            throw new IOException($"No reply to VIA command 0x{command[0]:X2}.");
        }
    }

    // Windows delivers every input report to every open handle, so replies to other programs
    // (the VIA web app, the phub CLI) queue up here too. Drop them before sending a request.
    void DiscardQueuedReports(byte[] buffer)
    {
        stream.ReadTimeout = 1;
        try
        {
            for (int i = 0; i < 64; i++) stream.Read(buffer);
        }
        catch (TimeoutException)
        {
            // Queue is empty.
        }
        finally
        {
            stream.ReadTimeout = 1000;
        }
    }

    public void Dispose() => stream.Dispose();
}
