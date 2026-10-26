using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace PeripheralHub.Core.Bluetooth;

/// <summary>
/// Reads the standard BLE Battery Service (0x180F) of a paired device and follows its level notifications.
/// </summary>
public sealed class BluetoothBatteryMonitor(string namePrefix) : IDisposable
{
    readonly SemaphoreSlim gate = new(1, 1);
    BluetoothLEDevice? device;
    GattDeviceService? batteryService;
    GattCharacteristic? levelCharacteristic;

    public event EventHandler? Changed;

    public bool IsPaired => device != null;
    public bool IsConnected => device?.ConnectionStatus == BluetoothConnectionStatus.Connected;
    public int? BatteryPercent { get; private set; }
    public DateTimeOffset? BatteryUpdated { get; private set; }

    /// <summary>Finds the device if needed and reads the current level. Safe to call repeatedly.</summary>
    public async Task RefreshAsync()
    {
        await gate.WaitAsync();
        try
        {
            device ??= await FindDeviceAsync();
            if (device == null || !IsConnected) return;

            levelCharacteristic ??= await SubscribeAsync(device);
            if (levelCharacteristic == null) return;

            var result = await levelCharacteristic.ReadValueAsync(BluetoothCacheMode.Uncached);
            if (result.Status == GattCommunicationStatus.Success)
                SetLevel(ReadLevel(result.Value));
        }
        catch (Exception)
        {
            // The link dropped mid-request; the next refresh or reconnect starts over.
            ReleaseService();
        }
        finally
        {
            gate.Release();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    async Task<BluetoothLEDevice?> FindDeviceAsync()
    {
        var paired = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true));
        BluetoothLEDevice? fallback = null;

        // A keyboard paired on several slots shows up once per slot; prefer the one that is connected.
        foreach (var info in paired.Where(i => i.Name.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase)))
        {
            var candidate = await BluetoothLEDevice.FromIdAsync(info.Id);
            if (candidate == null) continue;
            if (candidate.ConnectionStatus == BluetoothConnectionStatus.Connected)
            {
                fallback?.Dispose();
                return Track(candidate);
            }
            if (fallback == null) fallback = candidate;
            else candidate.Dispose();
        }
        return fallback == null ? null : Track(fallback);
    }

    BluetoothLEDevice Track(BluetoothLEDevice found)
    {
        found.ConnectionStatusChanged += OnConnectionStatusChanged;
        return found;
    }

    async Task<GattCharacteristic?> SubscribeAsync(BluetoothLEDevice target)
    {
        var services = await target.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached);
        if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0) return null;
        batteryService = services.Services[0];

        var chars = await batteryService.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached);
        if (chars.Status != GattCommunicationStatus.Success || chars.Characteristics.Count == 0) return null;
        var level = chars.Characteristics[0];

        if (level.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify))
        {
            var status = await level.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify);
            if (status == GattCommunicationStatus.Success)
                level.ValueChanged += OnLevelChanged;
        }
        return level;
    }

    void OnLevelChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        SetLevel(ReadLevel(args.CharacteristicValue));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Connected)
        {
            _ = RefreshAsync();
        }
        else
        {
            ReleaseService();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    void SetLevel(int percent)
    {
        BatteryPercent = Math.Clamp(percent, 0, 100);
        BatteryUpdated = DateTimeOffset.Now;
    }

    static int ReadLevel(IBuffer buffer)
    {
        using var reader = DataReader.FromBuffer(buffer);
        return reader.ReadByte();
    }

    void ReleaseService()
    {
        if (levelCharacteristic != null) levelCharacteristic.ValueChanged -= OnLevelChanged;
        levelCharacteristic = null;
        batteryService?.Dispose();
        batteryService = null;
    }

    public void Dispose()
    {
        ReleaseService();
        if (device != null) device.ConnectionStatusChanged -= OnConnectionStatusChanged;
        device?.Dispose();
        device = null;
    }
}
