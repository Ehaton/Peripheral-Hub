namespace PeripheralHub.Core.Via;

/// <summary>VIA raw-HID command IDs (protocol 12). Only the ones this app uses are listed.</summary>
public static class ViaCommand
{
    public const byte GetProtocolVersion = 0x01;
    public const byte GetKeyboardValue = 0x02;
    public const byte DynamicKeymapGetKeycode = 0x04;
    public const byte DynamicKeymapSetKeycode = 0x05;
    public const byte DynamicKeymapReset = 0x06;
    public const byte CustomSetValue = 0x07;
    public const byte CustomGetValue = 0x08;
    public const byte CustomSave = 0x09;
    public const byte MacroGetCount = 0x0C;
    public const byte MacroGetBufferSize = 0x0D;
    public const byte MacroGetBuffer = 0x0E;
    public const byte MacroSetBuffer = 0x0F;
    public const byte DynamicKeymapGetLayerCount = 0x11;
    public const byte DynamicKeymapGetBuffer = 0x12;
    public const byte DynamicKeymapGetEncoder = 0x14;
    public const byte DynamicKeymapSetEncoder = 0x15;
    public const byte Unhandled = 0xFF;

    /// <summary>Largest data chunk a buffer read/write can carry in one 32-byte packet (4-byte header).</summary>
    public const int MaxChunk = 28;
}

public static class ViaChannel
{
    public const byte RgbMatrix = 0x03;
}

public enum RgbMatrixValue : byte
{
    Brightness = 1,
    Effect = 2,
    EffectSpeed = 3,
    Color = 4,
}

/// <summary>Lighting state as VIA reports it; every field is 0-255, effect 0 means lighting off.</summary>
public readonly record struct RgbMatrixState(byte Brightness, byte Effect, byte Speed, byte Hue, byte Saturation);
