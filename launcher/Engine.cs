using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AndroidPC;

public sealed class Options {
    public int Screen { get; set; } = 2;
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public int Memory { get; set; } = 3072;
    public int Cores { get; set; } = 4;
    public int Fps { get; set; }
    public int CustomFps { get; set; } = 120;
    public bool ManualFps { get; set; }
    public int DisplayVersion { get; set; } = 1;
    public string Gpu { get; set; } = "auto";
    public bool Fullscreen { get; set; }
    public bool Sound { get; set; } = true;
    public bool Microphone { get; set; }
    public bool Gamepad { get; set; } = true;
    public bool HidMouse { get; set; }
    public bool HidKeyboard { get; set; }
    public bool English { get; set; } = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ru";
    public bool QuickBoot { get; set; }
}

public sealed class Engine {
    public static readonly string Root = AppContext.BaseDirectory;
    public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AndroidPC");
    static readonly string Settings = Path.Combine(Data,"settings.json");
    static readonly string Avds = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".android","avd");
    static readonly string Profile = Path.Combine(Avds,"Android_PC.avd");
    public readonly string Sdk, Mirror, Serial;
    readonly int port;
    string Adb => Path.Combine(Sdk,"platform-tools","adb.exe");
    string Emulator => Path.Combine(Sdk,"emulator","emulator.exe");
    public bool Ready => File.Exists(Adb) && File.Exists(Emulator) && File.Exists(Mirror) &&
        File.Exists(Path.Combine(Sdk,@"system-images\android-34\android-tv\x86\system.img"));
    public Options Config = new();
    public Process? Display, Machine;
    public bool Running => Machine is { HasExited:false };
    public bool Visible => Display is { HasExited:false };
    public bool OwnsDevice { get; private set; }
    public bool Booted { get; private set; }
    public string? ActualSize { get; private set; }
    VideoMode screen;
    static readonly object LogLock = new();
    public Engine(){
        Directory.CreateDirectory(Data);
        var env = new Dictionary<string,string>();
        var file=Path.Combine(Root,".env");
        if(File.Exists(file))foreach(var line in File.ReadLines(file)){
            var v=line.Split('=',2);
            if(v.Length==2 && !line.TrimStart().StartsWith('#'))env[v[0].Trim()]=v[1].Trim().Trim('"');
        }
        string Read(string key,string fallback)=>env.TryGetValue(key,out var v)&&v.Length>0?Environment.ExpandEnvironmentVariables(v):fallback;
        Sdk=Read("ANDROID_SDK_ROOT",Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Android","Sdk"));
        Mirror=Read("SCRCPY_PATH",Path.Combine(Root,"tools","scrcpy","scrcpy.exe"));
        if(!int.TryParse(Read("ANDROID_PC_PORT","5582"),out port)||port<5554||port>5682||port%2!=0)port=5582;
        Serial="emulator-"+port;
        if(File.Exists(Settings))try{
            var json=File.ReadAllText(Settings);
            Config=JsonSerializer.Deserialize<Options>(json)??new();
            using var old=JsonDocument.Parse(json);
            if(old.RootElement.ValueKind==JsonValueKind.Object&&!old.RootElement.TryGetProperty("DisplayVersion",out _)){
                Config.Screen=2;
                Config.Fps=0;
            }
        }catch(JsonException){}
        if(Config.Cores is not (2 or 4 or 6) || Config.Memory is not (2048 or 3072 or 4096) || Config.Gpu is not ("auto" or "host" or "software"))Config=new();
        if(Config.Fps<0)Config.Fps=0;
        if(Config.CustomFps<=0)Config.CustomFps=120;
        if(Config.Screen is <0 or >3 || Config.Width<1 || Config.Height<1)Config.Screen=2;
    }
    public void Save(){
        File.WriteAllText(Settings+".new",JsonSerializer.Serialize(Config,new JsonSerializerOptions{WriteIndented=true}));
        File.Move(Settings+".new",Settings,true);
    }
    public static void Log(string? line){
        if(line==null)return;
        lock(LogLock)try{File.AppendAllText(Path.Combine(Data,"session.log"),line+Environment.NewLine);}catch(IOException){}
    }
    Process Launch(string path,IEnumerable<string> args){
        var info=new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path)!,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};
        foreach(string s in args)info.ArgumentList.Add(s);
        info.Environment["ANDROID_HOME"]=info.Environment["ANDROID_SDK_ROOT"]=Sdk;
        info.Environment["ANDROID_AVD_HOME"]=Avds;
        info.Environment["ADB"]=Adb;
        var p=Process.Start(info)??throw new Exception("Could not start "+Path.GetFileName(path));
        p.OutputDataReceived+=(_,e)=>Log(e.Data);
        p.ErrorDataReceived+=(_,e)=>Log(e.Data);
        p.BeginOutputReadLine();p.BeginErrorReadLine();
        return p;
    }
    async Task<string> Command(params string[] args){
        var info=new ProcessStartInfo(Adb){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string s in args)info.ArgumentList.Add(s);
        using var p=Process.Start(info)!;
        var stdout=p.StandardOutput.ReadToEndAsync();
        var stderr=p.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(7000);
        try{await p.WaitForExitAsync(timeout.Token);}
        catch(OperationCanceledException){if(!p.HasExited)p.Kill();return "";}
        await stderr;
        return (await stdout).Trim();
    }
    async Task<bool> IsOurs()=> (await Command("-s",Serial,"emu","avd","name")).Split('\n')[0].Trim()=="Android_PC";
    void Configure(){
        Directory.CreateDirectory(Profile);
        string ini=Path.Combine(Avds,"Android_PC.ini"),file=Path.Combine(Profile,"config.ini");
        if(!File.Exists(ini)) File.WriteAllText(ini,$"avd.ini.encoding=UTF-8\npath={Profile}\npath.rel=avd\\Android_PC.avd\ntarget=android-34\n");
        if(!File.Exists(file)){
            using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("AndroidPC.config.ini")!;
            using var output=File.Create(file);stream.CopyTo(output);
        }
        var lines=File.ReadAllLines(file).ToList();
        void Set(string key,string v){lines.RemoveAll(l=>l.Split('=')[0].Trim()==key);lines.Add($"{key} = {v}");}
        var o=Config;
        screen=VideoMode.Resolve(o);
        ActualSize=null;
        string w=screen.Width.ToString(),h=screen.Height.ToString();
        Set("hw.lcd.width",w);Set("hw.lcd.height",h);
        Set("hw.lcd.density",screen.Density.ToString());
        Set("hw.lcd.vsync",screen.Hz.ToString());
        Set("skin.name",w+"x"+h);Set("skin.path",w+"x"+h);
        Set("hw.cpu.ncore",o.Cores.ToString());Set("hw.ramSize",o.Memory.ToString());Set("hw.gpu.mode",o.Gpu);
        Set("hw.keyboard","yes");Set("hw.audioInput",o.Microphone?"yes":"no");Set("hw.audioOutput",o.Sound?"yes":"no");
        File.WriteAllLines(file+".new",lines);
        File.Replace(file+".new",file,file+".bak");
    }
    // sys.boot_completed can precede the first composited TV frame. Sample a
    // thumbnail in memory only. No screenshots are stored or sent off-device.
    async Task<bool> HasPicture(CancellationToken cancel){
        var info=new ProcessStartInfo(Adb){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
            ArgumentList={"-s",Serial,"exec-out","screencap","-p"}
        };
        using var p=Process.Start(info)!;
        using var png=new MemoryStream();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(6000);
        try{
            await p.StandardOutput.BaseStream.CopyToAsync(png,timeout.Token);
            await p.WaitForExitAsync(timeout.Token);
            if(p.ExitCode!=0||png.Length==0)return false;
            png.Position=0;
            var frame=new BitmapImage();
            frame.BeginInit();
            frame.CacheOption=BitmapCacheOption.OnLoad;
            frame.DecodePixelWidth=64;
            frame.StreamSource=png;
            frame.EndInit();
            var gray=new FormatConvertedBitmap(frame,PixelFormats.Gray8,null,0);
            var pixels=new byte[gray.PixelWidth*gray.PixelHeight];
            gray.CopyPixels(pixels,gray.PixelWidth,0);
            return pixels.Any(v=>v>16);
        }catch(OperationCanceledException){
            if(!p.HasExited)p.Kill();
            cancel.ThrowIfCancellationRequested();
            return false;
        }catch(Exception ex) when(ex is IOException or FormatException or NotSupportedException){
            Log("Frame probe: "+ex.Message);
            return false;
        }
    }
    const string ResetGeometry="wm user-rotation lock 0; wm size reset; wm density reset; wm fixed-to-user-rotation default; wm user-rotation free";
    async Task ApplyDisplay(CancellationToken cancel){
        async Task<string> Shell(string command){
            cancel.ThrowIfCancellationRequested();
            return await Command("-s",Serial,"shell",command);
        }
        async Task<string> Size(){
            var info=await Shell("cmd display get-displays");
            var match=Regex.Match(info,@"Display id 0:[^\n]*?real (\d+) x (\d+)");
            return match.Success?match.Groups[1].Value+" × "+match.Groups[2].Value:"";
        }
        string wanted=$"{screen.Width} × {screen.Height}";
        // The TV framework limits the natural width of its UI. On wide displays
        // use the short edge as the natural width, then rotate to landscape.
        bool rotate=screen.Width>1920 && screen.Width>screen.Height;
        // Android persists the rotated override across cold boots. Rebuild
        // the landscape surface before reapplying it, even at the same size.
        const string reset=ResetGeometry+"; wm user-rotation lock 0; wm fixed-to-user-rotation enabled";
        await Shell("input keyevent WAKEUP; "+reset);
        if(rotate){
            for(int i=0;i<10;i++){
                await Task.Delay(1000,cancel);
                if(await HasPicture(cancel))break;
            }
            await Shell($"wm size {screen.Height}x{screen.Width}; wm density {screen.Density}; wm user-rotation lock 1");
        }else await Shell("wm fixed-to-user-rotation default; wm user-rotation free");
        var mode=await Shell("cmd display get-active-display-mode-at-start 0");
        var boot=Regex.Match(mode,@"Boot display mode: (\d+ \d+ [0-9.]+)");
        string rate=screen.Hz+".0";
        await Shell($"settings put system peak_refresh_rate {rate}; settings put system min_refresh_rate {rate}");
        if(boot.Success)await Shell("cmd display set-user-preferred-display-mode "+boot.Groups[1].Value+" 0");
        for(int i=0;i<15;i++){
            await Task.Delay(1000,cancel);
            if(i==8 && rotate){
                Log("Blank display, retrying with Android TV default geometry");
                await Shell(reset);
                continue;
            }
            if(!await HasPicture(cancel))continue;
            var current=await Size();
            if(current!=wanted && i<4)continue;
            ActualSize=current.Length>0&&current!=wanted?current:null;
            Log($"Display ready: {current}, requested {screen.Hz} Hz");
            return;
        }
        throw new TimeoutException(Config.English?"No picture yet. Try opening TV again.":"Нет изображения. Попробуйте открыть ТВ ещё раз.");
    }
    public async Task Boot(CancellationToken cancel){
        if(!Ready)throw new FileNotFoundException("Android TV 34 x86 / Emulator / platform-tools / scrcpy");
        if(!Running){
            string devices=await Command("devices");
            if(!devices.Contains("List of devices"))throw new Exception("ADB unavailable");
            foreach(var row in devices.Split('\n').Where(x=>x.StartsWith("emulator-"))){
                var id=row.Split('\t',' ')[0];
                if(id==Serial||(await Command("-s",id,"emu","avd","name")).Split('\n')[0].Trim()=="Android_PC")
                    throw new Exception("Android_PC / "+id+" already active");
            }
            cancel.ThrowIfCancellationRequested();
            File.WriteAllText(Path.Combine(Data,"session.log"),DateTime.Now+Environment.NewLine);
            Configure();
            var args=new List<string>{"-avd","Android_PC","-port",port.ToString(),"-no-window","-no-boot-anim","-no-metrics"};
            if(!Config.QuickBoot||Config.Microphone)args.Add("-no-snapshot");
            if(Config.Microphone)args.Add("-allow-host-audio");
            if(!Config.Sound&&!Config.Microphone)args.Add("-no-audio");
            Machine=Launch(Emulator,args);
            OwnsDevice=false;Booted=false;
        }
        var watch=Stopwatch.StartNew();
        while(watch.Elapsed.TotalMinutes<5){
            await Task.Delay(1350,cancel);
            if(!Running)throw new Exception("Emulator exited");
            if(!OwnsDevice)OwnsDevice=await IsOurs();
            if(OwnsDevice && await Command("-s",Serial,"shell","getprop","sys.boot_completed")=="1"){
                cancel.ThrowIfCancellationRequested();
                var deviceName=await Command("-s",Serial,"shell","settings","get","global","device_name");
                if(deviceName=="AOSP TV on x86")
                    await Command("-s",Serial,"shell","settings put global device_name 'Android PC'");
                cancel.ThrowIfCancellationRequested();
                if(!Booted)await ApplyDisplay(cancel);
                cancel.ThrowIfCancellationRequested();
                Booted=true;ShowTV();return;
            }
        }
        throw new TimeoutException("Android startup timeout");
    }
    public void ShowTV(){
        if(Visible||!Running||!OwnsDevice||!Booted)return;
        var o=Config;
        var args=new List<string>{"-s",Serial,"--window-title=Android PC","--no-audio","--no-clipboard-autosync","--mouse-bind=bhss:++++","--shortcut-mod=lalt",
            "--keyboard="+(o.HidKeyboard?"uhid":"sdk"),"--mouse="+(o.HidMouse?"uhid":"sdk"),"--gamepad="+(o.Gamepad?"uhid":"disabled")};
        if(o.Fps>0)args.Add("--max-fps="+o.Fps);
        if(o.Fullscreen)args.Add("--fullscreen");
        Display=Launch(Mirror,args);
    }
    public async Task Key(int code){
        if(Running&&OwnsDevice&&Booted)await Command("-s",Serial,"shell","input","keyevent",code.ToString());
    }
    public async Task Stop(){
        if(Visible)Display!.CloseMainWindow();
        if(Running){
            for(int i=0;i<6&&Running;i++){
                if(await IsOurs()){
                    if(Visible)await Task.WhenAny(Display!.WaitForExitAsync(),Task.Delay(2000));
                    if(await Command("-s",Serial,"shell","getprop","sys.boot_completed")=="1"){
                        await Command("-s",Serial,"shell",ResetGeometry+"; sync");
                        if(!Config.QuickBoot||Config.Microphone){
                            Log("Requesting Android power off");
                            await Command("-s",Serial,"shell","reboot","-p");
                            await Task.WhenAny(Machine!.WaitForExitAsync(),Task.Delay(12000));
                        }
                    }
                    if(Running&&await IsOurs())await Command("-s",Serial,"emu","kill");
                    break;
                }
                await Task.Delay(750);
            }
            if(Running)await Task.WhenAny(Machine!.WaitForExitAsync(),Task.Delay(15000));
        }
        if(!Running)OwnsDevice=Booted=false;
    }
}
