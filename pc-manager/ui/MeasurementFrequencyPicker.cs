using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace PCManager {
    // The full sweep stays available without expanding the list of frequencies.
    internal sealed class MeasurementFrequencyPicker {
        readonly TextBlock label=new TextBlock{Text="Frekans (MHz)",VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(0,0,7,6)};
        readonly TextBox input=new TextBox{Width=95,MaxLength=16,Margin=new Thickness(0,0,6,6)};
        readonly Button go=new Button{Content="Git",Margin=new Thickness(0,0,6,6)};
        readonly Button all=new Button{Content="Tüm frekanslar",Margin=new Thickness(0,0,6,6)};
        readonly WrapPanel results=new WrapPanel();
        readonly InlineNotice notice=new InlineNotice();
        int[] values=Array.Empty<int>(),matches=Array.Empty<int>();
        bool updating;
        internal event Action Changed;
        internal int? Selected{get;private set;}
        internal MeasurementFrequencyPicker(WrapPanel bar,StackPanel controls){
            AutomationProperties.SetName(input,"Frekans (MHz)");
            AutomationProperties.SetLabeledBy(input,label);
            AutomationProperties.SetHelpText(input,"Frekansı MHz olarak yaz; Enter ile grafiğe git.");
            AutomationProperties.SetName(go,"Yazılan frekansa git");
            input.ToolTip="Örnek: 1025. Enter ile grafiğe git.";
            bar.Children.Add(label);bar.Children.Add(input);bar.Children.Add(go);bar.Children.Add(all);
            controls.Children.Add(results);controls.Children.Add(notice);
            input.TextChanged+=(s,e)=>ShowSuggestions();
            input.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Enter){e.Handled=true;Apply();}
                else if(e.Key==Key.Escape){e.Handled=true;SetSelection(Selected);}
                else if(e.Key==Key.Down&&results.Children.Count>0){
                    e.Handled=true;((Button)results.Children[0]).Focus();
                }
            };
            go.Click+=(s,e)=>Apply();
            all.Click+=(s,e)=>SetSelection(null);
            Reset(Array.Empty<int>(),null);
        }
        internal void Reset(int[] frequencies,int? selected,bool withinRange=false){
            values=frequencies;
            all.Content=withinRange?"Aralıktaki tüm ölçümler":"Tüm frekanslar";
            all.ToolTip=withinRange?"Tek frekans seçimini kaldır, yalnız uygulanan aralığı göster.":
                "Tek frekans seçimini kaldır ve tüm ölçümleri göster.";
            label.IsEnabled=input.IsEnabled=go.IsEnabled=all.IsEnabled=values.Length>0;
            SetSelection(selected);
        }
        void SetSelection(int? value){
            bool changed=value!=Selected;
            Selected=value;
            updating=true;
            try{input.Text=value?.ToString(CultureInfo.InvariantCulture)??"";}
            finally{updating=false;}
            matches=Array.Empty<int>();results.Children.Clear();
            results.Visibility=Visibility.Collapsed;notice.Text="";
            all.Tag=values.Length>0&&!value.HasValue?"primary":null;
            if(changed)Changed?.Invoke();
        }
        void ShowSuggestions(){
            if(updating)return;
            notice.Text="";matches=Array.Empty<int>();results.Children.Clear();
            if(FrequencyLookup.TryQuery(input.Text,out int prefix,out bool explicitUnit)&&!explicitUnit)
                matches=FrequencyLookup.Suggest(values,prefix,7);
            for(int i=0;i<Math.Min(6,matches.Length);i++){
                int frequency=matches[i];
                var b=new Button{Content=frequency.ToString(CultureInfo.InvariantCulture)+" MHz",Tag="frequency-suggestion",
                    Margin=new Thickness(0,0,6,5)};
                b.Click+=(s,e)=>{SetSelection(frequency);input.Focus();input.SelectAll();};
                results.Children.Add(b);
            }
            results.Visibility=results.Children.Count==0?Visibility.Collapsed:Visibility.Visible;
        }
        void Apply(){
            if(!input.IsEnabled)return;
            if(!FrequencyLookup.TryQuery(input.Text,out int value,out bool explicitUnit)){
                notice.FieldError(input,"Frekansı tam sayı olarak MHz cinsinden yaz. Örnek: 1025.");return;
            }
            if(FrequencyLookup.Contains(values,value)){SetSelection(value);input.Focus();input.SelectAll();return;}
            if(!explicitUnit&&matches.Length==1){SetSelection(matches[0]);input.Focus();input.SelectAll();return;}
            if(matches.Length>0&&!explicitUnit)notice.Warn("Birden fazla sonuç var. Yazmaya devam et veya bir öneriyi seç.");
            else notice.FieldError(input,"Bu frekansta ölçüm yok. Başka bir frekans yaz.");
        }
    }
}
