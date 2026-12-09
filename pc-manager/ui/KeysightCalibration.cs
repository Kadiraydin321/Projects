using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace PCManager {
    public sealed class VnaTemplate {
        public string Name{get;set;}
        public double StartMhz{get;set;}=1000;
        public double StopMhz{get;set;}=1100;
        public bool UseStep{get;set;}
        public double StepOrPoints{get;set;}=101;
        public double IfHz{get;set;}=1000;
        public int Average{get;set;}=1;
        public double Power{get;set;}=-20;
        public int Method{get;set;}
        public string Kit{get;set;}
        public string Connector1{get;set;}
        public string Connector2{get;set;}
        public override string ToString()=>Name;
    }
    internal static class KeysightCalibration {
        internal static readonly string[] Models={"E5061B","E5063A","E5071C","E5072A","E5071B","E5080A","E5080B","E5081A",
            "E5055A","E5056A","E5057A","E5058A","N5221A","N5222A","N5224A","N5225A","N5227A","N5230C",
            "N5221B","N5222B","N5224B","N5225B","N5227B","N5231B","N5232B","N5234B","N5235B",
            "N5241B","N5242B","N5244B","N5245B","N5247B","NA5202A","NA5204A","NA5205A",
            "M9370A","M9371A","M9372A","M9373A","M9374A","M9375A","M9485A","P5000A","P5001A","P5002A","P5003A","P5004A"};
        internal static bool Legacy(string model)=>model=="E5071C"||model=="E5072A";
        internal static bool Modern(string model)=>model=="E5080B"||model=="E5055A"||
            (Models.Contains(model)&&(model.StartsWith("N522",StringComparison.Ordinal)||model.StartsWith("N524",StringComparison.Ordinal))&&model.EndsWith("B",StringComparison.Ordinal));
        internal static string Identify(string raw){
            if(raw.IndexOf("PCMANAGER",StringComparison.OrdinalIgnoreCase)>=0)throw new InvalidDataException("Simülatör kalibrasyon için kullanılamaz.");
            var fields=raw.Trim('"').Split(',');
            var vendor=fields[0].Trim().ToUpperInvariant();
            if(fields.Length<4||string.IsNullOrWhiteSpace(fields[2])||
                !(vendor=="KEYSIGHT"||vendor=="KEYSIGHT TECHNOLOGIES"||vendor=="AGILENT"||vendor=="AGILENT TECHNOLOGIES"))
                throw new InvalidDataException("Bu adres doğrulanabilir bir Keysight analizörü değil.");
            var model=fields[1].Trim().ToUpperInvariant();
            if(!Models.Contains(model))throw new InvalidDataException("Bu Keysight modeli VNA listesinde yok: "+model);
            return model;
        }
        internal static int Validate(VnaTemplate t){
            bool In(double x,double low,double high)=>x>=low&&x<=high;
            if(!In(t.StartMhz,.001,120000)||!In(t.StopMhz,.001,120000)||t.StartMhz>=t.StopMhz)
                throw new ArgumentException("Başlangıç ve bitiş MHz değerlerini, küçükten büyüğe gir.");
            if(!In(t.IfHz,1,1e7)||t.Average<1||t.Average>999||!In(t.Power,-50,0)||t.Method<0||t.Method>2)
                throw new ArgumentException("IF BW, ortalama veya güç değeri geçersiz. Bu sürümde güç −50…0 dBm.");
            double count=t.UseStep?(t.StopMhz-t.StartMhz)/t.StepOrPoints+1:t.StepOrPoints;
            if(!In(count,2-1e-8,1601+1e-8)||t.UseStep&&t.StepOrPoints<=0||
                Math.Abs(count-Math.Round(count))>(t.UseStep?1e-8:0))
                throw new ArgumentException(t.UseStep?"Adım frekans aralığını tam bölmeli; 2–1601 nokta olmalı.":"NOP 2–1601 arasında tam sayı olmalı.");
            return (int)Math.Round(count);
        }
        internal static string Quote(string name){
            name=(name??"").Trim();
            if(!Regex.IsMatch(name,@"\A[A-Za-z0-9 ._()+/\-]{1,96}\z")||name.Contains(".."))
                throw new ArgumentException("Cihaz etiketi için güvenli bir ad yaz; tırnak ve özel karakter kullanma.");
            return "'"+name+"'";
        }
        internal static string ArchiveName(string name,bool modern){
            name=(name??"").Trim();
            if(!Regex.IsMatch(name,@"\A[A-Za-z0-9][A-Za-z0-9 _-]{0,72}\z"))
                throw new ArgumentException("Dosya adını uzantısız yaz; harf, rakam, boşluk, alt çizgi veya tire kullan.");
            return "D:/"+name+(modern?".csa":".sta");
        }
        internal static void Configure(VnaTemplate t,bool modern,Func<string,string> ask,Action<string> set){
            int points=Validate(t);
            string N(double d)=>d.ToString("G17",CultureInfo.InvariantCulture);
            double start=t.StartMhz*1e6,stop=t.StopMhz*1e6;
            void Confirm(string query,double expected,double tolerance){
                if(!double.TryParse(ask(query),NumberStyles.Float,CultureInfo.InvariantCulture,out var measured)||Math.Abs(measured-expected)>tolerance||double.IsNaN(measured))
                    throw new InvalidDataException(query+" geri okuması şablonla eşleşmedi. Cihazın opsiyonlarını ve sınırlarını kontrol et.");
            }
            set(":SENS1:SWE:TYPE LIN");
            if(double.TryParse(ask(":SENS1:FREQ:STOP?"),NumberStyles.Float,CultureInfo.InvariantCulture,out var oldStop)&&start>=oldStop)
            {set(":SENS1:FREQ:STOP "+N(stop));set(":SENS1:FREQ:STAR "+N(start));}
            else{set(":SENS1:FREQ:STAR "+N(start));set(":SENS1:FREQ:STOP "+N(stop));}
            set(":SENS1:SWE:POIN "+points);set(":SENS1:BWID "+N(t.IfHz));
            set(":SENS1:AVER:COUN "+t.Average);set(":SENS1:AVER:STAT "+(t.Average>1?"ON":"OFF"));
            set(modern?":SOUR1:POW:COUP ON":":SOUR1:POW:PORT:COUP ON");
            set(":SOUR1:POW "+N(t.Power));
            Confirm(":SENS1:FREQ:STAR?",start,.5);Confirm(":SENS1:FREQ:STOP?",stop,.5);
            Confirm(":SENS1:SWE:POIN?",points,0);Confirm(":SENS1:BWID?",t.IfHz,.01);
            Confirm(":SENS1:AVER:COUN?",t.Average,0);Confirm(":SENS1:AVER:STAT?",t.Average>1?1:0,0);
            Confirm(":SOUR1:POW?",t.Power,.026);
        }
        internal static void Complete(VnaTemplate t,bool modern,Func<string,string> ask,Action<string> set,Action<string> confirm){
            const string c=":SENS1:CORR:COLL";
            if(modern){
                if(t.Method==0){
                    confirm("ECal modülünü USB’ye ve port 1–2’ye bağla. Modül hazır olduğunda devam et.");
                    set(c+":GUID:ECAL:ACQ SOLT,1,2");
                }else if(t.Method==1){
                    var catalog=ask(":CALC1:PAR:CAT:EXT?").Trim('"').Split(',');
                    string trace=null;
                    for(int i=1;i<catalog.Length;i+=2)if(catalog[i].Trim().Equals("S21",StringComparison.OrdinalIgnoreCase)){trace=catalog[i-1];break;}
                    if(trace==null)throw new InvalidDataException("Kanal 1’de bir S21 izi oluştur ve cihazdan doğru Thru kitini seç.");
                    confirm("Port 1 ve 2 arasına Thru standardını bağla. Kanal 1’de doğru kitin seçili olduğunu doğrula.");
                    set(":CALC1:PAR:SEL "+Quote(trace));
                    set(c+":METH TRAN1");set(c+":ACQ STAN4,SST1,SYNC");set(c+":SAVE");
                }else{
                    string kit=Quote(t.Kit);
                    set(c+":GUID:CONN:PORT1 "+Quote(t.Connector1));set(c+":GUID:CONN:PORT2 "+Quote(t.Connector2));
                    set(c+":GUID:CKIT:PORT1 "+kit);set(c+":GUID:CKIT:PORT2 "+kit);
                    set(c+":GUID:THRU:PORT 1,2");set(c+":GUID:INIT");
                    if(!int.TryParse(ask(c+":GUID:STEP?"),out var count)||count<3||count>32)
                        throw new InvalidDataException("Cihaz geçerli bir iki port kalibrasyon adım listesi vermedi.");
                    for(int i=1;i<=count;i++){confirm(ask(c+":GUID:DESC? "+i));set(c+":GUID:ACQ STAN"+i);}
                    set(c+":GUID:SAVE");
                }
            }else{
                if(t.Method==0){
                    confirm("ECal modülünü USB’ye ve port 1–2’ye bağla. Modül hazır olduğunda devam et.");
                    set(c+":ECAL:SOLT2 1,2");
                }else{
                    if(t.Method==1){
                        confirm("Port 1 ve 2 arasına Thru standardını bağla. Doğru kitin seçili olduğunu doğrula.");
                        set(c+":METH:THRU 1,2");set(c+":THRU 1,2");
                    }else{
                        confirm("Kalibrasyon kitini analizörde seç. Seçili kit: "+ask(c+":CKIT:LAB?"));
                        set(c+":METH:SOLT2 1,2");
                        for(int p=1;p<=2;p++)foreach(string standard in new[]{"OPEN","SHORT","LOAD"}){
                            confirm("Port "+p+" için "+standard+" standardını bağla.");
                            set(c+":"+standard+" "+p);
                        }
                        confirm("Port 1 ve 2 arasına Thru standardını bağla.");
                        set(c+":THRU 1,2");set(c+":THRU 2,1");
                    }
                    set(c+":SAVE");
                }
            }
            if(ask(":SENS1:CORR:STAT?").Trim()!="1")throw new InvalidDataException("Cihaz kanal 1 düzeltmesinin etkin olduğunu doğrulamadı.");
        }
    }
}
