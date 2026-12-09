using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace PCManager {
    sealed partial class Screen {
        Func<string,Task> cableLossImport;
        Action<CableLossInput.Data> showLiveCablePlot;
        UIElement BuildCableLoss(){
            var root=new DockPanel{Margin=new Thickness(16)};
            var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
            header.Children.Add(SectionTitle("Kayıp grafiği",true));
            var toolbar=Buttons();header.Children.Add(toolbar);
            var status=new InlineNotice();header.Children.Add(status);
            var range=new RfFrequencyRange();header.Children.Add(range);
            var targetStatus=new InlineNotice();header.Children.Add(targetStatus);
            var chart=new CableLossChart{Margin=new Thickness(0,0,0,8)};
            var analysis=new Expander{Header="İncele ve dışa aktar",Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,5)};
            var analysisContent=new StackPanel{Margin=new Thickness(10,0,0,0)};
            analysis.Content=analysisContent;header.Children.Add(analysis);
            analysisContent.Children.Add(Note("Özet ve CSV, frekans filtresindeki noktaları kapsar. Grafik yakınlaştırması tabloyu değiştirmez."));
            var stats=Note("");analysisContent.Children.Add(stats);
            AutomationProperties.SetName(stats,"Kayıp grafiği özeti");
            var analysisButtons=Buttons();analysisContent.Children.Add(analysisButtons);
            var analysisStatus=new InlineNotice();analysisContent.Children.Add(analysisStatus);
            var navigation=new DockPanel{LastChildFill=true};header.Children.Add(navigation);
            var zoom=new PlotZoomBar(chart.Viewport);
            DockPanel.SetDock(zoom,Dock.Left);navigation.Children.Add(zoom);
            var expand=PlotFullscreen.Entry(this,"Kablo kaybı grafiği",new[]{chart},zoom.Actions);
            DockPanel.SetDock(expand,Dock.Left);navigation.Children.Add(expand);
            var selected=new TextBlock{Margin=new Thickness(9,0,0,6),VerticalAlignment=VerticalAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis};
            navigation.Children.Add(selected);
            var table=Table(new[]{"Ölçüm|Measurement","Frekans (MHz)|Mhz","Kayıp (dB)|Db"});
            table.CanUserSortColumns=false;
            AutomationProperties.SetName(table,"Kablo kaybı ölçüm tablosu");
            VirtualizingPanel.SetIsVirtualizing(table,true);
            VirtualizingPanel.SetVirtualizationMode(table,VirtualizationMode.Recycling);
            var body=new Grid();
            body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1.55,GridUnitType.Star)});
            body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            body.Children.Add(chart);Grid.SetRow(table,1);body.Children.Add(table);root.Children.Add(body);
            theme.SelectionChanged+=(s,e)=>Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,new Action(chart.Restyle));
            CableLossInput.Data loadedFile=null;
            var shown=Array.Empty<CableLossReader.Point>();
            string loadedName=null;
            CancellationTokenSource reading=null,writing=null;
            Closed+=(s,e)=>{reading?.Cancel();writing?.Cancel();};

            var open=Add(toolbar,"Ölçüm dosyası aç…",async(s,e)=>{
                if(reading!=null)return;
                try{
                    var dialog=new Microsoft.Win32.OpenFileDialog{Title="Kablo ölçüm dosyasını seç",
                        Filter="Ölçüm dosyaları (*.xml; *.s1p; *.s2p)|*.xml;*.s1p;*.s2p|Kablo kaybı XML (*.xml)|*.xml|Touchstone (*.s1p; *.s2p)|*.s1p;*.s2p",
                        CheckFileExists=true};
                    if(dialog.ShowDialog(this)==true)await cableLossImport(dialog.FileName);
                }catch(System.Runtime.InteropServices.COMException){status.Error("Dosya seçici açılamadı.");}
            });
            open.Tag="primary";
            var direction=new ComboBox{MinWidth=116,Margin=new Thickness(0,0,6,6),Visibility=Visibility.Collapsed};
            AutomationProperties.SetName(direction,"İletim yönü");
            direction.Items.Add("S21 · 1 → 2");
            direction.Items.Add("S12 · 2 → 1");
            direction.SelectedIndex=0;
            toolbar.Children.Add(direction);
            bool settingDirection=false;
            var input=new TextBox{Width=105,MaxLength=24,IsEnabled=false,Margin=new Thickness(6,0,6,6)};
            AutomationProperties.SetName(input,"Kablo kaybı için frekans (MHz)");
            input.ToolTip="MHz olarak yazıp Enter’a bas.";
            toolbar.Children.Add(new TextBlock{Text="Frekans (MHz)",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,6)});
            toolbar.Children.Add(input);
            void Pick(int index){
                if(index<0||index>=shown.Length)return;
                table.SelectedIndex=index;table.ScrollIntoView(shown[index]);chart.Select(index);
            }
            (int MinIndex,int MaxIndex,int FiniteCount,double Mean,double Spread) report=(-1,-1,0,double.NaN,double.NaN);
            var jumpMin=Add(analysisButtons,"En düşüğe git",(s,e)=>Pick(report.MinIndex));
            var jumpMax=Add(analysisButtons,"En yükseğe git",(s,e)=>Pick(report.MaxIndex));
            Button csv=null;
            csv=Add(analysisButtons,"Aralığı CSV olarak kaydet…",async(s,e)=>{
                if(writing!=null||shown.Length==0)return;
                var rows=shown;string column=table.Columns[2].Header as string;
                var dialog=new Microsoft.Win32.SaveFileDialog{Title="Kayıp grafiğini CSV olarak kaydet",Filter="CSV (*.csv)|*.csv",
                    DefaultExt=".csv",AddExtension=true,OverwritePrompt=true,FileName="Kayıp grafiği.csv"};
                try{if(dialog.ShowDialog(this)!=true)return;}
                catch(SystemException){analysisStatus.Error("Kaydetme penceresi açılamadı.");return;}
                string path=dialog.FileName;bool replace=File.Exists(path);
                var save=writing=new CancellationTokenSource();
                csvBusy(true);
                analysisStatus.Text="CSV kaydediliyor…";
                try{
                    await graphWork.Run(()=>{CablePlotAnalysis.SaveCsv(path,rows,column,replace,save.Token);return true;},save.Token);
                    if(!closing)analysisStatus.Success("CSV kaydedildi: "+Path.GetFileName(path));
                }catch(OperationCanceledException){}
                catch(Exception ex) when(CableLossArchive.StorageError(ex)||ex is ArgumentException||ex is NotSupportedException){
                    if(!closing)analysisStatus.Error("CSV kaydedilemedi. Farklı bir dosya adı veya yazılabilir klasör seç.");
                }finally{
                    writing=null;save.Dispose();
                    if(!closing)csvBusy(false);
                }
            });
            void csvBusy(bool busy){csv.IsEnabled=!busy&&shown.Length>0;}
            var go=Add(toolbar,"En yakın ölçüme git",(s,e)=>{
                if(shown.Length==0)return;
                targetStatus.Text="";
                if(!CableLossReader.TryNumber(input.Text,out var value)||value<0){
                    targetStatus.FieldError(input,"MHz cinsinden sıfır veya pozitif bir frekans yaz.");return;
                }
                Pick(CableLossReader.Nearest(shown,value));
            });
            go.IsEnabled=false;
            input.KeyDown+=(s,e)=>{
                if(e.Key==Key.Enter&&go.IsEnabled){e.Handled=true;go.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
            };
            table.SelectionChanged+=(s,e)=>{
                chart.Select(table.SelectedIndex);
                var row=table.SelectedItem as CableLossReader.Point;
                selected.Text=row==null?"":row.Mhz+" MHz · "+row.Db+" dB";
            };
            chart.Picked+=Pick;
            void Show(CableLossInput.Series series,CableLossReader.Point previous=null){
                range.Slice(series.Points.Length,i=>series.Points[i].Frequency,out int first,out int length);
                if(length==series.Points.Length)shown=series.Points;
                else{
                    shown=new CableLossReader.Point[length];
                    Array.Copy(series.Points,first,shown,0,length);
                }
                table.Columns[2].Header=series.Column;
                table.ItemsSource=shown;chart.Set(shown,series.Heading);
                chart.Visibility=length==0?Visibility.Hidden:Visibility.Visible;
                var summary=loadedName+" · "+series.Detail+" · "+length.ToString("N0",CableLossReader.Turkish)+" ölçüm";
                report=CablePlotAnalysis.Summarize(shown);
                int nonFinite=shown.Length-report.FiniteCount;
                analysis.Visibility=Visibility.Visible;
                jumpMin.IsEnabled=jumpMax.IsEnabled=report.FiniteCount>0;
                csvBusy(writing!=null);
                string Format(double value)=>value.ToString("G8",CableLossReader.Turkish);
                string Sample(int rowIndex)=>Format(shown[rowIndex].Loss)+" dB @ "+shown[rowIndex].Mhz+" MHz";
                stats.Text=report.FiniteCount==0?(length==0?"Aralıkta ölçüm yok.":"Özet için sonlu dB değeri yok."):
                    "En düşük: "+Sample(report.MinIndex)+"  ·  En yüksek: "+Sample(report.MaxIndex)+
                    "\nOrtalama (dB): "+Format(report.Mean)+"  ·  Değişim: "+Format(report.Spread)+" dB"+
                    (nonFinite>0?"  ·  Sonlu olmayan "+nonFinite+" değer özet dışında.":"");
                if(series.Unmatched>0)status.Warn(summary+" · "+series.Unmatched+" eksik çift çizilmedi.");
                else if(nonFinite>0)status.Warn(summary+" · "+nonFinite+" sonsuz dB değeri yalnız tabloda gösteriliyor.");
                else status.Text=summary;
                range.ReportCount(length,series.Points.Length);
                targetStatus.Text="";
                go.IsEnabled=input.IsEnabled=length>0;
                if(length==0){input.Text="";return;}
                int index=previous==null?0:Array.IndexOf(shown,previous);
                if(index<0)index=CableLossReader.Nearest(shown,previous.Frequency);
                input.Text=shown[index].Mhz;
                Pick(index);
            }
            CableLossInput.Series Current()=>direction.SelectedIndex==1&&loadedFile.Reverse!=null?loadedFile.Reverse:loadedFile.First;
            range.Changed+=()=>{
                if(loadedFile!=null)Show(Current(),table.SelectedItem as CableLossReader.Point);
            };
            direction.SelectionChanged+=(s,e)=>{
                if(!settingDirection&&loadedFile?.Reverse!=null)
                    Show(Current(),table.SelectedItem as CableLossReader.Point);
            };
            showLiveCablePlot=live=>{
                // A live result should not be overwritten by a file read already in flight.
                reading?.Cancel();
                loadedFile=live;loadedName="Canlı kablo ölçümü";range.Reset();
                settingDirection=true;direction.SelectedIndex=0;direction.Visibility=Visibility.Collapsed;settingDirection=false;
                range.IsEnabled=true;Show(loadedFile.First);
            };
            cableLossImport=async path=>{
                if(closing||reading!=null)return;
                SelectMeasurementPlot(true);
                var active=reading=new CancellationTokenSource();
                open.IsEnabled=direction.IsEnabled=range.IsEnabled=false;status.Text="Ölçüm dosyası okunuyor…";
                try{
                    var loaded=await graphWork.Run(()=>CableLossInput.Read(path,active.Token),active.Token);
                    if(closing||active.IsCancellationRequested)return;
                    loadedFile=loaded;loadedName=Path.GetFileName(path);range.Reset();
                    settingDirection=true;
                    direction.SelectedIndex=0;
                    direction.Visibility=loaded.Reverse==null?Visibility.Collapsed:Visibility.Visible;
                    settingDirection=false;
                    Show(loaded.First);
                }catch(OperationCanceledException){}
                catch(InvalidDataException e){if(!closing&&!active.IsCancellationRequested)status.Error(e.Message);}
                catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){
                    if(!closing&&!active.IsCancellationRequested)status.Error("Ölçüm dosyası okunamadı. Dosyanın konumunu ve erişim iznini kontrol et.");
                }finally{
                    reading=null;active.Dispose();
                    if(!closing){open.IsEnabled=direction.IsEnabled=true;range.IsEnabled=loadedFile!=null;}
                }
            };
            status.Text="XML kablo kaybı, S21/S12 iletim veya S11 yansıma grafiği açabilirsin.";
            return root;
        }
    }
}
