using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace PCManager {
    sealed partial class Screen {
        static double RfScaled(TextBox value,ComboBox unit,string label,params double[] factors)=>
            RfRead(value,label)*factors[unit.SelectedIndex];
        static string RfTime(double seconds){
            if(seconds==0)return "0 ns";
            if(seconds<1e-6)return RfNumber(seconds*1e9)+" ns";
            if(seconds<1e-3)return RfNumber(seconds*1e6)+" µs";
            if(seconds<1)return RfNumber(seconds*1e3)+" ms";
            return RfNumber(seconds)+" s";
        }
        static string RfRate(double hz)=>hz>=1e6?RfNumber(hz/1e6)+" MHz":
            hz>=1e3?RfNumber(hz/1e3)+" kHz":RfNumber(hz)+" Hz";
        static string RfLength(double metres)=>metres>=1?RfNumber(metres)+" m":
            metres>=.01?RfNumber(metres*100)+" cm":RfNumber(metres*1000)+" mm";

        static UIElement RfPulseView(){
            var panel=Section();
            panel.Children.Add(SectionTitle("RF darbesi: süre ve güç",true));
            panel.Children.Add(Note("Darbe süresini ve PRI ya da PRF’den birini gir. Sonuç darbenin ne kadar süre açık kaldığını ve tekrar hızını gösterir."));
            var width=RfBox("10");var widthUnit=RfChoices("µs","ns","ms");
            var row=RfRow(panel);RfField(row,"Darbe süresi",width);RfField(row,"Süre birimi",widthUnit,97);
            var timingType=RfChoices("PRI · Tekrar aralığı","PRF · Tekrar frekansı");
            var timing=RfBox("100");var timingUnit=RfChoices("µs","ns","ms");
            var tr=RfRow(panel);RfField(tr,"Elindeki tekrar bilgisi",timingType,196);RfField(tr,"Tekrar değeri",timing);
            RfField(tr,"Tekrar birimi",timingUnit,97);
            AutomationProperties.SetName(timingType,"Darbe tekrar bilgisi");
            AutomationProperties.SetName(timing,"Darbe tekrar değeri");
            timingType.SelectionChanged+=(s,e)=>{
                timing.Clear();
                timingUnit.ItemsSource=timingType.SelectedIndex==0?new[]{"µs","ns","ms"}:new[]{"Hz","kHz","MHz"};
                timingUnit.SelectedIndex=0;
            };
            var powerType=RfChoices("Darbe açıkken güç","Çevrim ortalaması");
            var power=RfBox("");
            var pr=RfRow(panel);RfField(pr,"Elindeki güç",powerType,196);RfField(pr,"Güç (dBm, isteğe bağlı)",power,177);
            AutomationProperties.SetName(power,"Darbe gücü (dBm)");
            powerType.SelectionChanged+=(s,e)=>power.Clear();
            panel.Children.Add(Note("Güç hesabı eşit, dikdörtgen darbeler ve darbeler arasında sıfır güç varsayar. Örnek: 10 µs / 100 µs = %10; darbe içinde 0 dBm, çevrim ortalaması −10 dBm."));
            RfResult(panel,()=>{
                bool rate=timingType.SelectedIndex==1;
                double seconds=RfScaled(width,widthUnit,"Darbe süresi",1e-6,1e-9,1e-3);
                double timingValue=rate?RfScaled(timing,timingUnit,"PRF",1,1e3,1e6):RfScaled(timing,timingUnit,"PRI",1e-6,1e-9,1e-3);
                double? dbm=string.IsNullOrWhiteSpace(power.Text)?(double?)null:RfRead(power,"Güç");
                var result=RfSignalMath.Pulse(seconds,timingValue,rate,dbm,powerType.SelectedIndex==1);
                string output="Açık kalma oranı (duty cycle): %"+RfNumber(result.DutyPercent)+
                    "\nPRI: "+RfTime(result.PriSeconds)+"  ·  PRF: "+RfRate(result.PrfHz)+
                    "\nDarbeler arası kapalı süre: "+RfTime(result.OffSeconds)+
                    "\nDarbe gücü ile ortalama arasındaki fark: "+RfNumber(result.DifferenceDb)+" dB";
                if(result.OnDbm.HasValue)
                    output+="\nDarbe açıkken: "+RfNumber(result.OnDbm.Value)+" dBm  ·  Çevrim ortalaması: "+RfNumber(result.AverageDbm.Value)+" dBm";
                return output;
            },width,widthUnit,timingType,timing,timingUnit,powerType,power);
            return RfScroll(panel);
        }

        static UIElement RfElectricalLengthView(){
            var panel=Section();
            panel.Children.Add(SectionTitle("Dalga boyu ve elektriksel uzunluk",true));
            panel.Children.Add(Note("Frekansı gir. Kablodaki dalga boyu ve faz için kablo boyunu ve veri sayfasındaki hız faktörünü kullan; VF %66 ise 0,66 gir."));
            var freq=RfBox("1000");var freqUnit=RfChoices("MHz","GHz");
            var frequency=RfRow(panel);RfField(frequency,"Frekans",freq);RfField(frequency,"Frekans birimi",freqUnit,112);
            var length=RfBox("1");var lengthUnit=RfChoices("m","cm","mm");var vf=RfBox("0,66");
            var cable=RfRow(panel);RfField(cable,"Kablo boyu",length);RfField(cable,"Boy birimi",lengthUnit,95);
            RfField(cable,"Hız faktörü (VF)",vf);
            panel.Children.Add(Note("Bu teorik hesaptır; hız faktörünün seçilen frekansta geçerli olduğu varsayılır. Faz gecikmesi pozitif büyüklük olarak gösterilir."));
            RfResult(panel,()=>{
                var result=RfSignalMath.ElectricalLength(RfScaled(freq,freqUnit,"Frekans",1e6,1e9),
                    RfScaled(length,lengthUnit,"Kablo boyu",1,.01,.001),RfRead(vf,"Hız faktörü"));
                return "Boşlukta dalga boyu: "+RfLength(result.FreeMetres)+"\nKabloda dalga boyu: "+RfLength(result.CableMetres)+
                    "\nKabloda çeyrek dalga boyu: "+RfLength(result.CableMetres/4)+
                    "\nElektriksel uzunluk: "+RfNumber(result.Wavelengths)+" λ"+
                    "\nFaz gecikmesi: "+RfNumber(result.PhaseDegrees)+"°  ·  0–360° gösterimi: "+RfNumber(result.WrappedDegrees)+"°";
            },freq,freqUnit,length,lengthUnit,vf);
            return RfScroll(panel);
        }
    }
}
