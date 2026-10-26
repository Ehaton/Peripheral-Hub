using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Controls;
using System.Windows.Input;
using PeripheralHub.App.ViewModels;

namespace PeripheralHub.App.Pages;

public partial class MacrosPage : Page
{
    readonly MacrosViewModel viewModel = App.Shell.Macros;

    public MacrosPage()
    {
        InitializeComponent();
        DataContext = viewModel;
        PreviewKeyDown += (_, e) => Record(e, isDown: true);
        PreviewKeyUp += (_, e) => Record(e, isDown: false);
        viewModel.PropertyChanged += (_, e) =>
        {
            // Take keyboard focus so typing goes to the recorder, not the Record button.
            if (e.PropertyName == nameof(MacrosViewModel.IsRecording) && viewModel.IsRecording) Focus();
        };
    }

    void Record(KeyEventArgs e, bool isDown)
    {
        if (!viewModel.IsRecording) return;
        e.Handled = true;
        if (isDown && e.IsRepeat) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        int vk = KeyInterop.VirtualKeyFromKey(key);
        if (!VirtualKeyToHid.TryGetValue(vk, out byte hid)) return;

        // Characters typed without Ctrl/Alt/Win become text; anything else is a key press.
        var mods = Keyboard.Modifiers;
        char? typed = isDown && (mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0 ? CharFor(vk) : null;
        viewModel.RecordKey(hid, isDown, typed);
    }

    [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int ToUnicode(uint vk, uint scan, byte[] state, StringBuilder buffer, int size, uint flags);

    static char? CharFor(int vk)
    {
        var state = new byte[256];
        GetKeyboardState(state);
        var buffer = new StringBuilder(4);
        // Flag 4: don't change the keyboard's dead-key state.
        int n = ToUnicode((uint)vk, MapVirtualKey((uint)vk, 0), state, buffer, buffer.Capacity, 4);
        return n == 1 && buffer[0] != '\r' && buffer[0] != '\b' && buffer[0] != '\t' && buffer[0] != 27 ? buffer[0] : null;
    }

    // Windows virtual-key code → USB HID usage (what QMK macros send).
    static readonly Dictionary<int, byte> VirtualKeyToHid = Build();

    static Dictionary<int, byte> Build()
    {
        var map = new Dictionary<int, byte>();
        for (int i = 0; i < 26; i++) map[0x41 + i] = (byte)(0x04 + i);           // A-Z
        for (int i = 1; i <= 9; i++) map[0x30 + i] = (byte)(0x1E + i - 1);       // 1-9
        map[0x30] = 0x27;                                                         // 0
        for (int i = 0; i < 12; i++) map[0x70 + i] = (byte)(0x3A + i);           // F1-F12
        for (int i = 0; i < 12; i++) map[0x7C + i] = (byte)(0x68 + i);           // F13-F24
        int[] vks = [0x0D, 0x1B, 0x08, 0x09, 0x20, 0xBD, 0xBB, 0xDB, 0xDD, 0xDC, 0xBA, 0xDE, 0xC0, 0xBC, 0xBE, 0xBF, 0x14,
                     0x2C, 0x91, 0x13, 0x2D, 0x24, 0x21, 0x2E, 0x23, 0x22, 0x27, 0x25, 0x28, 0x26, 0x5D,
                     0xA2, 0xA0, 0xA4, 0x5B, 0xA3, 0xA1, 0xA5, 0x5C];
        byte[] hids = [0x28, 0x29, 0x2A, 0x2B, 0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39,
                       0x46, 0x47, 0x48, 0x49, 0x4A, 0x4B, 0x4C, 0x4D, 0x4E, 0x4F, 0x50, 0x51, 0x52, 0x65,
                       0xE0, 0xE1, 0xE2, 0xE3, 0xE4, 0xE5, 0xE6, 0xE7];
        for (int i = 0; i < vks.Length; i++) map[vks[i]] = hids[i];
        return map;
    }
}
