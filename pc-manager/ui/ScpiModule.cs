using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

namespace PCManager {
    sealed partial class Screen {
        sealed class ScpiRow : INotifyPropertyChanged {
            internal ScpiProfile Profile {get;}
            internal ScpiState Active;
            internal string Busy,Error,TestResult;
            internal bool Testing;
            internal int Revision;
            internal ScpiRow(ScpiProfile profile){Profile=profile;}
            public string Name=>Profile.Name;
            public string Model=>Profile.Configuration.Model.Id;
            public string Visa=>Active==null?"—":ScpiVisa(Active);
            public string State=>Busy??(Active!=null?"Çalışıyor":Error!=null?"Kontrol gerekli":"Duruyor");
            public bool CanStart=>Busy==null&&Active==null;
            public bool CanStop=>Busy==null&&Active!=null;
            public event PropertyChangedEventHandler PropertyChanged;
            internal void Notify()=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(""));
        }
        readonly List<ScpiRow> simRows=new List<ScpiRow>();
        readonly ObservableCollection<ScpiRow> simVisibleRows=new ObservableCollection<ScpiRow>();
        readonly ComboBox simModel=new ComboBox{MinWidth=228,IsTextSearchEnabled=true};
        readonly TextBox simModelSearch=new TextBox{Width=105,MaxLength=36,ToolTip="Model kodunu yaz (ör. N5222B)."};
        readonly TextBox simVisaAddress=new TextBox{IsReadOnly=true,MinWidth=245,FontFamily=new FontFamily("Consolas")};
        readonly TextBox simTraffic=new TextBox{FontFamily=new FontFamily("Consolas"),IsReadOnly=true,AcceptsReturn=true,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Height=155};
        readonly CheckBox simFollow=new CheckBox{Content="Sona otomatik kaydır",IsChecked=true,Margin=new Thickness(0,0,0,6)};
        readonly TextBlock simTrafficTitle=Note(""),
            simCount=Note(""),simPageStatus=Note("");
        readonly DispatcherTimer simLogTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(600)};
        DataGrid simList;
        Button simAdd,simRemove,simProbe,simCopyVisa,simPrevious,simNext;
        WrapPanel simPagination;
        Expander simDiagnostics;
        readonly InlineNotice simSummary=new InlineNotice(),simNotification=new InlineNotice(),simManagement=new InlineNotice(),
            simCopyNotice=new InlineNotice(),simLastTest=new InlineNotice();
        bool simLoaded,simPolling,simSaving,simReadingTraffic;
        int simPage;
        ScpiRow SimSelection=>simList?.SelectedItem as ScpiRow;
        static void ScpiAutomationName(DependencyObject item,string title)=>System.Windows.Automation.AutomationProperties.SetName(item,title);

        UIElement BuildScpi(){
            simModel.ItemsSource=ScpiPlatform.Models;simModel.SelectedIndex=0;
            var panel=Section();
            panel.Children.Add(SectionTitle("Simülatör ekle",true));
            var choose=Buttons();panel.Children.Add(choose);
            FieldInto(choose,"Model ara",simModelSearch);
            FieldInto(choose,"Keysight modeli",simModel);
            simAdd=Add(choose,"Cihaz ekle ve başlat",async(s,e)=>await AddScpi());
            simAdd.Tag="primary";
            panel.Children.Add(Note("Liste ve eşzamanlı çalışma sınırı: "+ScpiCapacity.Limit+
                " cihaz. Her cihazın yerel portu otomatik atanır."));
            panel.Children.Add(simNotification);
            panel.Children.Add(SectionTitle("Simülatör listesi"));
            panel.Children.Add(simCount);

            simList=Table(new[]{"Cihaz|Name","Model|Model","Durum|State","VISA adresi|Visa"});
            simList.MinHeight=105;simList.MaxHeight=335;
            simList.Columns[0].MinWidth=83;simList.Columns[1].MinWidth=74;
            simList.Columns[2].MinWidth=78;simList.Columns[3].Width=new DataGridLength(2,DataGridLengthUnitType.Star);
            simList.Columns[3].MinWidth=140;
            simList.ItemsSource=simVisibleRows;
            simList.Columns.Add(ScpiActionColumn("Başlat","CanStart",false));
            simList.Columns.Add(ScpiActionColumn("Durdur","CanStop",true));
            simList.SelectionChanged+=(s,e)=>SelectScpiRow();
            ScpiAutomationName(simList,"Keysight cihazları");
            panel.Children.Add(simList);

            simPagination=Buttons();panel.Children.Add(simPagination);
            simPrevious=Add(simPagination,"Önceki",(s,e)=>{simPage--;RefreshVisibleScpi();});
            simNext=Add(simPagination,"Sonraki",(s,e)=>{simPage++;RefreshVisibleScpi();});
            simPagination.Children.Add(simPageStatus);

            panel.Children.Add(SectionTitle("Seçili cihaz"));
            var copy=Buttons();panel.Children.Add(copy);
            FieldInto(copy,"Seçili cihazın VISA adresi",simVisaAddress);
            simCopyVisa=Add(copy,"VISA adresini kopyala",async(s,e)=>await CopyScpiVisa());
            simCopyVisa.Tag="primary";
            panel.Children.Add(simCopyNotice);
            panel.Children.Add(simSummary);
            var manage=Buttons();panel.Children.Add(manage);
            simRemove=Add(manage,"Seçili cihazı kaldır",async(s,e)=>await RemoveScpi());
            Add(manage,"Listeyi yenile",async(s,e)=>await LoadScpi(true));
            panel.Children.Add(simManagement);

            var diagnostics=new StackPanel{Margin=new Thickness(0,6,0,0)};
            var diagnosticActions=Buttons();diagnostics.Children.Add(diagnosticActions);
            simProbe=Add(diagnosticActions,"Bağlantıyı test et (*IDN?)",async(s,e)=>await ProbeSelectedScpi());
            directScpiSelected=Add(diagnosticActions,"Seçili cihaza bağlan",async(s,e)=>await ConnectSelectedScpi());
            diagnostics.Children.Add(simLastTest);
            diagnostics.Children.Add(BuildDirectScpi());
            diagnostics.Children.Add(simTrafficTitle);
            diagnostics.Children.Add(simFollow);simFollow.Checked+=(s,e)=>simTraffic.ScrollToEnd();
            diagnostics.Children.Add(simTraffic);
            diagnostics.Children.Add(Note("RX: gelen komut; TX: giden yanıt. Simülatör gerçek cihazı veya RF çıkışını yönetmez."));
            simDiagnostics=new Expander{Header="Bağlantı testi ve mesajlar",Margin=new Thickness(0,7,0,0),Content=diagnostics};
            panel.Children.Add(simDiagnostics);
            var view=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            simLogTimer.Tick+=async(s,e)=>await RefreshSelectedScpiTraffic();
            void UpdateLogTimer(){if(view.IsVisible&&simDiagnostics.IsExpanded)simLogTimer.Start();else simLogTimer.Stop();}
            view.IsVisibleChanged+=(s,e)=>UpdateLogTimer();
            simDiagnostics.Expanded+=(s,e)=>UpdateLogTimer();simDiagnostics.Collapsed+=(s,e)=>UpdateLogTimer();
            simModelSearch.TextChanged+=(s,e)=>FilterScpiModels();
            simModel.SelectionChanged+=(s,e)=>RenderScpiSelection();
            RenderScpiSelection();return view;
        }
        void FilterScpiModels(){
            var query=simModelSearch.Text.Trim();
            var selected=simModel.SelectedItem as ScpiModel;
            var list=ScpiPlatform.Models.Where(m=>query.Length==0||
                m.ToString().IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
            simModel.ItemsSource=list;
            if(list.Length==0)simNotification.Warn("Bu kodla eşleşen model yok. Örnek: N5222B.");
            else simNotification.Text="";
            if(selected!=null&&list.Contains(selected))simModel.SelectedItem=selected;
            else if(list.Length>0)simModel.SelectedIndex=0;
            RenderScpiSelection();
        }
        DataGridTemplateColumn ScpiActionColumn(string title,string enabled,bool stop){
            var element=new FrameworkElementFactory(typeof(Button));
            element.SetValue(ContentControl.ContentProperty,title);
            element.SetValue(FrameworkElement.MarginProperty,new Thickness(2));
            element.SetValue(Control.PaddingProperty,new Thickness(4,0,4,0));
            element.SetBinding(UIElement.IsEnabledProperty,new Binding(enabled));
            element.AddHandler(Button.ClickEvent,new RoutedEventHandler(async(s,e)=>{
                if((s as FrameworkElement)?.DataContext is ScpiRow row){
                    simList.SelectedItem=row;e.Handled=true;await ChangeScpi(row,stop);
                }
            }));
            return new DataGridTemplateColumn{Header=title,Width=new DataGridLength(70),CellTemplate=new DataTemplate{VisualTree=element}};
        }
        void SelectScpiRow(){
            simTraffic.Text="";simCopyNotice.Text="";RenderScpiSelection();
        }
        void RefreshVisibleScpi(ScpiRow preferred=null){
            if(simList==null)return;
            var old=preferred??SimSelection;
            simPage=ScpiCapacity.NormalizePage(simRows.Count,simPage);
            var page=simRows.Skip(ScpiCapacity.PageOffset(simRows.Count,simPage)).Take(ScpiCapacity.Limit).ToArray();
            if(!simVisibleRows.SequenceEqual(page)){
                simVisibleRows.Clear();foreach(var row in page)simVisibleRows.Add(row);
            }
            if(old!=null&&page.Contains(old))simList.SelectedItem=old;
            else if(simList.SelectedItem==null&&page.Length>0)simList.SelectedIndex=0;
            RenderScpiSelection();
        }
        void RenderScpiSelection(){
            var row=SimSelection;
            var active=row?.Active;
            var total=simRows.Count;var running=simRows.Count(x=>x.Active!=null);
            simAdd.IsEnabled=simLoaded&&!simSaving&&simModel.SelectedItem!=null&&ScpiCapacity.CanAdd(total);
            simCount.Text=total>ScpiCapacity.Limit
                ? total+" eski kayıt · Yeni cihaz eklemek için kayıt sayısını "+ScpiCapacity.Limit+" sınırının altına indir."
                : total+" / "+ScpiCapacity.Limit+" cihaz · "+running+" çalışıyor";
            if(total==ScpiCapacity.Limit)simCount.Text+=" · Liste dolu";
            simPagination.Visibility=total>ScpiCapacity.Limit?Visibility.Visible:Visibility.Collapsed;
            simPageStatus.Text=(simPage+1)+" / "+(ScpiCapacity.LastPage(total)+1)+" sayfa";
            simPrevious.IsEnabled=simPage>0;simNext.IsEnabled=simPage<ScpiCapacity.LastPage(total);
            simRemove.IsEnabled=row!=null&&row.Busy==null&&active==null&&!simSaving;
            simCopyVisa.IsEnabled=active!=null&&row.Busy==null;
            simProbe.IsEnabled=active!=null&&row.Busy==null&&!row.Testing;
            var visa=active==null?"":ScpiVisa(active);
            if(simVisaAddress.Text!=visa){simVisaAddress.Text=visa;simCopyNotice.Text="";}
            if(row?.Error!=null)simSummary.Error(row.Name+": "+row.Error);
            else if(active!=null&&active.Host!=ScpiPlatform.LocalHost)
                simSummary.Warn("Bu cihaz önceki ağ ayarıyla çalışıyor. Durdurup başlatınca yerelde açılır.");
            else simSummary.Text=row==null?"":active==null?"VISA adresini görmek için cihazı başlat.":
                "VISA adresi hazır. Aynı bilgisayardaki istemciye yapıştır.";
            simTrafficTitle.Text=row==null?"Mesaj takibi: Bir cihaz seç.":"Mesaj takibi · "+row.Name;
            var test=row?.TestResult??"";
            if(test.StartsWith("Bağlantı testi başarısız:",StringComparison.Ordinal)||
               test.StartsWith("Model uyuşmuyor:",StringComparison.Ordinal))simLastTest.Error(test);
            else simLastTest.Text=test;
            RenderDirectScpi();
        }
        static string ScpiEndpoint(ScpiState value)=>value.Host+":"+value.Port.ToString(CultureInfo.InvariantCulture);
        static string ScpiVisa(ScpiState value)=>"TCPIP0::"+value.Host+"::"+value.Port.ToString(CultureInfo.InvariantCulture)+"::SOCKET";
        async Task CopyScpiVisa(){
            var row=SimSelection;var endpoint=row?.Active;
            if(endpoint==null||row.Busy!=null)return;
            var address=ScpiVisa(endpoint);
            for(int attempt=0;attempt<3;attempt++){
                if(closing||row!=SimSelection||row.Active?.Serialize()!=endpoint.Serialize())return;
                try{Clipboard.SetDataObject(address,true);simCopyNotice.Success("VISA adresi kopyalandı.");return;}
                catch(System.Runtime.InteropServices.ExternalException){if(attempt<2)await Task.Delay(65);}
            }
            simCopyNotice.Warn("Pano meşgul. Yeniden dene.");
        }
        async Task RefreshSelectedScpiTraffic(){
            var row=SimSelection;
            if(closing||simReadingTraffic||row==null)return;
            simReadingTraffic=true;
            try{
                var traffic=await Task.Run(()=>ScpiPlatform.Traffic(row.Profile.Id));
                if(!closing&&row==SimSelection&&simTraffic.Text!=traffic){
                    var scroll=simTraffic.VerticalOffset;simTraffic.Text=traffic;
                    if(simFollow.IsChecked==true)simTraffic.ScrollToEnd();else simTraffic.ScrollToVerticalOffset(scroll);
                }
            }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
            finally{simReadingTraffic=false;}
        }
        async Task ProbeSelectedScpi(){
            var row=SimSelection;
            if(row?.Active==null||row.Busy!=null||row.Testing)return;
            var endpoint=row.Active;var rev=row.Revision;
            row.Testing=true;row.TestResult="Bağlantı test ediliyor…";RenderScpiSelection();
            try{
                var result=await Task.Run(()=>ScpiPlatform.TestIdentity(row.Profile.Id,endpoint));
                var fields=result.Split(',');var model=fields.Length>1?fields[1].Trim():"tanınmadı";
                if(row.Revision==rev)row.TestResult=(string.Equals(model,endpoint.Model.Id,StringComparison.OrdinalIgnoreCase)?
                    "Bağlantı doğrulandı: ":"Model uyuşmuyor: ")+model+"\n*IDN? → "+result;
            }catch(Exception e){if(row.Revision==rev)row.TestResult="Bağlantı testi başarısız: "+e.Message;}
            finally{row.Testing=false;RenderScpiSelection();}
        }
        static bool SameScpiStatus(ScpiState a,ScpiState b)=>a?.Port==b?.Port&&a?.Host==b?.Host&&a?.Model.Id==b?.Model.Id;
        Task LoadScpi()=>LoadScpi(false);
        async Task LoadScpi(bool reload){
            if(closing||simList==null||simPolling||simSaving)return;
            simPolling=true;if(reload)simManagement.Text="Liste yenileniyor…";
            try{
                if(!simLoaded||reload){
                    var profiles=await Task.Run(()=>ScpiPlatform.LoadProfiles());
                    if(closing||simSaving)return;
                    var prior=simRows.ToDictionary(x=>x.Profile.Id);
                    var next=profiles.Select(p=>prior.TryGetValue(p.Id,out var existing)?existing:new ScpiRow(p)).ToList();
                    // Preserve a just-starting row during a refresh from another window.
                    next.AddRange(simRows.Where(x=>x.Busy!=null&&!next.Contains(x)));
                    simRows.Clear();simRows.AddRange(next);simLoaded=true;RefreshVisibleScpi();
                }
                var schedule=simRows.Where(x=>x.Busy==null).Select(x=>new{Row=x,Id=x.Profile.Id,x.Revision}).ToArray();
                var states=await Task.Run(()=>schedule.Select(x=>{
                    try{return new{x.Row,x.Revision,Status=ScpiPlatform.Status(x.Id),Error=(string)null};}
                    catch(Exception e){return new{x.Row,x.Revision,Status=(ScpiState)null,Error=e.Message};}
                }).ToArray());
                if(closing)return;
                bool changed=false;
                foreach(var result in states){
                    if(result.Row.Revision!=result.Revision||result.Row.Busy!=null||!simRows.Contains(result.Row))continue;
                    var row=result.Row;
                    if(result.Error==null){
                        bool statusChanged=!SameScpiStatus(row.Active,result.Status);
                        bool recovered=row.Error?.StartsWith("Durum okunamadı: ",StringComparison.Ordinal)==true;
                        if(!statusChanged&&!recovered)continue;
                        row.Active=result.Status;
                        if(recovered)row.Error=null;
                    }else if(row.Error==null)row.Error="Durum okunamadı: "+result.Error;
                    else continue;
                    row.Notify();changed=true;
                }
                if(changed)RenderScpiSelection();if(reload)simManagement.Success("Cihaz listesi yenilendi.");
            }catch(Exception e){if(!closing)simManagement.Error("Cihaz listesi okunamadı: "+e.Message);}
            finally{simPolling=false;}
        }
        async Task AddScpi(){
            if(closing||simSaving||!simLoaded||!ScpiCapacity.CanAdd(simRows.Count))return;
            if(!(simModel.SelectedItem is ScpiModel model))return;
            var names=new HashSet<string>(simRows.Select(x=>x.Name),StringComparer.OrdinalIgnoreCase);
            var name=model.Id;
            for(int i=2;names.Contains(name);i++)name=model.Id+" ("+i.ToString(CultureInfo.InvariantCulture)+")";
            var profile=ScpiPlatform.Profile(Guid.NewGuid(),name,ScpiPlatform.LocalHost,"0",model.Id);
            ScpiRow row=null;simSaving=true;RenderScpiSelection();
            try{
                await Task.Run(()=>ScpiPlatform.AddLocalProfile(profile));
                if(closing)return;
                row=new ScpiRow(profile);simRows.Add(row);simPage=0;
                simNotification.Text="";RefreshVisibleScpi(row);
            }catch(Exception e){if(!closing)simNotification.Error("Cihaz eklenemedi: "+e.Message);}
            finally{simSaving=false;if(!closing)RenderScpiSelection();}
            if(row!=null&&!closing)await ChangeScpi(row,false);
        }
        async Task RemoveScpi(){
            var row=SimSelection;
            if(closing||simSaving||!simLoaded||row==null||row.Busy!=null||row.Active!=null)return;
            if(MessageBox.Show(this,row.Name+" kayıtlı cihazlardan kaldırılsın mı?",Title,
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            row.Busy="Kaldırılıyor…";row.Revision++;row.Notify();simSaving=true;RenderScpiSelection();
            try{
                await Task.Run(()=>{ScpiPlatform.RemoveProfile(row.Profile.Id);ScpiPlatform.DeleteSavedTraffic(row.Profile.Id);});
                simRows.Remove(row);simManagement.Success(row.Name+" kaldırıldı.");RefreshVisibleScpi();
            }catch(Exception e){if(!closing)simManagement.Error(row.Name+" kaldırılamadı: "+e.Message);}
            finally{row.Busy=null;row.Notify();simSaving=false;if(!closing)RenderScpiSelection();}
        }
        async Task ChangeScpi(ScpiRow row,bool stop){
            if(closing||row==null||row.Busy!=null||!simRows.Contains(row))return;
            var profile=row.Profile;
            row.Revision++;row.Error=null;row.TestResult=null;row.Busy=stop?"Durduruluyor…":"Başlatılıyor…";
            row.Notify();RenderScpiSelection();
            try{
                if(stop){
                    await Task.Run(()=>ScpiPlatform.Stop(profile.Id));row.Active=null;
                }else row.Active=await Task.Run(()=>ScpiPlatform.Start(profile.Id,profile.Configuration));
            }catch(Exception e){row.Error=(stop?"Durdurulamadı: ":"Başlatılamadı: ")+e.Message;}
            finally{row.Busy=null;row.Notify();if(!closing){RenderScpiSelection();await LoadScpi();}}
        }
    }
}
