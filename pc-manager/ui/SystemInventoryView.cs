using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        UIElement BuildSystemInventory(){
            var panel=new DockPanel {Margin=new Thickness(14)};
            var top=new StackPanel();
            top.Children.Add(Note("Windows, işlemci, bellek, grafik ve yerel disk bilgileri. Seri numarası, kullanıcı adı ve IP adresi bu rapora alınmaz."));
            var actions=Buttons();top.Children.Add(actions);
            var status=new InlineNotice();top.Children.Add(status);
            var grid=Table(new[]{"Bölüm|Category","Bilgi|Item","Değer|Value"});
            grid.Columns[0].Width=new DataGridLength(1,DataGridLengthUnitType.Star);
            grid.Columns[1].Width=new DataGridLength(2,DataGridLengthUnitType.Star);
            grid.Columns[2].Width=new DataGridLength(3,DataGridLengthUnitType.Star);
            System.Windows.Automation.AutomationProperties.SetName(grid,"Windows ve donanım envanteri");

            List<InventoryRow> snapshot=null;
            DateTimeOffset captured=default(DateTimeOffset);
            bool busy=false,started=false;
            Task<List<InventoryRow>> detail=null;
            var life=new CancellationTokenSource();
            var cancellation=life.Token;
            Button reload=null,save=null;
            void Display(IEnumerable<InventoryRow> rows){
                snapshot=rows.GroupBy(x=>x.Category)
                    .OrderBy(g=>Array.IndexOf(new[]{"Windows","İşlemci","Bellek","Grafik","Yerel depolama"},g.Key))
                    .SelectMany(g=>g).ToList();
                grid.ItemsSource=snapshot;
                captured=DateTimeOffset.Now;
            }
            async Task<List<InventoryRow>> ReadDetail(){
                // Consume late provider failures even if the display has stopped waiting.
                try{return await Task.Run(()=>SystemInventoryPlatform.ReadDetails(cancellation),cancellation);}
                catch(OperationCanceledException){return null;}
                catch(SystemException){return new List<InventoryRow>{new InventoryRow("Windows","WMI","Donanım ayrıntıları okunamadı.")};}
            }
            async Task Refresh(){
                if(busy||closing)return;
                busy=true;reload.IsEnabled=false;save.IsEnabled=false;status.Text="Sistem bilgileri okunuyor…";
                try{
                    var basic=await Task.Run(()=>SystemInventoryPlatform.Read(cancellation),cancellation);
                    if(closing)return;
                    Display(basic);
                    if(detail==null||detail.IsCompleted)detail=ReadDetail();
                    if(await Task.WhenAny(detail,Task.Delay(TimeSpan.FromSeconds(7),cancellation))!=detail){
                        if(closing)return;
                        basic.Add(new InventoryRow("Windows","WMI","Ayrıntı sorgusu zaman aşımına uğradı."));
                        Display(basic);
                        status.Warn("Bazı donanım ayrıntıları zamanında okunamadı. Temel bilgiler kullanılabilir.");
                    }else{
                        if(closing)return;
                        var extra=await detail;
                        if(extra!=null)basic.AddRange(extra);
                        Display(basic);
                        status.Text=snapshot.Count+" bilgi · "+captured.ToString("HH:mm:ss");
                    }
                }catch(OperationCanceledException){}
                catch(SystemException){
                    if(!closing)status.Error("Sistem bilgileri okunamadı. Önceki liste varsa korunur.");
                }finally{
                    busy=false;
                    if(!closing){reload.IsEnabled=true;save.IsEnabled=snapshot?.Count>0;}
                }
            }

            reload=Add(actions,"Yenile",async(s,e)=>await Refresh());reload.Tag="primary";
            save=Add(actions,"Metin raporunu kaydet…",async(s,e)=>{
                if(snapshot==null||busy)return;
                var report=InventoryReport.Text(snapshot,captured);
                try{
                    var dialog=new Microsoft.Win32.SaveFileDialog{Title="Sistem envanterini kaydet",
                        Filter="Metin dosyası (*.txt)|*.txt",DefaultExt=".txt",AddExtension=true,
                        OverwritePrompt=true,FileName="PC-Manager-Sistem-Envanteri.txt"};
                    if(dialog.ShowDialog(this)!=true)return;
                    save.IsEnabled=false;reload.IsEnabled=false;busy=true;
                    await Task.Run(()=>File.WriteAllText(dialog.FileName,report,new UTF8Encoding(true)));
                    if(!closing)status.Success("Sistem raporu kaydedildi.");
                }catch(SystemException){
                    if(!closing)status.Error("Rapor kaydedilemedi. Yazılabilir bir klasör seç.");
                }finally{
                    busy=false;
                    if(!closing){save.IsEnabled=true;reload.IsEnabled=true;}
                }
            });
            save.IsEnabled=false;
            panel.Loaded+=async(s,e)=>{if(!started){started=true;await Refresh();}};
            Closed+=(s,e)=>{life.Cancel();life.Dispose();};
            DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);panel.Children.Add(grid);
            return panel;
        }
    }
}
