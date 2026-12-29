using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Input;
namespace AndroidPC;

public partial class Shell : Window {
    readonly Engine engine=new();
    Options O=>engine.Config;
    string L(string ru,string en)=>O.English?en:ru;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(175)};
    CancellationTokenSource? session;
    bool busy,closing,hot,stopping,changed;
    int page;
    nint hwnd;
    string? error;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint h,int id,uint mod,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint h,int id);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint h,int mode);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern uint ExtractIconEx(string file,int index,out nint large,out nint small,uint count);
    [DllImport("user32.dll")] static extern bool PostMessage(nint window,uint message,nint wParam,nint lParam);
    nint branded,largeIcon,smallIcon;

    [STAThread] public static void Main(string[] args){
        bool preview=args.Contains("--preview");
        using var mutex=new Mutex(true,preview?null:@"Local\AndroidPC.SDK.Launch",out bool first);
        if(!first){
            foreach(var p in Process.GetProcessesByName("Android PC"))
                if(p.Id!=Environment.ProcessId&&p.MainWindowHandle!=0&&p.MainModule?.FileName==Environment.ProcessPath)Bring(p.MainWindowHandle);
            return;
        }
        try{
            var app=new Application();
            var w=new Shell();
            if(!preview&&args.Contains("--start"))w.Loaded+=(_,_)=>w.PlayClick(w,new RoutedEventArgs());
            if(preview){
              w.O.English=args.Contains("--english");
              w.Draw();
              w.ContentRendered+=(_,_)=>{
                var v=(FrameworkElement)w.Content;
                var bmp=new RenderTargetBitmap((int)v.ActualWidth,(int)v.ActualHeight,96,96,PixelFormats.Pbgra32);
                bmp.Render(v);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                using var f=File.Create(Path.Combine(Engine.Root,"build","ui.png"));png.Save(f);w.Close();
              };
            }
            app.Run(w);
        }catch(Exception e){MessageBox.Show(e.Message,"Android PC");}
    }
    public Shell(){
        InitializeComponent();
        SourceInitialized+=(_,_)=>{
            hwnd=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd).AddHook(Hook);timer.Tick+=(_,_)=>Tick();timer.Start();
        };
        Closing+=async (_,e)=>{
            if(!closing&&(busy||engine.Running)){
                e.Cancel=true;
                if(stopping)return;
                await Stop();
                if(!engine.Running){closing=true;Close();}
            }else {timer.Stop();if(hot)UnregisterHotKey(hwnd,8);StopSearch();}
        };
        Draw();
    }
    static void Bring(nint w){if(w==0)return;if(IsIconic(w))ShowWindow(w,9);SetForegroundWindow(w);}
    nint Tv {get{
        if(!engine.Visible)return 0;
        engine.Display!.Refresh();return engine.Display.MainWindowHandle;
    }}
    nint Hook(nint h,int msg,nint w,nint l,ref bool handled){
        if(msg==0x312&&w==8){
            handled=true;
            if(GetForegroundWindow()==hwnd)Bring(Tv);else Bring(hwnd);
        }
        return 0;
    }
    void Tick(){
        var tv=Tv;
        if(tv!=0 && tv!=branded){
            if(largeIcon==0)ExtractIconEx(Environment.ProcessPath!,0,out largeIcon,out smallIcon,1);
            if(smallIcon!=0)PostMessage(tv,0x80,0,smallIcon);
            if(largeIcon!=0)PostMessage(tv,0x80,1,largeIcon);
            branded=tv;
        }
        if(tv==0)branded=0;
        var active=GetForegroundWindow();
        bool need=tv!=0&&(active==tv||active==hwnd);
        if(need&&!hot)hot=RegisterHotKey(hwnd,8,0x4002,0x4D);
        if(!need&&hot){UnregisterHotKey(hwnd,8);hot=false;}
        if(!busy&&!stopping&&engine.Display is {HasExited:true} last){
            if(last.ExitCode!=0)error=L("Ошибка окна ТВ. Откройте журнал.","TV window failed. Check the log.");
            last.Dispose();engine.Display=null;
            if(WindowState==WindowState.Minimized)Bring(hwnd);
        }
        if(!busy&&!stopping&&engine.Machine is {HasExited:true} ended){
            if(ended.ExitCode!=0)error=L("Ошибка запуска. Откройте журнал.","Startup failed. Check the log.");
            ended.Dispose();engine.Machine=null;
            if(WindowState==WindowState.Minimized)Bring(hwnd);
        }
        Status.Text=stopping?L("Выключение","Stopping"):busy?L("Загрузка ТВ","Starting TV"):engine.Running?L("ТВ включён","TV running"):engine.Ready?L("Готово","Ready"):L("Нужна установка","Setup needed");
        Play.Content=busy?L("Загрузка…","Starting…"):engine.Visible?L("Вернуться к ТВ","Return to TV"):engine.Running?L("Открыть ТВ","Open TV"):L("Запустить ТВ","Start TV");
        Play.IsEnabled=!busy&&!stopping;
        Shutdown.Visibility=engine.Running||busy?Visibility.Visible:Visibility.Collapsed;
        Shutdown.IsEnabled=!stopping;
        Hint.Text=error??(need&&!hot?L("Ctrl + M занято","Ctrl + M unavailable"):changed&&engine.Running?L("Перезапустите ТВ для применения","Restart TV to apply changes"):busy?L("Первый запуск занимает несколько минут","First boot can take several minutes"):L("Ctrl + M   Переключить окно","Ctrl + M   Switch windows"));
        if(error==null&&!busy&&engine.Running&&!changed&&engine.ActualSize!=null)
            Hint.Text=L("Android применил ","Android applied ")+engine.ActualSize;
    }
    async void PlayClick(object sender,RoutedEventArgs e){
        if(busy||stopping)return;
        if(engine.Visible){Bring(Tv);return;}
        if(!engine.Ready){page=4;Draw();error=L("Проверьте SDK и scrcpy","Check SDK and scrcpy");return;}
        busy=true;error=null;session=new();
        if(!engine.Running)changed=false;
        Tick();
        try{
            await engine.Boot(session.Token);
            for(int n=0;n<120&&engine.Visible&&Tv==0;n++)await Task.Delay(125,session.Token);
            if(Tv!=0){WindowState=WindowState.Minimized;Bring(Tv);}
        }catch(OperationCanceledException){}catch(Exception ex){Engine.Log(ex.Message);error=ex.Message;}
        finally{busy=false;Tick();}
    }
    async Task Stop(){
        stopping=true;session?.Cancel();Tick();
        try{await engine.Stop();if(engine.Running)error=L("ТВ ещё завершает работу","TV still shutting down");}
        catch(Exception ex){error=ex.Message;}
        finally{stopping=false;Tick();}
    }
    async void StopClick(object sender,RoutedEventArgs e)=>await Stop();
    void LanguageClick(object sender,RoutedEventArgs e){O.English=!O.English;engine.Save();Draw();}
    static void Open(string target){try{Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}catch(Exception e){MessageBox.Show(e.Message,"Android PC");}}
}
