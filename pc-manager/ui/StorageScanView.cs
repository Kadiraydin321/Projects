using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        UIElement BuildStorageScan(){
            var panel=new DockPanel{Margin=new Thickness(14)};
            var header=new StackPanel();
            var path=new TextBox();
            Field(header,"İncelenecek yerel klasör",path);
            header.Children.Add(Note("Dosya boyutlarını toplar; hiçbir dosyayı açmaz, silmez veya taşımaz. Bağlantılar izlenmez. Sonuçlar diskte ayrılan alanı değil, dosyaların bildirilen boyutunu gösterir."));
            var controls=Buttons();header.Children.Add(controls);
            var status=new InlineNotice();header.Children.Add(status);
            var totals=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};header.Children.Add(totals);
            var categories=new TabControl();
            var folders=StorageScanTable("Doğrudan alt klasör");
            var files=StorageScanTable("Göreli dosya yolu");
            categories.Items.Add(new TabItem{Header="Alt klasörler",Content=folders});
            categories.Items.Add(new TabItem{Header="En büyük dosyalar",Content=files});
            DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);panel.Children.Add(categories);

            CancellationTokenSource active=null;
            Button browse=null,scan=null,stop=null;
            void Controls(){
                bool running=active!=null;
                browse.IsEnabled=path.IsEnabled=!running;
                scan.IsEnabled=!running&&!string.IsNullOrWhiteSpace(path.Text);
                stop.IsEnabled=running&&!active.IsCancellationRequested;
            }
            async Task Run(){
                if(closing||active!=null||string.IsNullOrWhiteSpace(path.Text))return;
                string input=path.Text.Trim().Trim('"');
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
                    if(closing)return;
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
            browse=Add(controls,"Klasör seç…",(s,e)=>{
                try{
                    string selected=ComparisonFolderPicker.Pick(this,"Boyutunu incelemek istediğin klasörü seç",path.Text);
                    if(!string.IsNullOrEmpty(selected))path.Text=selected;
                }catch(SystemException){status.Error("Klasör seçici açılamadı. Klasör yolunu elle girebilirsin.");}
            });
            scan=Add(controls,"Tara",async(s,e)=>await Run());scan.Tag="primary";
            stop=Add(controls,"Durdur",(s,e)=>{active?.Cancel();status.Text="Tarama durduruluyor…";Controls();});
            path.TextChanged+=(s,e)=>{Controls();status.ToolTip=null;};
            Closed+=(s,e)=>active?.Cancel();
            Controls();
            return panel;
        }
        static DataGrid StorageScanTable(string label){
            var table=Table(new[]{label+"|RelativePath","Boyut|DisplaySize"});
            table.Columns[0].Width=new DataGridLength(4,DataGridLengthUnitType.Star);
            table.Columns[1].Width=new DataGridLength(1,DataGridLengthUnitType.Star);
            table.Columns[1].SortMemberPath="Bytes";
            return table;
        }
    }
}
