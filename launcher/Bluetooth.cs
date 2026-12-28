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

using Windows.Devices.Enumeration;
using Windows.Devices.Bluetooth;

public partial class Shell {
    readonly List<DeviceWatcher> watchers=new();
    readonly Dictionary<string,DeviceInformation> devices=new();
    int generation;
    void StopSearch(){
        generation++;
        foreach(var watcher in watchers)if(watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)watcher.Stop();
        watchers.Clear();devices.Clear();
    }
    void BluetoothPage(){
        Section(L("Подключение через Windows","Pair through Windows"));
        Note(L("1. Включите Bluetooth в Windows. Переведите пульт или геймпад в режим сопряжения до мигания индикатора.","1. Turn on Windows Bluetooth. Put your remote or gamepad in pairing mode until its light flashes."));
        Note(L("2. Нажмите «Поиск», выберите устройство и подтвердите сопряжение Windows. Для USB просто подключите приёмник.","2. Click Scan, select your device and confirm the Windows pairing prompt. For USB, plug in the receiver."));
        Note(L("3. Включите геймпад в разделе «Управление» и запустите ТВ. Для пульта выберите режим клавиатуры HID на самом пульте.","3. Enable Gamepad in Controls and start TV. For a remote, select its HID keyboard mode."));
        Field(L("Bluetooth компьютера","PC Bluetooth"),Btn(L("Настройки Windows","Windows settings"),()=>Open("ms-settings:bluetooth")));
        var result=new StackPanel();
        var info=Txt(L("Поиск выключен","Scan stopped"),14,Muted);
        var scan=Btn(L("Поиск","Scan"),()=>{});
        scan.Click+=async (_,_)=>{
            StopSearch();int id=generation;result.Children.Clear();
            info.Text=L("Поиск…","Scanning…");
            try{
                var adapter=await BluetoothAdapter.GetDefaultAsync();
                if(id!=generation)return;
                if(adapter==null){info.Text=L("Адаптер недоступен","No accessible adapter");return;}
                void ListDevices(){
                    result.Children.Clear();
                    foreach(var dev in devices.Values.Where(d=>!string.IsNullOrWhiteSpace(d.Name)).OrderByDescending(d=>d.Pairing.IsPaired).ThenBy(d=>d.Name)){
                        var row=new DockPanel{Margin=new Thickness(0,5,0,5)};
                        var button=Btn(dev.Pairing.IsPaired?L("Сопряжено","Paired"):L("Подключить","Pair"),async ()=>{
                            try{
                                if(!dev.Pairing.CanPair){Open("ms-settings:bluetooth");return;}
                                var r=await dev.Pairing.PairAsync();
                                if(id!=generation)return;
                                if(r.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired){
                                    info.Text=L("Устройство сопряжено","Device paired");ListDevices();
                                }else info.Text=L("Подключите в Windows","Try Windows settings")+" · "+r.Status;
                            }catch{Open("ms-settings:bluetooth");}
                        });
                        button.IsEnabled=!dev.Pairing.IsPaired;DockPanel.SetDock(button,Dock.Right);
                        row.Children.Add(button);row.Children.Add(Txt(dev.Name));result.Children.Add(row);
                    }
                }
                foreach(var guid in new[]{"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}","{bb7bb05e-5972-42b5-94fc-76eaa7084d49}"}){
                    var watcher=DeviceInformation.CreateWatcher($"System.Devices.Aep.ProtocolId:=\"{guid}\"",null,DeviceInformationKind.AssociationEndpoint);
                    watchers.Add(watcher);
                    void Refresh(Action change)=>Dispatcher.InvokeAsync(()=>{if(id==generation){change();ListDevices();}});
                    watcher.Added+=(_,d)=>Refresh(()=>devices[d.Id]=d);
                    watcher.Updated+=(_,d)=>Refresh(()=>{if(devices.TryGetValue(d.Id,out var old))old.Update(d);});
                    watcher.Removed+=(_,d)=>Refresh(()=>devices.Remove(d.Id));
                    watcher.Start();
                }
                await Task.Delay(25000);
                if(id==generation){
                    foreach(var w in watchers)if(w.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)w.Stop();
                    info.Text=L("Поиск завершён","Scan finished");
                }
            }catch(Exception){if(id==generation)info.Text=L("Проверьте доступ в Windows","Check Windows access");}
        };
        var controls=new DockPanel{Margin=new Thickness(0,12,0,10)};
        DockPanel.SetDock(scan,Dock.Right);controls.Children.Add(scan);controls.Children.Add(info);Add(controls);Add(result);
        Note(L("Устройства сопрягаются с ПК. Android получает ввод от Windows, а не доступ к радиомодулю.","Devices pair with the PC. Android receives input from Windows without direct radio access."));
    }
}
