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
        UIElement BuildCableLoss(){
            var root=new DockPanel{Margin=new Thickness(16)};
            var header=new StackPanel();DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
            header.Children.Add(SectionTitle("Kablo kaybı ölçümü",true));
            var toolbar=Buttons();header.Children.Add(toolbar);
            var status=new InlineNotice();header.Children.Add(status);
            var selected=new TextBlock{Margin=new Thickness(0,0,0,6)};header.Children.Add(selected);
            var chart=new CableLossChart{Margin=new Thickness(0,0,0,8)};
            var table=Table(new[]{"Ölçüm|Measurement","Frekans (MHz)|Mhz","Kayıp (dB)|Db"});
            table.CanUserSortColumns=false;
            AutomationProperties.SetName(table,"Kablo kaybı ölçüm tablosu");
            VirtualizingPanel.SetIsVirtualizing(table,true);
            VirtualizingPanel.SetVirtualizationMode(table,VirtualizationMode.Recycling);
            var body=new Grid();
            body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1.28,GridUnitType.Star)});
            body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            body.Children.Add(chart);Grid.SetRow(table,1);body.Children.Add(table);root.Children.Add(body);
            theme.SelectionChanged+=(s,e)=>Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,new Action(chart.Restyle));
            CableLossReader.Result result=null;
            CancellationTokenSource reading=null;
            Closed+=(s,e)=>reading?.Cancel();

            var open=Add(toolbar,"XML dosyası aç…",async(s,e)=>{
                if(reading!=null)return;
                try{
                    var dialog=new Microsoft.Win32.OpenFileDialog{Title="Kablo kaybı XML dosyasını seç",
                        Filter="XML ölçüm dosyası (*.xml)|*.xml",CheckFileExists=true};
                    if(dialog.ShowDialog(this)==true)await cableLossImport(dialog.FileName);
                }catch(System.Runtime.InteropServices.COMException){status.Error("Dosya seçici açılamadı.");}
            });
            open.Tag="primary";
            var input=new TextBox{Width=105,MaxLength=24,IsEnabled=false,Margin=new Thickness(6,0,6,6)};
            AutomationProperties.SetName(input,"Kablo kaybı için frekans (MHz)");
            input.ToolTip="MHz olarak yazıp Enter’a bas.";
            toolbar.Children.Add(new TextBlock{Text="Frekans (MHz)",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,6)});
            toolbar.Children.Add(input);
            void Pick(int index){
                if(result==null||index<0||index>=result.Points.Length)return;
                table.SelectedIndex=index;table.ScrollIntoView(result.Points[index]);chart.Select(index);
            }
            var go=Add(toolbar,"En yakın ölçüme git",(s,e)=>{
                if(result==null)return;
                if(!CableLossReader.TryNumber(input.Text,out var value)||value<0){
                    status.FieldError(input,"MHz cinsinden sıfır veya pozitif bir frekans yaz.");return;
                }
                Pick(CableLossReader.Nearest(result.Points,value));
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
            cableLossImport=async path=>{
                if(closing||reading!=null)return;
                var active=reading=new CancellationTokenSource();
                open.IsEnabled=false;status.Text="XML okunuyor…";
                try{
                    var loaded=await Task.Run(()=>CableLossReader.Read(path,active.Token),active.Token);
                    if(closing)return;
                    result=loaded;
                    table.ItemsSource=result.Points;chart.Set(result.Points);
                    string summary=Path.GetFileName(path)+" · "+result.Points.Length.ToString("N0",CableLossReader.Turkish)+" ölçüm";
                    if(result.Unmatched==0)status.Text=summary;
                    else status.Warn(summary+" · "+result.Unmatched+" eksik çift çizilmedi.");
                    go.IsEnabled=input.IsEnabled=true;
                    input.Text=result.Points[0].Mhz;
                    Pick(0);
                }catch(OperationCanceledException){}
                catch(InvalidDataException e){if(!closing)status.Error(e.Message);}
                catch(Exception e) when(e is IOException||e is UnauthorizedAccessException){
                    if(!closing)status.Error("XML dosyası okunamadı. Dosyanın konumunu ve erişim iznini kontrol et.");
                }finally{
                    reading=null;active.Dispose();if(!closing)open.IsEnabled=true;
                }
            };
            status.Text="Frekans ve kayıp, etiketteki aynı numaraya göre eşleştirilir.";
            return root;
        }
    }
}
