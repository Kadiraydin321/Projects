using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PlotData=PCManager.MeasurementPlotData;
using Channel=PCManager.MeasurementPlotData.Channel;

namespace PCManager {
    sealed partial class Screen {
        readonly MeasurementWork graphWork=new MeasurementWork();
        Func<string,Task> measurementImport;
        Func<string,Task<bool>> measurementExport;
        UIElement BuildMeasurement(){
            var root=new Grid{Margin=new Thickness(14,10,14,10)};
            root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            TextBlock Caption(string text){
                var label=new TextBlock{Text=text,FontSize=11,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,3)};
                label.SetResourceReference(TextBlock.ForegroundProperty,"PingMuted");return label;
            }
            Border Panel(UIElement child,Thickness padding,bool shaded){
                var card=new Border{Child=child,Padding=padding,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10)};
                card.SetResourceReference(Border.BorderBrushProperty,"PingEdge");
                if(shaded)card.SetResourceReference(Border.BackgroundProperty,"PingSoft");
                return card;
            }
            var controls=new StackPanel();
            var toolbar=Panel(controls,new Thickness(10,7,10,4),false);
            toolbar.Margin=new Thickness(0,0,0,8);root.Children.Add(toolbar);
            var fileBar=new DockPanel{LastChildFill=true,Margin=new Thickness(0,0,0,3)};
            controls.Children.Add(fileBar);
            var choose=new Button{Content="Excel dosyasını aç…",Tag="primary",Margin=new Thickness(0,0,8,4)};
            var export=new Button{Content="PNG olarak kaydet…",IsEnabled=false,Margin=new Thickness(8,0,0,4),
                ToolTip="Görünen ölçüm grafiklerini PNG olarak kaydet"};
            DockPanel.SetDock(choose,Dock.Left);DockPanel.SetDock(export,Dock.Right);
            var cancelImport=new Button{Content="Okumayı iptal et",Visibility=Visibility.Collapsed,Margin=new Thickness(5,0,0,4)};
            var cancelExport=new Button{Content="PNG’yi iptal et",Visibility=Visibility.Collapsed,Margin=new Thickness(5,0,0,4)};
            DockPanel.SetDock(cancelExport,Dock.Right);
            DockPanel.SetDock(cancelImport,Dock.Right);
            fileBar.Children.Add(choose);fileBar.Children.Add(export);fileBar.Children.Add(cancelImport);fileBar.Children.Add(cancelExport);
            var fileLabel=new TextBlock{Text="Henüz dosya açılmadı",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(2,0,2,4)};
            fileBar.Children.Add(fileLabel);
            var notice=new InlineNotice();controls.Children.Add(notice);
            var exportNotice=new InlineNotice();controls.Children.Add(exportNotice);

            var actions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center,Visibility=Visibility.Collapsed};
            controls.Children.Add(actions);
            var paView=new Button{Content="PA karşılaştırması",IsEnabled=false,Margin=new Thickness(0,0,5,4)};
            var pulseView=new Button{Content="Darbe ölçümleri",IsEnabled=false,Margin=new Thickness(0,0,12,4)};
            var deltaView=new Button{Content="PA farkı",ToolTip="Aynı satırdaki PA 1 − PA 2 farkını göster",IsEnabled=false,Margin=new Thickness(0,0,8,4)};
            var deltaSign=new Button{Content="Mutlak farkı göster",Visibility=Visibility.Collapsed,
                ToolTip="Negatif farkları pozitif göster (−3 dB → 3 dB)",Margin=new Thickness(0,0,8,4)};
            actions.Children.Add(paView);actions.Children.Add(deltaView);actions.Children.Add(deltaSign);actions.Children.Add(pulseView);
            var frequencyPicker=new MeasurementFrequencyPicker(actions,controls);
            var filterToggle=new Button{Content="Filtreler",Margin=new Thickness(5,0,0,4),
                MinHeight=32,Padding=new Thickness(10,3,10,3),ToolTip="PA serileri, dinamik alanlar ve frekans aralığı"};
            System.Windows.Automation.AutomationProperties.SetName(filterToggle,"Ölçüm filtreleri");
            var byAntenna=new CheckBox{Content="AP’ye göre ayır",Visibility=Visibility.Collapsed,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,6,4),
                ToolTip="Q sütununa göre AP 1–6’yı ayır. Kapatınca normal grafiğe dön."};
            actions.Children.Add(byAntenna);actions.Children.Add(filterToggle);
            var filterBody=new StackPanel();
            var filterScroll=new ScrollViewer{Content=filterBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var drawer=Panel(filterScroll,new Thickness(12,8,12,6),true);
            var filterLayer=new MeasurementFilterOverlay{Child=drawer,Visibility=Visibility.Collapsed,ClipToBounds=true};
            System.Windows.Automation.AutomationProperties.SetName(filterScroll,"DTK filtre paneli");
            Grid.SetRow(filterLayer,1);System.Windows.Controls.Panel.SetZIndex(filterLayer,2);root.Children.Add(filterLayer);
            void ShowFilters(bool open){
                filterLayer.Visibility=open?Visibility.Visible:Visibility.Collapsed;
                filterToggle.Tag=open?"primary":null;
                System.Windows.Automation.AutomationProperties.SetItemStatus(filterToggle,open?"Açık":"Kapalı");
            }
            filterToggle.Click+=(s,e)=>ShowFilters(filterLayer.Visibility!=Visibility.Visible);
            var rangeCaption=Caption("FREKANS ARALIĞI · MHz");
            var rangeBar=new WrapPanel{Margin=new Thickness(0,2,0,3)};
            var rangeStartLabel=new TextBlock{Text="Başlangıç (MHz)",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,4)};
            var rangeEndLabel=new TextBlock{Text="Bitiş (MHz)",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,4)};
            var rangeStart=new TextBox{Width=92,MaxLength=20,Margin=new Thickness(0,0,10,4)};
            var rangeEnd=new TextBox{Width=92,MaxLength=20,Margin=new Thickness(0,0,8,4)};
            var applyRange=new Button{Content="Aralığı uygula",Margin=new Thickness(0,0,6,4),
                ToolTip="Girilen sınırlar dahil; boş sınır serbest. Uygula, tek frekanstan aralık görünümüne geçer."};
            var clearRange=new Button{Content="Aralığı temizle",IsEnabled=false,Margin=new Thickness(0,0,6,4)};
            System.Windows.Automation.AutomationProperties.SetName(rangeStart,"Başlangıç frekansı (MHz)");
            System.Windows.Automation.AutomationProperties.SetName(rangeEnd,"Bitiş frekansı (MHz)");
            System.Windows.Automation.AutomationProperties.SetName(applyRange,"Frekans aralığını uygula");
            System.Windows.Automation.AutomationProperties.SetName(clearRange,"Frekans aralığını temizle");
            System.Windows.Automation.AutomationProperties.SetLabeledBy(rangeStart,rangeStartLabel);
            System.Windows.Automation.AutomationProperties.SetLabeledBy(rangeEnd,rangeEndLabel);
            rangeStart.ToolTip=rangeEnd.ToolTip="MHz. Boş bırakılırsa bu yönde sınır uygulanmaz.";
            rangeBar.Children.Add(rangeStartLabel);rangeBar.Children.Add(rangeStart);
            rangeBar.Children.Add(rangeEndLabel);rangeBar.Children.Add(rangeEnd);
            rangeBar.Children.Add(applyRange);rangeBar.Children.Add(clearRange);
            var rangeNotice=new InlineNotice();
            var groupHeader=Caption("DİNAMİK ALANLAR");
            var filterHeader=new DockPanel();
            var closeFilters=new Button{Content="Kapat",Margin=new Thickness(0,0,0,4)};
            closeFilters.Click+=(s,e)=>{ShowFilters(false);filterToggle.Focus();};
            DockPanel.SetDock(closeFilters,Dock.Right);filterHeader.Children.Add(closeFilters);filterHeader.Children.Add(groupHeader);
            var areas=new WrapPanel{Margin=new Thickness(0,0,10,0)};
            var areaBox=new ScrollViewer{Content=areas,MaxHeight=57,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var allAreas=new Button{Content="Tüm alanları seç",Margin=new Thickness(0,0,8,3)};
            var areaLine=new DockPanel();
            DockPanel.SetDock(allAreas,Dock.Right);areaLine.Children.Add(allAreas);areaLine.Children.Add(areaBox);
            var pa1=new CheckBox{Content="PA 1",IsChecked=true,Margin=new Thickness(0,2,16,4)};
            var pa2=new CheckBox{Content="PA 2",IsChecked=true,Margin=new Thickness(0,2,16,4)};
            var channels=new WrapPanel();
            var channelCaption=Caption("PA ÇİZGİLERİ");channelCaption.Margin=new Thickness(0,3,12,0);
            channels.Children.Add(channelCaption);channels.Children.Add(pa1);channels.Children.Add(pa2);
            var areaPages=new WrapPanel{Visibility=Visibility.Collapsed};
            var previousAreaPage=new Button{Content="Önceki",Margin=new Thickness(0,2,6,4)};
            var nextAreaPage=new Button{Content="Sonraki",Margin=new Thickness(0,2,8,4)};
            var areaPageLabel=Caption("");
            areaPageLabel.VerticalAlignment=VerticalAlignment.Center;
            areaPages.Children.Add(previousAreaPage);areaPages.Children.Add(nextAreaPage);areaPages.Children.Add(areaPageLabel);
            filterBody.Children.Add(filterHeader);filterBody.Children.Add(areaLine);filterBody.Children.Add(areaPages);filterBody.Children.Add(channels);
            filterBody.Children.Add(rangeCaption);filterBody.Children.Add(rangeBar);filterBody.Children.Add(rangeNotice);

            var footer=new StackPanel{Visibility=Visibility.Collapsed,Margin=new Thickness(0,6,0,0)};
            Grid.SetRow(footer,2);root.Children.Add(footer);
            var footerBar=new DockPanel();
            var zoomBar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(6,0,0,0)};
            var zoomIn=new Button{Content="+",MinWidth=30,Padding=new Thickness(5,1,5,1),Margin=new Thickness(0,0,3,0)};
            var zoomOut=new Button{Content="Geri al",MinWidth=30,Padding=new Thickness(5,1,5,1),Margin=new Thickness(0,0,3,0)};
            var zoomReset=new Button{Content="Sığdır",Padding=new Thickness(8,1,8,1),Margin=new Thickness(0),IsEnabled=false};
            System.Windows.Automation.AutomationProperties.SetName(zoomIn,"Grafiği yakınlaştır");
            System.Windows.Automation.AutomationProperties.SetName(zoomOut,"Grafiği uzaklaştır");
            System.Windows.Automation.AutomationProperties.SetName(zoomReset,"Yakınlaştırmayı sıfırla");
            zoomIn.ToolTip="Grafikte bir alan seçmek için sürükle. Ctrl + fare tekerleği de kullanılabilir.";
            zoomOut.ToolTip="Bir önceki yakınlaştırmaya dön";zoomReset.ToolTip="Tüm seçili ölçümleri ekrana sığdır";
            zoomBar.Children.Add(zoomIn);zoomBar.Children.Add(zoomOut);zoomBar.Children.Add(zoomReset);
            var settingsToggle=new Button{Content="Test ayarları",Margin=new Thickness(8,0,0,0),
                MinHeight=30,Padding=new Thickness(10,2,10,2),ToolTip="Excel’deki uygulanan frekans, genlik, Pulse Width ve PRI"};
            System.Windows.Automation.AutomationProperties.SetName(settingsToggle,"Uygulanan test ayarları");
            DockPanel.SetDock(settingsToggle,Dock.Right);footerBar.Children.Add(settingsToggle);
            DockPanel.SetDock(zoomBar,Dock.Right);footerBar.Children.Add(zoomBar);
            var meta=Caption("");meta.FontSize=12;meta.TextTrimming=TextTrimming.CharacterEllipsis;
            meta.VerticalAlignment=VerticalAlignment.Center;meta.Margin=new Thickness(0);
            footerBar.Children.Add(meta);footer.Children.Add(footerBar);
            var settingCard=new AppliedSettingsCard();
            var settingsDrawer=new Border{Child=settingCard,Visibility=Visibility.Collapsed};
            void ShowSettings(bool open){
                settingsDrawer.Visibility=open?Visibility.Visible:Visibility.Collapsed;settingsToggle.Tag=open?"primary":null;
                System.Windows.Automation.AutomationProperties.SetItemStatus(settingsToggle,open?"Açık":"Kapalı");
            }
            settingsToggle.Click+=(s,e)=>ShowSettings(settingsDrawer.Visibility!=Visibility.Visible);
            footer.Children.Add(settingsDrawer);
            var plots=new Grid(); Grid.SetRow(plots,1);root.Children.Add(plots);
            var pa=new MeasurementChart(()=>Palette);plots.Children.Add(pa);
            var pulse=new Grid{Visibility=Visibility.Collapsed};
            pulse.ColumnDefinitions.Add(new ColumnDefinition());
            pulse.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(12)});
            pulse.ColumnDefinitions.Add(new ColumnDefinition());
            var width=new MeasurementChart(()=>Palette);
            var pri=new MeasurementChart(()=>Palette);
            Grid.SetColumn(pri,2);pulse.Children.Add(width);pulse.Children.Add(pri);plots.Children.Add(pulse);
            var charts=new[]{pa,width,pri};
            long revision=0;
            zoomBar.Children.Add(PlotFullscreen.Entry(this,"DTK grafiği çiz",new[]{plots},
                new[]{zoomIn,zoomOut,zoomReset,export},changed:()=>revision++));
            var zoomHistory=new PlotZoomHistory<(double? Left,double? Right,(double? Low,double? High)[] Vertical)>();
            (double? Left,double? Right,(double? Low,double? High)[] Vertical) zoom=(null,null,new (double?,double?)[charts.Length]);
            void ApplyZoom(){
                revision++;
                for(int i=0;i<charts.Length;i++)charts[i].ZoomWindow(zoom.Left,zoom.Right,zoom.Vertical[i].Low,zoom.Vertical[i].High);
                zoomIn.IsEnabled=charts.Any(c=>c.IsVisible&&c.CanZoom);
                zoomOut.IsEnabled=zoomHistory.CanUndo;
                zoomReset.IsEnabled=zoomHistory.CanUndo||charts.Any(c=>c.Zoomed);
            }
            void ResetZoom(){
                zoomHistory.Clear();zoom=(null,null,new (double?,double?)[charts.Length]);ApplyZoom();
            }
            void SetZoom(double? left,double? right){
                if(zoom.Left==left&&zoom.Right==right)return;
                zoomHistory.Push(zoom);zoom=(left,right,zoom.Vertical);ApplyZoom();
            }
            void BtnZoom(int direction){
                var chart=charts.FirstOrDefault(c=>c.IsVisible&&c.CanZoom);
                chart?.ZoomAt(direction,null);
            }
            zoomIn.Click+=(s,e)=>BtnZoom(1);
            zoomOut.Click+=(s,e)=>{if(zoomHistory.TryUndo(out var previous)){zoom=previous;ApplyZoom();}};
            zoomReset.Click+=(s,e)=>ResetZoom();
            for(int i=0;i<charts.Length;i++){
                int index=i;
                charts[i].ZoomChanged+=SetZoom;
                charts[i].RectangleZoomed+=(left,right,low,high)=>{
                    var axes=((double? Low,double? High)[])zoom.Vertical.Clone();
                    axes[index]=(low,high);
                    zoomHistory.Push(zoom);zoom=(left,right,axes);ApplyZoom();
                };
            }
            var items=new List<Tuple<CheckBox,MeasurementWorkbook.Group>>();
            var areaKeys=new List<Tuple<TextBlock,TextBlock>>();
            const int areaPageSize=24;
            int areaPage=0;
            void RenderAreaPage(){
                areas.Children.Clear();
                int first=areaPage*areaPageSize,last=Math.Min(first+areaPageSize,items.Count);
                for(int i=first;i<last;i++)areas.Children.Add(items[i].Item1);
                areaPages.Visibility=items.Count>areaPageSize?Visibility.Visible:Visibility.Collapsed;
                areaPageLabel.Text=(first+1)+"–"+last+" / "+items.Count+" grup";
                previousAreaPage.IsEnabled=areaPage>0;nextAreaPage.IsEnabled=last<items.Count;
                areaBox.ScrollToTop();
            }
            previousAreaPage.Click+=(s,e)=>{if(areaPage>0){areaPage--;RenderAreaPage();}};
            nextAreaPage.Click+=(s,e)=>{if((areaPage+1)*areaPageSize<items.Count){areaPage++;RenderAreaPage();}};
            double? activeStart=null,activeEnd=null,lastSweepStart=null,lastSweepEnd=null;
            void StyleAreaKeys(bool pulseMode,bool deltaMode){
                for(int i=0;i<areaKeys.Count;i++){
                    var key=areaKeys[i];
                    key.Item1.Text=pulseMode?"●":deltaMode?"Fark":"PA 1";
                    key.Item1.Foreground=MeasurementChart.SeriesBrush(Palette,i);
                    key.Item2.Foreground=MeasurementChart.SeriesBrush(Palette,i,items[i].Item2.Antenna==0);
                    key.Item2.Visibility=pulseMode||deltaMode||!PlotData.HasUsablePa2(items[i].Item2,frequencyPicker.Selected,activeStart,activeEnd)?Visibility.Collapsed:Visibility.Visible;
                }
            }
            MeasurementWorkbook.Result current=null;
            int[] workbookFrequencies=Array.Empty<int>();
            PlotData.Frame lastSweep=null;
            List<PlotData.Request> lastSweepRequests=null;
            bool showPulse=false,showDelta=false,absoluteDelta=false,loadingControls=false;
            string DeltaTitle()=>absoluteDelta?"|PA 1 − PA 2|":"PA 1 − PA 2";
            CancellationTokenSource preparing=null,importing=null,savingPng=null;
            var lifetime=new CancellationTokenSource();
            var traceCache=new PlotData.SweepCache();
            bool exportReady=false,exportBusy=false;
            cancelImport.Click+=(s,e)=>{
                if(importing==null)return;
                cancelImport.IsEnabled=false;importing.Cancel();notice.Text="Okuma durduruluyor…";
            };
            void UpdateExportButton()=>export.IsEnabled=exportReady&&!exportBusy&&importing==null;
            cancelExport.Click+=(s,e)=>{
                if(savingPng==null)return;
                cancelExport.IsEnabled=false;savingPng.Cancel();exportNotice.Text="PNG kaydı durduruluyor…";
            };
            measurementExport=async path=>{
                if(!export.IsEnabled||closing)return false;
                var saving=savingPng=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                var token=saving.Token;
                long saveRevision=revision;
                exportBusy=true;UpdateExportButton();
                cancelExport.Visibility=Visibility.Visible;cancelExport.IsEnabled=true;
                try{
                    using(await graphWork.Enter(token)){
                        // Let WPF commit any pending zoom/layout, but do not
                        // force a synchronous layout or draw the chart again.
                        var chartsNow=showPulse?new[]{width,pri}:new[]{pa};
                        var plotsNow=new MeasurementPng.Plot[chartsNow.Length];
                        bool captured=false;
                        for(int attempt=0;attempt<150&&!captured;attempt++){
                            if(attempt>0)await Task.Delay(35,token);
                            await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
                            token.ThrowIfCancellationRequested();
                            if(closing||importing!=null)return false;
                            if(saveRevision!=revision){exportNotice.Text="Görünüm değişti. PNG’yi yeniden kaydet.";return false;}
                            captured=true;
                            for(int i=0;i<chartsNow.Length;i++)
                                if(!chartsNow[i].TryExportPlot(out plotsNow[i])){
                                    if(attempt==0)chartsNow[i].InvalidateVisual();captured=false;
                                }
                        }
                        if(!captured)throw new InvalidOperationException("No ready chart snapshot.");
                        exportNotice.Text="Grafik kaydediliyor…";
                        await MeasurementPng.WriteAsync(plotsNow,Palette.Input,Palette.Ink,path,token);
                        if(!closing)exportNotice.Success("Grafik kaydedildi: "+Path.GetFileName(path));
                        return true;
                    }
                }catch(OperationCanceledException){
                    if(!closing)exportNotice.Text="PNG kaydı iptal edildi.";
                    return false;
                }catch(InvalidOperationException){
                    if(!closing)exportNotice.Error("Grafik henüz hazır değil veya çok küçük. Pencereyi büyütüp yeniden dene.");
                    return false;
                }catch(Exception ex) when(ex is IOException||ex is UnauthorizedAccessException||
                    ex is System.Security.SecurityException||ex is ArgumentException||ex is NotSupportedException||
                    ex is System.Runtime.InteropServices.COMException){
                    if(!closing)exportNotice.Error("PNG kaydedilemedi. Yazılabilir başka bir klasör seçip tekrar dene.");
                    return false;
                }finally{
                    savingPng=null;saving.Dispose();exportBusy=false;
                    cancelExport.Visibility=Visibility.Collapsed;UpdateExportButton();
                }
            };
            export.Click+=async(s,e)=>{
                if(!export.IsEnabled)return;
                var picker=new Microsoft.Win32.SaveFileDialog{Title="Ölçüm grafiğini kaydet",
                    Filter="PNG görüntüsü (*.png)|*.png",DefaultExt=".png",AddExtension=true,OverwritePrompt=true,
                    FileName=showPulse?"Mudur-Darbe-Olcumleri.png":showDelta?"Mudur-PA-Farki.png":"Mudur-PA-Grafigi.png"};
                try{if(picker.ShowDialog(Window.GetWindow(plots)??this)!=true)return;}
                catch(SystemException){
                    exportNotice.Error("Dosya kaydetme penceresi açılamadı.");
                    return;
                }
                await measurementExport(picker.FileName);
            };
            var graphStatus=new InlineNotice{FontSize=12,HorizontalAlignment=HorizontalAlignment.Right,
                VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(12,12,15,0),IsHitTestVisible=false};
            graphStatus.SetResourceReference(TextBlock.BackgroundProperty,"PingSoft");
            Grid.SetRow(graphStatus,1);root.Children.Add(graphStatus);
            Closed+=(o,e)=>{preparing?.Cancel();importing?.Cancel();lifetime.Cancel();traceCache.Clear();};
            void Refresh()=>RefreshPlot(false);
            async void RefreshPlot(bool keepHorizontalZoom){
                if(loadingControls||closing)return;
                preparing?.Cancel();
                revision++;
                exportReady=false;UpdateExportButton();
                if(!exportBusy)exportNotice.Text="";
                var work=new CancellationTokenSource();
                preparing=work;
                var chosen=items.Select((x,i)=>new{x,i}).Where(x=>x.x.Item1.IsChecked==true).ToList();
                double? f=frequencyPicker.Selected;
                var start=activeStart;var end=activeEnd;bool hasRange=start.HasValue||end.HasValue;
                var workbook=current;
                var pa2Groups=new HashSet<MeasurementWorkbook.Group>(chosen.Select(x=>x.x.Item2)
                    .Where(g=>PlotData.HasUsablePa2(g,f,start,end)));
                bool pa2Available=pa2Groups.Count>0;
                bool singleLine=!pa2Available&&chosen.Any(item=>{
                    var group=item.x.Item2;
                    PlotData.PointRange(group.Points,f,start,end,out int firstPa,out int endPa);
                    return group.HasPa1(firstPa,endPa);
                });
                if(!pa2Available)showDelta=false;
                var pulseMode=showPulse;var deltaMode=showDelta;
                var paTitle=deltaMode?DeltaTitle():singleLine?"PA 1 · Tek hat":"PA karşılaştırması";
                var paAxis=deltaMode?"Genlik farkı (dB)":"Genlik";
                settingCard.Update(workbook,chosen.Select(x=>x.x.Item2).ToList(),f);
                var first=new List<PlotData.Request>();
                var second=new List<PlotData.Request>();
                foreach(var item in chosen){
                    var g=item.x.Item2;var n=item.i;
                    if(pulseMode){
                        first.Add(new PlotData.Request(g,n,Channel.PulseWidth));
                        second.Add(new PlotData.Request(g,n,Channel.PRI));
                    }else if(deltaMode){
                        if(pa2Groups.Contains(g))first.Add(new PlotData.Request(g,n,absoluteDelta?Channel.AbsoluteDifference:Channel.Difference));
                    }else{
                        if(singleLine||pa1.IsChecked==true)first.Add(new PlotData.Request(g,n,Channel.PA1));
                        if(pa2.IsChecked==true&&pa2Groups.Contains(g))first.Add(new PlotData.Request(g,n,Channel.PA2));
                    }
                }
                var hint=workbook==null?"Grafiği görmek için bir Excel dosyası aç.":chosen.Count==0?
                    "En az bir ölçüm grubu seç.":hasRange?"Bu aralıkta çizilebilir ölçüm yok.":deltaMode?"Bu seçimde PA 1 ve PA 2 birlikte ölçülmemiş.":"Seçili ölçümlerde çizilebilir değer yok.";
                StyleAreaKeys(pulseMode,deltaMode);
                pa.Visibility=pulseMode?Visibility.Collapsed:Visibility.Visible;
                pulse.Visibility=pulseMode?Visibility.Visible:Visibility.Collapsed;
                paView.IsEnabled=pulseView.IsEnabled=workbook!=null;
                paView.Content=singleLine?"PA 1":"PA karşılaştırması";
                deltaView.IsEnabled=workbook!=null&&pa2Available;
                deltaView.Visibility=pa2Available?Visibility.Visible:Visibility.Collapsed;
                deltaSign.Visibility=deltaMode&&pa2Available?Visibility.Visible:Visibility.Collapsed;
                deltaSign.Content=absoluteDelta?"İşaretli farkı göster":"Mutlak farkı göster";
                deltaSign.ToolTip=absoluteDelta?"Eksi ve artı farkları olduğu gibi göster":"Negatif farkları pozitif göster (−3 dB → 3 dB)";
                System.Windows.Automation.AutomationProperties.SetItemStatus(deltaSign,absoluteDelta?"Mutlak fark açık":"İşaretli fark açık");
                paView.Tag=!pulseMode&&!deltaMode&&workbook!=null?"primary":null;
                deltaView.Tag=deltaMode&&workbook!=null?"primary":null;
                pulseView.Tag=pulseMode&&workbook!=null?"primary":null;
                channels.Visibility=pulseMode||deltaMode||singleLine?Visibility.Collapsed:Visibility.Visible;
                actions.Visibility=footer.Visibility=workbook!=null?Visibility.Visible:Visibility.Collapsed;
                if(workbook==null){ShowFilters(false);ShowSettings(false);}
                groupHeader.Text=byAntenna.IsChecked==true?"DİNAMİK ALAN VE ANTEN":"DİNAMİK ALANLAR";
                allAreas.Content=byAntenna.IsChecked==true?"Tüm grupları seç":"Tüm alanları seç";
                filterToggle.ToolTip=chosen.Count+"/"+items.Count+" grup seçili · PA çizgileri ve MHz aralığı";
                allAreas.IsEnabled=chosen.Count<items.Count;
                System.Windows.Automation.AutomationProperties.SetItemStatus(paView,!pulseMode&&!deltaMode?"Seçili":"");
                System.Windows.Automation.AutomationProperties.SetItemStatus(deltaView,deltaMode?"Seçili":"");
                System.Windows.Automation.AutomationProperties.SetItemStatus(pulseView,pulseMode?"Seçili":"");
                string rangeText=!hasRange?"":start.HasValue&&end.HasValue?
                    start.Value.ToString("G12",CultureInfo.GetCultureInfo("tr-TR"))+"–"+end.Value.ToString("G12",CultureInfo.GetCultureInfo("tr-TR"))+" MHz":
                    (start.HasValue?"≥ "+start.Value.ToString("G12",CultureInfo.GetCultureInfo("tr-TR")):"≤ "+end.Value.ToString("G12",CultureInfo.GetCultureInfo("tr-TR")))+" MHz";
                string count=chosen.Count==0?"":chosen.Count+(byAntenna.IsChecked==true?" ölçüm grubu · ":" dinamik alan · ")+chosen.Sum(x=>{
                    PlotData.PointRange(x.x.Item2.Points,f,start,end,out int firstRow,out int afterLastRow);
                    return afterLastRow-firstRow;
                })+" kayıt";
                string xMode=f.HasValue?f.Value.ToString("0",CultureInfo.GetCultureInfo("tr-TR"))+" MHz · Ölçüm sırası":
                    hasRange?"Aralık: "+rangeText:"Tüm frekanslar · MHz";
                meta.Text=xMode+(count.Length==0?"":"  |  "+count);meta.ToolTip=meta.Text;
                var working=first.Count>0;
                bool sweep=working&&!pulseMode&&!f.HasValue;
                bool reuse=sweep&&lastSweep!=null&&start==lastSweepStart&&end==lastSweepEnd&&first.Count==lastSweepRequests.Count;
                for(int i=0;reuse&&i<first.Count;i++){
                    var a=first[i];var b=lastSweepRequests[i];
                    reuse=ReferenceEquals(a.Group,b.Group)&&a.Kind==b.Kind&&a.Color==b.Color;
                }
                graphStatus.Text=working&&!reuse?"Grafik hazırlanıyor…":"";
                try{
                    PlotData.Frame main,extra=null;
                    if(reuse)main=lastSweep;
                    else if(working){
                        await Task.Delay(25,work.Token); // coalesce rapid filter changes
                        var result=await graphWork.Run(()=>Tuple.Create(
                            PlotData.Prepare(first,!pulseMode,f,work.Token,start,end,traceCache),
                            pulseMode?PlotData.Prepare(second,false,f,work.Token,start,end,traceCache):null),work.Token);
                        main=result.Item1;extra=result.Item2;
                    }else main=new PlotData.Frame();
                    if(closing||work.IsCancellationRequested||preparing!=work)return;
                    if(sweep&&!reuse){lastSweep=main;lastSweepRequests=first;lastSweepStart=start;lastSweepEnd=end;}
                    if(pulseMode){
                        width.Set("Pulse Width",workbook?.PulseWidthLabel??"Pulse Width",main,f,hint);
                        pri.Set("PRI",workbook?.PRILabel??"PRI",extra??new PlotData.Frame(),f,hint);
                    }else pa.Set(paTitle,paAxis,main,f,first.Count==0&&chosen.Count>0?"PA 1 veya PA 2’yi seç.":hint);
                    exportReady=main.Series.Count>0||(extra!=null&&extra.Series.Count>0);
                    if(keepHorizontalZoom){
                        zoomHistory.Clear();
                        zoom=(zoom.Left,zoom.Right,new (double?,double?)[charts.Length]);
                        ApplyZoom();
                    }else ResetZoom();
                    UpdateExportButton();
                    graphStatus.Text="";
                }catch(OperationCanceledException){
                    // Superseded by a newer selection or window close.
                }catch(Exception ex){
                    if(!closing&&preparing==work){
                        // The footer already reflects the new filter. Do not present a
                        // stale frame under the new selection's metadata after failure.
                        var failed=new PlotData.Frame();
                        if(pulseMode){
                            width.Set("Pulse Width",workbook?.PulseWidthLabel??"Pulse Width",failed,f,"Grafik hazırlanamadı.");
                            pri.Set("PRI",workbook?.PRILabel??"PRI",failed,f,"Grafik hazırlanamadı.");
                        }else pa.Set(paTitle,paAxis,failed,f,"Grafik hazırlanamadı.");
                        ResetZoom();
                        StartupReport.Record("measurement-frame",ex);
                        graphStatus.Error("Grafik hazırlanamadı. Filtreyi değiştirip yeniden dene.");
                    }
                }finally{
                    if(preparing==work)preparing=null;
                    work.Dispose();
                }
            }
            void UpdateRangeButton(){
                clearRange.IsEnabled=activeStart.HasValue||activeEnd.HasValue||
                    rangeStart.Text.Length>0||rangeEnd.Text.Length>0;
            }
            void ChangeRange(double? start,double? end){
                // Applying bounds is an explicit switch to the sweep. The
                // single-frequency picker stays available inside the range.
                activeStart=start;activeEnd=end;
                bool active=start.HasValue||end.HasValue;
                var allowed=active?workbookFrequencies.Where(f=>
                    (!start.HasValue||f>=start.Value)&&(!end.HasValue||f<=end.Value)).ToArray():workbookFrequencies;
                loadingControls=true;
                try{frequencyPicker.Reset(allowed,null,active);}
                finally{loadingControls=false;}
                rangeNotice.Text="";UpdateRangeButton();Refresh();
            }
            void ApplyRange(){
                if(current==null||loadingControls)return;
                if(!PlotData.TryBound(rangeStart.Text,out var start)){
                    rangeNotice.FieldError(rangeStart,"Başlangıcı MHz olarak yaz ya da boş bırak. Örnek: 1025 veya 1025,5.");return;
                }
                if(!PlotData.TryBound(rangeEnd.Text,out var end)){
                    rangeNotice.FieldError(rangeEnd,"Bitişi MHz olarak yaz ya da boş bırak. Örnek: 4000 veya 4000,5.");return;
                }
                if(start.HasValue&&end.HasValue&&start.Value>end.Value){
                    rangeNotice.FieldError(rangeEnd,"Bitiş frekansı başlangıçtan küçük olamaz.");return;
                }
                ChangeRange(start,end);
            }
            applyRange.Click+=(s,e)=>ApplyRange();
            clearRange.Click+=(s,e)=>{
                if(current==null||loadingControls)return;
                rangeStart.Clear();rangeEnd.Clear();ChangeRange(null,null);
            };
            rangeStart.TextChanged+=(s,e)=>{rangeNotice.Text="";UpdateRangeButton();};
            rangeEnd.TextChanged+=(s,e)=>{rangeNotice.Text="";UpdateRangeButton();};
            KeyEventHandler rangeKey=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;ApplyRange();}};
            rangeStart.PreviewKeyDown+=rangeKey;rangeEnd.PreviewKeyDown+=rangeKey;
            frequencyPicker.Changed+=Refresh;
            void SwitchGraph(bool pulseMode,bool deltaMode){
                if(showPulse==pulseMode&&showDelta==deltaMode)return;
                showPulse=pulseMode;showDelta=deltaMode;
                if(pulseMode){lastSweep=null;lastSweepRequests=null;}
                else pa.Set(deltaMode?DeltaTitle():"PA karşılaştırması",deltaMode?"Genlik farkı (dB)":"Genlik",
                    new PlotData.Frame(),frequencyPicker.Selected,"Grafik hazırlanıyor…");
                Refresh();
            }
            paView.Click+=(s,e)=>SwitchGraph(false,false);
            deltaView.Click+=(s,e)=>{if(deltaView.IsEnabled)SwitchGraph(false,true);};
            deltaSign.Click+=(s,e)=>{if(showDelta&&!showPulse){absoluteDelta=!absoluteDelta;RefreshPlot(true);}};
            pulseView.Click+=(s,e)=>SwitchGraph(true,false);
            theme.SelectionChanged+=(s,e)=>{
                StyleAreaKeys(showPulse,showDelta);
                foreach(var chart in new[]{pa,width,pri})chart.RefreshAppearance();
            };
            pa1.Checked+= (s,e)=>Refresh();pa1.Unchecked+=(s,e)=>Refresh();
            pa2.Checked+= (s,e)=>Refresh();pa2.Unchecked+=(s,e)=>Refresh();
            choose.Click+=async (s,e)=>{
                if(!choose.IsEnabled)return;
                var dialog=new Microsoft.Win32.OpenFileDialog{Title="Ölçüm Excel dosyasını seç",CheckFileExists=true,Filter="Excel çalışma kitabı (*.xlsx)|*.xlsx"};
                try{if(dialog.ShowDialog(this)!=true)return;}
                catch(SystemException ex){
                    StartupReport.Record("excel-picker",ex);
                    notice.Error("Dosya seçici açılamadı. Excel dosyasını yerel bir klasörden tekrar seçmeyi dene.");
                    return;
                }
                await measurementImport(dialog.FileName);
            };
            measurementImport=async path=>{
                if(!choose.IsEnabled||closing)return;
                bool committing=false;
                var import=importing=new CancellationTokenSource();
                revision++;
                choose.IsEnabled=false;cancelImport.Visibility=Visibility.Visible;cancelImport.IsEnabled=true;
                UpdateExportButton();notice.Text="Excel dosyası okunuyor…";
                try{
                    var imported=await graphWork.Run(()=>{
                        var data=MeasurementWorkbook.Read(path,import.Token);
                        var values=new SortedSet<int>();
                        foreach(var g in data.Groups)for(int i=0;i<g.Points.Count;i++){
                            if((i&1023)==0)import.Token.ThrowIfCancellationRequested();
                            var point=g.Points[i];
                            if(point.HasMeasurement)values.Add((int)point.Frequency);
                        }
                        return Tuple.Create(data,values.ToArray());
                    },import.Token);
                    import.Token.ThrowIfCancellationRequested();
                    var result=imported.Item1;
                    if(closing)return;
                    committing=true;loadingControls=true;
                    current=result; showPulse=showDelta=absoluteDelta=false;
                    workbookFrequencies=imported.Item2;activeStart=activeEnd=null;
                    rangeStart.Clear();rangeEnd.Clear();rangeNotice.Text="";UpdateRangeButton();
                    preparing?.Cancel();traceCache.Clear();lastSweep=null;lastSweepRequests=null;pa.ForgetSweep();
                    foreach(var chart in new[]{pa,width,pri})chart.Set("","",new PlotData.Frame(),null,"Grafik hazırlanıyor…");
                    byAntenna.IsChecked=false;
                    byAntenna.Visibility=result.HasAntennas?Visibility.Visible:Visibility.Collapsed;
                    RebuildGroups(result,null);
                    frequencyPicker.Reset(imported.Item2,null);
                    var label=Path.GetFileName(path)+" · "+result.Sheet;
                    fileLabel.Text=label;fileLabel.ToolTip=path;
                    // A new workbook resets filter values, but not whether the
                    // user chose to leave the filter panel open.
                    filterScroll.ScrollToTop();ShowSettings(false);
                    WorkbookNotice(result);
                    loadingControls=false;Refresh();
                }catch(OperationCanceledException){
                    if(!closing)notice.Text="Excel okuma iptal edildi.";
                }catch(Exception ex){
                    if(closing)return;
                    if(committing){
                        loadingControls=true;
                        current=null;byAntenna.Visibility=Visibility.Collapsed;byAntenna.IsChecked=false;showPulse=showDelta=absoluteDelta=false;areas.Children.Clear();items.Clear();areaKeys.Clear();fileLabel.Text="Henüz dosya açılmadı";fileLabel.ToolTip=null;
                        workbookFrequencies=Array.Empty<int>();activeStart=activeEnd=null;
                        rangeStart.Clear();rangeEnd.Clear();rangeNotice.Text="";UpdateRangeButton();
                        frequencyPicker.Reset(workbookFrequencies,null);
                        foreach(var chart in new[]{width,pri})chart.Set("","",new PlotData.Frame(),null,"");
                        loadingControls=false;Refresh();
                    }
                    notice.Error(ex is InvalidDataException?ex.Message:"Excel dosyası okunamadı. Dosyanın geçerli bir .xlsx olduğundan ve erişilebildiğinden emin ol.");
                }finally{
                    importing=null;import.Dispose();choose.IsEnabled=true;cancelImport.Visibility=Visibility.Collapsed;
                    UpdateExportButton();
                }
            };
            void RebuildGroups(MeasurementWorkbook.Result result,HashSet<int> selection){
                areas.Children.Clear();items.Clear();areaKeys.Clear();
                var groups=result.PlotGroups(byAntenna.IsChecked==true);
                foreach(var g in groups){
                    var content=new StackPanel{Orientation=Orientation.Horizontal};
                    content.Children.Add(new TextBlock{Text=g.Name,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=180});
                    var one=new TextBlock{FontSize=10,FontWeight=FontWeights.SemiBold,Margin=new Thickness(7,2,0,0)};
                    var two=new TextBlock{Text="PA 2",FontSize=10,FontWeight=FontWeights.SemiBold,Margin=new Thickness(5,2,0,0)};
                    content.Children.Add(one);content.Children.Add(two);areaKeys.Add(Tuple.Create(one,two));
                    var option=new CheckBox{Content=content,IsChecked=selection==null?g.AreaOrder==groups[0].AreaOrder:selection.Contains(g.AreaOrder),Margin=new Thickness(0,0,14,5),ToolTip=g.Name};
                    System.Windows.Automation.AutomationProperties.SetName(option,g.Name);
                    option.Checked+=(sender,eventArgs)=>Refresh();option.Unchecked+=(sender,eventArgs)=>Refresh();
                    items.Add(Tuple.Create(option,g));
                }
                areaPage=0;RenderAreaPage();
            }
            void WorkbookNotice(MeasurementWorkbook.Result result){
                string warn=result.Skipped>0?result.Skipped+" satırda frekans, dinamik alan veya ölçüm değeri eksik ya da geçersiz.":"";
                if(byAntenna.IsChecked==true&&result.HasAntennas&&result.UnassignedAntennaRows>0)
                    warn+=(warn.Length==0?"":" ")+result.UnassignedAntennaRows+" ölçümde Q boş veya 1–6 dışında. Bu ölçümler «Anten belirsiz» grubunda.";
                if(warn.Length>0)notice.Warn(warn);else notice.Text="";
            }
            void ChangeAntennaMode(){
                if(loadingControls||current==null||!current.HasAntennas)return;
                var selection=new HashSet<int>(items.Where(item=>item.Item1.IsChecked==true).Select(item=>item.Item2.AreaOrder));
                loadingControls=true;
                try{RebuildGroups(current,selection);WorkbookNotice(current);}
                finally{loadingControls=false;}
                Refresh();
            }
            byAntenna.Checked+=(s,e)=>ChangeAntennaMode();
            byAntenna.Unchecked+=(s,e)=>ChangeAntennaMode();
            allAreas.Click+=(s,e)=>{
                // Apply one filter update, regardless of how many groups the file contains.
                loadingControls=true;
                try{foreach(var item in items)item.Item1.IsChecked=true;}
                finally{loadingControls=false;}
                Refresh();
            };

            Refresh();return root;
        }
    }

    // Measure the drawer against the current chart slot, not the previous
    // ActualWidth/ActualHeight of a collapsed Canvas. This layer contributes
    // no desired size, so showing it does not resize the chart.
    sealed class MeasurementFilterOverlay : Decorator {
        const double Inset=4, MaximumWidth=680;
        static Size Usable(Size space)=>new Size(
            Math.Max(0,Math.Min(MaximumWidth,space.Width-2*Inset)),Math.Max(0,space.Height-2*Inset));
        protected override Size MeasureOverride(Size available){
            Child?.Measure(Usable(available));
            return new Size(0,0);
        }
        protected override Size ArrangeOverride(Size finalSize){
            if(Child==null)return finalSize;
            var size=Usable(finalSize);
            // Arrange may receive a tighter size than measure, e.g. during a
            // window resize. Re-measure the scroll host to keep all controls reachable.
            Child.Measure(size);
            Child.Arrange(new Rect(Math.Max(0,finalSize.Width-size.Width-Inset),Math.Min(Inset,finalSize.Height),
                size.Width,Math.Min(size.Height,Child.DesiredSize.Height)));
            return finalSize;
        }
    }

    sealed class MeasurementChart : FrameworkElement {
        static readonly CultureInfo Tr=CultureInfo.GetCultureInfo("tr-TR");
        static readonly Typeface Face=new Typeface("Segoe UI");
        static SolidColorBrush[] PaletteBrushes(params string[] colors)=>colors.Select(c=>{
            var brush=(SolidColorBrush)BrushOf(c);brush.Freeze();return brush;
        }).ToArray();
        static readonly SolidColorBrush[] LightColors=PaletteBrushes("#2456D9","#157251","#A12E59","#685716","#246578","#513A9D","#8D2A29","#4C586F");
        static readonly SolidColorBrush[] LightPa2=PaletteBrushes("#984019","#803395","#006C78","#933964","#A03A15","#526713","#006C58","#856417");
        static readonly SolidColorBrush[] DarkColors=PaletteBrushes("#94C4FF","#82E2AF","#FFA5CB","#F0D978","#73DFE7","#D3B0FF","#FF9C98","#C4CFE6");
        static readonly SolidColorBrush[] DarkPa2=PaletteBrushes("#FFC291","#E7AFFF","#7CE9E5","#FFA0C9","#FFC29A","#CEE789","#78E5C0","#F5DB97");
        readonly Func<ThemePalette> palette;
        PlotData.Frame data=new PlotData.Frame();
        List<PlotData.Series> series=>data.Series;
        double? viewMin,viewMax,viewLow,viewHigh;
        double from=>viewMin??data.From; double to=>viewMax??data.To;
        internal bool Zoomed=>viewMin.HasValue||viewLow.HasValue;
        internal bool CanZoom=>series.Count>0&&data.To-data.From>(selectedFrequency.HasValue?1:25);
        internal event Action<double?,double?> ZoomChanged;
        internal event Action<double,double,double,double> RectangleZoomed;
        long ViewCost(){
            if(!Zoomed)return data.DrawCost;
            long total=0;
            foreach(var s in series){
                PlotData.ViewRows(s,from,to,selectedFrequency.HasValue,out int first,out int end);
                total+=(long)(end-first)*(s.Sweep==null?1:3);
            }
            return total;
        }
        internal void ZoomWindow(double? left,double? right,double? low,double? high){
            if(viewMin==left&&viewMax==right&&viewLow==low&&viewHigh==high)return;
            viewMin=left;viewMax=right;viewLow=low;viewHigh=high;
            drag.Cancel();CancelDrawing();plot=Rect.Empty;ClearHover();screenSource=null;screenBitmap=null;frameDrawing=null;InvalidateVisual();
        }
        internal void ZoomAt(int direction,double? anchor){
            if(!CanZoom)return;
            double full=data.To-data.From,span=to-from;
            double next=Math.Min(full,Math.Max(selectedFrequency.HasValue?1:25,span*(direction>0?.6:1/.6)));
            if(direction>0&&next>=span)return;
            if(next>=full*(1-1e-9)){ZoomChanged?.Invoke(null,null);return;}
            if(Math.Abs(next-span)<1e-9)return;
            var center=anchor??(from+span/2);
            var portion=Math.Max(0,Math.Min(1,(center-from)/span));
            double left=Math.Max(data.From,Math.Min(data.To-next,center-next*portion));
            ZoomChanged?.Invoke(left,left+next);
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e){
            base.OnMouseWheel(e);
            var pointer=e.GetPosition(this);
            if((Keyboard.Modifiers&ModifierKeys.Control)==0||!CanZoom||!plot.Contains(pointer)||e.Delta==0)return;
            drag.Cancel();e.Handled=true;ZoomAt(Math.Sign(e.Delta),from+(pointer.X-plot.Left)/plot.Width*(to-from));
        }
        IntegerYAxis yAxis;
        readonly DrawingVisual crosshair=new DrawingVisual();
        readonly PlotRectangleDrag drag;
        DrawingGroup frameDrawing;
        Size frameSize;
        double frameDpi;
        // Keep at most two sizes for the last sweep, including intermediate
        // layout sizes while the Test Ayarları card expands or collapses.
        sealed class SweepDrawing {
            internal DrawingGroup Drawing;
            internal Rect Plot;
            internal IntegerYAxis Axis;
            internal Size Size;
            internal double Dpi;
            internal bool Fits(Size size,double dpi)=>Dpi==dpi&&
                Math.Abs(Size.Width-size.Width)<0.05&&Math.Abs(Size.Height-size.Height)<0.05;
        }
        SweepDrawing sweepDrawing,previousSweepDrawing;
        PlotData.Frame sweepData;
        string title="", axisTitle="",hint="";
        Rect plot;
        double? hover,selectedFrequency;
        bool overlay=>series.Count>0&&series[0].Sweep!=null;
        readonly DispatcherTimer hoverClock;
        System.Windows.Point? pendingPointer;
        DrawingGroup screenSource,cachedSweepSource;
        BitmapSource screenBitmap,cachedSweepBitmap;
        internal MeasurementChart(Func<ThemePalette> palette){
            this.palette=palette;ClipToBounds=true;
            hoverClock=new DispatcherTimer(DispatcherPriority.Background,Dispatcher){Interval=TimeSpan.FromMilliseconds(24)};
            hoverClock.Tick+=(s,e)=>{
                hoverClock.Stop();
                var pointer=pendingPointer;pendingPointer=null;
                if(pointer.HasValue)UpdateHover(pointer.Value);
            };
            Loaded+=(s,e)=>InvalidateVisual();
            Unloaded+=(s,e)=>{ClearHover();ForgetSweep();frameDrawing=null;};
            IsVisibleChanged+=(s,e)=>{
                if(!IsVisible){ClearHover();ForgetSweep();frameDrawing=null;}
                else InvalidateVisual();
            };
            AddVisualChild(crosshair);
            drag=new PlotRectangleDrag(this,()=>plot,ClearHover,ZoomToRectangle);
            AddVisualChild(drag.Layer);
        }
        internal void ZoomToRectangle(Rect box){
            if(plot.IsEmpty||series.Count==0||plot.Width<=0||plot.Height<=0)return;
            var area=PlotRectangleDrag.ToValues(box,plot,from,to,yAxis);
            if(area.Right>area.Left&&PlotViewport.ValidY(area.Low,area.High))
                RectangleZoomed?.Invoke(area.Left,area.Right,area.Low,area.High);
        }
        internal static SolidColorBrush SeriesBrush(ThemePalette p,int index,bool pa2=false){
            var colors=p.Id=="dark"?(pa2?DarkPa2:DarkColors):(pa2?LightPa2:LightColors);
            return colors[index%colors.Length];
        }
        protected override int VisualChildrenCount=>crosshair==null?0:drag==null?1:2;
        protected override Visual GetVisualChild(int index){
            if(index==1&&drag!=null)return drag.Layer;
            if(index!=0||crosshair==null)throw new ArgumentOutOfRangeException(nameof(index));
            return crosshair;
        }
        void ClearScreenCache(){screenSource=cachedSweepSource=null;screenBitmap=cachedSweepBitmap=null;}
        internal void ForgetSweep(){CancelDrawing();sweepDrawing=previousSweepDrawing=null;sweepData=null;ClearScreenCache();}
        internal void RefreshAppearance(){drag.Cancel();ClearHover();ForgetSweep();frameDrawing=null;InvalidateVisual();}
        internal void Set(string title,string axisTitle,PlotData.Frame frame,double? frequency,string hint){
            drag.Cancel();CancelDrawing();plot=Rect.Empty;ClearHover();
            data=frame;viewMin=viewMax=viewLow=viewHigh=null;
            selectedFrequency=frequency;
            this.title=frequency.HasValue?title+" · "+frequency.Value.ToString("0",Tr)+" MHz":title;
            if(overlay)this.title+=data.RangeActive?" · Seçili aralık":" · Tüm frekanslar";
            this.axisTitle=axisTitle;this.hint=hint;
            System.Windows.Automation.AutomationProperties.SetName(this,title);
            frameDrawing=null;InvalidateVisual();
        }
        static Brush BrushOf(string value)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        FormattedText Format(string text,Brush brush,double size=12)=>new FormattedText(text,Tr,FlowDirection.LeftToRight,Face,size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double X(double value)=>plot.Left+(value-from)/(to-from)*plot.Width;

        static readonly MeasurementWork drawingWork=new MeasurementWork();
        CancellationTokenSource pendingDrawing;
        DrawingGroup busyDrawing;
        Size pendingSize;
        double pendingDpi;
        bool drawFailed;
        void CancelDrawing(){
            var pending=pendingDrawing;pendingDrawing=null;pending?.Cancel();
            busyDrawing=null;drawFailed=false;
        }
        protected override void OnRender(DrawingContext dc){
            var vector=SnapshotDrawing();
            if(screenBitmap!=null&&ReferenceEquals(screenSource,vector))
                dc.DrawImage(screenBitmap,new Rect(0,0,screenBitmap.Width,screenBitmap.Height));
            else dc.DrawDrawing(vector);
        }
        internal bool TryExportPlot(out MeasurementPng.Plot plot){
            plot=default(MeasurementPng.Plot);
            if(frameDrawing==null||!frameDrawing.IsFrozen||frameSize!=RenderSize||
                frameDpi!=VisualTreeHelper.GetDpi(this).PixelsPerDip||RenderSize.Width<140||RenderSize.Height<135)return false;
            var keys=series.Select(s=>new MeasurementPng.Key(s.Request.Group.Name,s.Request.Name,
                SeriesBrush(palette(),s.Request.Color,s.Request.Dashed&&s.Request.Group.Antenna==0).Color)).ToArray();
            plot=new MeasurementPng.Plot(frameDrawing,frameSize,keys);
            return true;
        }
        void Install(SweepDrawing ready,BitmapSource raster,bool remember){
            frameDrawing=ready.Drawing;plot=ready.Plot;yAxis=ready.Axis;
            frameSize=ready.Size;frameDpi=ready.Dpi;
            screenSource=ready.Drawing;screenBitmap=raster;
            if(remember&&overlay&&!Zoomed&&!plot.IsEmpty){
                previousSweepDrawing=ReferenceEquals(sweepData,data)?sweepDrawing:null;
                sweepDrawing=ready;sweepData=data;
                cachedSweepSource=ready.Drawing;cachedSweepBitmap=raster;
            }
        }
        DrawingGroup DrawingNotice(Size size,double dpi,string message){
            var p=palette();var result=new DrawingGroup();
            using(var dc=result.Open()){
                dc.DrawRoundedRectangle(BrushOf(p.Input),new Pen(BrushOf(p.Edge),1),new Rect(size),9,9);
                var label=new FormattedText(message,Tr,FlowDirection.LeftToRight,Face,13,BrushOf(p.Muted),dpi);
                label.MaxTextWidth=Math.Max(1,size.Width-26);
                dc.DrawText(label,new Point(13,13));
            }
            result.Freeze();return result;
        }
        internal DrawingGroup SnapshotDrawing(){
            var size=RenderSize;var dpi=VisualTreeHelper.GetDpi(this);
            double pixels=dpi.PixelsPerDip;
            if(frameDrawing!=null&&frameSize==size&&frameDpi==pixels)return frameDrawing;
            if(busyDrawing!=null&&pendingSize==size&&pendingDpi==pixels&&(pendingDrawing!=null||drawFailed))return busyDrawing;
            CancelDrawing();ClearHover();frameDrawing=null;plot=Rect.Empty;screenSource=null;screenBitmap=null;
            SweepDrawing saved=null;
            if(overlay&&!Zoomed&&ReferenceEquals(sweepData,data)){
                if(sweepDrawing!=null&&sweepDrawing.Fits(size,pixels))saved=sweepDrawing;
                else if(previousSweepDrawing!=null&&previousSweepDrawing.Fits(size,pixels)){
                    saved=previousSweepDrawing;previousSweepDrawing=sweepDrawing;sweepDrawing=saved;
                }
            }
            if(saved!=null){
                Install(saved,ReferenceEquals(saved.Drawing,cachedSweepSource)?cachedSweepBitmap:null,false);
                return frameDrawing;
            }
            long cost=ViewCost();
            var painter=new FramePainter(this,size,pixels,cost);
            if(cost<7000||size.Width<140||size.Height<135){
                Install(painter.Render(CancellationToken.None),null,true);
                return frameDrawing;
            }
            pendingSize=size;pendingDpi=pixels;
            busyDrawing=DrawingNotice(size,pixels,"Grafik çiziliyor…");
            var request=pendingDrawing=new CancellationTokenSource();
            _=DrawInBackground(painter,size,dpi,request);
            return busyDrawing;
        }
        async Task DrawInBackground(FramePainter painter,Size size,DpiScale dpi,CancellationTokenSource request){
            var token=request.Token;
            try{
                // A wheel/resize burst should only render its last viewport.
                await Task.Delay(24,token);
                SweepDrawing result=null;
                BitmapSource raster=null;
                using(await drawingWork.Enter(token)){
                    await MeasurementPng.RunSta(()=>{
                        result=painter.Render(token);
                        token.ThrowIfCancellationRequested();
                        if(result.Plot.IsEmpty)return;
                        double scale=Math.Min(1,Math.Sqrt(3000000.0/Math.Max(1,size.Width*dpi.DpiScaleX*size.Height*dpi.DpiScaleY)));
                        double sx=dpi.DpiScaleX*scale,sy=dpi.DpiScaleY*scale;
                        int w=Math.Max(1,(int)Math.Ceiling(size.Width*sx)),h=Math.Max(1,(int)Math.Ceiling(size.Height*sy));
                        try{
                            var visual=new DrawingVisual();
                            using(var c=visual.RenderOpen())c.DrawDrawing(result.Drawing);
                            var bitmap=new RenderTargetBitmap(w,h,96*sx,96*sy,PixelFormats.Pbgra32);
                            bitmap.Render(visual);bitmap.Freeze();raster=bitmap;
                        }catch(System.Runtime.InteropServices.COMException){
                            // Some virtual displays cannot allocate an offscreen bitmap.
                            // The unchanged frozen vector drawing remains usable.
                        }
                    },token);
                }
                if(pendingDrawing!=request||token.IsCancellationRequested||!IsVisible||RenderSize!=size||
                    VisualTreeHelper.GetDpi(this).PixelsPerDip!=dpi.PixelsPerDip)return;
                Install(result,raster,true);busyDrawing=null;InvalidateVisual();
            }catch(OperationCanceledException){}
            catch(Exception ex){
                if(pendingDrawing==request){
                    StartupReport.Record("measurement-drawing",ex);
                    drawFailed=true;
                    busyDrawing=DrawingNotice(size,dpi.PixelsPerDip,"Grafik çizilemedi. Görünümü değiştirip yeniden dene.");
                    InvalidateVisual();
                }
            }finally{
                if(pendingDrawing==request)pendingDrawing=null;
                request.Dispose();
            }
        }
        // Only immutable workbook data, copied settings and geometry leave the dispatcher.
        sealed class FramePainter {
            readonly PlotData.Frame data;
            readonly ThemePalette theme;
            readonly Typeface Face=new Typeface("Segoe UI");
            readonly string title,axisTitle,hint;
            readonly double from,to,dpi;
            readonly double? selectedFrequency,viewLow,viewHigh;
            readonly long cost;
            readonly bool Zoomed,overlay;
            readonly Size RenderSize;
            CancellationToken token;
            Rect plot=Rect.Empty;
            IntegerYAxis yAxis;
            List<PlotData.Series> series=>data.Series;
            double ActualWidth=>RenderSize.Width;
            double ActualHeight=>RenderSize.Height;
            internal FramePainter(MeasurementChart source,Size size,double dpi,long cost){
                data=source.data;var p=source.palette();
                theme=new ThemePalette{Id=p.Id,Ink=p.Ink,Input=p.Input,Edge=p.Edge,Muted=p.Muted,GridLine=p.GridLine};
                title=source.title;axisTitle=source.axisTitle;hint=source.hint;from=source.from;to=source.to;
                selectedFrequency=source.selectedFrequency;viewLow=source.viewLow;viewHigh=source.viewHigh;
                Zoomed=source.Zoomed;overlay=source.overlay;RenderSize=size;this.dpi=dpi;this.cost=cost;
            }
            internal SweepDrawing Render(CancellationToken cancellation){
                token=cancellation;token.ThrowIfCancellationRequested();
                var drawing=new DrawingGroup();
                using(var dc=drawing.Open())DrawFrame(dc);
                drawing.Freeze();token.ThrowIfCancellationRequested();
                return new SweepDrawing{Drawing=drawing,Plot=plot,Axis=yAxis,Size=RenderSize,Dpi=dpi};
            }
            FormattedText Format(string text,Brush brush,double size=12)=>
                new FormattedText(text,Tr,FlowDirection.LeftToRight,Face,size,brush,dpi);
            void DrawText(DrawingContext dc,string text,Brush brush,double x,double y,double size=12)=>
                dc.DrawText(Format(text,brush,size),new Point(x,y));
            double X(double value)=>plot.Left+(value-from)/(to-from)*plot.Width;
            double Y(double value)=>plot.Bottom-yAxis.Fraction(value)*plot.Height;
            Brush TraceBrush(ThemePalette p,PlotData.Series item)=>SeriesBrush(p,item.Request.Color,item.Request.Dashed&&item.Request.Group.Antenna==0);
            void DrawFrame(DrawingContext dc){
                var p=theme;var ink=BrushOf(p.Ink);var muted=BrushOf(p.Muted);
                dc.DrawRoundedRectangle(BrushOf(p.Input),new Pen(BrushOf(p.Edge),1),new Rect(RenderSize),9,9);
                if(ActualWidth<140||ActualHeight<135)return;
                bool compact=cost>65000;
                var heading=Format(title+(Zoomed?" · Yakınlaştırıldı":"")+(compact?" · Bağlantılı özet":""),ink,16);
                heading.MaxTextWidth=Math.Max(1,ActualWidth-32);heading.MaxLineCount=1;
                heading.Trimming=TextTrimming.CharacterEllipsis;
                dc.DrawText(heading,new System.Windows.Point(16,9));
                if(series.Count==0){
                    var note=Format(hint,muted,13);note.MaxTextWidth=Math.Max(1,ActualWidth-32);
                    var x=Math.Max(16,(ActualWidth-note.Width)/2);
                    dc.DrawText(note,new System.Windows.Point(x,Math.Max(40,(ActualHeight-note.Height)/2)));
                    return;
                }
                bool singleArea=series.All(item=>ReferenceEquals(item.Request.Group,series[0].Request.Group));
                bool legend=data.HasPA1||data.HasPA2;
                bool narrow=ActualWidth<390;
                bool difference=data.DifferenceMin.HasValue&&data.DifferenceMax.HasValue;
                int top=difference?(narrow?89:75):legend&&narrow?73:59;
                var antennaKeys=series.Where(item=>item.Request.Group.Antenna>0)
                    .GroupBy(item=>item.Request.Group).Take(7).Select(g=>g.First()).ToArray();
                if(antennaKeys.Length>0&&ActualWidth>=210){
                    bool severalAreas=antennaKeys.Select(a=>a.Request.Group.AreaName).Distinct().Skip(1).Any();
                    int slot=severalAreas?128:62;
                    int available=Math.Max(1,(int)(ActualWidth-32)/slot);
                    int shown=Math.Min(antennaKeys.Length,available);
                    for(int i=0;i<shown;i++){
                        var key=antennaKeys[i];var group=key.Request.Group;
                        int keyX=16+i*slot; string label=group.AntennaLabel+(severalAreas?" · "+group.AreaName:"");
                        var antennaText=Format(label,ink,11);
                        antennaText.MaxTextWidth=slot-17;antennaText.MaxLineCount=1;
                        antennaText.Trimming=TextTrimming.CharacterEllipsis;
                        dc.DrawLine(new Pen(TraceBrush(p,key),2),new Point(keyX,top+4),new Point(keyX+10,top+4));
                        dc.DrawText(antennaText,new Point(keyX+14,top-3));
                    }
                    top+=15;
                }
                var graphHeight=Math.Max(1,ActualHeight-top-45);
                yAxis=viewLow.HasValue?IntegerYAxis.Exact(viewLow.Value,viewHigh.Value,graphHeight):IntegerYAxis.Fit(data.Low,data.High,graphHeight);
                double width=yAxis.Count==0?0:Math.Max(Format(yAxis.Label(0,Tr),muted,11).Width,Format(yAxis.Label(yAxis.Count-1,Tr),muted,11).Width);
                int left=(int)Math.Max(48,Math.Min(ActualWidth*.44,width+16));
                plot=new Rect(left,top,Math.Max(1,ActualWidth-left-19),graphHeight);
                var grid=new Pen(BrushOf(p.GridLine),1);
                var axisLabel=Format(axisTitle+yAxis.ScaleSuffix,muted,11);
                axisLabel.MaxTextWidth=Math.Max(1,ActualWidth-32);
                axisLabel.Trimming=TextTrimming.CharacterEllipsis;
                dc.DrawText(axisLabel,new System.Windows.Point(16,34));
                if(difference){
                    void Stat(string name,PlotData.Extreme value,double y){
                        var stat=Format(name+": "+value.Value.ToString("G12",Tr)+" dB @ "+
                            value.Frequency.ToString("0",Tr)+" MHz",ink,11);
                        stat.MaxTextWidth=Math.Max(1,narrow?ActualWidth-34:(ActualWidth-48)/2);
                        stat.MaxLineCount=1;stat.Trimming=TextTrimming.CharacterEllipsis;
                        dc.DrawText(stat,new System.Windows.Point(narrow||name=="Maks"?16:ActualWidth/2, y));
                    }
                    Stat("Maks",data.DifferenceMax.Value,51);
                    Stat("Min",data.DifferenceMin.Value,narrow?65:51);
                }
                if(legend){
                    var keys=new[]{"PA 1","PA 2"}.Where(name=>name=="PA 1"?data.HasPA1:data.HasPA2).ToArray();
                    int keyX=Math.Max(16,(int)ActualWidth-17-keys.Length*55);
                    int legendY=narrow?59:41;
                    foreach(var name in keys){
                        var trace=series.FirstOrDefault(item=>item.Request.Name==name);
                        var keyBrush=singleArea&&trace!=null?TraceBrush(p,trace):muted;
                        dc.DrawLine(new Pen(keyBrush,1.8){DashStyle=name=="PA 2"?DashStyles.Dash:DashStyles.Solid},
                            new System.Windows.Point(keyX,legendY),new System.Windows.Point(keyX+17,legendY));
                        DrawText(dc,name,ink,keyX+21,legendY-7,11);
                        keyX+=55;
                    }
                    if(data.HasEstimates&&ActualWidth>=225){
                        int estimateX=narrow?21:Math.Max(78,(int)axisLabel.Width+31);
                        Diamond(dc,EstimateBrush,BrushOf(p.Input),estimateX,legendY);
                        DrawText(dc,"Tahmini",EstimateBrush,estimateX+10,legendY-7,11);
                    }
                }
                for(int i=0;i<yAxis.Count;i++){
                    double y=plot.Bottom-yAxis.TickFraction(i)*plot.Height;
                    dc.DrawLine(grid,new System.Windows.Point(plot.Left,y),new System.Windows.Point(plot.Right,y));
                    if(!yAxis.ShowLabel(i,plot.Height))continue;
                    var mark=Format(yAxis.Label(i,Tr),muted,11);
                    dc.DrawText(mark,new System.Windows.Point(Math.Max(2,plot.Left-8-mark.Width),y-mark.Height/2));
                }
                {
                    var unit=selectedFrequency.HasValue?1:25;
                    var slots=Math.Max(1,Math.Floor(plot.Width/68));
                    var minStep=Math.Max(unit,(to-from)/slots);
                    var decade=Math.Pow(10,Math.Floor(Math.Log10(minStep)));
                    double xstep=unit*Math.Ceiling(new[]{1.0,2,2.5,5,10,20}.First(v=>v*decade>=minStep)*decade/unit);
                    void Tick(double value){
                        double x=X(value);
                        dc.DrawLine(grid,new System.Windows.Point(x,plot.Top),new System.Windows.Point(x,plot.Bottom));
                        var mark=Format(value.ToString("0",Tr),muted,11);
                        double label=Math.Max(3,Math.Min(ActualWidth-3-mark.Width,x-mark.Width/2));
                        dc.DrawText(mark,new System.Windows.Point(label,plot.Bottom+6));
                    }
                    double first=Math.Ceiling(from/unit)*unit,last=Math.Floor(to/unit)*unit;
                    if(first<=last)Tick(first);
                    else {
                        var label=Format(from.ToString("G10",Tr)+" – "+to.ToString("G10",Tr),muted,11);
                        dc.DrawText(label,new System.Windows.Point(Math.Max(3,plot.Left+(plot.Width-label.Width)/2),plot.Bottom+6));
                    }
                    for(double tick=Math.Ceiling(from/xstep)*xstep;tick<=to;tick+=xstep)
                        if(tick>first&&tick<last&&X(tick)-X(first)>=37&&X(last)-X(tick)>=37)Tick(tick);
                    if(last>first&&X(last)-X(first)>=36)Tick(last);
                }
                if(data.HasDifference&&yAxis.Contains(0)){
                    double zero=Y(0);
                    dc.DrawLine(new Pen(muted,1){DashStyle=DashStyles.Dash},
                        new System.Windows.Point(plot.Left,zero),new System.Windows.Point(plot.Right,zero));
                    var label=Format("0 dB",muted,11);
                    dc.DrawText(label,new System.Windows.Point(plot.Right-label.Width-3,zero-label.Height-2));
                }
                dc.DrawLine(new Pen(muted,1),plot.BottomLeft,plot.BottomRight);
                dc.DrawLine(new Pen(muted,1),plot.TopLeft,plot.BottomLeft);
                var axis=Format(selectedFrequency.HasValue?"Ölçüm sırası":"Frekans (MHz)",muted);
                dc.DrawText(axis,new System.Windows.Point(plot.Left+(plot.Width-axis.Width)/2,plot.Bottom+24));
                dc.PushClip(new RectangleGeometry(plot));
                if(compact){
                    int columns=Math.Max(1,Math.Min((int)Math.Ceiling(plot.Width),16000/series.Count));
                    foreach(var s in series){token.ThrowIfCancellationRequested();DrawCompact(dc,s,TraceBrush(p,s),columns);}
                }else foreach(var s in series){token.ThrowIfCancellationRequested();DrawSeries(dc,s,TraceBrush(p,s));}
                if(overlay&&!compact){
                    var marks=series.SelectMany(s=>s.Sweep.Estimates);
                    var pink=EstimateBrush;var edge=BrushOf(p.Input);
                    foreach(var gap in marks)
                        if(gap.Frequency>=from&&gap.Frequency<=to)Diamond(dc,pink,edge,X(gap.Frequency),Y(gap.Estimate.Value));
                }
                dc.Pop();
            }
            // Draw real connected repeat lanes under the same bounded drawing
            // budget. Keep extrema as faint marks, never as invented vertical lines.
            void DrawCompact(DrawingContext dc,PlotData.Series series,Brush stroke,int count){
                DrawPreviewLinks(dc,series,stroke,Math.Max(32,14000/this.series.Count));
                var cols=PlotData.ScreenColumns(series,from,to,selectedFrequency.HasValue,count,token);
                var estimate=EstimateBrush;var edge=BrushOf(theme.Input);
                dc.PushOpacity(.26);
                for(int i=0;i<cols.Length;i++){
                    var c=cols[i];double x=plot.Left+(i+.5)*plot.Width/count;
                    if(c.Measured){
                        dc.DrawEllipse(stroke,null,new System.Windows.Point(x,Y(c.Max)),.9,.9);
                        if(Math.Abs(Y(c.Min)-Y(c.Max))>1)dc.DrawEllipse(stroke,null,new System.Windows.Point(x,Y(c.Min)),.9,.9);
                    }
                }
                dc.Pop();
                for(int i=0;i<cols.Length;i++)if(cols[i].Estimated)
                    Diamond(dc,estimate,edge,plot.Left+(i+.5)*plot.Width/count,Y(cols[i].Estimate));
            }
            void DrawPreviewLinks(DrawingContext dc,PlotData.Series series,Brush stroke,int budget){
                var points=PlotData.ConnectedPreview(series,from,to,selectedFrequency.HasValue,budget,token);
                var measured=new StreamGeometry();var forecast=new StreamGeometry();
                using(var real=measured.Open())
                using(var approximate=forecast.Open()){
                    foreach(var point in points){
                        var ctx=point.Estimated?approximate:real;
                        var p=new System.Windows.Point(X(point.X),Y(point.Y));
                        if(point.Start)ctx.BeginFigure(p,false,false);else ctx.LineTo(p,true,false);
                    }
                }
                measured.Freeze();forecast.Freeze();
                dc.DrawGeometry(null,new Pen(stroke,1.25){DashStyle=series.Request.Dashed?DashStyles.Dash:DashStyles.Solid},measured);
                if(!forecast.IsEmpty())dc.DrawGeometry(null,new Pen(EstimateBrush,1.15){DashStyle=DashStyles.Dot},forecast);
            }
            static void Circle(StreamGeometryContext ctx,System.Windows.Point point,double radius){
                var edge=new Size(radius,radius);
                var a=new System.Windows.Point(point.X-radius,point.Y);
                var b=new System.Windows.Point(point.X+radius,point.Y);
                ctx.BeginFigure(a,true,true);
                ctx.ArcTo(b,edge,0,false,SweepDirection.Clockwise,true,false);
                ctx.ArcTo(a,edge,0,false,SweepDirection.Clockwise,true,false);
            }
            void DrawSeries(DrawingContext dc,PlotData.Series s,Brush brush){
                if(s.Sweep!=null){DrawOverlaySeries(dc,s,brush);return;}
                if(s.Repeated)DrawPreviewLinks(dc,s,brush,Math.Max(32,14000/series.Count));
                var geometry=new StreamGeometry();
                var markers=new StreamGeometry{FillRule=FillRule.Nonzero};
                using(var ctx=geometry.Open())
                using(var dots=markers.Open()){
                    bool start=true;
                    var pixels=s.Repeated?new HashSet<int>():null;
                    int lastX=int.MinValue;
                    var points=s.Request.Group.Points;
                    int first=s.First,end=s.End;
                    if(Zoomed){
                        PlotData.ViewRows(s,from,to,selectedFrequency.HasValue,out first,out end);
                        first=Math.Max(s.First,first-1);end=Math.Min(s.End,end+1);
                    }
                    for(int i=first;i<end;i++){
                        if((i&1023)==0)token.ThrowIfCancellationRequested();
                        var at=points[i];
                        double val=s.Request.Read(at);if(double.IsNaN(val)){start=true;continue;}
                        var pt=new System.Windows.Point(X(selectedFrequency.HasValue?i-s.First+1:at.Frequency),Y(val));
                        bool isolated=!s.Repeated&&start&&(i+1==s.End||double.IsNaN(s.Request.Read(points[i+1])));
                        if(!s.Repeated){if(start){ctx.BeginFigure(pt,false,false);start=false;}else ctx.LineTo(pt,true,false);}
                        if(s.Repeated){
                            // Repeated pulse readings in the same display pixel are
                            // indistinguishable. Retain originals for hover and filters.
                            int px=(int)Math.Round(pt.X);
                            if(px!=lastX){pixels.Clear();lastX=px;}
                            if(pixels.Add((int)Math.Round(pt.Y)))Circle(dots,pt,1.8);
                        }else if(s.End-s.First<=300||isolated)Circle(dots,pt,2.5);
                    }
                }
                markers.Freeze();geometry.Freeze();
                if(!markers.IsEmpty())dc.DrawGeometry(brush,null,markers);
                if(!geometry.IsEmpty())dc.DrawGeometry(null,new Pen(brush,2){DashStyle=s.Request.Dashed?DashStyles.Dash:DashStyles.Solid},geometry);
            }
            Brush EstimateBrush=>BrushOf(theme.Id=="dark"?"#FF8BDB":"#97216F");
            static void Diamond(DrawingContext dc,Brush fill,Brush edge,double x,double y){
                var shape=new StreamGeometry();
                using(var ctx=shape.Open()){
                    ctx.BeginFigure(new System.Windows.Point(x,y-5),true,true);
                    ctx.LineTo(new System.Windows.Point(x+5,y),true,false);
                    ctx.LineTo(new System.Windows.Point(x,y+5),true,false);
                    ctx.LineTo(new System.Windows.Point(x-5,y),true,false);
                }
                shape.Freeze();dc.DrawGeometry(fill,new Pen(edge,1),shape);
            }
            void DrawOverlaySeries(DrawingContext dc,PlotData.Series s,Brush brush){
                var real=new StreamGeometry();
                var estimated=new StreamGeometry();
                using(var measured=real.Open())
                using(var forecast=estimated.Open()){
                    // One continuous polyline per repeat. The only corner is an
                    // actual sample, never an invented horizontal/vertical elbow.
                    foreach(var track in s.Sweep.Tracks){
                        token.ThrowIfCancellationRequested();
                        double lastFrequency=double.NaN;
                        bool lastEstimate=false;
                        foreach(var edge in track){
                            if(edge.RightFrequency<from)continue;
                            if(edge.LeftFrequency>to)break;
                            bool isEstimate=edge.StartEstimated||edge.EndEstimated;
                            var ctx=isEstimate?forecast:measured;
                            var start=new System.Windows.Point(X(edge.LeftFrequency),Y(edge.StartValue));
                            var end=new System.Windows.Point(X(edge.RightFrequency),Y(edge.EndValue));
                            if(lastFrequency!=edge.LeftFrequency||lastEstimate!=isEstimate)
                                ctx.BeginFigure(start,false,false);
                            ctx.LineTo(end,true,false);
                            lastFrequency=edge.RightFrequency;
                            lastEstimate=isEstimate;
                        }
                    }
                }
                real.Freeze();estimated.Freeze();
                var width=s.Sweep.Expected<=8?1.65:1.0;
                dc.DrawGeometry(null,new Pen(brush,width){DashStyle=s.Request.Dashed?DashStyles.Dash:DashStyles.Solid},real);
                if(!estimated.IsEmpty())dc.DrawGeometry(null,new Pen(EstimateBrush,1.15){DashStyle=DashStyles.Dot},estimated);
                // Keep individual real endpoints readable, including unpaired extra repeats.
                var pixels=new HashSet<int>();
                var markers=new StreamGeometry{FillRule=FillRule.Nonzero};
                var radius=s.Sweep.Blocks.Count<=30?1.65:0.85;
                using(var dots=markers.Open()){
                    foreach(var block in s.Sweep.Blocks.Values){
                        token.ThrowIfCancellationRequested();
                        if(block.Frequency<from)continue;
                        if(block.Frequency>to)break;
                        pixels.Clear();
                        double x=X(block.Frequency);
                        foreach(var value in block.Raw){
                            var y=Y(value);
                            if(pixels.Add((int)Math.Round(y)))Circle(dots,new System.Windows.Point(x,y),radius);
                        }
                    }
                }
                markers.Freeze();
                if(!markers.IsEmpty())dc.DrawGeometry(brush,null,markers);
            }
        }
        void DrawCrosshair(string readout,System.Windows.Point pointer){
            using(var dc=crosshair.RenderOpen()){
                var p=palette();double x=X(hover.Value);
                if(x<plot.Left||x>plot.Right)return;
                dc.DrawLine(new Pen(BrushOf(p.Muted),1){DashStyle=DashStyles.Dot},
                    new System.Windows.Point(x,plot.Top),new System.Windows.Point(x,plot.Bottom));
                if(ActualWidth<115||ActualHeight<100)return;
                var label=Format(readout,BrushOf(p.Ink),11.5);
                label.MaxTextWidth=Math.Min(330,ActualWidth-28);
                label.MaxTextHeight=Math.Max(18,ActualHeight-25);
                label.Trimming=TextTrimming.CharacterEllipsis;
                double w=Math.Min(label.Width+14,ActualWidth-12),h=label.Height+10;
                double left=pointer.X>ActualWidth/2?pointer.X-w-14:pointer.X+14;
                left=Math.Max(6,Math.Min(left,ActualWidth-w-6));
                double top=Math.Max(5,Math.Min(pointer.Y+12,ActualHeight-h-5));
                dc.DrawRoundedRectangle(BrushOf(p.Surface),new Pen(BrushOf(p.Edge),1),new Rect(left,top,w,h),6,6);
                dc.DrawText(label,new System.Windows.Point(left+7,top+5));
            }
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);QueueHover(e.GetPosition(this));
        }
        void QueueHover(System.Windows.Point point){
            if(series.Count==0||!plot.Contains(point)){ClearHover();return;}
            pendingPointer=point;
            if(!hoverClock.IsEnabled)hoverClock.Start();
        }
        void UpdateHover(System.Windows.Point pointer){
            if(series.Count==0||!plot.Contains(pointer))return;
            var x=from+(pointer.X-plot.Left)/plot.Width*(to-from);
            var target=selectedFrequency.HasValue?Math.Round(x,MidpointRounding.AwayFromZero):MeasurementWorkbook.Nominal(x);
            if(target==hover)return;
            var rows=new List<string>();
            foreach(var s in series){
                if(overlay){
                    if(!s.Sweep.Blocks.TryGetValue(target,out var block)||block.Raw.Count==0&&!block.Estimate.HasValue)continue;
                    if(rows.Count>=12){rows.Add("…");break;}
                    var summary=s.Request.Group.Name+" · "+s.Request.Name+": "+block.Raw.Count+" ölçüm";
                    if(block.Raw.Count>0){
                        double lower=block.Minimum,upper=block.Maximum;
                        summary+=" ("+lower.ToString("G6",Tr)+(lower==upper?"":" / "+upper.ToString("G6",Tr))+")";
                    }
                    if(block.ExtraCount>0)summary+=" · "+block.ExtraCount+" fazla, korundu";
                    if(block.Estimate.HasValue)summary+=" · "+block.EstimatedCount+" tahmini: "+block.Estimate.Value.ToString("G6",Tr);
                    rows.Add(summary);
                    continue;
                }
                var points=s.Request.Group.Points;
                int first=selectedFrequency.HasValue?s.First+(int)target-1:MeasurementWorkbook.LowerFrequency(points,target);
                for(int i=first;i>=s.First&&i<s.End&&(selectedFrequency.HasValue?i==first:points[i].Frequency==target);i++){
                    var value=s.Request.Read(points[i]);if(double.IsNaN(value))continue;
                    if(rows.Count==12){rows.Add("…");break;}
                    rows.Add(s.Request.Group.Name+(s.Request.Name.Length==0?"":" · "+s.Request.Name)+": "+value.ToString("G12",Tr));
                }
                if(rows.Count>12)break;
            }
            if(rows.Count==0){ClearHover();return;}
            hover=target;
            string readout=(selectedFrequency.HasValue?selectedFrequency.Value.ToString("0",Tr)+" MHz · Ölçüm "+target.ToString("0",Tr):target.ToString("0",Tr)+" MHz")+"\n"+string.Join("\n",rows);
            DrawCrosshair(readout,pointer);
        }
        protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);ClearHover();}
        void ClearHover(){
            hoverClock.Stop();pendingPointer=null;
            if(hover.HasValue){hover=null;using(crosshair.RenderOpen()){}}
        }
    }
}
