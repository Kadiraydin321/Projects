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
            top.Children.Add(Note("Donanım, Windows, ağ bağdaştırıcıları ve masaüstü uygulamaları. Rapor yerel olarak kaydedilir; seri numarası, kullanıcı hesabı, IP/MAC adresi ve lisans anahtarı okunmaz."));
            var actions=Buttons();top.Children.Add(actions);
            var filters=new WrapPanel{Margin=new Thickness(0,4,0,4)};
            const string everything="Tüm bölümler";
            var category=new ComboBox{MinWidth=164,ItemsSource=new[]{everything}.Concat(InventoryReport.SectionNames),SelectedIndex=0,
                Margin=new Thickness(0,0,8,4)};
            var search=new TextBox{Width=180,MaxLength=120,ToolTip="Bilgi, değer veya bölüm adıyla ara",Margin=new Thickness(0,0,8,4)};
            var count=Note("");
            System.Windows.Automation.AutomationProperties.SetName(category,"Envanter bölümü");
            System.Windows.Automation.AutomationProperties.SetName(search,"Envanterde ara");
            filters.Children.Add(category);filters.Children.Add(search);filters.Children.Add(count);top.Children.Add(filters);
            var status=new InlineNotice();top.Children.Add(status);
            var grid=Table(new[]{"Bölüm|Category","Bilgi|Item","Değer|Value"});
            grid.Columns[0].Width=new DataGridLength(1,DataGridLengthUnitType.Star);
            grid.Columns[1].Width=new DataGridLength(2,DataGridLengthUnitType.Star);
            grid.Columns[2].Width=new DataGridLength(3,DataGridLengthUnitType.Star);
            System.Windows.Automation.AutomationProperties.SetName(grid,"Windows ve donanım envanteri");

            List<InventoryRow> snapshot=null;
            DateTimeOffset captured=default(DateTimeOffset);
            bool busy=false,started=false,reading=false;
            int detailGeneration=0;
            Task<List<InventoryRow>> detail=null;
            var arrived=new List<InventoryRow>();
            List<InventoryRow> basicRows=null;
            var life=new CancellationTokenSource();
            var cancellation=life.Token;
            Button reload=null,save=null;
            void ApplyFilter(){
                var chosen=category.SelectedIndex>0?(string)category.SelectedItem:null;
                if(snapshot==null)return;
                var visible=snapshot.Where(row=>InventoryReport.Matches(row,chosen,search.Text)).ToList();
                grid.ItemsSource=visible;
                count.Text=visible.Count+" / "+snapshot.Count+" bilgi";
            }
            category.SelectionChanged+=(s,e)=>ApplyFilter();
            search.TextChanged+=(s,e)=>ApplyFilter();
            void Display(IEnumerable<InventoryRow> rows){
                snapshot=InventoryReport.Order(rows).ToList();ApplyFilter();captured=DateTimeOffset.Now;
            }
            async Task<List<InventoryRow>> ReadDetail(IProgress<List<InventoryRow>> progress){
                try{return await SystemInventoryPlatform.ReadDetails(cancellation,progress);}
                catch(OperationCanceledException){return null;}
                catch(SystemException){
                    return arrived.Concat(new[]{new InventoryRow("Windows","WMI","Bazı donanım ayrıntıları okunamadı.")}).ToList();
                }
            }
            async Task Refresh(){
                if(busy||closing)return;
                busy=reading=true;reload.IsEnabled=false;save.IsEnabled=false;status.Text="Sistem bilgileri okunuyor…";
                try{
                    var basic=await Task.Run(()=>SystemInventoryPlatform.Read(cancellation),cancellation);
                    if(closing)return;
                    basicRows=basic;
                    if(detail==null||detail.IsCompleted){
                        arrived.Clear();
                        int generation=++detailGeneration;
                        detail=ReadDetail(new Progress<List<InventoryRow>>(chunk=>{
                            if(closing||generation!=detailGeneration)return;
                            arrived.AddRange(chunk);
                            if(reading&&basicRows!=null)Display(basicRows.Concat(arrived));
                        }));
                    }
                    Display(basic.Concat(arrived));
                    if(await Task.WhenAny(detail,Task.Delay(TimeSpan.FromSeconds(7),cancellation))!=detail){
                        if(closing)return;
                        Display(basic.Concat(arrived));
                        status.Warn("Bazı ayrıntılar zamanında gelmedi. Okunabilen bilgiler gösteriliyor.");
                    }else{
                        if(closing)return;
                        Display(basic.Concat((IEnumerable<InventoryRow>)await detail??arrived));
                        status.Text="Son kontrol: "+captured.ToString("HH:mm:ss");
                    }
                }catch(OperationCanceledException){}
                catch(SystemException){
                    if(!closing)status.Error("Sistem bilgileri okunamadı. Önceki liste varsa korunur.");
                }finally{
                    busy=reading=false;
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
                    save.ToolTip="Arama filtresinden bağımsız olarak güncel envanterin tamamını kaydeder. Paylaşmadan önce raporu gözden geçir.";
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
            save.ToolTip="Arama filtresinden bağımsız olarak güncel envanterin tamamını kaydeder. Paylaşmadan önce raporu gözden geçir.";
            save.IsEnabled=false;
            panel.Loaded+=async(s,e)=>{if(!started){started=true;await Refresh();}};
            Closed+=(s,e)=>{life.Cancel();life.Dispose();};
            DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);panel.Children.Add(grid);
            return panel;
        }
    }
}
