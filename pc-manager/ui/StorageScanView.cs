using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;

namespace PCManager {
    sealed partial class Screen {
        Func<Task> storageScanRun;
        UIElement BuildStorageScan(){
            var panel=new DockPanel{Margin=new Thickness(14)};
            var header=new StackPanel();
            var path=new TextBox();
            Field(header,"İncelenecek yerel klasör",path);
            AutomationProperties.SetName(path,"İncelenecek yerel klasör");
            header.Children.Add(Note("Boyutlar dosyaların bildirilen boyutudur; diskte ayrılan alan değildir. Bağlantılar izlenmez."));
            var controls=Buttons();header.Children.Add(controls);
            var status=new InlineNotice();header.Children.Add(status);
            var totals=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};header.Children.Add(totals);
            var actions=Buttons();actions.Margin=new Thickness(0,0,0,2);header.Children.Add(actions);
            var actionStatus=new InlineNotice();header.Children.Add(actionStatus);
            var categories=new TabControl();
            var folders=StorageScanTable("Doğrudan alt klasör");
            var files=StorageScanTable("Göreli dosya yolu");
            AutomationProperties.SetName(categories,"Klasör boyutu sonuçları");
            AutomationProperties.SetName(folders,"Klasör boyutu alt klasörler");
            AutomationProperties.SetName(files,"Klasör boyutu en büyük dosyalar");
            categories.Items.Add(new TabItem{Header="Alt klasörler",Content=folders});
            categories.Items.Add(new TabItem{Header="En büyük dosyalar",Content=files});
            DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);panel.Children.Add(categories);

            CancellationTokenSource active=null;
            Button browse=null,scan=null,stop=null,open=null,copy=null,delete=null;
            StorageScanEngine.Result committed=null;
            string scannedInput=null;
            DataGrid CurrentTable()=>categories.SelectedIndex==1?files:folders;
            StorageScanRow Selected()=>CurrentTable().SelectedItem as StorageScanRow;
            void ResetResults(){
                committed=null;scannedInput=null;folders.ItemsSource=files.ItemsSource=null;totals.Text="";
            }
            void Controls(){
                if(browse==null||scan==null||stop==null||open==null||copy==null||delete==null)return;
                bool running=active!=null;
                browse.IsEnabled=path.IsEnabled=!running;
                scan.IsEnabled=!running&&!string.IsNullOrWhiteSpace(path.Text);
                stop.IsEnabled=running&&!active.IsCancellationRequested;
                var selected=Selected();
                bool canManage=!running&&committed!=null&&scannedInput==path.Text&&selected!=null;
                open.IsEnabled=copy.IsEnabled=delete.IsEnabled=canManage;
            }
            async Task Run(){
                if(closing||active!=null||string.IsNullOrWhiteSpace(path.Text))return;
                string entered=path.Text;
                string input=entered.Trim().Trim('"');
                ResetResults();
                var source=active=new CancellationTokenSource();
                var token=source.Token;
                Controls();status.ToolTip=null;status.Text="Klasör taranıyor…";
                try{
                    var result=await Task.Run(()=>{
                        if(!Path.IsPathRooted(input)||input.StartsWith(@"\\",StringComparison.Ordinal))
                            throw new IOException("Tam bir yerel klasör yolu seç (ör. C:\\Belgeler).");
                        string full=Path.GetFullPath(input);
                        string root=Path.GetPathRoot(full);
                        if(root==null||root.Length!=3||root[1]!=':'||root[2]!='\\')
                            throw new IOException("Tam bir yerel sürücü yolu seç.");
                        if(input.Length<3||input[1]!=':'||input[2]!='\\'&&input[2]!='/')
                            throw new IOException("Klasör yolu sürücü harfiyle başlamalı (ör. C:\\Belgeler).");
                        var type=new DriveInfo(root).DriveType;
                        if(type!=DriveType.Fixed&&type!=DriveType.Removable)
                            throw new IOException("Bu tarama yalnız yerel sabit veya çıkarılabilir sürücülerde çalışır.");
                        return StorageScanEngine.Read(full,token);
                    },token);
                    if(closing||entered!=path.Text)return;
                    committed=result;scannedInput=entered;
                    folders.ItemsSource=result.TopFolders;files.ItemsSource=result.TopFiles;
                    totals.Text="Bu tarama: "+input+" · "+StorageScanRow.Size(result.Total)+" · "+
                        result.Files.ToString("N0",CultureInfo.CurrentCulture)+" dosya · "+result.Folders.ToString("N0",CultureInfo.CurrentCulture)+" klasör";
                    string suffix="";
                    if(result.SkippedLinks>0)suffix+=" · "+result.SkippedLinks+" bağlantı atlandı";
                    if(result.SkippedDepth>0)suffix+=" · "+result.SkippedDepth+" derin klasör atlandı";
                    if(result.Errors>0)suffix+=" · "+result.Errors+" giriş okunamadı";
                    status.ToolTip=result.ErrorExamples.Count==0?null:"Okunamayan örnek yollar:\n"+string.Join("\n",result.ErrorExamples);
                    string prefix=result.Stop==StorageScanEngine.StopReason.Cancelled?"Tarama durduruldu. Kısmi sonuç":
                        result.Stop==StorageScanEngine.StopReason.EntryLimit?"250.000 giriş sınırına ulaşıldı. Kısmi sonuç":
                        result.Stop==StorageScanEngine.StopReason.TimeLimit?"Süre sınırına ulaşıldı. Kısmi sonuç":
                        result.Errors>0||result.SkippedDepth>0?"Tarama tamamlandı, bazı girişler dahil edilemedi":"Tarama tamamlandı";
                    if(result.Stop!=StorageScanEngine.StopReason.Finished||result.Errors>0||result.SkippedDepth>0)status.Warn(prefix+suffix+".");
                    else status.Text=prefix+suffix+".";
                }catch(OperationCanceledException){if(!closing)status.Text="Tarama durduruldu.";}
                catch(Exception ex) when(ex is ArgumentException||ex is IOException||ex is UnauthorizedAccessException||
                    ex is NotSupportedException||ex is System.Security.SecurityException){
                    if(!closing)status.Error("Klasör taranamadı: "+ex.Message);
                }finally{
                    active=null;source.Dispose();
                    if(!closing)Controls();
                }
            }
            async Task Manage(string action){
                var chosen=Selected();
                var result=committed;
                string entered=scannedInput;
                if(closing||active!=null||result==null||chosen==null||entered!=path.Text)return;
                bool mayNeedTree=action!="open";
                bool refresh=false;
                var work=active=new CancellationTokenSource();
                var token=work.Token;
                Controls();actionStatus.Text="Seçili öğe denetleniyor…";
                try{
                    string full=await Task.Run(()=>StorageScanSelection.Check(result,chosen,false,token),token);
                    token.ThrowIfCancellationRequested();
                    if(closing||entered!=path.Text)return;
                    if(action=="delete"){
                        string prompt="Seçili "+(chosen.IsDirectory?"klasör (içeriğiyle birlikte)":"dosya")+" silinsin mi?\n\n"+full+
                            "\n\nWindows önce Geri Dönüşüm Kutusu’nu kullanır. Kalıcı silme gerekiyorsa Windows’un ayrı uyarısını görürsün.";
                        if(MessageBox.Show(this,prompt,"Silme işlemini onayla",MessageBoxButton.YesNo,MessageBoxImage.Warning,
                            MessageBoxResult.No)!=MessageBoxResult.Yes){
                            actionStatus.Text="Silme iptal edildi.";return;
                        }
                    }else if(action=="open"&&!chosen.IsDirectory&&StorageScanExecutable(full)){
                        if(MessageBox.Show(this,"Bu dosyayı açmak bir program veya komut çalıştırabilir. Yalnız dosyaya güveniyorsan devam et.\n\n"+full,
                            "Dosyayı aç",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes){
                            actionStatus.Text="Açma iptal edildi.";return;
                        }
                    }
                    full=await Task.Run(()=>StorageScanSelection.Check(result,chosen,mayNeedTree,token),token);
                    token.ThrowIfCancellationRequested();
                    if(closing||entered!=path.Text)return;
                    if(action=="open"){StorageScanShell.Open(full);actionStatus.Text="Seçili öğe Windows’a gönderildi.";}
                    else if(action=="copy"){
                        StorageScanShell.Copy(full);
                        actionStatus.Success("Seçili öğe kopyalandı. Dosya Gezgini’nde hedef klasöre gidip Ctrl+V’ye bas.");
                    }else{
                        refresh=true;
                        bool completed=StorageScanShell.Recycle(new WindowInteropHelper(this).Handle,full);
                        if(completed)actionStatus.Success("Windows silme işlemini tamamladı.");
                        else actionStatus.Text="Windows silme işlemi iptal edildi.";
                    }
                }catch(OperationCanceledException){if(!closing)actionStatus.Text="İşlem durduruldu.";}
                catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException||
                    ex is NotSupportedException||ex is Win32Exception||ex is ExternalException||ex is InvalidOperationException||
                    ex is System.Security.SecurityException){
                    if(!closing)actionStatus.Error("İşlem yapılamadı: "+ex.Message);
                }finally{
                    active=null;work.Dispose();if(!closing)Controls();
                }
                if(refresh&&!closing&&entered==path.Text)await Run();
            }
            open=Add(actions,"Aç",async(s,e)=>await Manage("open"));
            copy=Add(actions,"Kopyala",async(s,e)=>await Manage("copy"));
            delete=Add(actions,"Sil…",async(s,e)=>await Manage("delete"));
            AutomationProperties.SetName(open,"Seçili öğeyi aç");
            AutomationProperties.SetName(copy,"Seçili öğeyi kopyala");
            AutomationProperties.SetName(delete,"Seçili öğeyi sil");
            open.ToolTip="Seçili dosyayı varsayılan Windows uygulamasında veya klasörü Dosya Gezgini’nde aç.";
            copy.ToolTip="Seçili öğeyi Dosya Gezgini’ne yapıştırmak için panoya kopyala.";
            delete.ToolTip="Seçili öğeyi silmeden önce tam yolunu gösterip onay ister.";
            folders.SelectionChanged+=(s,e)=>Controls();
            files.SelectionChanged+=(s,e)=>Controls();
            categories.SelectionChanged+=(s,e)=>{if(e.Source==categories)Controls();};
            browse=Add(controls,"Klasör seç…",(s,e)=>{
                try{
                    string selected=ComparisonFolderPicker.Pick(this,"Boyutunu incelemek istediğin klasörü seç",path.Text);
                    if(!string.IsNullOrEmpty(selected))path.Text=selected;
                }catch(SystemException){status.Error("Klasör seçici açılamadı. Klasör yolunu elle girebilirsin.");}
            });
            storageScanRun=Run;
            scan=Add(controls,"Tara",async(s,e)=>{actionStatus.Text="";await storageScanRun();});scan.Tag="primary";
            stop=Add(controls,"Durdur",(s,e)=>{active?.Cancel();Controls();});
            path.TextChanged+=(s,e)=>{
                ResetResults();actionStatus.Text="";status.Text="";status.ToolTip=null;Controls();
            };
            Closed+=(s,e)=>active?.Cancel();
            Controls();
            return panel;
        }
        static bool StorageScanExecutable(string path){
            string extension=Path.GetExtension(path).ToLowerInvariant();
            switch(extension){
                case ".exe": case ".com": case ".bat": case ".cmd": case ".ps1": case ".lnk": case ".url":
                case ".vbs": case ".vbe": case ".js": case ".jse": case ".wsf": case ".wsh": case ".scr":
                case ".msi": case ".msp": case ".cpl": case ".hta": case ".reg": case ".msc": case ".pif":
                case ".appref-ms": case ".application": case ".dll": return true;
                default: return false;
            }
        }
        static DataGrid StorageScanTable(string label){
            var table=Table(new[]{label+"|RelativePath","Boyut|DisplaySize"});
            table.SelectionMode=DataGridSelectionMode.Single;
            table.SelectionUnit=DataGridSelectionUnit.FullRow;
            table.Columns[0].Width=new DataGridLength(4,DataGridLengthUnitType.Star);
            table.Columns[1].Width=new DataGridLength(1,DataGridLengthUnitType.Star);
            table.Columns[1].SortMemberPath="Bytes";
            return table;
        }
    }
}
