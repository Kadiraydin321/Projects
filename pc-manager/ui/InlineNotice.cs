using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PCManager {
    // A message belongs to a single action or field. Empty messages take no space.
    sealed class InlineNotice : TextBlock {
        string value;
        string tone;
        internal InlineNotice(string initial=""){
            TextWrapping=TextWrapping.Wrap;
            Margin=new Thickness(0,3,0,5);
            AutomationProperties.SetLiveSetting(this,AutomationLiveSetting.Polite);
            Text=initial;
        }
        internal new string Text {
            get=>value??"";
            set=>Set(value,"PingInk",null);
        }
        internal void Warn(string message)=>Set(message,"PingBad","Uyarı: ");
        internal void Error(string message)=>Set(message,"PingBad","Hata: ");
        internal void Success(string message)=>Set(message,"PingGood",null);
        void Set(string message,string key,string prefix){
            message=message??"";
            string shown=message.Length==0?"":prefix+message;
            bool changed=base.Text!=shown;
            if(!changed&&tone==key)return;
            value=message;tone=key;
            SetResourceReference(ForegroundProperty,key);
            FontWeight=key=="PingBad"?FontWeights.SemiBold:FontWeights.Normal;
            base.Text=shown;
            Visibility=shown.Length==0?Visibility.Collapsed:Visibility.Visible;
            if(changed&&IsVisible&&shown.Length!=0)
                UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        internal void ClearOnEdit(TextBox field)=>field.TextChanged+=(s,e)=>Text="";
        internal void FieldError(Control field,string message){
            Error(message);
            void Reveal(){if(field.IsVisible){field.Focus();BringIntoView();}}
            if(field.IsVisible)Reveal();
            else field.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(Reveal));
        }
    }
}
