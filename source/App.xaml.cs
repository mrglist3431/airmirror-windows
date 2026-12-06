using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

namespace AirMirror;
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(e.Args.Contains("--bluetooth-check")||e.Args.Contains("--hid-check")||e.Args.Contains("--bluetooth-enable-check")) {
            ShutdownMode=ShutdownMode.OnExplicitShutdown;
            string report;
            try{if(e.Args.Contains("--bluetooth-enable-check"))await Control.BluetoothDiagnostics.EnableRadio();report=await Control.BluetoothDiagnostics.Probe(!e.Args.Contains("--bluetooth-check"));}catch(Exception ex){report=ex.ToString();}
            Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory,"data"));
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"data","bluetooth-check.txt"),report);
            Shutdown();return;
        }
        DispatcherUnhandledException += (_, ev) => { MessageBox.Show(ev.Exception.Message, "AirMirror"); ev.Handled = true; };
        if(e.Args.Contains("--control-preview")) {
            var control=new ControlWindow(()=>0);MainWindow=control;
            control.PairingInstructions.Text=control.PairingInstructions.Text.Replace(Environment.MachineName,"имя ноутбука");
            control.Loaded+=async(_,_)=>{
                await Task.Delay(500);SavePreview(control,"control-preview.png");
                if(control.Content is System.Windows.Controls.ScrollViewer scroll){scroll.ScrollToEnd();await Task.Delay(100);SavePreview(control,"control-preview-bottom.png");}
                await control.ShutdownAsync();control.Close();
            };
            control.Show();return;
        }
        var window = new MainWindow();
        MainWindow = window;
        if (e.Args.Contains("--preview"))
        {
            window.ReceiverName.Text="AirMirror";window.Quality.SelectedIndex=0;window.Audio.IsChecked=true;window.FullScreen.IsChecked=false;window.Compatible.IsChecked=false;
            window.NetworkInfo.Text="iPhone и ноутбук подключены к одной сети Wi-Fi";
            window.Loaded += async (_, _) => {
                await Task.Delay(500);
                SavePreview(window,"preview.png");
                Shutdown();
            };
        }
        if (e.Args.Contains("--check"))
            window.Loaded += async (_, _) => { await window.CheckReceiver(); Shutdown(); };
        window.Show();
    }
    static void SavePreview(Window window,string filename)
    {
        var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(window);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=File.Create(Path.Combine(AppContext.BaseDirectory,filename));encoder.Save(stream);
    }
}
