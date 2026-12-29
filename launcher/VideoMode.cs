using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AndroidPC;

public readonly record struct VideoMode(int Width,int Height,int Hz){
    // DEVMODEW fields for the current primary display in physical pixels.
    [StructLayout(LayoutKind.Explicit,Size=220)]
    struct DisplaySettings {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(172)] public int Width;
        [FieldOffset(176)] public int Height;
        [FieldOffset(184)] public int Hz;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplaySettings(string? name,int index,ref DisplaySettings settings);
    public static VideoMode Desktop(){
        var s=new DisplaySettings{Size=220};
        if(!EnumDisplaySettings(null,-1,ref s)||s.Width<=0||s.Height<=0)return new(1920,1080,60);
        return new(s.Width,s.Height,s.Hz>1?s.Hz:60);
    }
    public static VideoMode Resolve(Options o){
        var display=Desktop();
        var (width,height)=o.Screen switch{0=>(1280,720),1=>(1920,1080),3=>(o.Width,o.Height),_=>(display.Width,display.Height)};
        return new(width,height,o.Fps>0?Math.Max(display.Hz,o.Fps):display.Hz);
    }
    public int Density=>(int)Math.Clamp(Math.Round(Math.Min(Width/1920.0,Height/1080.0)*320),72,1000);
}

public partial class Shell {
    void DisplayFields(){
        var monitor=VideoMode.Desktop();
        Pick(L("Разрешение","Resolution"),
            ["1280 × 720","1920 × 1080",L("Как у монитора","Match display"),L("Своё","Custom")],
            O.Screen,x=>{O.Screen=x;O.QuickBoot=false;},O.Screen==2?$"{monitor.Width} × {monitor.Height}  /  {monitor.Hz} "+L("Гц","Hz"):null);
        if(O.Screen==3)Numbers(true);
        int[] rates=[0,30,60,90,120,144,165,240];
        int i=O.ManualFps?-1:Array.IndexOf(rates,O.Fps);
        var labels=rates.Select(x=>x==0?L("Без лимита","Unlimited"):$"{x} FPS").Append(L("Свой лимит","Custom")).ToArray();
        Pick(L("Частота кадров","Frame rate"),labels,i<0?rates.Length:i,
            n=>{O.ManualFps=n==rates.Length;O.Fps=O.ManualFps?O.CustomFps:rates[n];O.QuickBoot=false;});
        if(i<0)Numbers(false);
    }
    void Numbers(bool resolution){
        var line=new StackPanel{Orientation=Orientation.Horizontal};
        TextBox Input(int value,string title){
            var input=new TextBox{
                Width=93,Height=37,Text=value.ToString(),Foreground=B("#F5F7EF"),Background=B("#1D201C"),
                BorderBrush=B("#62695F"),CaretBrush=B(Lime),Padding=new Thickness(6,0,6,0),
                VerticalContentAlignment=VerticalAlignment.Center,ToolTip=title};
            System.Windows.Automation.AutomationProperties.SetName(input,title);
            input.GotKeyboardFocus+=(_,_)=>input.SelectAll();
            line.Children.Add(input);return input;
        }
        var a=Input(resolution?O.Width:O.Fps,resolution?L("Ширина","Width"):"FPS");
        TextBox? b=null;
        if(resolution){
            line.Children.Add(Txt(" × "));b=Input(O.Height,L("Высота","Height"));
        }
        void Apply(){
            int y=0;
            if(!int.TryParse(a.Text,out int x)||x<=0||(b!=null&&(!int.TryParse(b.Text,out y)||y<=0))){
                MessageBox.Show(this,L("Введите целые числа больше нуля.","Use positive integers."),"Android PC");return;
            }
            if(resolution){O.Width=x;O.Height=y;}else O.Fps=O.CustomFps=x;
            O.QuickBoot=false;
            Save();
        }
        var apply=Btn(L("Применить","Apply"),Apply);
        apply.Margin=new Thickness(10,0,0,0);apply.Height=37;
        line.Children.Add(apply);
        line.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Apply();}};
        Field(resolution?L("Ширина × высота","Width × height"):"FPS",line);
    }
}
