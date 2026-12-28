using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace AndroidPC;

public sealed class Options {
    public int Screen { get; set; }
    public int Memory { get; set; } = 3072;
    public int Cores { get; set; } = 4;
    public int Fps { get; set; } = 60;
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
        if(File.Exists(Settings))try{Config=JsonSerializer.Deserialize<Options>(File.ReadAllText(Settings))??new();}catch(JsonException){}
        if(Config.Cores is not (2 or 4 or 6) || Config.Memory is not (2048 or 3072 or 4096) || Config.Gpu is not ("auto" or "host" or "software") || Config.Fps is not (30 or 60) || Config.Screen is not (0 or 1))Config=new();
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
        string w=o.Screen==0?"1280":"1920",h=o.Screen==0?"720":"1080";
        Set("hw.lcd.width",w);Set("hw.lcd.height",h);Set("hw.lcd.density",o.Screen==0?"213":"320");
        Set("skin.name",w+"x"+h);Set("skin.path",w+"x"+h);
        Set("hw.cpu.ncore",o.Cores.ToString());Set("hw.ramSize",o.Memory.ToString());Set("hw.gpu.mode",o.Gpu);
        Set("hw.keyboard","yes");Set("hw.audioInput",o.Microphone?"yes":"no");Set("hw.audioOutput",o.Sound?"yes":"no");
        File.WriteAllLines(file+".new",lines);
        File.Replace(file+".new",file,file+".bak");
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
                Booted=true;ShowTV();return;
            }
        }
        throw new TimeoutException("Android startup timeout");
    }
    public void ShowTV(){
        if(Visible||!Running||!OwnsDevice||!Booted)return;
        var o=Config;
        var args=new List<string>{"-s",Serial,"--window-title=Android PC","--no-audio","--no-clipboard-autosync","--mouse-bind=bhss:++++","--shortcut-mod=lalt","--max-fps="+o.Fps,
            "--keyboard="+(o.HidKeyboard?"uhid":"sdk"),"--mouse="+(o.HidMouse?"uhid":"sdk"),"--gamepad="+(o.Gamepad?"uhid":"disabled")};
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
                if(await IsOurs()){await Command("-s",Serial,"emu","kill");break;}
                await Task.Delay(750);
            }
            if(Running)await Task.WhenAny(Machine!.WaitForExitAsync(),Task.Delay(15000));
        }
        if(!Running)OwnsDevice=Booted=false;
    }
}
