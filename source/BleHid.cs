// Based on BleKeyboard.cs from TypeOver (github.com/SaqibS/typeover). Serves the same
// HID report map as phoneuse's Linux daemon (github.com/lxe/phoneuse), over BLE:
//   1 keyboard, 2 relative mouse, 3 absolute pointer, 4 consumer keys.
using System.Runtime.InteropServices.WindowsRuntime;
using System.IO;
using AirMirror.Control;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using static Windows.Devices.Bluetooth.GenericAttributeProfile.GattCharacteristicProperties;

namespace AirMirror.Control;

sealed class BleHid : IDisposable, IHidTransport
{
    const ushort HidServiceId = 0x1812;
    const ushort HidInformationId = 0x2a4a;
    const ushort ReportMapId = 0x2a4b;
    const ushort ReportId = 0x2a4d;
    const ushort ControlPointId = 0x2a4c;
    const ushort ProtocolModeId = 0x2a4e;
    const ushort ReportReferenceId = 0x2908;
    const byte InputReport = 1;
    const byte OutputReport = 2;

    static readonly byte[] HidInformation = [0x11, 0x01, 0x00, 0x02];

    static readonly byte[] ReportMap = Convert.FromHexString(
        "05010906a1018501050719e029e71500250175019508810295017508810395067508150025650507190029658100c0" +
        "05010902a10185020901a1000509190129031500250195037501810295017505810305010930093109381581257f750895038106c0c0" +
        "05010902a10185030901a1000509190129031500250195037501810295017505810305010930093115002" +
        "6ff7f751095028102c0c0" +
        "050c0901a10185041500250175019501" +
        "09b88102" + "09cf8102" + "09408102" + "0a21028102" +
        "95048103c0");

    // Input report sizes (without the report ID).
    static readonly Dictionary<byte, int> InputSizes = new() { [1] = 8, [2] = 4, [3] = 5, [4] = 1 };

    GattServiceProvider? _provider;
    readonly Dictionary<byte, GattLocalCharacteristic> _inputs = [];

    public event Action<string>? StatusChanged;
    public bool Connected => _inputs.Values.Any(c => c.SubscribedClients.Count > 0);
    public bool IsSubscribed(byte reportId) => _inputs.TryGetValue(reportId, out var c) && c.SubscribedClients.Count > 0;
    public bool PointerConnected => IsSubscribed(3);
    public bool Advertising => _provider?.AdvertisementStatus is GattServiceProviderAdvertisementStatus.Started
        or GattServiceProviderAdvertisementStatus.StartedWithoutAllAdvertisementData;
    public string Peer => _inputs.Values.SelectMany(c => c.SubscribedClients)
        .Select(c => c.Session.DeviceId.Id).FirstOrDefault() ?? "None";

    public async Task StartAsync()
    {
        if (_provider is not null) return;
        var adapter = await BluetoothAdapter.GetDefaultAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(12));
        if (adapter is null) throw new InvalidOperationException("Не найден Bluetooth-адаптер. Проверь Bluetooth в Windows.");
        if (!adapter.IsLowEnergySupported || !adapter.IsPeripheralRoleSupported)
            throw new InvalidOperationException("Адаптер не поддерживает BLE Peripheral Role. Управление с этого Bluetooth-адаптера недоступно.");
        var radio = await adapter.GetRadioAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        if (radio.State != Windows.Devices.Radios.RadioState.On)
            throw new InvalidOperationException("Bluetooth выключен. Включи его в настройках Windows.");
        var result = await GattServiceProvider.CreateAsync(Uuid(HidServiceId)).AsTask().WaitAsync(TimeSpan.FromSeconds(8));
        Check(result.Error, "Create HID service");
        _provider = result.ServiceProvider;

        await CharacteristicAsync(HidInformationId, Read, HidInformation);
        await CharacteristicAsync(ReportMapId, Read, ReportMap);

        var mode = await CharacteristicAsync(ProtocolModeId, Read | WriteWithoutResponse);
        AnswerReads(mode, [1]);
        mode.WriteRequested += AcceptWrite;

        foreach (var (id, size) in InputSizes)
        {
            var c = await CharacteristicAsync(ReportId, Read | Notify);
            AnswerReads(c, new byte[size]);
            await ReportReferenceAsync(c, id, InputReport);
            c.SubscribedClientsChanged += (_, _) => StatusChanged?.Invoke(
                Connected ? ($"Подключено каналов ввода: {_inputs.Count(x => x.Value.SubscribedClients.Count > 0)}/4")
                          : "iPhone отключён");
            _inputs[id] = c;
        }

        var leds = await CharacteristicAsync(ReportId, Read | Write | WriteWithoutResponse);
        AnswerReads(leds, new byte[1]);
        leds.WriteRequested += AcceptWrite;
        await ReportReferenceAsync(leds, 1, OutputReport);

        var control = await CharacteristicAsync(ControlPointId, WriteWithoutResponse);
        control.WriteRequested += AcceptWrite;

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _provider.AdvertisementStatusChanged += (_, args) =>
        {
            StatusChanged?.Invoke(($"Bluetooth: {args.Status} / {args.Error}"));
            if (args.Status is GattServiceProviderAdvertisementStatus.Started
                or GattServiceProviderAdvertisementStatus.StartedWithoutAllAdvertisementData)
                started.TrySetResult();
            // Some drivers emit Aborted immediately before Started. Wait for the final status.
        };
        _provider.StartAdvertising(new GattServiceProviderAdvertisingParameters
        {
            IsConnectable = true,
            IsDiscoverable = true
        });
        try { await started.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(($"Bluetooth-реклама не запустилась: {_provider.AdvertisementStatus}. Проверь драйвер Bluetooth."));
        }
    }

    /// Sends one input report (payload without the report ID).
    public async Task SendAsync(byte reportId, byte[] payload)
    {
        if (!InputSizes.TryGetValue(reportId, out int expected) || payload.Length != expected)
            throw new ArgumentException("HID report size does not match the descriptor.");
        if (!_inputs.TryGetValue(reportId, out var c))
            throw new ArgumentException($"unknown report {reportId}");
        if (c.SubscribedClients.Count == 0)
            throw new InvalidOperationException("no iPhone connected");
        if (_inputs.Values.SelectMany(x=>x.SubscribedClients).Select(x=>x.Session.DeviceId.Id).Distinct().Count()>1)
            throw new InvalidOperationException("Подключено несколько Bluetooth-устройств. Оставь подключённым только свой iPhone.");
        var results = await c.NotifyValueAsync(payload.AsBuffer()).AsTask().WaitAsync(TimeSpan.FromSeconds(3));
        if (results.Any(r => r.Status != GattCommunicationStatus.Success))
            throw new IOException("Не удалось передать ввод. Переподключи iPhone по Bluetooth.");
    }

    async Task<GattLocalCharacteristic> CharacteristicAsync(
        ushort uuid, GattCharacteristicProperties properties, byte[]? staticValue = null)
    {
        var result = await _provider!.Service.CreateCharacteristicAsync(Uuid(uuid),
            new GattLocalCharacteristicParameters
            {
                CharacteristicProperties = properties,
                ReadProtectionLevel = GattProtectionLevel.EncryptionRequired,
                WriteProtectionLevel = GattProtectionLevel.EncryptionRequired,
                StaticValue = staticValue?.AsBuffer()
            }).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Check(result.Error, $"Create characteristic {uuid:X4}");
        return result.Characteristic;
    }

    static async Task ReportReferenceAsync(GattLocalCharacteristic c, byte id, byte type)
    {
        var result = await c.CreateDescriptorAsync(Uuid(ReportReferenceId),
            new GattLocalDescriptorParameters
            {
                ReadProtectionLevel = GattProtectionLevel.EncryptionRequired,
                StaticValue = new byte[] { id, type }.AsBuffer()
            }).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Check(result.Error, "Create report reference");
    }

    static void AnswerReads(GattLocalCharacteristic c, byte[] value) =>
        c.ReadRequested += async (_, args) =>
        {
            using var deferral = args.GetDeferral();
            try
            {
                var request = await args.GetRequestAsync();
                if (request is null) return;
                if (request.Offset > value.Length) request.RespondWithProtocolError(0x07);
                else request.RespondWithValue(value.AsSpan((int)request.Offset).ToArray().AsBuffer());
            }
            catch (Exception) { /* Host may disconnect while a request is in flight. */ }
        };

    static async void AcceptWrite(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
    {
        using var deferral = args.GetDeferral();
        try
        {
            var request = await args.GetRequestAsync();
            if (request is not null && request.Option == GattWriteOption.WriteWithResponse) request.Respond();
        }
        catch (Exception) { /* Host may disconnect while a request is in flight. */ }
    }

    static Guid Uuid(ushort value) => new($"{value:x8}-0000-1000-8000-00805f9b34fb");

    static void Check(BluetoothError error, string operation)
    {
        if (error != BluetoothError.Success)
            throw new InvalidOperationException($"{operation}: {error}");
    }

    public void Dispose()
    {
        try { _provider?.StopAdvertising(); }
        catch (Exception) { /* The radio may have been disabled during shutdown. */ }
        finally { _provider = null; _inputs.Clear(); }
    }
}
