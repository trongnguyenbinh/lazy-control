using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;

namespace LazyControl.Core;

public sealed class BluetoothUnavailableException(StatusMessage status) : Exception(status.ToString())
{
    public StatusMessage Status => status;
}

public sealed class BlePeripheral : IHidLink, IDisposable
{
    private const byte InputReport = 1;
    private const byte OutputReport = 2;
    private const int AdvertisingStartTries = 30;
    private static readonly TimeSpan AdvertisingStartInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan DisposeTimeout = TimeSpan.FromSeconds(2);

    private readonly Dictionary<byte, GattLocalCharacteristic> _inputs = new();
    private readonly Dictionary<string, BluetoothLEDevice> _known = new();
    private readonly SemaphoreSlim _refresh = new(1, 1);
    private volatile IReadOnlyList<RemoteDevice> _devices = [];
    private volatile Dictionary<string, string> _ids = new();
    private GattServiceProvider? _hid;
    private GattServiceProvider? _battery;
    private int _startCalls;
    private volatile bool _advertising;
    private volatile bool _disposed;

    public IReadOnlyList<RemoteDevice> Devices => _devices;

    public event Action? DevicesChanged;
    public event Action<StatusMessage>? Faulted;

    public async Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Interlocked.Exchange(ref _startCalls, 1) != 0)
            throw new InvalidOperationException("Bluetooth can be started only once.");

        var adapter = await BluetoothAdapter.GetDefaultAsync()
                      ?? throw new BluetoothUnavailableException(new(MessageId.NoBluetooth));
        if (!adapter.IsPeripheralRoleSupported)
            throw new BluetoothUnavailableException(new(MessageId.PeripheralUnsupported));
        if (await adapter.GetRadioAsync() is not { State: RadioState.On })
            throw new BluetoothUnavailableException(new(MessageId.BluetoothOff));

        _hid = await CreateServiceAsync(GattServiceUuids.HumanInterfaceDevice);
        var service = _hid.Service;
        await AddStaticAsync(service, GattCharacteristicUuids.HidInformation, [0x11, 0x01, 0x00, 0x03]);
        await AddStaticAsync(service, GattCharacteristicUuids.ReportMap, Hid.ReportMap);
        await AddWritableAsync(service, GattCharacteristicUuids.HidControlPoint,
            GattCharacteristicProperties.WriteWithoutResponse, [0]);
        await AddWritableAsync(service, GattCharacteristicUuids.ProtocolMode,
            GattCharacteristicProperties.Read | GattCharacteristicProperties.WriteWithoutResponse, [1]);
        await AddInputAsync(service, Hid.KeyboardId, Hid.Keyboard(Modifiers.None));
        await AddInputAsync(service, Hid.MouseId, Hid.Mouse(MouseButtons.None, 0, 0));
        await AddInputAsync(service, Hid.ConsumerId, Hid.Consumer(0));
        var leds = await AddWritableAsync(service, GattCharacteristicUuids.Report,
            GattCharacteristicProperties.Read | GattCharacteristicProperties.Write |
            GattCharacteristicProperties.WriteWithoutResponse, [0]);
        await AddReferenceAsync(leds, Hid.KeyboardId, OutputReport);
        _inputs[Hid.MouseId].SubscribedClientsChanged += (_, _) => _ = RefreshAsync();

        _battery = await CreateServiceAsync(GattServiceUuids.Battery);
        await AddStaticAsync(_battery.Service, GattCharacteristicUuids.BatteryLevel, [100]);

        _hid.AdvertisementStatusChanged += (_, args) =>
        {
            if (_advertising && args.Status == GattServiceProviderAdvertisementStatus.Aborted)
                Report(MessageId.BluetoothStopped);
        };
        ObjectDisposedException.ThrowIf(_disposed, this);
        Advertise(_battery, false);
        Advertise(_hid, true);
        for (var i = 0; i < AdvertisingStartTries && !_disposed && !IsAdvertising(_hid); i++)
            await Task.Delay(AdvertisingStartInterval);
        if (_disposed)
        {
            StopAdvertising();
            throw new ObjectDisposedException(nameof(BlePeripheral));
        }
        _advertising = true;
        if (!IsAdvertising(_hid))
            throw new BluetoothUnavailableException(new(MessageId.BluetoothRejected, $"advertising: {_hid.AdvertisementStatus}"));
    }

    public async Task SendAsync(string address, byte reportId, byte[] report)
    {
        var characteristic = _inputs[reportId];
        var client = _ids.TryGetValue(address, out var id)
            ? characteristic.SubscribedClients.FirstOrDefault(candidate => candidate.Session.DeviceId.Id == id)
            : null;
        if (client is null) throw new IOException("The device disconnected.");

        var result = await characteristic.NotifyValueAsync(report.AsBuffer(), client);
        if (result.Status != GattCommunicationStatus.Success) throw new IOException($"Sending failed: {result.Status}.");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopAdvertising();
        if (!_refresh.Wait(DisposeTimeout)) return;
        try
        {
            DisposeKnown();
        }
        finally
        {
            _refresh.Release();
        }
    }

    private async Task RefreshAsync()
    {
        if (_disposed) return;
        var errors = new List<string>();
        await _refresh.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            var subscribed = _inputs[Hid.MouseId].SubscribedClients
                .Select(client => client.Session.DeviceId.Id).ToHashSet();
            foreach (var id in subscribed.Where(id => !_known.ContainsKey(id)).ToList())
            {
                try
                {
                    await AddKnownAsync(id).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    errors.Add(error.Message);
                }
                if (_disposed) return;
            }
            PublishDevices(subscribed, errors);
        }
        catch (Exception error)
        {
            errors.Add(error.Message);
        }
        finally
        {
            if (_disposed) DisposeKnown();
            _refresh.Release();
        }

        foreach (var error in errors) Report(MessageId.DeviceListFailed, error);
        try
        {
            if (!_disposed) DevicesChanged?.Invoke();
        }
        catch (Exception error)
        {
            Report(MessageId.DeviceListFailed, error.Message);
        }
    }

    private async Task AddKnownAsync(string id)
    {
        if (await BluetoothLEDevice.FromIdAsync(id).AsTask().ConfigureAwait(false) is not { } device) return;
        device.ConnectionStatusChanged += (_, _) => _ = RefreshAsync();
        device.NameChanged += (_, _) => _ = RefreshAsync();
        _known[id] = device;
    }

    private void PublishDevices(HashSet<string> subscribed, List<string> errors)
    {
        var ids = new Dictionary<string, string>();
        var devices = new List<RemoteDevice>();
        foreach (var (id, device) in _known)
        {
            try
            {
                if (!subscribed.Contains(id) || device.ConnectionStatus != BluetoothConnectionStatus.Connected) continue;
                var remote = RemoteDevice.FromReportedName(device.BluetoothAddress.ToString("X12"), device.Name);
                if (ids.TryAdd(remote.Address, id)) devices.Add(remote);
            }
            catch (Exception error)
            {
                errors.Add(error.Message);
            }
        }
        _ids = ids;
        _devices = devices.OrderBy(device => device.Address, StringComparer.Ordinal).ToList();
    }

    private void DisposeKnown()
    {
        foreach (var device in _known.Values) device.Dispose();
        _known.Clear();
    }

    private void Report(MessageId id, string detail = "")
    {
        if (!_disposed) Faulted?.Invoke(new(id, detail));
    }

    private void StopAdvertising()
    {
        _hid?.StopAdvertising();
        _battery?.StopAdvertising();
    }

    private static bool IsAdvertising(GattServiceProvider provider) => provider.AdvertisementStatus
        is GattServiceProviderAdvertisementStatus.Started
        or GattServiceProviderAdvertisementStatus.StartedWithoutAllAdvertisementData;

    private static void Advertise(GattServiceProvider provider, bool visible) =>
        provider.StartAdvertising(new GattServiceProviderAdvertisingParameters
        {
            IsConnectable = visible,
            IsDiscoverable = visible
        });

    private static async Task<GattServiceProvider> CreateServiceAsync(Guid uuid)
    {
        var result = await GattServiceProvider.CreateAsync(uuid);
        return result.Error == BluetoothError.Success
            ? result.ServiceProvider
            : throw new BluetoothUnavailableException(new(MessageId.BluetoothRejected, $"service: {result.Error}"));
    }

    private static async Task<GattLocalCharacteristic> AddAsync(GattLocalService service, Guid uuid,
        GattLocalCharacteristicParameters parameters)
    {
        parameters.ReadProtectionLevel = GattProtectionLevel.EncryptionRequired;
        parameters.WriteProtectionLevel = GattProtectionLevel.EncryptionRequired;
        var result = await service.CreateCharacteristicAsync(uuid, parameters);
        return result.Error == BluetoothError.Success
            ? result.Characteristic
            : throw new BluetoothUnavailableException(new(MessageId.BluetoothRejected, $"characteristic: {result.Error}"));
    }

    private static Task<GattLocalCharacteristic> AddStaticAsync(GattLocalService service, Guid uuid, byte[] value) =>
        AddAsync(service, uuid, new GattLocalCharacteristicParameters
        {
            CharacteristicProperties = GattCharacteristicProperties.Read,
            StaticValue = value.AsBuffer()
        });

    private async Task<GattLocalCharacteristic> AddWritableAsync(GattLocalService service, Guid uuid,
        GattCharacteristicProperties properties, byte[] value)
    {
        var characteristic = await AddAsync(service, uuid,
            new GattLocalCharacteristicParameters { CharacteristicProperties = properties });
        AnswerReads(characteristic, value);
        characteristic.WriteRequested += async (_, args) =>
        {
            using var deferral = args.GetDeferral();
            try
            {
                if (await args.GetRequestAsync() is { Option: GattWriteOption.WriteWithResponse } request) request.Respond();
            }
            catch (Exception error)
            {
                Report(MessageId.ReplyFailed, error.Message);
            }
        };
        return characteristic;
    }

    private async Task AddInputAsync(GattLocalService service, byte reportId, byte[] empty)
    {
        var characteristic = await AddAsync(service, GattCharacteristicUuids.Report,
            new GattLocalCharacteristicParameters
            {
                CharacteristicProperties = GattCharacteristicProperties.Read | GattCharacteristicProperties.Notify
            });
        AnswerReads(characteristic, empty);
        await AddReferenceAsync(characteristic, reportId, InputReport);
        _inputs[reportId] = characteristic;
    }

    private void AnswerReads(GattLocalCharacteristic characteristic, byte[] value) =>
        characteristic.ReadRequested += async (_, args) =>
        {
            using var deferral = args.GetDeferral();
            try
            {
                if (await args.GetRequestAsync() is { } request) request.RespondWithValue(value.AsBuffer());
            }
            catch (Exception error)
            {
                Report(MessageId.ReplyFailed, error.Message);
            }
        };

    private static async Task AddReferenceAsync(GattLocalCharacteristic characteristic, byte reportId, byte type)
    {
        var result = await characteristic.CreateDescriptorAsync(BluetoothUuidHelper.FromShortId(0x2908),
            new GattLocalDescriptorParameters
            {
                ReadProtectionLevel = GattProtectionLevel.EncryptionRequired,
                StaticValue = new[] { reportId, type }.AsBuffer()
            });
        if (result.Error != BluetoothError.Success)
            throw new BluetoothUnavailableException(new(MessageId.BluetoothRejected, $"report reference: {result.Error}"));
    }
}
