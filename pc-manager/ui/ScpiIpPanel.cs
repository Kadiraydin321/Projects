using System;
using System.IO;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PCManager {
    sealed partial class Screen {
        readonly TextBox directScpiQuery=new TextBox{Text="*IDN?",MaxLength=4096,MinWidth=155,Width=225};
        readonly TextBox directScpiReply=new TextBox{IsReadOnly=true,AcceptsReturn=true,FontFamily=new FontFamily("Consolas"),
            TextWrapping=TextWrapping.Wrap,MinHeight=52,MaxHeight=148,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        readonly InlineNotice directScpiStatus=new InlineNotice("Bağlı değil."), directQueryNotice=new InlineNotice();
        Button directScpiSelected,directScpiStop,directScpiSend;
        Expander directScpiPanel;
        ScpiIpClient directClient;
        bool directBusy;

        UIElement BuildDirectScpi(){
            var body=new StackPanel{Margin=new Thickness(0,3,0,8)};
            body.Children.Add(directScpiStatus);
            var queries=Buttons();
            FieldInto(queries,"SCPI sorgusu",directScpiQuery);
            directScpiSend=Add(queries,"Sorgula",async(s,e)=>await QueryDirectScpi());
            directScpiStop=Add(queries,"Bağlantıyı kapat",(s,e)=>DisconnectDirectScpi("Bağlantı kapatıldı."));
            body.Children.Add(queries);body.Children.Add(directQueryNotice);body.Children.Add(directScpiReply);
            directQueryNotice.ClearOnEdit(directScpiQuery);
            directScpiQuery.KeyDown+=async(s,e)=>{if(e.Key==Key.Enter&&directScpiSend.IsEnabled){e.Handled=true;await QueryDirectScpi();}};
            Closed+=(s,e)=>directClient?.Dispose();
            directScpiPanel=new Expander{Header="SCPI sorgusu gönder",Content=body,Margin=new Thickness(0,9,0,7)};
            RenderDirectScpi();return directScpiPanel;
        }
        static void FieldInto(WrapPanel root,string label,Control control){
            System.Windows.Automation.AutomationProperties.SetName(control,label);
            root.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,7,6)});
            control.Margin=new Thickness(0,0,8,6);root.Children.Add(control);
        }
        async Task ConnectSelectedScpi(){
            var row=SimSelection;var state=row?.Active;
            if(state==null||row.Busy!=null||directBusy||state.Host!=ScpiPlatform.LocalHost)return;
            if(directClient!=null)DisconnectDirectScpi("");
            directScpiPanel.IsExpanded=true;
            directBusy=true;directScpiStatus.Text="Bağlanılıyor: "+row.Name;
            directScpiReply.Text="";directQueryNotice.Text="";RenderDirectScpi();
            try{
                var connection=await Task.Run(()=>ScpiIpClient.Open(ScpiEndpoint(state),state.Model.Id));
                if(closing){connection.Dispose();return;}
                directClient=connection;
                directScpiStatus.Text="Bağlı: "+row.Name+" · "+ScpiEndpoint(state);
                directScpiReply.Text=connection.Identity;
            }catch(Exception e)when(e is ArgumentException||e is InvalidDataException||e is IOException||e is SocketException||e is TimeoutException){
                if(!closing)directScpiStatus.Error("Bağlanamadı: "+e.Message);
            }finally{directBusy=false;RenderDirectScpi();}
        }
        void RenderDirectScpi(){
            if(directScpiSend==null||closing)return;
            bool connected=directClient!=null;
            directScpiStop.IsEnabled=connected;directScpiSend.IsEnabled=!directBusy&&connected;
            directScpiQuery.IsEnabled=!directBusy&&connected;
            if(directScpiSelected!=null)
                directScpiSelected.IsEnabled=!directBusy&&SimSelection?.Active?.Host==ScpiPlatform.LocalHost&&SimSelection.Busy==null;
        }
        void DisconnectDirectScpi(string message){
            var old=directClient;directClient=null;old?.Dispose();
            if(!closing){directScpiStatus.Text=message;RenderDirectScpi();}
        }
        async Task QueryDirectScpi(){
            var session=directClient;if(session==null||directBusy)return;
            string query;
            try{query=ScpiIpClient.ValidateQuery(directScpiQuery.Text);}
            catch(ArgumentException e){directQueryNotice.FieldError(directScpiQuery,e.Message);return;}
            directQueryNotice.Text="";
            directBusy=true;RenderDirectScpi();
            try{
                var reply=await Task.Run(()=>session.Query(query));
                if(!closing&&directClient==session){
                    directScpiStatus.Text="Bağlı: "+session.Model;
                    directScpiReply.Text=reply.Length==0?"(Boş yanıt)":reply;
                }
            }catch(Exception e)when(e is InvalidDataException||e is IOException||e is SocketException||e is TimeoutException||e is ObjectDisposedException){
                if(!closing&&directClient==session){DisconnectDirectScpi("Bağlı değil.");directQueryNotice.Error("Sorgu tamamlanamadı, bağlantı kapandı: "+e.Message);}
            }finally{directBusy=false;RenderDirectScpi();}
        }
    }
}
