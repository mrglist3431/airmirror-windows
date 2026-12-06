using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AirMirror.Control;
namespace AirMirror;

// Transparent input layer over our own native receiver. Video stays in the
// original D3D window; no screenshots, re-encoding or global input hooks.
sealed class InputOverlay : Window
{
    readonly nint target;
    readonly HidInput input;
    readonly Action<string> error;
    readonly double aspect;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(80)};
    bool busy;
    public InputOverlay(nint target,HidInput input,double aspect,Action<string> error)
    {
        this.target=target;this.input=input;this.error=error;this.aspect=aspect;
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
        Background=new SolidColorBrush(Color.FromArgb(1,0,0,0));ShowInTaskbar=false;ShowActivated=false;
        Width=100;Height=100;
        Content=new System.Windows.Controls.Border{Background=new SolidColorBrush(Color.FromArgb(190,12,20,37)),CornerRadius=new CornerRadius(6),Padding=new Thickness(8,4,8,4),Margin=new Thickness(8),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false,Child=new System.Windows.Controls.TextBlock{Text="Управление iPhone · F8 — выйти",FontSize=11,Foreground=Brushes.White}};
        SourceInitialized+=(_,_)=>{new WindowInteropHelper(this).Owner=target;Position();};
        MouseLeftButtonDown+=async(_,e)=>{
            e.Handled=true;if(busy||!input.Enabled)return;Focus();
            var p=e.GetPosition(this);
            var mapped=VideoCoordinates.Map(ActualWidth,ActualHeight,aspect,p.X,p.Y);
            if(mapped==null)return;busy=true;
            try{await input.Tap(mapped.Value.X,mapped.Value.Y);}catch(Exception ex){error(ex.Message);}finally{busy=false;}
        };
        MouseWheel+=async(_,e)=>{e.Handled=true;try{await input.Wheel(e.Delta/120);}catch(Exception ex){error(ex.Message);}};
        KeyDown+=async(_,e)=>{
            if(e.Key==Key.F8){e.Handled=true;Close();return;}
            byte code=HidKeys.Code(e.Key==Key.System?e.SystemKey:e.Key);
            if(code==0)return;e.Handled=true;
            try{await input.Key(code,HidKeys.Modifiers());}catch(Exception ex){error(ex.Message);}
        };
        timer.Tick+=(_,_)=>Position();timer.Start();Closed+=(_,_)=>timer.Stop();
    }
    void Position()
    {
        if(!IsWindow(target)||!input.Enabled){Close();return;}
        var hwnd=new WindowInteropHelper(this).Handle;if(hwnd==0)return;
        if(IsIconic(target)||!IsWindowVisible(target)){ShowWindow(hwnd,0);return;}
        if(!GetClientRect(target,out var r))return;
        var p=new POINT();if(!ClientToScreen(target,ref p))return;
        if(r.Right<8||r.Bottom<8)return;
        SetWindowPos(hwnd,0,p.X,p.Y,r.Right,r.Bottom,0x0010|0x0004);
        if(!IsWindowVisible(hwnd))ShowWindow(hwnd,4);
    }
    public static nint FindReceiver(int pid)
    {
        if(pid<=0)return 0;nint found=0;
        EnumWindows((hwnd,_)=>{
            GetWindowThreadProcessId(hwnd,out uint windowPid);
            if(windowPid==pid && IsWindowVisible(hwnd)&&GetClientRect(hwnd,out var r)&&r.Right>80&&r.Bottom>80){found=hwnd;return false;}
            return true;
        },0);return found;
    }
    delegate bool EnumProc(nint hwnd,nint param);
    [StructLayout(LayoutKind.Sequential)]struct RECT{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]struct POINT{public int X,Y;}
    [DllImport("user32.dll")]static extern bool EnumWindows(EnumProc callback,nint param);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll")]static extern bool GetClientRect(nint hwnd,out RECT rect);
    [DllImport("user32.dll")]static extern bool ClientToScreen(nint hwnd,ref POINT point);
    [DllImport("user32.dll")]static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")]static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")]static extern bool ShowWindow(nint hwnd,int mode);
    [DllImport("user32.dll")]static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int width,int height,uint flags);
}
