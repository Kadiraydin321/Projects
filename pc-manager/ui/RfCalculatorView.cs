using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        static readonly CultureInfo RfCulture=CultureInfo.GetCultureInfo("tr-TR");
        UIElement BuildRfCalculator(){
            var tabs=new TabControl{Margin=new Thickness(12,8,12,8)};
            tabs.Items.Add(new TabItem{Header="Güç ve gerilim",Content=RfPowerView()});
            tabs.Items.Add(new TabItem{Header="VSWR ve S11",Content=RfMatchView()});
            tabs.Items.Add(new TabItem{Header="Kablo gecikmesi",Content=RfCableView()});
            return tabs;
        }
        static ScrollViewer RfScroll(StackPanel content)=>new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        static TextBox RfBox(string value)=>new TextBox{Text=value,MaxLength=48,MinWidth=140};
        static ComboBox RfChoices(params string[] choices)=>new ComboBox{ItemsSource=choices,SelectedIndex=0};
        static string RfNumber(double value) {
            if(double.IsPositiveInfinity(value))return "∞";
            if(double.IsNegativeInfinity(value))return "−∞";
            return value==0?"0":value.ToString("G8",RfCulture);
        }
        static double RfRead(TextBox box,string field) {
            if(RfCalculatorMath.TryNumber(box.Text,out var value))return value;
            throw new ArgumentException(field+" için geçerli bir sayı gir.");
        }
        static void RfResult(StackPanel panel,Func<string> run) {
            var value=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
                VerticalContentAlignment=VerticalAlignment.Top,Padding=new Thickness(10),MinHeight=88};
            System.Windows.Automation.AutomationProperties.SetName(value,"Hesaplama sonucu");
            var notice=new InlineNotice();
            var buttons=Buttons();panel.Children.Add(buttons);
            var calculate=Add(buttons,"Hesapla",(s,e)=>{
                notice.Text="";
                try{value.Text=run();}
                catch(ArgumentException error){value.Clear();notice.Error(error.Message);}
            });
            calculate.IsDefault=true;calculate.Tag="primary";
            panel.Children.Add(notice);panel.Children.Add(SectionTitle("Sonuç"));panel.Children.Add(value);
        }
        static UIElement RfPowerView(){
            var panel=Section();panel.Children.Add(SectionTitle("Bir güç veya gerilim değeri gir",true));
            var unit=RfChoices("dBm","W","mW","V RMS");var input=RfBox("0");var load=RfBox("50");
            Field(panel,"Giriş birimi",unit);Field(panel,"Giriş değeri",input);Field(panel,"Yük direnci (Ω)",load);
            panel.Children.Add(Note("Gerilim hesabı dirençli bir yük içindir. Çıkış, yük üzerindeki RMS gerilimidir."));
            RfResult(panel,()=>{
                var r=RfCalculatorMath.Power(RfRead(input,"Giriş değeri"),(RfCalculatorMath.PowerUnit)unit.SelectedIndex,RfRead(load,"Yük direnci"));
                return RfNumber(r.Dbm)+" dBm\n"+RfNumber(r.Watts)+" W\n"+RfNumber(r.Vrms)+" V RMS";
            });
            return RfScroll(panel);
        }
        static UIElement RfMatchView(){
            var panel=Section();panel.Children.Add(SectionTitle("Pasif yükte yansımayı hesapla",true));
            var unit=RfChoices("Geri dönüş kaybı (pozitif dB)","S11 (negatif dB)","VSWR (2:1 için 2 yaz)");var input=RfBox("20");
            Field(panel,"Ölçüm türü",unit);Field(panel,"Ölçüm değeri",input);
            RfResult(panel,()=>{
                var r=RfCalculatorMath.Match(RfRead(input,"Ölçüm değeri"),(RfCalculatorMath.MatchUnit)unit.SelectedIndex);
                return "Geri dönüş kaybı: "+RfNumber(r.ReturnLoss)+" dB\nS11: "+RfNumber(r.S11)+" dB\nVSWR: "+
                    RfNumber(r.Vswr)+(double.IsInfinity(r.Vswr)?"":":1")+"\nYansıma katsayısı: "+RfNumber(r.Reflection)+
                    "\nYansıyan güç: %"+RfNumber(r.ReflectedPercent);
            });
            return RfScroll(panel);
        }
        static UIElement RfCableView(){
            var panel=Section();panel.Children.Add(SectionTitle("Fiziksel uzunluk ve gecikme",true));
            var unit=RfChoices("Tek yön gecikme (ns)","Gidiş-dönüş gecikme, TDR (ns)","Kablo uzunluğu (m)");
            var input=RfBox("10");var speed=RfBox("0,66");var unitHint=Note("TDR’de ham gidiş-dönüş süresi girilir. Cihaz tek yön süresi gösteriyorsa tek yön seç.");
            Field(panel,"Ölçüm türü",unit);Field(panel,"Ölçüm değeri",input);Field(panel,"Kablonun hız faktörü (0–1)",speed);
            panel.Children.Add(unitHint);
            RfResult(panel,()=>{
                var r=RfCalculatorMath.Cable(RfRead(input,"Ölçüm değeri"),unit.SelectedIndex==2,RfRead(speed,"Hız faktörü"),unit.SelectedIndex==1);
                return "Fiziksel uzunluk: "+RfNumber(r.Metres)+" m\nTek yön gecikme: "+RfNumber(r.OneWayNs)+
                    " ns\nGidiş-dönüş gecikme: "+RfNumber(r.RoundTripNs)+" ns";
            });
            return RfScroll(panel);
        }
    }
}
