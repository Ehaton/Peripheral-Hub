using System.Text;

namespace PeripheralHub.Core.Via;

/// <summary>One action inside a VIA macro.</summary>
public abstract record MacroStep;
public sealed record TextStep(string Text) : MacroStep;
public sealed record TapStep(byte Keycode) : MacroStep;
public sealed record KeyDownStep(byte Keycode) : MacroStep;
public sealed record KeyUpStep(byte Keycode) : MacroStep;
public sealed record DelayStep(int Milliseconds) : MacroStep;
/// <summary>Bytes this app doesn't understand; kept so saving never corrupts them.</summary>
public sealed record RawStep(byte[] Bytes) : MacroStep;

/// <summary>
/// VIA's macro store: macros are NUL-terminated, back to back. Printable ASCII is typed as-is;
/// byte 0x01 starts an action: 01 tap, 02 key down, 03 key up (each + 1-byte keycode),
/// 04 delay (ASCII milliseconds then '|').
/// </summary>
public static class MacroCodec
{
    const byte Prefix = 0x01, Tap = 0x01, Down = 0x02, Up = 0x03, Delay = 0x04;

    public static List<List<MacroStep>> Parse(byte[] buffer, int count)
    {
        var macros = new List<List<MacroStep>>();
        int i = 0;
        for (int m = 0; m < count; m++)
        {
            var steps = new List<MacroStep>();
            var text = new StringBuilder();
            void FlushText()
            {
                if (text.Length == 0) return;
                steps.Add(new TextStep(text.ToString()));
                text.Clear();
            }

            while (i < buffer.Length && buffer[i] != 0)
            {
                byte b = buffer[i];
                if (b == Prefix && i + 1 < buffer.Length)
                {
                    FlushText();
                    byte action = buffer[i + 1];
                    if (action is Tap or Down or Up && i + 2 < buffer.Length)
                    {
                        byte key = buffer[i + 2];
                        steps.Add(action switch { Tap => new TapStep(key), Down => new KeyDownStep(key), _ => new KeyUpStep(key) });
                        i += 3;
                    }
                    else if (action == Delay)
                    {
                        int end = Array.IndexOf(buffer, (byte)'|', i + 2);
                        if (end < 0) end = buffer.Length;
                        int.TryParse(Encoding.ASCII.GetString(buffer, i + 2, end - (i + 2)), out int ms);
                        steps.Add(new DelayStep(ms));
                        i = end + 1;
                    }
                    else
                    {
                        // Unknown action: keep the rest of this macro verbatim.
                        int end = Array.IndexOf(buffer, (byte)0, i);
                        if (end < 0) end = buffer.Length;
                        steps.Add(new RawStep(buffer[i..end]));
                        i = end;
                    }
                }
                else
                {
                    text.Append((char)b);
                    i++;
                }
            }
            FlushText();
            macros.Add(steps);
            i++;   // skip the NUL terminator
        }
        return macros;
    }

    /// <summary>Encodes all macros padded to <paramref name="capacity"/>; null if they don't fit.</summary>
    public static byte[]? Serialize(IEnumerable<IEnumerable<MacroStep>> macros, int capacity)
    {
        var bytes = macros.SelectMany(Encode).ToList();
        if (bytes.Count > capacity) return null;
        bytes.AddRange(new byte[capacity - bytes.Count]);   // clear leftovers from longer old macros
        return bytes.ToArray();
    }

    /// <summary>Bytes one macro takes, including its terminator.</summary>
    public static int SizeOf(IEnumerable<MacroStep> macro) => Encode(macro).Count;

    static List<byte> Encode(IEnumerable<MacroStep> macro)
    {
        var bytes = new List<byte>();
        foreach (var step in macro)
        {
            switch (step)
            {
                case TextStep t: bytes.AddRange(t.Text.Where(IsTypeable).Select(c => (byte)c)); break;
                case TapStep t: bytes.AddRange([Prefix, Tap, t.Keycode]); break;
                case KeyDownStep d: bytes.AddRange([Prefix, Down, d.Keycode]); break;
                case KeyUpStep u: bytes.AddRange([Prefix, Up, u.Keycode]); break;
                case DelayStep d: bytes.AddRange([Prefix, Delay, .. Encoding.ASCII.GetBytes(d.Milliseconds.ToString()), (byte)'|']); break;
                case RawStep r: bytes.AddRange(r.Bytes); break;
            }
        }
        bytes.Add(0);
        return bytes;
    }

    /// <summary>QMK's send_string can type printable ASCII plus newline and tab.</summary>
    public static bool IsTypeable(char c) => c is >= ' ' and <= '~' or '\n' or '\t';
}
