using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace PCManager {
    // Shared by the RF pages. No frequencies are rounded or inserted.
    sealed class RfFrequencyRange : StackPanel {
        readonly TextBox startInput,endInput;
        readonly InlineNotice notice=new InlineNotice();
        double? low,high;
        internal event Action Changed;
        internal bool Active=>low.HasValue||high.HasValue;
        static readonly CultureInfo Turkish=CultureInfo.GetCultureInfo("tr-TR");

        internal RfFrequencyRange(){
            var bar=new WrapPanel{Margin=new Thickness(0,1,0,0)};
            Children.Add(bar);
            bar.Children.Add(Label("MHz aralığı"));
            startInput=Field("Başlangıç frekansı (MHz)");
            endInput=Field("Bitiş frekansı (MHz)");
            bar.Children.Add(Label("Başlangıç"));
            bar.Children.Add(startInput);
            bar.Children.Add(Label("Bitiş"));
            bar.Children.Add(endInput);
            var apply=new Button{Content="Aralığı uygula",Margin=new Thickness(0,0,6,6)};
            var reset=new Button{Content="Aralığı temizle",Margin=new Thickness(0,0,6,6),
                ToolTip="Frekans aralığını temizle ve tüm ölçümleri göster."};
            AutomationProperties.SetName(apply,"Frekans aralığını uygula");
            AutomationProperties.SetName(reset,"Frekans aralığını temizle");
            bar.Children.Add(apply);bar.Children.Add(reset);Children.Add(notice);
            apply.Click+=(s,e)=>Apply();
            reset.Click+=(s,e)=>{Reset();Changed?.Invoke();};
            startInput.KeyDown+=Enter;endInput.KeyDown+=Enter;
            startInput.TextChanged+=(s,e)=>notice.Text="";
            endInput.TextChanged+=(s,e)=>notice.Text="";
            IsEnabled=false;
        }
        static TextBlock Label(string text)=>new TextBlock{Text=text,VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(0,0,6,6)};
        static TextBox Field(string name){
            var result=new TextBox{Width=86,MaxLength=48,Margin=new Thickness(0,0,9,6),
                ToolTip="MHz cinsinden. Bu uç için sınır yoksa boş bırak."};
            AutomationProperties.SetName(result,name);
            return result;
        }
        void Enter(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;Apply();}}
        internal void Reset(){
            low=high=null;startInput.Clear();endInput.Clear();notice.Text="";
        }
        static bool ReadBound(string text,out double? frequency){
            frequency=null;
            if(string.IsNullOrWhiteSpace(text))return true;
            text=text.Trim();
            if(text.EndsWith("MHz",StringComparison.OrdinalIgnoreCase))text=text.Substring(0,text.Length-3).TrimEnd();
            if(!(double.TryParse(text,NumberStyles.Float,Turkish,out double value)||
                double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value))||
                double.IsNaN(value)||double.IsInfinity(value)||value<0)return false;
            frequency=value;return true;
        }
        void Apply(){
            if(!IsEnabled)return;
            const string message="Sıfır veya pozitif bir frekans yaz (MHz), ya da alanı boş bırak.";
            if(!ReadBound(startInput.Text,out var start)){notice.FieldError(startInput,message);return;}
            if(!ReadBound(endInput.Text,out var end)){notice.FieldError(endInput,message);return;}
            if(start.HasValue&&end.HasValue&&start.Value>end.Value){
                notice.FieldError(endInput,"Bitiş frekansı başlangıç frekansından küçük olamaz.");return;
            }
            low=start;high=end;Changed?.Invoke();
        }
        // Sorted measurements only. Lower/upper bound preserve all samples
        // matching either edge, even if they share the same frequency.
        internal void Slice(int count,Func<int,double> mhz,out int first,out int length){
            int start=0,end=count;
            if(low.HasValue){
                int upper=count;
                while(start<upper){int mid=start+(upper-start)/2;if(mhz(mid)<low.Value)start=mid+1;else upper=mid;}
            }
            if(high.HasValue){
                int lower=start;
                while(lower<end){int mid=lower+(end-lower)/2;if(mhz(mid)<=high.Value)lower=mid+1;else end=mid;}
            }
            first=start;length=end-start;
        }
        internal void ReportCount(int visible,int total){
            if(visible==0&&Active){notice.Warn("Bu aralıkta ölçüm yok. Aralığı değiştir ya da temizle.");return;}
            notice.Text=Active?visible.ToString("N0",Turkish)+" / "+total.ToString("N0",Turkish)+" ölçüm gösteriliyor.":"";
        }
    }
}
