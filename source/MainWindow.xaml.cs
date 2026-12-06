using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace AirMirror;
public sealed record Preferences(string Name, int Quality, bool Audio, bool FullScreen, bool Compatible);
public partial class MainWindow : Window
{
    readonly string root = AppContext.BaseDirectory;
    readonly string data;
    Process? receiver;
    bool closing;
    int generation;
    ControlWindow? controlWindow;
    bool shuttingDown;
    public MainWindow()
    {
        InitializeComponent();
        data = Path.Combine(root, "data");
        Directory.CreateDirectory(data);
        try {
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Path.Combine(data,"settings.json")));
            if (p != null) { ReceiverName.Text=p.Name; Quality.SelectedIndex=Math.Clamp(p.Quality,0,2); Audio.IsChecked=p.Audio; FullScreen.IsChecked=p.FullScreen; Compatible.IsChecked=p.Compatible; }
        } catch { }
        try {
            var ips = NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
                .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Where(a=>a.Address.AddressFamily==AddressFamily.InterNetwork).Select(a=>a.Address.ToString());
            NetworkInfo.Text="Адреса ноутбука: " + string.Join(" · ", ips);
        } catch { NetworkInfo.Text="Подключи ноутбук к Wi-Fi."; }
        Closing += MainClosing;
    }
    async void MainClosing(object? sender,System.ComponentModel.CancelEventArgs e)
    {
        if(shuttingDown){e.Cancel=true;return;}
        if(controlWindow!=null) {
            e.Cancel=true;shuttingDown=true;var control=controlWindow;
            try{await control.ShutdownAsync();if(control.IsVisible)control.Close();}
            finally{controlWindow=null;shuttingDown=false;Close();}
            return;
        }
        closing=true;StopReceiver();
    }
    void Control_Click(object sender,RoutedEventArgs e)
    {
        if(controlWindow!=null){controlWindow.Activate();return;}
        controlWindow=new ControlWindow(()=>{try{return receiver is {HasExited:false}?receiver.Id:0;}catch{return 0;}}){Owner=this};
        controlWindow.Closed+=(_,_)=>controlWindow=null;
        controlWindow.Show();
    }
    void Log(string text)
    {
        if (closing) return;
        Dispatcher.BeginInvoke(new Action(()=>{
            var line=$"[{DateTime.Now:HH:mm:ss}] {text}";
            LogBox.AppendText(line+Environment.NewLine);
            if(LogBox.Text.Length>24000) LogBox.Text=LogBox.Text[^16000..];
            LogBox.ScrollToEnd();
            try { File.AppendAllText(Path.Combine(data,"receiver.log"),line+Environment.NewLine); } catch { }
        }));
    }
    void Controls(bool running)
    {
        StartButton.IsEnabled=!running; StopButton.IsEnabled=running;
        SettingsPanel.IsEnabled=!running; ExtraPanel.IsEnabled=!running;
    }
    async void Start_Click(object sender,RoutedEventArgs e)
    {
        if(receiver != null) return;
        var name=ReceiverName.Text.Trim();
        if(string.IsNullOrEmpty(name)) { MessageBox.Show("Введи имя ноутбука для списка AirPlay.","AirMirror"); return; }
        var engine=Path.Combine(root,"engine");
        var exe=Path.Combine(engine,"uxplay.exe");
        if(!File.Exists(exe)) { MessageBox.Show("Не найден engine/uxplay.exe. Сохрани папку приложения целиком.","AirMirror");return; }
        try {
            var pref=new Preferences(name,Quality.SelectedIndex,Audio.IsChecked==true,FullScreen.IsChecked==true,Compatible.IsChecked==true);
            File.WriteAllText(Path.Combine(data,"settings.json"),JsonSerializer.Serialize(pref));
            // Limit old diagnostic logs; no screen or audio is recorded.
            var logPath=Path.Combine(data,"receiver.log");
            if(File.Exists(logPath) && new FileInfo(logPath).Length>2000000) File.WriteAllText(logPath,"");
            var psi=new ProcessStartInfo(exe) { WorkingDirectory=data,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true };
            string[] args={"-n",name,"-nh","-s",pref.Quality==1?"1920x1080":"1280x720","-fps",pref.Quality==2?"30":"60","-vs",pref.Compatible?"autovideosink":"d3d11videosink","-p","48000"};
            foreach(var a in args) psi.ArgumentList.Add(a);
            if(!pref.Compatible) { psi.ArgumentList.Add("-vsync");psi.ArgumentList.Add("no"); }
            if(!pref.Audio) {psi.ArgumentList.Add("-as");psi.ArgumentList.Add("0");}
            if(pref.FullScreen) psi.ArgumentList.Add("-fs");
            psi.Environment["PATH"]=engine+";"+Environment.GetEnvironmentVariable("PATH");
            var plugins=Path.Combine(engine,"lib","gstreamer-1.0");
            foreach(var key in new[]{"GST_PLUGIN_PATH","GST_PLUGIN_PATH_1_0","GST_PLUGIN_SYSTEM_PATH","GST_PLUGIN_SYSTEM_PATH_1_0"}) psi.Environment[key]=plugins;
            var scanner=Path.Combine(engine,"libexec","gstreamer-1.0","gst-plugin-scanner.exe");
            if(File.Exists(scanner)) psi.Environment["GST_PLUGIN_SCANNER"]=scanner;
            psi.Environment["GST_REGISTRY"]=Path.Combine(data,"gstreamer-registry.bin");
            var current=++generation;
            var p=new Process {StartInfo=psi,EnableRaisingEvents=true};
            receiver=p;
            p.OutputDataReceived+=(_,ev)=>{if(ev.Data!=null)Log(ev.Data);};
            p.ErrorDataReceived+=(_,ev)=>{if(ev.Data!=null)Log(ev.Data);};
            p.Exited+=(_,_)=>Dispatcher.BeginInvoke(new Action(()=>{
                if(closing || generation!=current || receiver!=p)return;
                int code; try{code=p.ExitCode;}catch{code=-1;}
                receiver=null; p.Dispose(); Controls(false);
                Status.Text="Приёмник остановлен";
                Detail.Text="Процесс завершился (код "+code+"). Открой диагностику ниже и попробуй совместимый режим.";
                Log("Приёмник завершил работу: "+code);
            }));
            Controls(true);Status.Text="Запускаем приёмник…";Detail.Text="Подготавливаем AirPlay и видеовывод.";
            p.Start();p.BeginOutputReadLine();p.BeginErrorReadLine();
            Log("Запуск "+name+" · "+(pref.Quality==1?"1080p":"720p")+" · "+(pref.Compatible?"совместимый режим":"низкая задержка"));
            Instruction.Text="3. Выбери «"+name+"». Экран появится в отдельном окне.";
            // Process liveness alone does not establish a listening AirPlay server.
            bool listening=false;
            Detail.Text="Первый запуск может занять до 45 секунд: проверяем видеокодеки и сеть.";
            for(int attempt=0;attempt<45;attempt++) {
                await Task.Delay(1000);
                if(receiver!=p || p.HasExited || closing)return;
                try { listening=IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x=>x.Port>=48000 && x.Port<=48002); } catch { }
                if(listening)break;
            }
            Status.Text=listening?"Приёмник запущен":"Сеть пока не готова";
            Detail.Text=listening?"На iPhone: Пункт управления → Повтор экрана → "+name+". Ожидаем подключения телефона.":"Приёмник не открыл сетевые порты за 45 секунд. Открой диагностику ниже или попробуй совместимый режим.";
        } catch(Exception ex) { StopReceiver();Status.Text="Не удалось запустить приём";Detail.Text=ex.Message;Log(ex.ToString()); }
    }
    void Stop_Click(object sender,RoutedEventArgs e) => StopReceiver();
    void StopReceiver()
    {
        generation++;
        var p=receiver;receiver=null;
        if(p!=null) { try{if(!p.HasExited)p.Kill(true);}catch(Exception ex){Log("Остановка: "+ex.Message);}finally{p.Dispose();} }
        if(!closing){Controls(false);Status.Text="Приём остановлен";Detail.Text="Можно изменить настройки и снова запустить приём.";}
    }
    void Firewall_Click(object sender,RoutedEventArgs e)
    {
        try {
            var script=Path.Combine(root,"Allow-PrivateNetwork.ps1");
            var p=Process.Start(new ProcessStartInfo("powershell.exe") {Arguments="-NoProfile -ExecutionPolicy Bypass -File \""+script+"\"",UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden});
            if(p!=null) _=ObserveFirewall(p);
        } catch(Exception ex) { Log("Правило сети не добавлено: "+ex.Message); }
    }
    async Task ObserveFirewall(Process p)
    {
        await p.WaitForExitAsync();
        if(p.ExitCode==0){Log("Доступ в частной локальной сети разрешён.");MessageBox.Show("Доступ разрешён для частной сети. Запусти приём заново.","AirMirror");}
        else {Log("Не удалось добавить правило брандмауэра. Код: "+p.ExitCode);MessageBox.Show("Не удалось добавить правило. Проверь права администратора и тип сети Windows.","AirMirror");}
        p.Dispose();
    }
    internal async Task CheckReceiver()
    {
        var report=new List<string>();
        var settingsPath=Path.Combine(data,"settings.json");
        var savedSettings=File.Exists(settingsPath)?File.ReadAllText(settingsPath):null;
        try {
            foreach(bool compatible in new[]{false,true}) {
                Compatible.IsChecked=compatible;
                Start_Click(this,new RoutedEventArgs());
                for(int tick=0;tick<48;tick++) {
                    await Task.Delay(1000);
                    if(Status.Text=="Приёмник запущен")break;
                }
                bool alive=receiver!=null && !receiver.HasExited;
                var ports=IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(p=>p.Port>=48000 && p.Port<=48002).Select(p=>p.Port).Distinct().ToArray();
                report.Add($"{(compatible?"compatible":"low latency")}: process={alive}; TCP={string.Join(",",ports)}; UI={Status.Text}");
                StopReceiver();
                await Task.Delay(600);
                report.Add("stop: owned process cleared="+(receiver==null));
                if(!alive || ports.Length==0)throw new Exception("Receiver did not listen on configured TCP ports");
            }
            report.Add("PASS: both receiver modes started, listened and stopped. iPhone connection and latency have not been tested.");
        } catch(Exception ex) {report.Add("FAIL: "+ex);StopReceiver();}
        finally {
            if(savedSettings!=null)File.WriteAllText(settingsPath,savedSettings);else File.Delete(settingsPath);
            File.WriteAllText(Path.Combine(data,"check.txt"),string.Join(Environment.NewLine,report));
        }
    }
}
