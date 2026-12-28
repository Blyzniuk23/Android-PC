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

public partial class Shell {
    static Brush B(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    const string Lime="#C6FF4A", Muted="#A7AEA1", Ink="#0B0C0A";
    static TextBlock Txt(string s,double size=15,string color="#F5F7EF",bool bold=false)=>new(){Text=s,TextWrapping=TextWrapping.Wrap,FontSize=size,Foreground=B(color),VerticalAlignment=VerticalAlignment.Center,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};
    static Button Btn(string title,Action action){
        var b=new Button{Content=title};b.Click+=(_,_)=>action();return b;
    }
    void Add(UIElement v)=>Page.Children.Add(v);
    void Note(string s)=>Add(new Border{Padding=new Thickness(0,9,0,15),Child=Txt(s,14,Muted)});
    void Section(string title)=>Add(new Border{Padding=new Thickness(0,16,0,9),Child=Txt(title,14,Lime,true)});
    void Field(string name,FrameworkElement control,string? details=null){
        var row=new DockPanel();
        DockPanel.SetDock(control,Dock.Right);row.Children.Add(control);
        var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
        stack.Children.Add(Txt(name,16));
        if(details!=null){var d=Txt(details,13,Muted);d.Margin=new Thickness(0,4,0,0);stack.Children.Add(d);}
        row.Children.Add(stack);
        Add(new Border{BorderBrush=B("#292E26"),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,11,0,11),MinHeight=60,Child=row});
    }
    void Save(){changed=true;engine.Save();Draw();}
    void Switch(string title,bool value,Action<bool> change,string? detail=null){
        var btn=Btn("",()=>{change(!value);Save();});
        btn.Width=58;btn.Height=29;btn.Padding=new Thickness(4);btn.Background=B(value?Lime:"#2B3029");
        btn.Content=new Border{Width=20,Height=17,Background=B(value?Ink:"#B7BFB0")};
        btn.HorizontalContentAlignment=value?HorizontalAlignment.Right:HorizontalAlignment.Left;
        btn.ToolTip=title;System.Windows.Automation.AutomationProperties.SetName(btn,title);
        Field(title,btn,detail);
    }
    void Pick(string title,string[] items,int current,Action<int> change){
        var b=new Button{Width=208,Height=39,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var content=new DockPanel();
        var arrow=new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,0 L5,5 10,0"),Stroke=B(Lime),StrokeThickness=2,VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(arrow,Dock.Right);content.Children.Add(arrow);content.Children.Add(Txt(items[current],14));
        b.Content=content;
        var pop=new Popup{PlacementTarget=b,Placement=PlacementMode.Bottom,StaysOpen=false};
        var group=new StackPanel();
        for(int i=0;i<items.Length;i++){
            int n=i;var item=Btn(items[i],()=>{pop.IsOpen=false;change(n);Save();});
            item.Width=208;item.HorizontalContentAlignment=HorizontalAlignment.Left;
            if(n==current)item.Foreground=B(Lime);group.Children.Add(item);
        }
        pop.Child=group;b.Click+=(_,_)=>{pop.IsOpen=true;group.Children[current].Focus();};
        group.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){pop.IsOpen=false;b.Focus();}};
        Field(title,b);
    }
    void Draw(){
        StopSearch();Page.Children.Clear();Nav.Children.Clear();
        string[] titles=O.English?["Display & audio","Controls","Bluetooth","Remote","System"]:["Экран и звук","Управление","Bluetooth","Пульт","Система"];
        string[] icons=["M1,3 H21 V17 H1Z M6,21 H16","M1,5 H22 V19 H1Z M5,9 H8 M10,9 H13 M15,9 H18 M6,15 H17","M5,6 L17,17 11,22 V1 L17,6 5,17","M5,2 H17 V22 H5Z M8,8 H14 M11,5 V11 M9,17 H13","M3,5 H20 M3,12 H20 M3,19 H20 M7,2 V8 M16,9 V15 M9,16 V22"];
        for(int i=0;i<titles.Length;i++){
            int n=i;
            var b=Btn("",()=>{page=n;Scroll.ScrollToTop();Draw();});
            b.Margin=new Thickness(0,0,0,5);b.Height=49;b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.Background=b.BorderBrush=B(i==page?"#233018":"#121411");
            var line=new StackPanel{Orientation=Orientation.Horizontal};
            line.Children.Add(new System.Windows.Shapes.Path{Width=26,Height=24,Margin=new Thickness(0,0,11,0),Data=Geometry.Parse(icons[i]),StrokeThickness=1.65,Stroke=B(i==page?Lime:Muted)});
            line.Children.Add(Txt(titles[i],15,i==page?Lime:"#D0D6CB",i==page));
            b.Content=line;Nav.Children.Add(b);
        }
        Heading.Text=titles[page];Shutdown.Content=L("Выключить","Stop TV");Lang.Content=L("English","Русский");
        switch(page){
            case 0:
                Section(L("Изображение","Display"));
                Pick(L("Разрешение","Resolution"),["1280 × 720","1920 × 1080"],O.Screen,x=>O.Screen=x);
                Pick(L("Частота кадров","Frame rate"),["30 FPS","60 FPS"],O.Fps==30?0:1,x=>O.Fps=x==0?30:60);
                Switch(L("На весь экран","Full screen"),O.Fullscreen,x=>O.Fullscreen=x,L("F11 переключает режим в окне ТВ","Press F11 in the TV window to toggle"));
                Section(L("Аудио","Audio"));
                Switch(L("Звук ТВ","TV audio"),O.Sound,x=>O.Sound=x);
                Switch(L("Микрофон компьютера","PC microphone"),O.Microphone,x=>{O.Microphone=x;if(x)O.QuickBoot=false;},L("Вход Windows по умолчанию. Дайте доступ в приложении ТВ.","Uses the default Windows input. Grant permission in the TV app."));
                Field(L("Вход и выход Windows","Windows audio devices"),Btn(L("Выбрать","Choose"),()=>Open("ms-settings:sound")));
                break;
            case 1:
                Section(L("Режим ввода","Input mode"));
                Pick(L("Мышь","Mouse"),[L("Касания","Touch"),"HID"],O.HidMouse?1:0,i=>O.HidMouse=i==1);
                Pick(L("Клавиатура","Keyboard"),[L("Обычная","Standard"),"HID"],O.HidKeyboard?1:0,i=>O.HidKeyboard=i==1);
                Switch(L("Геймпад","Gamepad"),O.Gamepad,x=>O.Gamepad=x,L("USB или Bluetooth через Windows. Для игр с поддержкой контроллера.","USB or Bluetooth through Windows for controller-aware games."));
                Section(L("В окне ТВ","TV window shortcuts"));
                Note(L("Стрелки и Enter — навигация и выбор. ПКМ — назад, средняя кнопка — домой. В режиме HID нажмите левый Alt для освобождения курсора.","Arrows and Enter navigate and select. Right click goes back, middle click goes home. Left Alt releases the HID mouse."));
                Note(L("F11 — полный экран. Alt + H — домой. Alt + B — назад. Alt + вверх или вниз — громкость.","F11 toggles full screen. Alt + H goes home. Alt + B goes back. Alt + Up or Down adjusts volume."));
                Field(L("Подключить пульт или джойстик","Connect a controller"),Btn("Bluetooth",()=>{page=2;Draw();}));
                break;
            case 2:BluetoothPage();break;
            case 3:RemotePage();break;
            case 4:
                Section(L("Ресурсы виртуального устройства","Virtual device"));
                Pick(L("Ядра процессора","CPU cores"),["2","4","6"],O.Cores/2-1,i=>O.Cores=(i+1)*2);
                Pick(L("Память","Memory"),["2 GB","3 GB","4 GB"],O.Memory/1024-2,i=>O.Memory=(i+2)*1024);
                string[] mode=["auto","host","software"];
                Pick(L("Графика","Graphics"),[L("Авто","Auto"),"GPU",L("Программная","Software")],Array.IndexOf(mode,O.Gpu),i=>O.Gpu=mode[i]);
                Switch(L("Быстрая загрузка","Quick boot"),O.QuickBoot,x=>{O.QuickBoot=x;if(x)O.Microphone=false;},L("Восстановление снимка. Отключает микрофон.","Resume a snapshot. Disables the microphone."));
                Note(engine.Ready?L("Android SDK и scrcpy установлены.","Android SDK and scrcpy are installed."):L("Нужны Emulator, platform-tools, Android TV 34 x86 и scrcpy. См. README.","Install Emulator, platform-tools, Android TV 34 x86 and scrcpy. See README."));
                Field(L("Локальные файлы","Local data"),Btn(L("Открыть","Open"),()=>Open(Engine.Data)));
                Field(L("Настройки лаунчера","Launcher settings"),Btn(L("Сбросить","Reset"),()=>{engine.Config=new Options{English=O.English};Save();}));
                break;
        }
        Tick();
    }
    void RemotePage(){
        Note(L("Запустите ТВ. Нажимайте кнопки мышью или используйте пульт с клавишами стрелок и Enter в окне ТВ.","Start TV. Click these controls or use a remote with arrows and Enter in the TV window."));
        var grid=new UniformGrid{Columns=3,Width=455,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,14,0,0)};
        int[] codes=[4,19,3,21,23,22,25,20,24,88,85,87];
        string[] labels=O.English?["Back","Up","Home","Left","OK","Right","Vol −","Down","Vol +","Previous","Play/Pause","Next"]:["Назад","Вверх","Домой","Влево","OK","Вправо","Звук −","Вниз","Звук +","Назад трек","Пуск/Пауза","След. трек"];
        for(int i=0;i<codes.Length;i++){
            int code=codes[i];var key=Btn(labels[i],async ()=>{
                if(!engine.Booted||!engine.Running){error=L("Сначала запустите ТВ","Start TV first");return;}
                try{await engine.Key(code);}catch(Exception ex){error=ex.Message;}
            });
            key.Height=68;key.Margin=new Thickness(4);
            if(i==4){key.Background=B(Lime);key.Foreground=B(Ink);}grid.Children.Add(key);
        }
        Add(grid);
    }
}
