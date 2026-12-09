using System;
using System.Globalization;
using System.Linq;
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
            tabs.Items.Add(new TabItem{Header="Kablo kaybı",Content=RfCableLossView()});
            tabs.Items.Add(new TabItem{Header="Serbest uzay kaybı",Content=RfFreeSpaceView()});
            tabs.Items.Add(new TabItem{Header="Darbe ve güç",Content=RfPulseView()});
            tabs.Items.Add(new TabItem{Header="Dalga boyu ve faz",Content=RfElectricalLengthView()});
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
        static void RfResult(StackPanel panel,Func<string> run,params Control[] inputs) {
            var value=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
                VerticalContentAlignment=VerticalAlignment.Top,Padding=new Thickness(10),MinHeight=88};
            System.Windows.Automation.AutomationProperties.SetName(value,"Hesaplama sonucu");
            var notice=new InlineNotice();
            foreach(var input in inputs){
                if(input is TextBox text)text.TextChanged+=(s,e)=>{value.Clear();notice.Text="";};
                if(input is ComboBox combo)combo.SelectionChanged+=(s,e)=>{value.Clear();notice.Text="";};
            }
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
        static void RfGuidedInput(StackPanel panel,ComboBox type,TextBox box,string[] labels,string[] examples){
            Field(panel,"Elindeki değer",type);
            Field(panel,labels[0],box);
            var caption=System.Windows.Automation.AutomationProperties.GetLabeledBy(box) as TextBlock;
            var hint=Note("");hint.Margin=new Thickness(0,0,0,5);panel.Children.Add(hint);
            void UpdateHint(){
                int index=type.SelectedIndex;
                if(index<0)return;
                caption.Text=labels[index];hint.Text=examples[index];
                System.Windows.Automation.AutomationProperties.SetHelpText(box,examples[index]);
            }
            type.SelectionChanged+=(s,e)=>{box.Clear();UpdateHint();};
            UpdateHint();
        }
        static UIElement RfMatchView(){
            var panel=Section();panel.Children.Add(SectionTitle("Yansıyan gücü hesapla",true));
            panel.Children.Add(Note("Cihaz ekranında gördüğün ölçüm türünü seç, sayıyı gir ve Hesapla’ya bas. Bu ekran ölçüm yapmaz; tek bir değerden diğer gösterimleri ve geri yansıyan güç yüzdesini hesaplar."));
            var unit=RfChoices("Geri dönüş kaybı (dB)","S11 (dB)","VSWR (oran)");
            var input=RfBox("");
            string[] labels={"Geri dönüş kaybı (dB)","S11 (dB)","VSWR (ilk sayı)"};
            RfGuidedInput(panel,unit,input,labels,new[]{
                "Cihazda Return Loss 20 dB yazıyorsa 20 gir. Değer büyüdükçe yansıma azalır.",
                "Cihazda S11 −20 dB yazıyorsa -20 gir. Eksi işaretini koru. Değer daha negatif oldukça yansıma azalır.",
                "Cihazda VSWR 2:1 yazıyorsa yalnızca 2 gir. Oran 1:1’e yaklaştıkça yansıma azalır."
            });
            RfResult(panel,()=>{
                var r=RfCalculatorMath.Match(RfRead(input,labels[unit.SelectedIndex]),(RfCalculatorMath.MatchUnit)unit.SelectedIndex);
                return "Geri yansıyan güç: %"+RfNumber(r.ReflectedPercent)+" (gelen gücün yüzdesi)"+
                    "\nGeri dönüş kaybı: "+RfNumber(r.ReturnLoss)+" dB\nS11: "+RfNumber(r.S11)+" dB\nVSWR: "+
                    RfNumber(r.Vswr)+":1"+"\nYansıma katsayısı (büyüklük): "+RfNumber(r.Reflection);
            },unit,input);
            return RfScroll(panel);
        }
        static WrapPanel RfRow(StackPanel panel){
            var row=new WrapPanel();panel.Children.Add(row);return row;
        }
        static void RfField(WrapPanel row,string label,Control input,double width=154){
            var field=new StackPanel{Width=width,Margin=new Thickness(0,0,10,0)};
            if(input is TextBox box)box.MinWidth=0;
            Field(field,label,input);row.Children.Add(field);
        }
        static UIElement RfCableLossView(){
            var panel=Section();panel.Children.Add(SectionTitle("Kablo kaybı ve çıkış seviyesi",true));
            const string custom="Kendi kayıp değerim";
            var brand=RfChoices(RfCableLossMath.Models.Select(m=>m.Brand).Distinct().Concat(new[]{custom}).ToArray());
            var model=new ComboBox();
            var models=RfRow(panel);RfField(models,"Marka",brand,200);RfField(models,"Model",model,195);
            var details=Note("");
            var source=new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run("Üretici veri sayfası"));
            var citation=new TextBlock{Margin=new Thickness(0,0,0,6)};citation.Inlines.Add(source);
            var linkNotice=new InlineNotice();
            source.Click+=(s,e)=>{
                if(!(model.SelectedItem is RfCableLossMath.Model item))return;
                try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(item.Source){UseShellExecute=true})?.Dispose();}
                catch(Exception ex) when(ex is System.ComponentModel.Win32Exception||ex is InvalidOperationException){linkNotice.Warn("Veri sayfası açılamadı.");}
            };
            panel.Children.Add(details);panel.Children.Add(citation);panel.Children.Add(linkNotice);
            var freq=RfBox("18");var frequencyUnit=RfChoices("GHz","MHz");
            var length=RfBox("7");var extra=RfBox("0");
            var loss=RfBox("0,25");var impedance=RfChoices("50 Ω","75 Ω");
            var catalogRow=RfRow(panel);RfField(catalogRow,"Frekans",freq,120);RfField(catalogRow,"Frekans birimi",frequencyUnit,120);
            var manualRow=RfRow(panel);RfField(manualRow,"Bilinen kayıp (dB/m)",loss,155);RfField(manualRow,"Hat empedansı",impedance,138);
            var lengthRow=RfRow(panel);RfField(lengthRow,"Kablo uzunluğu (m)",length,154);RfField(lengthRow,"Ek kayıp (dB)",extra,154);
            extra.ToolTip="Adaptör ve konnektörlerin bilinen toplam kaybı. Eklemek istemiyorsan 0 bırak.";
            var mode=RfChoices("Girişten çıkışı hesapla","Hedef çıkıştan gerekli girişi hesapla");var level=RfBox("0");
            var powerRow=RfRow(panel);RfField(powerRow,"Hesap yönü",mode,270);RfField(powerRow,"Güç seviyesi (dBm)",level,154);
            level.ToolTip="İlk modda kablo giriş gücü, ikinci modda istenen çıkış gücü.";
            void ShowModel(){
                bool manual=Equals(brand.SelectedItem,custom);
                catalogRow.Visibility=citation.Visibility=manual?Visibility.Collapsed:Visibility.Visible;
                manualRow.Visibility=manual?Visibility.Visible:Visibility.Collapsed;
                model.IsEnabled=!manual;
                var item=model.SelectedItem as RfCableLossMath.Model;
                details.Text=item==null?"Seçtiğin frekansta ölçtüğün veya veri sayfasından aldığın dB/m değerini gir.":
                    RfNumber(item.MinMhz)+"–"+RfNumber(item.MaxMhz)+" MHz · "+RfNumber(item.Ohms)+" Ω · "+item.Method;
                linkNotice.Text="";
            }
            void ChangeBrand(){
                model.ItemsSource=RfCableLossMath.Models.Where(m=>Equals(m.Brand,brand.SelectedItem)).ToArray();
                model.SelectedIndex=model.Items.Count>0?0:-1;ShowModel();
            }
            brand.SelectionChanged+=(s,e)=>ChangeBrand();model.SelectionChanged+=(s,e)=>ShowModel();
            ChangeBrand();model.SelectedIndex=1; // SUCOFLEX 104 with the sample input above
            panel.Children.Add(Note("Tahmini sonuçtur. Hat uyumlu kabul edilir; hesap, kablonun veya cihazın güç sınırını doğrulamaz."));
            RfResult(panel,()=>{
                var item=model.SelectedItem as RfCableLossMath.Model;
                double rate=item==null?RfRead(loss,"Bilinen kayıp"):item.LossPerMetre(RfRead(freq,"Frekans")*(frequencyUnit.SelectedIndex==0?1000:1));
                double ohms=item?.Ohms??(impedance.SelectedIndex==1?75:50);
                var r=RfCableLossMath.Budget(rate,RfRead(length,"Kablo uzunluğu"),RfRead(extra,"Ek kayıp"),RfRead(level,"Güç seviyesi"),
                    ohms,mode.SelectedIndex==1);
                return "Kablo kaybı: "+RfNumber(r.CableDb)+" dB ("+RfNumber(rate)+" dB/m)\nToplam kayıp: "+RfNumber(r.TotalDb)+" dB"+
                    "\nGiriş: "+RfNumber(r.InputDbm)+" dBm  ·  Çıkış: "+RfNumber(r.OutputDbm)+" dBm"+
                    "\nÇıkış: "+RfNumber(r.OutputVrms)+" V RMS ("+RfNumber(ohms)+" Ω)";
            },brand,model,freq,frequencyUnit,length,extra,loss,impedance,mode,level);
            return RfScroll(panel);
        }
        static UIElement RfFreeSpaceView(){
            var panel=Section();panel.Children.Add(SectionTitle("Serbest uzay ve anten kazançları",true));
            var freq=RfBox("1000");var frequencyUnit=RfChoices("MHz","GHz");var distance=RfBox("1");var distanceUnit=RfChoices("m","cm","km");
            var path=RfRow(panel);RfField(path,"Frekans",freq,125);RfField(path,"Frekans birimi",frequencyUnit,125);
            RfField(path,"Mesafe",distance,125);RfField(path,"Mesafe birimi",distanceUnit,125);
            var tx=RfBox("0");var rx=RfBox("0");var extra=RfBox("0");var power=RfBox("");
            var radio=RfRow(panel);RfField(radio,"Verici anten kazancı (dBi)",tx,174);RfField(radio,"Alıcı anten kazancı (dBi)",rx,174);
            RfField(radio,"Ek kayıp (dB)",extra,116);
            var optional=RfRow(panel);RfField(optional,"Verici çıkışı (dBm, isteğe bağlı)",power,226);
            power.ToolTip="Girersen alıcıdaki tahmini güç de gösterilir.";
            panel.Children.Add(Note("Boş uzay, açık görüş ve uzak alan varsayımıdır. Engeller, yakın alan ve polarizasyon uyumsuzluğu kendiliğinden hesaba katılmaz."));
            RfResult(panel,()=>{
                if(!RfFreeSpaceMath.TryMetres(RfRead(distance,"Mesafe"),(string)distanceUnit.SelectedItem,out double metres))
                    throw new ArgumentException("Mesafe sıfırdan büyük olmalı.");
                double mhz=RfRead(freq,"Frekans")*(frequencyUnit.SelectedIndex==1?1000:1);
                if(!RfFreeSpaceMath.TryCalculate(mhz,metres,RfRead(tx,"Verici anten kazancı"),RfRead(rx,"Alıcı anten kazancı"),
                    RfRead(extra,"Ek kayıp"),out double free,out double net))
                    throw new ArgumentException("Frekans pozitif, ek kayıp sıfır veya pozitif olmalı. Değerleri kontrol et.");
                string output="Serbest uzay kaybı: "+RfNumber(free)+" dB\nAntenler ve ek kayıplarla net kayıp: "+RfNumber(net)+" dB";
                if(string.IsNullOrWhiteSpace(power.Text))return output;
                double received=RfRead(power,"Verici çıkışı")-net;
                if(double.IsInfinity(received)||double.IsNaN(received))throw new ArgumentException("Alıcı güç hesabı aralık dışında.");
                return output+"\nTahmini alıcı gücü: "+RfNumber(received)+" dBm";
            },freq,frequencyUnit,distance,distanceUnit,tx,rx,extra,power);
            return RfScroll(panel);
        }
        static UIElement RfCableView(){
            var panel=Section();panel.Children.Add(SectionTitle("Kablo uzunluğu ve sinyal gecikmesi",true));
            panel.Children.Add(Note("Kablonun boyunu biliyorsan gecikmeyi, ölçülen süreyi biliyorsan kablonun boyunu hesapla."));
            var unit=RfChoices("Kablo uzunluğu (m)","Tek yön gecikme (ns)","Gidiş-dönüş gecikme, TDR (ns)");
            var input=RfBox("");var speed=RfBox("");
            string[] labels={"Kablo uzunluğu (m)","Tek yön gecikme (ns)","Gidiş-dönüş gecikme (ns)"};
            RfGuidedInput(panel,unit,input,labels,new[]{
                "Örneğin 10 metrelik bir kablo için 10 gir. Sonuçta tek yön ve gidiş-dönüş sürelerini göreceksin.",
                "Cihaz sinyalin bir uçtan diğerine geçiş süresini gösteriyorsa o değeri ns olarak gir.",
                "TDR’de yansımanın gidip geri dönmesi için ölçülen ham süreyi ns olarak gir. Süreyi ikiye bölme; hesaplayıcı böler."
            });
            Field(panel,"Kablonun hız faktörü (VF)",speed);
            const string vfHelp="Kablonun veri sayfasındaki hız faktörünü kullan. Örneğin VF %66 yazıyorsa 0,66 gir. 0,66 her kablo için geçerli değildir.";
            var speedHint=Note(vfHelp);speedHint.Margin=new Thickness(0,0,0,5);panel.Children.Add(speedHint);
            System.Windows.Automation.AutomationProperties.SetHelpText(speed,vfHelp);
            panel.Children.Add(Note("Örnek: 10 m ve VF 0,66 → tek yön yaklaşık 50,5 ns, gidiş-dönüş yaklaşık 101 ns."));
            RfResult(panel,()=>{
                var r=RfCalculatorMath.Cable(RfRead(input,labels[unit.SelectedIndex]),unit.SelectedIndex==0,RfRead(speed,"Hız faktörü"),unit.SelectedIndex==2);
                return "Fiziksel uzunluk: "+RfNumber(r.Metres)+" m\nTek yön gecikme: "+RfNumber(r.OneWayNs)+
                    " ns\nGidiş-dönüş gecikme: "+RfNumber(r.RoundTripNs)+" ns";
            },unit,input,speed);
            return RfScroll(panel);
        }
    }
}
