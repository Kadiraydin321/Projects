using System;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Parameter=PCManager.TouchstoneReader.Parameter;

namespace PCManager {
    sealed partial class Screen {
        Func<string,Task> touchstoneImport;
        sealed class TouchstoneGridRow : INotifyPropertyChanged {
            internal TouchstoneReader.Point Point;
            internal Parameter Parameter;
            TouchstoneReader.Value Value=>Point.At(Parameter);
            public string Frequency=>TouchstoneNumber(Point.Hz/1e6);
            public string Magnitude=>TouchstoneNumber(Value.Db);
            public string Phase=>TouchstoneNumber(Value.Phase);
            public string ReturnLoss=>TouchstoneReader.Reflection(Parameter)?TouchstoneNumber(Value.ReturnLoss):"—";
            public string Vswr=>TouchstoneReader.Reflection(Parameter)?TouchstoneNumber(Value.Vswr):"—";
            public event PropertyChangedEventHandler PropertyChanged;
            internal void Select(Parameter value){
                if(Parameter==value)return;
                Parameter=value;
                PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(""));
            }
        }
        static readonly CultureInfo TouchstoneCulture=CultureInfo.GetCultureInfo("tr-TR");
        static string TouchstoneNumber(double value)=>double.IsNaN(value)?"—":
            double.IsPositiveInfinity(value)?"∞":double.IsNegativeInfinity(value)?"−∞":
            (value==0?0:value).ToString("G12",TouchstoneCulture);
        UIElement BuildTouchstone(){
            var root=new DockPanel{Margin=new Thickness(16)};
            var header=new StackPanel();
            DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
            header.Children.Add(SectionTitle("S-parametreleri",true));
            header.Children.Add(Note("Touchstone 1.x: .s1p (tek port), .s2p (iki port). VSWR ve geri dönüş kaybı yalnızca S11/S22 için gösterilir."));
            var toolbar=Buttons();header.Children.Add(toolbar);
            var status=new InlineNotice();header.Children.Add(status);
            var summary=Note("");header.Children.Add(summary);
            var jumpPanel=Buttons();header.Children.Add(jumpPanel);
            var frequency=new TextBox{MinWidth=135,MaxLength=48,VerticalContentAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(frequency,"Aranacak frekans (MHz)");
            jumpPanel.Children.Add(new TextBlock{Text="Frekans (MHz)",Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center});
            jumpPanel.Children.Add(frequency);
            var parameterPicker=new ComboBox{MinWidth=85,Margin=new Thickness(6,0,6,0)};
            var metric=new ComboBox{MinWidth=112,Margin=new Thickness(0,0,6,0)};
            AutomationProperties.SetName(parameterPicker,"S parametresi");
            AutomationProperties.SetName(metric,"Grafik ölçüsü");
            parameterPicker.ItemsSource=new[]{Parameter.S11};parameterPicker.SelectedIndex=0;
            metric.ItemsSource=new[]{"Büyüklük (dB)","Faz (°)"};metric.SelectedIndex=0;
            parameterPicker.IsEnabled=metric.IsEnabled=false;
            jumpPanel.Children.Add(parameterPicker);jumpPanel.Children.Add(metric);
            var range=new RfFrequencyRange();header.Children.Add(range);
            var targetStatus=new InlineNotice();header.Children.Add(targetStatus);
            var grid=Table(new[]{"Frekans (MHz)|Frequency","S11 (dB)|Magnitude","Faz (°)|Phase","Geri dönüş kaybı (dB)|ReturnLoss","VSWR|Vswr"});
            grid.CanUserSortColumns=false;
            VirtualizingPanel.SetIsVirtualizing(grid,true);
            VirtualizingPanel.SetVirtualizationMode(grid,VirtualizationMode.Recycling);
            var chart=new TouchstoneChart{Margin=new Thickness(0,0,0,8)};
            var zoom=new PlotZoomBar(chart.Viewport);
            toolbar.Children.Add(zoom);
            toolbar.Children.Add(PlotFullscreen.Entry(this,"Touchstone grafiği",new[]{chart},zoom.Actions));
            var body=new Grid();
            body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1.35,GridUnitType.Star)});
            body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            body.Children.Add(chart);Grid.SetRow(grid,1);body.Children.Add(grid);
            root.Children.Add(body);
            theme.SelectionChanged+=(s,e)=>Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,new Action(chart.Restyle));
            TouchstoneReader.Sweep source=null,sweep=null;
            PrnTouchstone.Plot prnSource=null;
            TouchstoneGridRow[] allRows=null,rows=null;
            CancellationTokenSource reading=null;
            Closed+=(s,e)=>reading?.Cancel();
            Parameter ActiveParameter()=>parameterPicker.SelectedItem is Parameter current?current:Parameter.S11;
            string RowText(TouchstoneGridRow row)=>row.Frequency+" MHz · "+ActiveParameter()+" "+row.Magnitude+" dB · Faz "+row.Phase+"°";
            void RefreshParameter(){
                if(source==null)return;
                var channel=ActiveParameter();
                string name=channel.ToString();
                bool hasPhase=prnSource==null||prnSource.HasPhase(channel);
                if(!hasPhase&&metric.SelectedIndex!=0)metric.SelectedIndex=0;
                metric.IsEnabled=hasPhase;grid.Columns[2].Visibility=hasPhase?Visibility.Visible:Visibility.Collapsed;
                chart.SetMetric(channel,hasPhase&&metric.SelectedIndex==1);
                grid.Columns[1].Header=name+" (dB)";
                grid.Columns[3].Visibility=grid.Columns[4].Visibility=TouchstoneReader.Reflection(channel)?Visibility.Visible:Visibility.Collapsed;
                string Label(TouchstoneReader.Point p)=>TouchstoneNumber(p.At(channel).Db)+" dB @ "+TouchstoneNumber(p.Hz/1e6)+" MHz";
                string reference=prnSource!=null?"PRN · Empedans belirtilmemiş":TouchstoneNumber(source.Ohms)+" Ω";
                if(prnSource==null&&source.Ports==2&&source.Port2Ohms!=source.Ohms)
                    reference="P1 "+reference+" / P2 "+TouchstoneNumber(source.Port2Ohms)+" Ω";
                summary.Text=sweep==null?"0 nokta · "+reference:rows.Length.ToString("N0",TouchstoneCulture)+" nokta · "+reference+" · "+
                    rows[0].Frequency+"–"+rows[rows.Length-1].Frequency+" MHz\n"+
                    "En düşük "+name+": "+Label(sweep.Lowest(channel))+"   ·   En yüksek "+name+": "+Label(sweep.Highest(channel));
                if(grid.SelectedItem is TouchstoneGridRow picked)targetStatus.Text=RowText(picked);
            }
            parameterPicker.SelectionChanged+=(s,e)=>{
                if(rows!=null){
                    var value=ActiveParameter();foreach(var row in rows)row.Select(value);
                }
                RefreshParameter();
            };
            metric.SelectionChanged+=(s,e)=>RefreshParameter();
            void SelectMeasure(int index){
                if(rows==null||index<0||index>=rows.Length)return;
                grid.SelectedIndex=index;grid.ScrollIntoView(rows[index]);
                targetStatus.Text=RowText(rows[index]);
            }
            grid.SelectionChanged+=(s,e)=>{
                chart.SetSelected(grid.SelectedIndex);
                targetStatus.Text=grid.SelectedItem is TouchstoneGridRow picked?RowText(picked):"";
            };
            chart.PointPicked+=SelectMeasure;
            var go=Add(jumpPanel,"En yakın noktaya git",(s,e)=>{
                targetStatus.Text="";
                if(sweep==null)return;
                var input=frequency.Text.Trim();
                const NumberStyles style=NumberStyles.Float;
                if(!(double.TryParse(input,style,TouchstoneCulture,out double mhz)||
                    double.TryParse(input,style,CultureInfo.InvariantCulture,out mhz))||double.IsNaN(mhz)||
                    double.IsInfinity(mhz*1e6)||mhz<0){
                    targetStatus.FieldError(frequency,"Sıfır veya pozitif bir MHz değeri gir.");return;
                }
                int index=sweep.Nearest(mhz*1e6);
                SelectMeasure(index);
            });
            go.IsEnabled=frequency.IsEnabled=false;
            frequency.KeyDown+=(s,e)=>{
                if(e.Key!=System.Windows.Input.Key.Enter||!go.IsEnabled)return;
                e.Handled=true;go.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,go));
            };
            void ShowRange(TouchstoneGridRow previous){
                if(source==null)return;
                range.Slice(allRows.Length,i=>allRows[i].Point.Hz/1e6,out int first,out int length);
                if(length==allRows.Length){
                    sweep=source;rows=allRows;
                }else{
                    rows=new TouchstoneGridRow[length];
                    Array.Copy(allRows,first,rows,0,length);
                    if(length==0)sweep=null;
                    else{
                        var points=new List<TouchstoneReader.Point>(length);
                        foreach(var row in rows)points.Add(row.Point);
                        sweep=new TouchstoneReader.Sweep(source.Ohms,source.Port2Ohms,source.Ports,source.NoiseRows,points);
                    }
                }
                var value=ActiveParameter();foreach(var row in rows)row.Select(value);
                grid.ItemsSource=rows;chart.SetSweep(sweep,length==0);
                go.IsEnabled=frequency.IsEnabled=length>0;
                frequency.Text=length==0?"":rows[0].Frequency;
                targetStatus.Text="";
                RefreshParameter();
                range.ReportCount(length,allRows.Length);
                if(previous!=null&&sweep!=null){
                    int index=Array.IndexOf(rows,previous);
                    // Don't silently turn a tracked point into a different
                    // measurement when the filter excludes it.
                    if(index>=0){frequency.Text=rows[index].Frequency;SelectMeasure(index);}
                }
            }
            range.Changed+=()=>ShowRange(grid.SelectedItem as TouchstoneGridRow);
            void InstallSweep(TouchstoneReader.Sweep parsed,TouchstoneGridRow[] table,PrnTouchstone.Plot prn=null){
                source=parsed;allRows=table;prnSource=prn;sweep=null;rows=null;
                range.Reset();
                var parameters=prn?.Parameters??(source.Ports==2?new[]{Parameter.S11,Parameter.S21,Parameter.S12,Parameter.S22}:new[]{Parameter.S11});
                parameterPicker.ItemsSource=parameters;
                parameterPicker.SelectedIndex=0;parameterPicker.IsEnabled=parameters.Length>1;
                ShowRange(null);
            }
            async Task OpenPrn(string path){
                var dialog=new PrnConvertDialog(this,true,path);
                dialog.ShowDialog();
                var result=dialog.PlotResult;
                if(closing||result==null)return;
                reading=new CancellationTokenSource();
                var token=reading.Token;
                try{
                    var table=await graphWork.Run(()=>{
                        var points=result.Sweep.Points;
                        var data=new TouchstoneGridRow[points.Count];
                        for(int i=0;i<data.Length;i++){
                            if((i&1023)==0)token.ThrowIfCancellationRequested();
                            data[i]=new TouchstoneGridRow{Point=points[i]};
                        }
                        return data;
                    },token);
                    if(closing)return;
                    InstallSweep(result.Sweep,table,result);
                    range.IsEnabled=true;status.Success(dialog.InputName+" doğrudan çizildi.");
                }catch(OperationCanceledException){}
                finally{reading.Dispose();reading=null;}
            }
            Button open=null;
            open=Add(toolbar,"S-parametre dosyası aç…",async(s,e)=>{
                if(reading!=null)return;
                try{
                    var dialog=new Microsoft.Win32.OpenFileDialog{Filter="Ölçüm dosyaları (*.s1p;*.s2p;*.prn)|*.s1p;*.s2p;*.prn|Touchstone (*.s1p;*.s2p)|*.s1p;*.s2p|PRN (*.prn)|*.prn",CheckFileExists=true};
                    if(dialog.ShowDialog(this)==true)await touchstoneImport(dialog.FileName);
                }catch(System.Runtime.InteropServices.COMException){
                    if(!closing)status.Error("Dosya seçilemedi. Konumunu ve erişim iznini kontrol et.");
                }
            });
            touchstoneImport=async path=>{
                if(reading!=null||closing)return;
                SelectMeasurementPlot(false);
                if(string.Equals(Path.GetExtension(path),".prn",StringComparison.OrdinalIgnoreCase)){await OpenPrn(path);return;}
                try{
                    reading=new CancellationTokenSource();
                    var token=reading.Token;
                    open.IsEnabled=range.IsEnabled=false;status.Text="Dosya okunuyor…";
                    var loaded=await graphWork.Run(()=>{
                        var parsed=TouchstoneReader.Read(path,token);
                        var table=new TouchstoneGridRow[parsed.Points.Count];
                        for(int i=0;i<table.Length;i++){
                            if((i&1023)==0)token.ThrowIfCancellationRequested();
                            table[i]=new TouchstoneGridRow{Point=parsed.Points[i]};
                        }
                        return Tuple.Create(parsed,table);
                    },token);
                    if(closing)return;
                    InstallSweep(loaded.Item1,loaded.Item2);
                    if(source.NoiseRows>0)status.Warn(Path.GetFileName(path)+" açıldı. Gürültü bloğu çizime dahil edilmedi.");
                    else status.Success(Path.GetFileName(path)+" açıldı.");
                }catch(OperationCanceledException){}
                catch(InvalidDataException ex){if(!closing)status.Error(ex.Message);}
                catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is System.Runtime.InteropServices.COMException){
                    if(!closing)status.Error("Dosya açılamadı. Erişim iznini ve dosyanın konumunu kontrol et.");
                }
                finally{reading?.Dispose();reading=null;if(!closing){open.IsEnabled=true;range.IsEnabled=source!=null;}}
            };
            open.Tag="primary";
            Add(toolbar,"PRN çiz…",async(s,e)=>{
                if(!closing&&reading==null)await OpenPrn(null);
            });
            Add(toolbar,"PRN → S2P…",async(s,e)=>{
                if(closing||reading!=null)return;
                var converter=new PrnConvertDialog(this);
                converter.ShowDialog();
                if(!closing&&converter.OutputPath!=null)await touchstoneImport(converter.OutputPath);
            });
            return root;
        }
    }
}
