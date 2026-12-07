using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        sealed class TouchstoneGridRow {
            internal TouchstoneReader.Point Point;
            public string Frequency=>TouchstoneNumber(Point.Hz/1e6);
            public string S11=>TouchstoneNumber(Point.S11);
            public string ReturnLoss=>TouchstoneNumber(Point.ReturnLoss);
            public string Vswr=>TouchstoneNumber(Point.Vswr);
        }
        static readonly CultureInfo TouchstoneCulture=CultureInfo.GetCultureInfo("tr-TR");
        static string TouchstoneNumber(double value)=>double.IsNaN(value)?"—":
            double.IsPositiveInfinity(value)?"∞":double.IsNegativeInfinity(value)?"−∞":
            (value==0?0:value).ToString("G12",TouchstoneCulture);
        UIElement BuildTouchstone(){
            var root=new DockPanel{Margin=new Thickness(16)};
            var header=new StackPanel();
            DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
            header.Children.Add(SectionTitle("Touchstone ölçüm dosyasını incele",true));
            header.Children.Add(Note("Tek portlu Touchstone 1.x (.s1p) dosyaları. VSWR yalnızca yansıma büyüklüğü 1 veya altındaysa gösterilir."));
            var toolbar=Buttons();header.Children.Add(toolbar);
            var status=new InlineNotice();header.Children.Add(status);
            var summary=Note("");header.Children.Add(summary);
            var jumpPanel=Buttons();header.Children.Add(jumpPanel);
            var frequency=new TextBox{MinWidth=135,MaxLength=48,VerticalContentAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(frequency,"Aranacak frekans (MHz)");
            jumpPanel.Children.Add(new TextBlock{Text="Frekans (MHz)",Margin=new Thickness(0,0,8,0),VerticalAlignment=VerticalAlignment.Center});
            jumpPanel.Children.Add(frequency);
            var targetStatus=new InlineNotice();header.Children.Add(targetStatus);
            var grid=Table(new[]{"Frekans (MHz)|Frequency","S11 (dB)|S11","Geri dönüş kaybı (dB)|ReturnLoss","VSWR|Vswr"});
            grid.CanUserSortColumns=false;
            VirtualizingPanel.SetIsVirtualizing(grid,true);
            VirtualizingPanel.SetVirtualizationMode(grid,VirtualizationMode.Recycling);
            var chart=new TouchstoneChart{Margin=new Thickness(0,0,0,8)};
            var body=new Grid();
            body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            body.Children.Add(chart);Grid.SetRow(grid,1);body.Children.Add(grid);
            root.Children.Add(body);
            theme.SelectionChanged+=(s,e)=>Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,new Action(chart.Restyle));
            TouchstoneReader.Sweep sweep=null;
            TouchstoneGridRow[] rows=null;
            CancellationTokenSource reading=null;
            Closed+=(s,e)=>reading?.Cancel();
            void SelectMeasure(int index){
                if(rows==null||index<0||index>=rows.Length)return;
                grid.SelectedIndex=index;grid.ScrollIntoView(rows[index]);
                targetStatus.Text=rows[index].Frequency+" MHz · S11 "+rows[index].S11+" dB";
            }
            grid.SelectionChanged+=(s,e)=>{
                chart.SetSelected(grid.SelectedIndex);
                if(grid.SelectedItem is TouchstoneGridRow picked)
                    targetStatus.Text=picked.Frequency+" MHz · S11 "+picked.S11+" dB";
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
            Button open=null;
            open=Add(toolbar,".s1p dosyası aç…",async(s,e)=>{
                if(reading!=null)return;
                try{
                    var dialog=new Microsoft.Win32.OpenFileDialog{Filter="Touchstone S11 (*.s1p)|*.s1p",CheckFileExists=true};
                    if(dialog.ShowDialog(this)!=true)return;
                    var path=dialog.FileName;
                    reading=new CancellationTokenSource();
                    var token=reading.Token;
                    open.IsEnabled=false;status.Text="Dosya okunuyor…";
                    var loaded=await Task.Run(()=>{
                        var parsed=TouchstoneReader.Read(path,token);
                        var table=new TouchstoneGridRow[parsed.Points.Count];
                        for(int i=0;i<table.Length;i++){
                            if((i&1023)==0)token.ThrowIfCancellationRequested();
                            table[i]=new TouchstoneGridRow{Point=parsed.Points[i]};
                        }
                        return Tuple.Create(parsed,table);
                    },token);
                    if(closing)return;
                    sweep=loaded.Item1;rows=loaded.Item2;grid.ItemsSource=rows;chart.SetSweep(sweep);
                    string Label(TouchstoneReader.Point p)=>TouchstoneNumber(p.S11)+" dB @ "+TouchstoneNumber(p.Hz/1e6)+" MHz";
                    summary.Text=rows.Length.ToString("N0",TouchstoneCulture)+" nokta · "+TouchstoneNumber(sweep.Ohms)+" Ω · "+
                        rows[0].Frequency+"–"+rows[rows.Length-1].Frequency+" MHz\n"+
                        "En düşük S11: "+Label(sweep.Best)+"   ·   En yüksek S11: "+Label(sweep.Worst);
                    status.Success(System.IO.Path.GetFileName(path)+" açıldı.");
                    targetStatus.Text="";frequency.Text=rows[0].Frequency;go.IsEnabled=frequency.IsEnabled=true;
                }catch(OperationCanceledException){}
                catch(InvalidDataException ex){if(!closing)status.Error(ex.Message);}
                catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||ex is System.Runtime.InteropServices.COMException){
                    if(!closing)status.Error("Dosya açılamadı. Erişim iznini ve dosyanın konumunu kontrol et.");
                }
                finally{reading?.Dispose();reading=null;if(!closing)open.IsEnabled=true;}
            });
            open.Tag="primary";
            return root;
        }
    }
}
