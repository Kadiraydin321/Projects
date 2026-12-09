using System.Linq;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PCManager;

static class Program {
    static int passed;
    static void Check(bool value,string id){if(!value)throw new Exception(id);passed++;}
    static void Fails<T>(Action work,string id) where T:Exception{
        try{work();}catch(T){passed++;return;}throw new Exception(id);
    }
    sealed class Source:LiveCableSweep.Source {
        internal long Frequency;
        internal bool On,FailOff;
        internal int TuneCount, OnCount;
        public string Identity{get;set;}="source_serial1";
        public void Configure(LiveCableSweep.Plan p,CancellationToken t){t.ThrowIfCancellationRequested();}
        public void Tune(long f,CancellationToken t){t.ThrowIfCancellationRequested();if(On)throw new Exception("tuned while on");Frequency=f;TuneCount++;}
        public void Output(bool on,CancellationToken t){
            if(!on&&FailOff)throw new IOException("offline");
            t.ThrowIfCancellationRequested();On=on;if(on)OnCount++;
        }
        public void Dispose(){}
    }
    sealed class Analyzer:LiveCableSweep.Analyzer {
        readonly Source source;
        internal double Offset,Loss=0,Noise=-100;
        internal bool CancelOnSignal;
        internal CancellationTokenSource Cancel;
        public string Identity=>"receiver_serial1";
        internal Analyzer(Source s){source=s;}
        public void Configure(LiveCableSweep.Plan p,CancellationToken t){}
        public void Tune(long hz,int bw,CancellationToken t){if(hz!=source.Frequency||bw!=10000)throw new Exception("configure mismatch");}
        public LiveCableSweep.Reading Read(CancellationToken t){
            if(source.On&&CancelOnSignal){Cancel.Cancel();t.ThrowIfCancellationRequested();}
            return new LiveCableSweep.Reading(source.Frequency+(source.On?Offset:0),source.On?-23-Loss:Noise);
        }
        public void Dispose(){}
    }
    sealed class GuardedAnalyzer:LiveCableSweep.Analyzer,LiveCableSweep.InputGuard {
        readonly Source source;
        public string Identity=>"guarded";
        internal string Preamp="OFF";
        internal double Attenuation=10, Ref=20;
        internal GuardedAnalyzer(Source s){source=s;}
        public void Configure(LiveCableSweep.Plan p,CancellationToken t){}
        public void Tune(long hz,int bw,CancellationToken t){}
        public LiveCableSweep.Reading Read(CancellationToken t)=>new LiveCableSweep.Reading(source.Frequency,source.On?-23:-100);
        public string CheckBeforeRf(LiveCableSweep.Plan p,long hz,CancellationToken t){
            if(source.On)throw new Exception("guard queried after RF on");
            return LiveCableSweep.CheckHarogicInput(p,hz,"NXN-400",Preamp,Attenuation,Ref);
        }
        public void Dispose(){}
    }
    sealed class RepeatedAnalyzer:LiveCableSweep.Analyzer {
        readonly Source source;
        internal double[] Signal={-23,-22.5,-22.75},Noise={-90,-80,-85};
        internal double Loss,Shift;
        internal int SignalCount,NoiseCount;
        public string Identity=>"repeat receiver";
        internal RepeatedAnalyzer(Source source){this.source=source;}
        public void Configure(LiveCableSweep.Plan p,CancellationToken t){}
        public void Tune(long hz,int bw,CancellationToken t){SignalCount=NoiseCount=0;}
        public LiveCableSweep.Reading Read(CancellationToken t)=>source.On?
            new LiveCableSweep.Reading(source.Frequency+Shift,Signal[SignalCount++%Signal.Length]-Loss):
            new LiveCableSweep.Reading(source.Frequency,Noise[NoiseCount++%Noise.Length]);
        public void Dispose(){}
    }
    static void Main(){
        var p=new LiveCableSweep.Plan(1000,1050,25,10000);var t=CancellationToken.None;
        Check(p.PowerDbm==-20&&p.PowerQuarterDbm==-80&&p.ImpedanceOhms==50,"RF defaults");
        var p75=new LiveCableSweep.Plan(1000,1050,25,10000,-12.75m,75,true);
        Check(p75.PowerDbm==-12.75m&&p75.PowerQuarterDbm==-51&&p75.ImpedanceOhms==75,"manual RF plan");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1000,1050,25,10000,-12.75m,75),"unconfirmed matching");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1000,1050,25,10000,-20,60,true),"unsupported impedance");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1000,1050,25,10000,40.25m,50,false,40),"above software cap");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1000,1050,25,10000,-100.25m),"below software floor");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1000,1050,25,10000,-20.1m),"no silent power rounding");
        var positive=new LiveCableSweep.Plan(1000,1000,25,10000,12.75m,50,false,15);
        Check(positive.PowerDbm==12.75m&&positive.PowerQuarterDbm==51,"confirmed positive power");
        Check(new LiveCableSweep.Plan(1000,1000,25,10000,40,50,false,40).PowerDbm==40,"upper input boundary is inclusive");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1000,1000,25,10000,1),"positive requires fixture limit");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1000,1000,25,10000,12.75m,50,false,12.5m),"beyond confirmed fixture");
        Check(LiveCableIdentity.InputRating("Harogic","NXN-400",50).Contains("50 MHz")&&
            LiveCableIdentity.InputRating("Harogic","NXN-45",50).Contains("30 MHz"),"input specs show scoped frequency");
        Check(!LiveCableIdentity.InputRating("Keysight","N9000B",75).Contains("+30 dBm"),"do not reuse main input rating for optional 75 ohm port");
        Check(LiveCableIdentity.InputRating("Rohde & Schwarz","FSVR",50).Contains("kılavuzdan"),"unknown ratings not invented");
        var gs=new Source();var ga=new GuardedAnalyzer(gs);
        LiveCableSweep.VerifySelectedIdentity("vendor,model,serial-A","vendor,model,serial-A","Analizör");
        Fails<InvalidDataException>(()=>LiveCableSweep.VerifySelectedIdentity("vendor,model,serial-A","vendor,model,serial-B","Analizör"),"analyzer swapped at same address");
        ga.Preamp="AUTO";
        Fails<InvalidDataException>(()=>LiveCableSweep.Run(positive,gs,ga,null,null,t),"AUTO never means disabled");
        Check(gs.OnCount==0&&!gs.On,"invalid configuration never enables RF");
        ga.Preamp="OFF";ga.Attenuation=-1;
        Fails<InvalidDataException>(()=>LiveCableSweep.Run(positive,gs,ga,null,null,t),"AUTO attenuation rejected");
        ga.Attenuation=10;ga.Ref=15;
        Fails<InvalidDataException>(()=>LiveCableSweep.Run(positive,gs,ga,null,null,t),"headroom checked");
        ga.Ref=20;
        var gr=LiveCableSweep.Run(positive,gs,ga,null,null,t);
        Check(gr.InputState=="10/20"&&gs.OnCount==1&&!gs.On,"verified guard precedes RF");
        ga.Attenuation=15;
        Fails<InvalidDataException>(()=>LiveCableSweep.Run(positive,gs,ga,gr,null,t),"input settings changed from reference");
        Check(gs.OnCount==1&&!gs.On,"settings change does not key RF");
        Fails<InvalidDataException>(()=>LiveCableSweep.CheckHarogicInput(positive,50000000,"NXN-400","OFF",10,20),"conservative boundary");
        Fails<InvalidDataException>(()=>LiveCableSweep.CheckHarogicInput(positive,1000000000,"Hardware","OFF",10,20),"generic identity not trusted for higher limit");
        var pp=new LiveCableSweep.Plan(50,50,25,10000,12.75m,50,false,15,10);
        Check(LiveCableSweep.CheckHarogicInput(pp,50000000,"NXN-400","OFF",10,20)=="10/20","declared fixed external pad");
        var qp=new LiveCableSweep.Plan(1000,1000,25,10000,mode:LiveCableSweep.Quality.Standard);
        var qs=new Source{Identity="=7"};
        using(var qa=new RepeatedAnalyzer(qs)){
            var qr=LiveCableSweep.Run(qp,qs,qa,null,null,t);
            Check(qa.SignalCount==3&&qa.NoiseCount==3&&qs.OnCount==1&&!qs.On,"three readings for each of two legs, one RF-on");
            Check(qr.Power[0]==-22.75&&qr.Noise[0]==-80&&qr.Margin[0]==57&&qr.Spread[0]==0.5,"median and conservative quality");
            Check(qr.RawCarrier[0][0]==-23&&qr.RawCarrier[0][1]==-22.5,"raw order retained");
            qa.Loss=7.25;
            var qc=LiveCableSweep.Run(qp,qs,qa,qr,null,t);
            var report=new LiveCableSweep.Report(qr,qc);
            Check(report.HasSpread&&report.MinLoss==7.25&&report.MaxLoss==7.25&&report.WorstMargin==49.75&&report.MaxSpread==0.5,"paired report");
            using(var csv=new StringWriter()){
                report.WriteCsv(csv);
                string raw=csv.ToString();
                Check(raw.Contains("Kayıp dB")&&raw.Contains(";-22,75;-30;7,25;")&&raw.Contains("Referans taşıyıcı 3")&&raw.Contains("'=7"),"Turkish CSV and neutralized identity");
            }
            string file=Path.Combine(Path.GetTempPath(),"quality-"+Guid.NewGuid().ToString("N")+".csv");
            try{File.WriteAllText(file,"old");report.SaveCsv(file);Check(File.ReadAllText(file).Contains("Hedef MHz"),"atomic CSV replacement");}
            finally{File.Delete(file);}
            qa.Loss=0.5;
            var recheck=LiveCableSweep.Run(qp,qs,qa,qr,null,t);
            report.CheckReference(recheck);
            Check(!report.DriftFailed&&report.WorstDrift==0.5,"exact drift threshold passes");
            qa.Loss=0.75;report.CheckReference(LiveCableSweep.Run(qp,qs,qa,qr,null,t));
            Check(report.DriftFailed&&report.WorstDrift==0.75&&report.WorstDriftIndex==0,"drift over threshold invalidates graph usability");
            using(var csv=new StringWriter()){
                report.WriteCsv(csv);Check(csv.ToString().Contains("Eşik aşıldı")&&csv.ToString().Contains(";-0,75;"),"drift flag and signed delta are auditable");
            }
            var invalid=new LiveCableSweep.Capture(qp,qr.Source,qr.Analyzer);
            Fails<InvalidDataException>(()=>report.CheckReference(invalid),"incomplete recheck rejected");
            qa.Noise=new[]{-80.0,-38.0,-80.0};qa.Loss=7.25;
            Fails<InvalidDataException>(()=>LiveCableSweep.Run(qp,qs,qa,qr,null,t),"worst noise and weakest carrier enforce margin");
            Check(!qs.On,"signal margin rejection leaves RF off");
            qa.Noise=new[]{-80.0};qa.Loss=0;qa.Signal=new[]{-23.0,-22,-21};
            Fails<InvalidDataException>(()=>LiveCableSweep.Run(qp,qs,qa,null,null,t),"unstable samples rejected");
            Check(!qs.On,"unstable sample rejection leaves RF off");
            qa.Signal=new[]{-22.75};qa.Noise=new[]{double.NaN};int on=qs.OnCount;
            Fails<InvalidDataException>(()=>LiveCableSweep.Run(qp,qs,qa,null,null,t),"invalid noise aborts before RF on");
            Check(!qs.On&&qs.OnCount==on,"invalid noise did not turn on RF");
            var precise=new LiveCableSweep.Plan(1000,1000,25,10000,mode:LiveCableSweep.Quality.Precision);
            qa.Noise=new[]{-35.0};
            Fails<InvalidDataException>(()=>LiveCableSweep.Run(precise,qs,qa,null,null,t),"precision minimum is 15 dB");
            qa.Noise=new[]{-90.0};
            qa.Shift=11000;
            Fails<InvalidDataException>(()=>LiveCableSweep.Run(precise,qs,qa,null,null,t),"a displaced repeated marker is rejected");
            Check(!qs.On,"RF off after displaced marker");
            qa.Shift=0;
            var pc=LiveCableSweep.Run(precise,qs,qa,null,null,t);
            Check(qa.SignalCount==5&&qa.NoiseCount==5&&pc.RawFrequency[0].Length==5,"precision five readings");
        }
        Check(p.Hz.Length==3&&p.Hz[1]==1025000000&&p.Hz[2]==1050000000,"grid");
        Check(new LiveCableSweep.Plan(1,1,25,1).Hz.Length==1,"single");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1,4,2,10000),"off grid");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1,4000,1,10000),"too long");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1,4,1,0),"bad rbw");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1,4,0,1000),"zero step");
        Fails<InvalidDataException>(()=>new LiveCableSweep.Plan(1,4,1,10.2m),"fractional rbw");
        Fails<InvalidDataException>(()=>LiveCableSweep.Parse("9.9E37"),"SCPI sentinel");
        var s=new Source();var a=new Analyzer(s);int progress=0;
        var r=LiveCableSweep.Run(p,s,a,null,(x,n)=>progress=x,t);
        Check(!s.On&&progress==3&&s.TuneCount==3,"reference + stops");
        a.Loss=7.25;
        var c=LiveCableSweep.Run(p,s,a,r,null,t);
        Check(!s.On&&r.Power[1]-c.Power[1]==7.25,"signed loss");
        s.Identity="other";
        Fails<InvalidDataException>(()=>LiveCableSweep.Run(p,s,a,r,null,t),"identity mismatch");
        s.Identity=r.Source;
        Fails<InvalidDataException>(()=>LiveCableSweep.Run(new LiveCableSweep.Plan(1,1,1,10000),s,a,r,null,t),"plan changed");
        Fails<InvalidDataException>(()=>LiveCableSweep.Run(p75,s,a,r,null,t),"plan change invalidates RF reference");
        foreach(bool keysight in new[]{true,false}){
            var rfListener=new TcpListener(IPAddress.Loopback,0);rfListener.Start();
            var wire=Task.Run(()=>{
                using(var client=rfListener.AcceptTcpClient())
                using(var reader=new StreamReader(client.GetStream(),Encoding.ASCII))
                using(var writer=new StreamWriter(client.GetStream(),Encoding.ASCII){NewLine="\n",AutoFlush=true}){
                    bool powerSeen=false,modOff=false;string freq="",cmd;
                    while((cmd=reader.ReadLine())!=null){
                        if(cmd==":POW -12.75 DBM")powerSeen=true;
                        else if(cmd==":OUTP:MOD OFF")modOff=true;
                        else if(cmd=="SYST:ERR?")writer.WriteLine("0,No error");
                        else if(cmd==":POW?")writer.WriteLine(powerSeen?"-12.75":"-20");
                        else if(cmd.StartsWith(":FREQ ")&&cmd.EndsWith(" Hz"))freq=cmd.Substring(6,cmd.Length-9);
                        else if(cmd==":FREQ?")writer.WriteLine(freq);
                        else if(cmd!=":FREQ:MODE CW")throw new Exception("unexpected RF prepare command "+cmd);
                    }
                    return powerSeen&&modOff==keysight;
                }
            });
            int rfPort=((IPEndPoint)rfListener.LocalEndpoint).Port;
            try{
                using(var link=new LiveCableScpi("127.0.0.1",rfPort,t))
                using(var generator=new LiveScpiSource(link,"test","127.0.0.1",rfPort,"test",keysight))
                    generator.Configure(p75,t);
                Check(wire.GetAwaiter().GetResult(),"vendor route sends selected dBm without RF on");
            }finally{rfListener.Stop();}
        }
        foreach(bool keysight in new[]{true,false})foreach(int failure in new[]{0,1,2}){
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
            var wire=Task.Run(()=>{
                using(var client=listener.AcceptTcpClient())
                using(var reader=new StreamReader(client.GetStream(),Encoding.ASCII))
                using(var writer=new StreamWriter(client.GetStream(),Encoding.ASCII){NewLine="\n",AutoFlush=true}){
                    int levels=0;string cmd;
                    while((cmd=reader.ReadLine())!=null){
                        switch(cmd){
                            case ":FREQ:MODE CW":case ":POW:MODE CW":case ":FREQ 1000000000 Hz":break;
                            case ":OUTP:MOD OFF":if(!keysight)throw new Exception("wrong vendor");break;
                            case ":POW:MODE?":writer.WriteLine(keysight?"CW":"FIX");break;
                            case ":FREQ?":writer.WriteLine("1000000000");break;
                            case "SYST:ERR?":writer.WriteLine("0,No error");break;
                            case ":POW? MAX":case ":POW:RANG:MAX?":writer.WriteLine("19.5");break;
                            case ":POW? MIN":case ":POW:RANG:MIN?":writer.WriteLine("-100");break;
                            case ":POW:OFFS?":writer.WriteLine(failure==1?"-3":"0");break;
                            case ":POW 12.75 DBM":levels++;break;
                            case ":POW?":writer.WriteLine(failure==2?"10":"12.75");break;
                            default:throw new Exception("unexpected power preparation command: "+cmd);
                        }
                    }
                    return levels;
                }
            });
            int port=((IPEndPoint)listener.LocalEndpoint).Port;
            try{
                using(var link=new LiveCableScpi("127.0.0.1",port,t))
                using(var generator=new LiveScpiSource(link,"test","127.0.0.1",port,"test",keysight)){
                    Check(generator.ReadMaximum(t,out var freq)==19.5&&freq==1000000000,"vendor limit query is read-only");
                    if(failure==0){generator.Configure(positive,t);generator.Tune(positive.Hz[0],t);}
                    else Fails<InvalidDataException>(()=>generator.Configure(positive,t),"refuse offset or clipped RF level");
                }
                Check(wire.GetAwaiter().GetResult()==(failure==0?3:failure==1?0:1),"verify positive level for each frequency before RF on");
            }finally{listener.Stop();}
        }
        a.Noise=-35;
        Fails<InvalidDataException>(()=>LiveCableSweep.Run(p,s,a,r,null,t),"noise floor");
        Check(!s.On,"safe after bad signal");
        a.Noise=-100;a.Offset=11000;
        Fails<InvalidDataException>(()=>LiveCableSweep.Run(p,s,a,r,null,t),"off frequency");
        using(var cts=new CancellationTokenSource()){
            a.Cancel=cts;a.CancelOnSignal=true;
            Fails<OperationCanceledException>(()=>LiveCableSweep.Run(p,s,a,r,null,cts.Token),"cancel while output on");
            Check(!s.On,"safe after cancelled");
        }
        s.FailOff=true;
        Fails<IOException>(()=>LiveCableSweep.Run(p,s,a,r,null,t),"cannot verify off");
        var self=IPAddress.Parse("192.168.15.10").GetAddressBytes();var mask=IPAddress.Parse("255.255.255.0").GetAddressBytes();
        bool Nearby(string x)=>LiveCableDiscovery.OnLink(self,mask,IPAddress.Parse(x).GetAddressBytes());
        Check(Nearby("192.168.15.41"),"on link");
        Check(!Nearby("192.168.16.41")&&!Nearby("192.168.15.255")&&!Nearby("192.168.15.0")&&!Nearby("192.168.15.10"),"filter");
        LiveCableScpi.Verify("HTRA,NXN400,SN001,V1","Harogic","NXN-400");
        Fails<InvalidDataException>(()=>LiveCableScpi.Verify("HTRA,NXN60,SN002,V1","Harogic","NXN-400"),"reject wrong Harogic");
        Fails<InvalidDataException>(()=>LiveCableScpi.Verify("Keysight Technologies,N5222B,SN,V1","Keysight","N9020B"),"reject wrong Keysight");
        Fails<InvalidDataException>(()=>LiveCableScpi.Verify("Keysight Technologies,N9020B,SIM0001,PCMANAGER-1.0","Keysight","N9020B"),"reject PC Manager simulator");
        var aId=LiveCableIdentity.Classify("HTRA,Hardware,SN567,V4","127.0.0.1",5025);
        Check(aId!=null&&!aId.Source&&aId.Model=="Hardware","HTRA board label accepted without inventing instrument model");
        var sId=LiveCableIdentity.Classify("Keysight Technologies,N5182B,MY123,V1","192.168.20.1",5025);
        Check(sId!=null&&sId.Source&&sId.Model=="N5182B","Keysight source identified");
        var rsSource=LiveCableIdentity.Classify("Rohde & Schwarz,SMB100B-6,RS123,2.0","192.168.20.4",5025);
        Check(rsSource!=null&&rsSource.Source&&rsSource.Model=="SMB100B","R&S generator model variant");
        var moved=LiveCableIdentity.Classify("KEYSIGHT,N5182B,MY123,V2","192.168.20.8",5025);
        var other=LiveCableIdentity.Classify("Keysight,N5182B,MY124,V1",sId.Host,sId.Port);
        string lastKey=LiveCableIdentity.LanGeneratorKey(sId);
        var restored=LiveCableIdentity.ReconnectGenerators(new[]{other,rsSource,moved},lastKey);
        Check(restored.Length==1&&restored[0]==moved,"reconnect by physical ID, even when moved or firmware changed");
        Check(LiveCableIdentity.ReconnectGenerators(new[]{other,rsSource},lastKey).Length==0,"no implicit replacement");
        Check(LiveCableIdentity.ReconnectGenerators(new[]{other,rsSource},null).Length==2,"fresh discovery considers both generator vendors");
        Check(LiveCableIdentity.LanGeneratorKey(LiveCableIdentity.Classify("Keysight,N5182B,0000,V1",sId.Host,sId.Port))==null,"placeholder is not a persistent ID");
        var rId=LiveCableIdentity.Classify("Rohde & Schwarz,FSW-26,3456,2.0","192.168.20.2",5025);
        Check(rId!=null&&!rId.Source&&rId.Vendor=="Rohde & Schwarz","R&S analyzer identified");
        Check(LiveCableIdentity.Classify("Keysight,N5222B,123,3.0","192.168.20.3",5025)==null,"unsupported VNA not selected");
        Check(LiveCableIdentity.Classify("Harogic,SGF-60,123,3.0","192.168.20.3",5025)==null,"unknown Harogic role not guessed");
        Check(LiveCableIdentity.Classify("Keysight,N5182B,SIM0001,PCMANAGER-1.0","192.168.20.3",5025)==null,"simulator not automatically selected");
        Check(LiveCableIdentity.Classify("Keysight,N5182B,,3.0","192.168.20.3",5025)==null,"serial required");
        const string lan="192.168.20.10";
        void NewModels(string vendor,string replyVendor,bool source,params string[] models){
            foreach(string model in models){
                string raw=replyVendor+","+model+",LAB123,1.0";
                var d=LiveCableIdentity.Classify(raw,lan,5025);
                Check(d!=null&&d.Model==model&&d.Vendor==vendor&&d.Source==source&&
                    Array.Exists(LiveCableIdentity.Models(source,vendor),m=>m==model),"model routed correctly: "+model);
                LiveCableScpi.Verify(raw,vendor,model);
            }
        }
        NewModels("Keysight","Keysight Technologies",true,"N5166B","N5173B","N5183B","E8267D");
        NewModels("Keysight","Agilent Technologies",false,"N9000A","N9010A","N9020A","N9030A");
        NewModels("Rohde & Schwarz","Rohde&Schwarz",true,"SMA100A","SMA100B");
        NewModels("Rohde & Schwarz","Rohde & Schwarz",false,"FSVR","FPL1003","FPL1007","FPL1014","FPL1026");
        foreach(var label in new[]{"FSVR7","FSVR-13","FSVR30","FSVR-40"}){
            string raw="Rohde&Schwarz,"+label+",LAB123,1";
            var d=LiveCableIdentity.Classify(raw,lan,5025);
            Check(d!=null&&d.Model=="FSVR"&&!d.Source,"documented FSVR variant: "+label);
            LiveCableScpi.Verify(raw,"Rohde & Schwarz","FSVR");
        }
        Check(LiveCableIdentity.Classify("Rohde&Schwarz,FSVR-9000,LAB123,1",lan,5025)==null,"unknown FSVR variant");
        Check(LiveCableIdentity.Classify("Keysight Technologies,N5166BX,LAB123,1",lan,5025)==null,"do not guess unsupported model");
        Fails<InvalidDataException>(()=>LiveCableScpi.Verify("Rohde&Schwarz,SMA100A,LAB123,1","Rohde & Schwarz","SMA100B"),"do not confuse SMA models");
        var detectionListener=new TcpListener(IPAddress.Loopback,0);detectionListener.Start();
        int detectionPort=((IPEndPoint)detectionListener.LocalEndpoint).Port;
        var detectionTask=Task.Run(()=>{
            using(var client=detectionListener.AcceptTcpClient())
            using(var reader=new StreamReader(client.GetStream(),Encoding.ASCII))
            using(var writer=new StreamWriter(client.GetStream(),Encoding.ASCII){NewLine="\n",AutoFlush=true}){
                if(reader.ReadLine()!="*IDN?")throw new Exception("discovery must be read-only");
                writer.WriteLine("Keysight Technologies,N5182B,123,A");
                if(reader.ReadLine()!=null)throw new Exception("discovery must use just one query");
            }
        });
        var found=LiveCableIdentity.Discover(new[]{Tuple.Create("127.0.0.1",detectionPort),Tuple.Create("127.0.0.1",detectionPort)},t);
        detectionTask.GetAwaiter().GetResult();detectionListener.Stop();
        Check(found.Devices.Length==1&&found.Devices[0].Source&&found.Unknown.Length==0,"one-shot instrument discovery and address de-duplication");
        using(var cancelled=new CancellationTokenSource()){
            cancelled.Cancel();
            Fails<OperationCanceledException>(()=>LiveCableIdentity.Discover(new[]{Tuple.Create("127.0.0.1",detectionPort)},cancelled.Token),"cancelled discovery");
        }
        foreach(bool haro in new[]{true,false})foreach(string scenario in haro?
            new[]{"","BARE","EDGES","RBW","TRACE","READBACK","SPAN_RANGE","SPAN_MISMATCH"}:new[]{""}){
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
            var task=Task.Run(()=>{
                using(var client=listener.AcceptTcpClient())
                using(var reader=new StreamReader(client.GetStream(),Encoding.ASCII))
                using(var writer=new StreamWriter(client.GetStream(),Encoding.ASCII){NewLine="\n",AutoFlush=true}){
                    string q;string error=null;var tune=new System.Collections.Generic.List<string>();
                    while((q=reader.ReadLine())!=null){
                        if(q.StartsWith("FREQ:CENT ",StringComparison.Ordinal)||q.StartsWith("FREQ:SPAN ",StringComparison.Ordinal)||
                           q.StartsWith("FREQ:STAR ",StringComparison.Ordinal)||q.StartsWith("FREQ:STOP ",StringComparison.Ordinal)||
                           q.StartsWith("BAND:RES ",StringComparison.Ordinal)){
                            tune.Add(q);
                            if(q=="FREQ:SPAN 120kHz"&&(scenario=="BARE"||scenario=="EDGES")||
                               q=="FREQ:SPAN 120000"&&scenario=="EDGES"||q=="BAND:RES 10000"&&scenario=="RBW")
                                error="-104, Data type error";
                            if(q=="FREQ:SPAN 120kHz"&&scenario=="SPAN_RANGE")error="-222, Data out of range";
                            continue;
                        }
                        if(scenario=="TRACE"&&q=="TRAC:TYPE WRIT"){error="-104, Data type error";continue;}
                        switch(q){
                            case "*IDN?":writer.WriteLine(haro?"HTRA,NXN400,123,A":"Keysight Technologies,N9020B,123,A");break;
                            case "SYST:ERR?":writer.WriteLine("\""+(error??"0, No error")+"\"");error=null;break;
                            case "FREQ:SPAN?":writer.WriteLine(scenario=="SPAN_MISMATCH"?"119000":"120000");break;
                            case "DISP:GRAP:UNIT?":case ":UNIT:POW?":writer.WriteLine("DBM");break;
                            case "BAND:RES?":error=scenario=="READBACK"?"-104, Data type error":null;writer.WriteLine(error!=null?"Invalid":"10000");break;
                            case "FREQ:CENT?":writer.WriteLine("1000000000");break;
                            case "SWE:TIME?":writer.WriteLine("0.003");break;
                            case "CALC:MARK:MAX?":writer.WriteLine("1000000000,-22.35");break;
                            case ":INIT:IMM;*OPC?":writer.WriteLine("1");break;
                            case ":CALC:MARK1:X?":writer.WriteLine("1000000000");break;
                            case ":CALC:MARK1:Y?":writer.WriteLine("-22.35");break;
                            default:if(q.EndsWith("?"))throw new Exception("unexpected query "+q);break;
                        }
                    }
                    var expected=new System.Collections.Generic.List<string>();
                    if(scenario!="TRACE"){
                        expected.Add(haro?"FREQ:CENT 1000000000":"FREQ:CENT 1000000000 Hz");
                        expected.Add(haro?"FREQ:SPAN 120kHz":"FREQ:SPAN 120000 Hz");
                        if(scenario=="BARE"||scenario=="EDGES")expected.Add("FREQ:SPAN 120000");
                        if(scenario=="EDGES"){expected.Add("FREQ:STAR 999940kHz");expected.Add("FREQ:STOP 1000060kHz");}
                        if(scenario!="SPAN_RANGE")expected.Add(haro?"BAND:RES 10000":"BAND:RES 10000 Hz");
                    }
                    if(!tune.SequenceEqual(expected))throw new Exception("unexpected tune sequence: "+string.Join("; ",tune));
                }
            });
            using(var link=new LiveCableScpi("127.0.0.1",((IPEndPoint)listener.LocalEndpoint).Port,t)){
                var id=link.Ask("*IDN?",t);
                LiveCableScpi.Verify(id,haro?"Harogic":"Keysight",haro?"NXN-400":"N9020B");
                using(var inst=new LiveScpiAnalyzer(link,id,haro)){
                    if(scenario==""||scenario=="BARE"||scenario=="EDGES"){
                        inst.Configure(p,t);inst.Tune(1000000000,10000,t);
                        var reading=inst.Read(t);
                        Check(reading.Hz==1000000000&&reading.Dbm==-22.35,haro?"HAROGIC span encoding "+scenario:"standard suffix profile unchanged");
                    }else{
                        string command=scenario=="TRACE"?"TRAC:TYPE WRIT":scenario=="RBW"?"BAND:RES 10000":
                            scenario=="READBACK"?"BAND:RES?":scenario=="SPAN_RANGE"?"FREQ:SPAN 120kHz":"istenen spanı doğrulamadı";
                        string code=scenario=="SPAN_RANGE"?"-222":scenario=="SPAN_MISMATCH"?"119000":"-104";
                        try{inst.Configure(p,t);inst.Tune(1000000000,10000,t);throw new Exception("expected rejected command");}
                        catch(InvalidDataException e){Check(e.Message.Contains("HAROGIC")&&e.Message.Contains(command)&&e.Message.Contains(code),"identify failing HAROGIC command: "+command);}
                    }
                }
            }
            task.GetAwaiter().GetResult();listener.Stop();
        }
        Console.WriteLine(passed+" cable sweep/SCPI checks passed.");
    }
}
