using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AirMirror.Control;

namespace AirMirror;
public partial class ControlWindow : Window
{
    readonly Func<int> receiverPid;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(25)};
    readonly SemaphoreSlim shutdownGate=new(1,1);
    BleHid? hid;
    HidInput? input;
    InputOverlay? overlay;
    Task? starting;
    bool moving,stopping,canClose,closingControl;
    Point? padPosition;
    double pendingX,pendingY;
    public ControlWindow(Func<int> receiverPid)
    {
        InitializeComponent();this.receiverPid=receiverPid;
        PairingInstructions.Text="1. На iPhone: Настройки → Универсальный доступ → Касание → AssistiveTouch: включить.\n2. Нажми кнопку Bluetooth выше. На iPhone: AssistiveTouch → Устройства → Устройства Bluetooth; выбери «"+Environment.MachineName+"» и подтверди сопряжение. Если не найден, проверь обычный раздел Bluetooth.\n3. Дождись подключения, затем поставь галочку «Передавать мышь и клавиатуру».";
        timer.Tick+=Timer_Tick;timer.Start();
        Touchpad.MouseLeave+=(_,_)=>{if(!Touchpad.IsMouseCaptured)padPosition=null;};
        Closing+=async(_,e)=>{
            if(canClose){timer.Stop();return;}
            e.Cancel=true;if(closingControl)return;closingControl=true;
            await ShutdownAsync();canClose=true;Close();
        };
    }
    async void Connect_Click(object sender,RoutedEventArgs e)
    { if(starting!=null||hid!=null)return;starting=StartBluetooth();try{await starting;}finally{starting=null;} }
    async Task StartBluetooth()
    {
        canClose=false;stopping=false;ControlError.Text="";ConnectButton.IsEnabled=false;
        BluetoothStatus.Text="Проверяем Bluetooth…";BluetoothDetail.Text="Подготавливаем Bluetooth-мышь и клавиатуру. Сопряжение нужно подтвердить на iPhone.";
        var local=new BleHid();hid=local;input=new HidInput(local);
        local.StatusChanged+=message=>Dispatcher.BeginInvoke(new Action(()=>{if(hid==local&&!stopping)BluetoothDetail.Text=message;}));
        try{
            await local.StartAsync();
            if(!stopping){BluetoothStatus.Text="Ожидаем подключения iPhone";BluetoothDetail.Text="На iPhone выбери «"+Environment.MachineName+"» в списке устройств Bluetooth.";DisconnectButton.IsEnabled=true;}
        }catch(Exception ex){local.Dispose();if(hid==local){hid=null;input=null;}BluetoothStatus.Text="Управление Bluetooth недоступно";ControlError.Text=ex.Message;ConnectButton.IsEnabled=true;}
    }
    async void Disconnect_Click(object sender,RoutedEventArgs e)=>await ShutdownAsync();
    void Settings_Click(object sender,RoutedEventArgs e)
    {try{Process.Start(new ProcessStartInfo("ms-settings:bluetooth"){UseShellExecute=true});}catch(Exception ex){ControlError.Text=ex.Message;}}
    async void Input_Changed(object sender,RoutedEventArgs e)
    {
        if(input==null)return;
        if(AllowInput.IsChecked==true && hid?.Connected==true){input.Enabled=true;InputPanel.IsEnabled=true;}
        else {InputPanel.IsEnabled=false;pendingX=pendingY=0;overlay?.Close();overlay=null;await input.Stop();}
    }
    async void Timer_Tick(object? sender,EventArgs e)
    {
        if(stopping)return;
        bool connected=hid?.Connected==true;
        AllowInput.IsEnabled=connected;
        if(!connected && AllowInput.IsChecked==true)AllowInput.IsChecked=false;
        if(connected)BluetoothStatus.Text="iPhone подключён · "+(hid!.PointerConnected?"указатель готов":"ждём канал указателя");
        if(!connected&&hid?.Advertising==true)BluetoothStatus.Text="Ожидаем подключения iPhone";
        if(moving||input?.Enabled!=true)return;
        int x=(int)Math.Clamp(Math.Round(pendingX),-127,127),y=(int)Math.Clamp(Math.Round(pendingY),-127,127);
        if(x==0&&y==0)return;
        pendingX-=x;pendingY-=y;moving=true;
        try{await Guard(()=>input.Move(x,y));}finally{moving=false;}
    }
    void Pad_Move(object sender,MouseEventArgs e)
    {
        var point=e.GetPosition(Touchpad);
        if(padPosition is { } last && input?.Enabled==true) {
            pendingX=Math.Clamp(pendingX+(point.X-last.X)*Sensitivity.Value,-512,512);
            pendingY=Math.Clamp(pendingY+(point.Y-last.Y)*Sensitivity.Value,-512,512);
        }
        padPosition=point;
    }
    async void Pad_Down(object sender,MouseButtonEventArgs e)
    {Touchpad.Focus();Touchpad.CaptureMouse();e.Handled=true;if(input!=null)await Guard(()=>input.Button(true));}
    async void Pad_Up(object sender,MouseButtonEventArgs e)
    {if(input!=null)await Guard(()=>input.Button(false));Touchpad.ReleaseMouseCapture();e.Handled=true;}
    async void Pad_LostCapture(object sender,MouseEventArgs e)
    {padPosition=null;if(input?.Enabled==true)await Guard(()=>input.Button(false));}
    async void Pad_Wheel(object sender,MouseWheelEventArgs e)
    {e.Handled=true;if(input!=null)await Guard(()=>input.Wheel(e.Delta/120));}
    async void Pad_KeyDown(object sender,KeyEventArgs e)
    {
        var key=HidKeys.Code(e.Key==Key.System?e.SystemKey:e.Key);
        if(key!=0&&input!=null){e.Handled=true;await Guard(()=>input.Key(key,HidKeys.Modifiers()));}
    }
    async void Home_Click(object sender,RoutedEventArgs e){if(input!=null)await Guard(()=>input.Home());}
    async void Enter_Click(object sender,RoutedEventArgs e){if(input!=null)await Guard(()=>input.Key(40));}
    async void Backspace_Click(object sender,RoutedEventArgs e){if(input!=null)await Guard(()=>input.Key(42));}
    async void Escape_Click(object sender,RoutedEventArgs e){if(input!=null)await Guard(()=>input.Key(41));}
    async void Curtain_Click(object sender,RoutedEventArgs e)
    {
        if(input==null||!input.Enabled)return;
        await Guard(async()=>{await input.Key(22,7);ControlError.Text="Команда VoiceOver отправлена. Приложение не может проверить, включено ли затемнение на iPhone.";});
    }
    async void Send_Click(object sender,RoutedEventArgs e)
    {
        if(input==null)return;SendButton.IsEnabled=false;
        try{await Guard(()=>input.Text(TextToSend.Text,Layout.SelectedIndex==0));}finally{SendButton.IsEnabled=true;}
    }
    void Overlay_Click(object sender,RoutedEventArgs e)
    {
        if(input?.Enabled!=true||hid?.PointerConnected!=true){ControlError.Text="Дождись подключения канала указателя iPhone и разреши передачу ввода.";return;}
        if(overlay!=null){overlay.Close();overlay=null;return;}
        var handle=InputOverlay.FindReceiver(receiverPid());
        if(handle==0){ControlError.Text="Сначала запусти трансляцию и подключи iPhone через «Повтор экрана». Окно с изображением должно быть открыто.";return;}
        double aspect=ScreenShape.SelectedIndex switch{0=>9.0/19.5,1=>19.5/9,2=>9.0/16,3=>16.0/9,_=>0};
        overlay=new InputOverlay(handle,input,aspect,message=>ControlError.Text=message);
        overlay.Closed+=(_,_)=>{overlay=null;OverlayButton.Content="Нажимать прямо по изображению →";};
        overlay.Show();OverlayButton.Content="Закрыть слой нажатий (F8)";
    }
    internal async Task Guard(Func<Task> action)
    {
        try{ControlError.Text="";await action();}catch(Exception ex){ControlError.Text=ex.Message;}
    }
    public async Task ShutdownAsync()
    {
        await shutdownGate.WaitAsync();
        try {
        stopping=true;DisconnectButton.IsEnabled=false;ConnectButton.IsEnabled=false;
        if(starting!=null)try{await starting;}catch{/* Start handler already reports its error. */}
        overlay?.Close();overlay=null;
        if(input!=null)await input.Stop();
        hid?.Dispose();hid=null;input=null;
        pendingX=pendingY=0;padPosition=null;
        AllowInput.IsChecked=false;AllowInput.IsEnabled=false;InputPanel.IsEnabled=false;
        BluetoothStatus.Text="Управление отключено";BluetoothDetail.Text="Bluetooth-мышь и клавиатура больше не передают ввод.";
        ConnectButton.IsEnabled=true;stopping=false;
        canClose=true;
        } finally {shutdownGate.Release();}
    }
}

static class HidKeys
{
    public static byte Code(Key key)
    {
        if(key>=Key.A&&key<=Key.Z)return(byte)(4+key-Key.A);
        if(key>=Key.D1&&key<=Key.D9)return(byte)(30+key-Key.D1);
        if(key>=Key.F1&&key<=Key.F12)return(byte)(58+key-Key.F1);
        return key switch {Key.D0=>39,Key.Enter=>40,Key.Escape=>41,Key.Back=>42,Key.Tab=>43,Key.Space=>44,Key.OemMinus=>45,Key.OemPlus=>46,Key.OemOpenBrackets=>47,Key.OemCloseBrackets=>48,Key.OemPipe=>49,Key.OemSemicolon=>51,Key.OemQuotes=>52,Key.OemTilde=>53,Key.OemComma=>54,Key.OemPeriod=>55,Key.OemQuestion=>56,Key.CapsLock=>57,Key.Insert=>73,Key.Home=>74,Key.PageUp=>75,Key.Delete=>76,Key.End=>77,Key.PageDown=>78,Key.Right=>79,Key.Left=>80,Key.Down=>81,Key.Up=>82,_=>0};
    }
    public static byte Modifiers()
    {
        var m=Keyboard.Modifiers;
        return(byte)(((m&ModifierKeys.Control)!=0?1:0)|((m&ModifierKeys.Shift)!=0?2:0)|((m&ModifierKeys.Alt)!=0?4:0)|((m&ModifierKeys.Windows)!=0?8:0));
    }
}
