using HidSharp;
using PeripheralHub.Core.Bluetooth;
using PeripheralHub.Core.Via;

namespace PeripheralHub.Core.Devices;

/// <summary>
/// Tracks one keyboard across USB-C, Bluetooth and the 2.4GHz dongle, and owns the VIA connection
/// while it is wired. Raises <see cref="Changed"/> from background threads.
/// </summary>
public sealed class KeyboardMonitor : IDisposable
{
    static readonly TimeSpan BatteryPollInterval = TimeSpan.FromMinutes(2);

    readonly Lock gate = new();
    readonly Timer pollTimer;
    bool dongleConnected;

    public KeyboardMonitor(DeviceProfile profile)
    {
        Profile = profile;
        Bluetooth = new BluetoothBatteryMonitor(profile.BluetoothNamePrefix);
        Bluetooth.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        pollTimer = new Timer(_ => _ = Bluetooth.RefreshAsync());
    }

    public event EventHandler? Changed;

    public DeviceProfile Profile { get; }
    public BluetoothBatteryMonitor Bluetooth { get; }

    /// <summary>Open VIA connection; only present while the keyboard is in wired mode.</summary>
    public ViaKeyboard? Via { get; private set; }

    // The keyboard is in exactly one mode at a time. The dongle can stay plugged in while the
    // keyboard is on another mode or off, so it only counts when nothing else is active.
    public ConnectionMode Mode =>
        Via != null ? ConnectionMode.Wired
        : Bluetooth.IsConnected ? ConnectionMode.Bluetooth
        : dongleConnected ? ConnectionMode.Dongle
        : ConnectionMode.Disconnected;

    public async Task StartAsync()
    {
        DeviceList.Local.Changed += (_, _) => UpdateUsb();
        UpdateUsb();
        await Bluetooth.RefreshAsync();
        pollTimer.Change(BatteryPollInterval, BatteryPollInterval);
    }

    void UpdateUsb()
    {
        lock (gate)
        {
            bool wired = DeviceList.Local.GetHidDevices(Profile.UsbVendorId, Profile.WiredProductId).Any();
            dongleConnected = DeviceList.Local.GetHidDevices(Profile.UsbVendorId, Profile.DongleProductId).Any();

            if (wired && Via == null)
            {
                Via = ViaKeyboard.TryOpen(Profile);
            }
            else if (!wired && Via != null)
            {
                Via.Dispose();
                Via = null;
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        pollTimer.Dispose();
        Via?.Dispose();
        Bluetooth.Dispose();
    }
}
