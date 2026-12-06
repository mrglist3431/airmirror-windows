using System.IO;
using System.Text.Json;
using Windows.Devices.Bluetooth;
namespace AirMirror.Control;
static class BluetoothDiagnostics
{
    public static async Task EnableRadio()
    {
        var access=await Windows.Devices.Radios.Radio.RequestAccessAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(15));
        if(access!=Windows.Devices.Radios.RadioAccessStatus.Allowed)throw new InvalidOperationException("Windows не разрешила включить Bluetooth. Включи его вручную в настройках.");
        var adapter=await BluetoothAdapter.GetDefaultAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(12));
        if(adapter==null)throw new InvalidOperationException("Не найден Bluetooth-адаптер.");
        var radio=await adapter.GetRadioAsync();
        var result=await radio.SetStateAsync(Windows.Devices.Radios.RadioState.On).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        if(result!=Windows.Devices.Radios.RadioAccessStatus.Allowed)throw new InvalidOperationException("Не удалось включить Bluetooth. Проверь переключатель в Windows.");
        await Task.Delay(1200);
    }
    public static async Task<string> Probe(bool advertise=false)
    {
        var adapter=await BluetoothAdapter.GetDefaultAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(12));
        if(adapter==null)return "Bluetooth adapter not found";
        var radio=await adapter.GetRadioAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        string result=JsonSerializer.Serialize(new {bluetooth=radio.State.ToString(),lowEnergy=adapter.IsLowEnergySupported,peripheral=adapter.IsPeripheralRoleSupported,computer=Environment.MachineName},new JsonSerializerOptions{WriteIndented=true});
        if(advertise){try{using var hid=new BleHid();await hid.StartAsync();result+="\nHID advertising="+hid.Advertising;await Task.Delay(1500);}catch(Exception ex){result+="\nHID check: "+ex.Message;}}
        return result;
    }
}
