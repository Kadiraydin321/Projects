using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PCManager {
    internal sealed class ScpiModel {
        internal enum Family { Network, Spectrum, Generator, Waveform }
        internal string Id {get;}
        internal Family Kind {get;}
        internal ScpiModel(string id,Family kind){Id=id;Kind=kind;}
        public override string ToString()=>Id+"  ·  "+ScpiCatalog.FamilyLabel(Kind);
    }
    internal sealed class ScpiState {
        internal string Host {get;}
        internal int Port {get;}
        internal bool AutoPort=>Port==0;
        internal ScpiModel Model {get;}
        internal ScpiState(string host,int port,ScpiModel model){Host=host;Port=port;Model=model;}
        internal string Serialize()=>Host+"\t"+Port.ToString(CultureInfo.InvariantCulture)+"\t"+Model.Id;
    }
    internal sealed class ScpiProfile {
        internal Guid Id {get;}
        internal string Name {get;}
        internal ScpiState Configuration {get;}
        internal ScpiProfile(Guid id,string name,ScpiState configuration){
            Id=id;Name=name;Configuration=configuration;
        }
    }
    internal static class ScpiPlatform {
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
        static readonly Encoding Utf8=new UTF8Encoding(false,true);
        internal const string LocalHost="127.0.0.1";
        internal static readonly IReadOnlyList<ScpiModel> Models=ScpiCatalog.Models;
        internal static ScpiState LocalState(ScpiState state)=>new ScpiState(LocalHost,0,state.Model);
        internal static ScpiState Validate(string ip,string port,string model,bool allowAuto=false){
            ip=(ip??"").Trim();port=(port??"").Trim();
            var octets=ip.Split('.');
            if(octets.Length!=4||octets.Any(o=>o.Length<1||o.Length>3||o.Any(c=>c<'0'||c>'9')||!byte.TryParse(o,NumberStyles.None,Invariant,out _)))
                throw new ArgumentException("Dört parçalı bir IPv4 adresi gir (ör. 127.0.0.1).");
            var bytes=octets.Select(x=>byte.Parse(x,Invariant)).ToArray();
            if(bytes[0]==0||bytes[0]>=224)throw new ArgumentException("Bu bilgisayara ait belirli bir IPv4 adresi gir. Tüm arayüzlere yayın yapılmaz.");
            if(!int.TryParse(port,NumberStyles.None,Invariant,out var n)||n<(allowAuto?0:1)||n>65535)throw new ArgumentException("TCP portu 1–65535 arasında olmalı.");
            var instrument=Models.FirstOrDefault(x=>string.Equals(x.Id,model,StringComparison.OrdinalIgnoreCase));
            if(instrument==null)throw new ArgumentException("Listeden bir Keysight modeli seç.");
            return new ScpiState(new IPAddress(bytes).ToString(),n,instrument);
        }
        static string AppData(){
            var exeRoot=AppDomain.CurrentDomain.BaseDirectory;
            if(!File.Exists(Path.Combine(exeRoot,".pcmanager-installed")))return exeRoot;
            var userData=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if(string.IsNullOrWhiteSpace(userData))throw new IOException("Yerel uygulama verisi klasörü bulunamadı.");
            return Path.Combine(userData,"PC Manager");
        }
        internal static ScpiProfile Profile(Guid id,string name,string ip,string port,string model){
            name=(name??"").Trim();
            if(name.Length>64||name.Any(char.IsControl))throw new ArgumentException("Sunucu adı en fazla 64 karakter olmalı ve kontrol karakteri içermemeli.");
            var config=Validate(ip,port,model,true);
            return new ScpiProfile(id,name.Length==0?config.Model.Id:name,config);
        }
        internal static IReadOnlyList<ScpiProfile> LoadProfiles(){
            var path=Path.Combine(AppData(),"scpi-sunucular.tsv");
            if(!File.Exists(path))return Array.Empty<ScpiProfile>();
            var text=ReadSmall(path,65536);
            var profiles=new List<ScpiProfile>();
            foreach(var line in text.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){
                var fields=line.TrimEnd('\r').Split('\t');
                if(fields.Length!=5||!Guid.TryParseExact(fields[0],"N",out var id)||profiles.Any(x=>x.Id==id))
                    throw new IOException("Kaydedilmiş SCPI sunucu listesi okunamadı.");
                profiles.Add(Profile(id,fields[1],fields[2],fields[3],fields[4]));
                if(profiles.Count>ScpiCapacity.LegacyLimit)throw new IOException("Eski cihaz kaydı beklenen sınırı aşıyor.");
            }
            return profiles;
        }
        static void SaveProfiles(IEnumerable<ScpiProfile> configs){
            var folder=AppData();Directory.CreateDirectory(folder);
            var lines=configs.Select(x=>x.Id.ToString("N")+"\t"+x.Name+"\t"+x.Configuration.Serialize()).ToArray();
            if(lines.Length>ScpiCapacity.LegacyLimit)throw new InvalidOperationException("Cihaz kaydı beklenen sınırı aşıyor.");
            WriteAtomic(Path.Combine(folder,"scpi-sunucular.tsv"),string.Join("\n",lines));
        }
        static void ModifyProfiles(Action<List<ScpiProfile>> change){
            var scope=new Scope(Guid.Empty);
            using(var guard=new Mutex(false,scope.Name("profiles"))){
                bool owns=false;
                try{
                    try{owns=guard.WaitOne(TimeSpan.FromSeconds(3));}catch(AbandonedMutexException){owns=true;}
                    if(!owns)throw new IOException("Cihaz listesi meşgul. Yeniden dene.");
                    var profiles=LoadProfiles().ToList();
                    change(profiles);
                    SaveProfiles(profiles);
                }finally{if(owns)guard.ReleaseMutex();}
            }
        }
        internal static void AddLocalProfile(ScpiProfile profile){
            ModifyProfiles(profiles=>{
                if(!ScpiCapacity.CanAdd(profiles.Count))
                    throw new InvalidOperationException("Liste sınırı "+ScpiCapacity.Limit+" cihaz. Yeni cihaz eklemek için önce bir kaydı kaldır.");
                profiles.Add(new ScpiProfile(profile.Id,profile.Name,LocalState(profile.Configuration)));
            });
        }
        internal static void RemoveProfile(Guid id){
            var scope=new Scope(id);
            using(var guard=new Mutex(false,scope.Name("single"))){
                bool owns=false;
                try{
                    try{owns=guard.WaitOne(0);}catch(AbandonedMutexException){owns=true;}
                    if(!owns||Status(id)!=null)throw new InvalidOperationException("Çalışan veya başlatılan cihazı önce durdur.");
                    ModifyProfiles(profiles=>profiles.RemoveAll(x=>x.Id==id));
                }finally{if(owns)guard.ReleaseMutex();}
            }
        }
        sealed class Scope {
            internal string Prefix {get;}
            internal string Folder {get;}
            internal string StateFile=>Path.Combine(Folder,Prefix.Substring(6)+"-status.txt");
            internal string LastPortFile=>Path.Combine(Folder,Prefix.Substring(6)+"-port.txt");
            internal string LogFile=>Path.Combine(Folder,Prefix.Substring(6)+"-trafik.txt");
            internal string Handshake(Guid nonce)=>Path.Combine(Folder,Prefix.Substring(6)+"-"+nonce.ToString("N")+".tmp");
            internal Scope(Guid id){
                var exeRoot=AppDomain.CurrentDomain.BaseDirectory;
                Folder=AppData();
                using(var hash=SHA256.Create()){
                    string key=exeRoot.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar).ToUpperInvariant()+"|"+Environment.UserDomainName+"|"+Environment.UserName+"|"+id.ToString("N");
                    Prefix="Local\\PCMScpi3_"+BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(key)),0,12).Replace("-","");
                }
            }
            internal string Name(string suffix)=>Prefix+"_"+suffix;
            internal EventWaitHandle Open(string suffix){
                try{return EventWaitHandle.OpenExisting(Name(suffix));}catch(WaitHandleCannotBeOpenedException){return null;}
            }
        }
        static string ReadSmall(string path,int max=8192){
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(stream.Length>max)throw new IOException("Yerel SCPI kaydı beklenen boyutu aşıyor.");
                using(var reader=new StreamReader(stream,Utf8,false,512))return reader.ReadToEnd();
            }
        }
        static void WriteAtomic(string path,string content){
            var temp=path+"."+Guid.NewGuid().ToString("N")+".new";
            try{
                File.WriteAllText(temp,content,Utf8);
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }finally{TryDelete(temp);}
        }
        static void TryDelete(string path){try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
        internal static ScpiState Status(Guid id)=>Status(new Scope(id));
        static ScpiState Status(Scope scope){
            using(var ready=scope.Open("ready")){
                if(ready==null||!ready.WaitOne(0))return null;
                try{
                    var fields=ReadSmall(scope.StateFile).Split('\t');
                    if(fields.Length!=3)throw new IOException("Sunucu durum bilgisi okunamadı.");
                    return Validate(fields[0],fields[1],fields[2]);
                }catch(IOException){
                    if(!ready.WaitOne(0))return null;
                    throw;
                }
            }
        }
        static string ExePath(){
            var exe=Assembly.GetEntryAssembly()?.Location;
            if(string.IsNullOrWhiteSpace(exe)||!File.Exists(exe))throw new IOException("PC Manager çalıştırılabilir dosyası bulunamadı.");
            return exe;
        }
        static int LastPort(Scope scope,string host){
            try{
                var parts=ReadSmall(scope.LastPortFile,90).Split('\t');
                if(parts.Length==2&&parts[0]==host&&int.TryParse(parts[1],NumberStyles.None,Invariant,out int port)&&port>0&&port<=65535)
                    return port;
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(DecoderFallbackException){}
            return 0;
        }
        static IEnumerable<int> OtherProfilePorts(Guid own,string host){
            IReadOnlyList<ScpiProfile> profiles;
            try{profiles=LoadProfiles();}
            catch(IOException){return Array.Empty<int>();}
            catch(UnauthorizedAccessException){return Array.Empty<int>();}
            catch(ArgumentException){return Array.Empty<int>();}
            return profiles.Where(p=>p.Id!=own).Select(p=>{
                int previous=LastPort(new Scope(p.Id),host);
                return previous>0?previous:p.Configuration.Host==host&&!p.Configuration.AutoPort?p.Configuration.Port:0;
            }).Where(p=>p>0);
        }
        internal static ScpiState Start(Guid id,ScpiState state){
            state=LocalState(state);
            var scope=new Scope(id);
            var running=Status(scope);
            if(running!=null)throw new InvalidOperationException("Bir sunucu zaten çalışıyor. Modeli değiştirmeden önce sunucuyu durdur.");
            Directory.CreateDirectory(scope.Folder);
            var nonce=Guid.NewGuid();var signalFile=scope.Handshake(nonce);
            var args="--scpi-worker "+state.Host+" "+state.Port.ToString(Invariant)+" "+state.Model.Id+" "+id.ToString("N")+" "+nonce.ToString("N");
            var info=new ProcessStartInfo(ExePath(),args){UseShellExecute=false,CreateNoWindow=true};
            using(var process=Process.Start(info)){
                if(process==null)throw new IOException("Arka plan işlemi oluşturulamadı.");
                try{
                    var sw=Stopwatch.StartNew();
                    while(sw.Elapsed<TimeSpan.FromSeconds(7)){
                        if(File.Exists(signalFile)){
                            var signal=ReadSmall(signalFile);
                            if(signal=="OK"){
                                var current=Status(scope);
                                if(current!=null&&current.Host==state.Host&&current.Model.Id==state.Model.Id&&
                                    (state.AutoPort?current.Port>0:current.Port==state.Port))return current;
                                throw new IOException("Sunucu başladı ancak durum doğrulanamadı.");
                            }
                            throw new IOException(signal.StartsWith("ERR\n",StringComparison.Ordinal)?signal.Substring(4):"Sunucunun başlatma yanıtı okunamadı.");
                        }
                        if(process.HasExited){
                            if(File.Exists(signalFile))continue;
                            throw new IOException("Arka plan işlemi başlamadan kapandı (çıkış kodu "+process.ExitCode+").");
                        }
                        Thread.Sleep(45);
                    }
                    throw new TimeoutException("Sunucu 7 saniye içinde başlamadı. IP adresini ve TCP portunu kontrol et.");
                }catch{
                    try{if(!process.HasExited)process.Kill();}catch(InvalidOperationException){}catch(Win32Exception){}
                    throw;
                }finally{TryDelete(signalFile);}
            }
        }
        internal static void Stop(Guid id){
            var scope=new Scope(id);
            using(var signal=scope.Open("stop")){
                if(signal==null)return;
                signal.Set();
            }
            var sw=Stopwatch.StartNew();
            while(sw.Elapsed<TimeSpan.FromSeconds(4)){
                using(var ready=scope.Open("ready")){
                    if(ready==null||!ready.WaitOne(0))return;
                }
                Thread.Sleep(40);
            }
            throw new TimeoutException("Durdurma gönderildi ama kapanış doğrulanamadı.");
        }
        static string StartError(Exception error,ScpiState state){
            var socket=error as SocketException;
            if(socket?.SocketErrorCode==SocketError.AddressAlreadyInUse||socket?.SocketErrorCode==SocketError.AccessDenied)
                return state.AutoPort?"Windows bu IP üzerinde otomatik bir port açamadı. Farklı bir yerel IP seç veya yöneticiye danış.":
                    "TCP portu "+state.Port+" kullanımda veya Windows tarafından ayrılmış. Otomatik portu açıp yeniden dene.";
            if(socket?.SocketErrorCode==SocketError.AddressNotAvailable)
                return "IP adresi bu bilgisayara ait değil veya ağ bağdaştırıcısı etkin değil: "+state.Host;
            return error.Message;
        }
        internal static int RunWorker(string[] args){
            if(args==null||args.Length!=5||!Guid.TryParseExact(args[3],"N",out var id)
                ||!Guid.TryParseExact(args[4],"N",out var nonce))return 2;
            var scope=new Scope(id);var handshake=scope.Handshake(nonce);
            ScpiState state=null;bool announced=false;
            try{
                Directory.CreateDirectory(scope.Folder);
                state=LocalState(Validate(args[0],args[1],args[2],true));
                using(var gate=new Mutex(true,scope.Name("single"),out var owns)){
                    if(!owns)throw new InvalidOperationException("Bir SCPI sunucusu zaten çalışıyor veya başlıyor.");
                    try{
                        if(!LoadProfiles().Any(p=>p.Id==id&&p.Configuration.Model.Id==state.Model.Id))
                            throw new InvalidOperationException("Bu cihaz artık kayıtlı değil. Listeyi yenile.");
                        using(var capacity=ScpiCapacity.Claim(new Scope(Guid.Empty).Name("capacity")))
                        using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,scope.Name("stop")))
                        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,scope.Name("ready"))){
                            stop.Reset();ready.Reset();
                            TcpListener listener=null;
                            try{
                                bool auto=state.AutoPort;
                                var host=IPAddress.Parse(state.Host);
                                listener=ScpiPortBinding.Start(host,state.Port,auto?LastPort(scope,state.Host):0,
                                    auto?OtherProfilePorts(id,state.Host):null);
                                if(auto){
                                    state=new ScpiState(state.Host,((IPEndPoint)listener.LocalEndpoint).Port,state.Model);
                                    try{WriteAtomic(scope.LastPortFile,state.Host+"\t"+state.Port.ToString(Invariant));}
                                    catch(IOException){}catch(UnauthorizedAccessException){}
                                }
                                var instrument=new ScpiInstrument(state.Model);
                                var log=new TrafficLog(scope.LogFile);
                                log.Add("SUNUCU","Başladı: "+state.Model.Id+" · "+state.Host+":"+state.Port.ToString(Invariant));
                                WriteAtomic(scope.StateFile,state.Serialize());
                                ready.Set();
                                WriteAtomic(handshake,"OK");announced=true;
                                Serve(listener,instrument,stop,log.Add);
                                log.Add("SUNUCU","Durduruldu.");
                            }finally{ready.Reset();listener?.Stop();TryDelete(scope.StateFile);}
                        }
                    }finally{gate.ReleaseMutex();}
                }
                return 0;
            }catch(Exception e){
                try{if(!announced&&!File.Exists(handshake))WriteAtomic(handshake,"ERR\n"+(state==null?e.Message:StartError(e,state)));}catch(IOException){}catch(UnauthorizedAccessException){}
                return 1;
            }
        }
        internal static string TestIdentity(Guid id,ScpiState expected){
            var active=Status(id);
            if(active==null||active.Serialize()!=expected.Serialize())
                throw new InvalidOperationException("Bu sunucu artık seçili adreste çalışmıyor.");
            return ProbeIdentity(active);
        }
        // One read-only query against the address of the simulator we already control.
        internal static string ProbeIdentity(ScpiState active){
            var time=Stopwatch.StartNew();
            using(var client=new TcpClient(AddressFamily.InterNetwork)){
                var pending=client.BeginConnect(IPAddress.Parse(active.Host),active.Port,null,null);
                using(var wait=pending.AsyncWaitHandle){
                    if(!wait.WaitOne(2400))throw new TimeoutException("TCP bağlantısı zaman aşımına uğradı.");
                    client.EndConnect(pending);
                }
                using(var stream=client.GetStream()){
                    stream.WriteTimeout=400;
                    var request=Encoding.ASCII.GetBytes("*IDN?\n");
                    stream.Write(request,0,request.Length);
                    var response=new byte[512];
                    int length=0;
                    while(length<response.Length){
                        var remaining=3000-(int)time.ElapsedMilliseconds;
                        if(remaining<=0)throw new TimeoutException("*IDN? yanıtı zaman aşımına uğradı.");
                        stream.ReadTimeout=remaining;
                        var next=stream.ReadByte();
                        if(next<0)break;
                        if(next==10)return Utf8.GetString(response,0,length).Trim();
                        response[length++]=(byte)next;
                    }
                    throw new IOException("Cihaz kimliği beklenen satır biçiminde dönmedi.");
                }
            }
        }
        internal static string Traffic(Guid id)=>TrafficLog.Tail(new Scope(id).LogFile);
        internal static void DeleteSavedTraffic(Guid id){
            var scope=new Scope(id);TryDelete(scope.LogFile);TryDelete(scope.LastPortFile);
        }
        internal sealed class TrafficLog {
            const int Limit=131072, MaxLine=180;
            readonly string path;
            readonly object gate=new object();
            internal TrafficLog(string path){this.path=path;}
            internal void Add(string direction,string text){
                var line=ShortLine(text??"");
                var stamp=DateTime.Now.ToString("HH:mm:ss.fff",Invariant);
                try{
                    lock(gate){
                        using(var stream=new FileStream(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete)){
                            var bytes=Encoding.UTF8.GetBytes(stamp+"  "+direction+"  "+line+Environment.NewLine);
                            if(stream.Length+bytes.Length>Limit)stream.SetLength(0);
                            stream.Seek(0,SeekOrigin.End);stream.Write(bytes,0,bytes.Length);
                        }
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            static string ShortLine(string text){
                // Display raw SCPI safely: a network peer cannot create a fake log row with a control character.
                var b=new StringBuilder(Math.Min(text.Length,MaxLine)+4);
                var value=text.TrimEnd('\r','\n');
                for(int i=0;i<Math.Min(value.Length,MaxLine);i++){
                    var ch=value[i];
                    b.Append(char.IsControl(ch)||char.IsSurrogate(ch)||char.GetUnicodeCategory(ch)==UnicodeCategory.Format?' ':ch);
                }
                if(value.Length>MaxLine)b.Append(" …");
                return b.ToString();
            }
            internal static string Tail(string path){
                if(!File.Exists(path))return "";
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    return BoundedTextTail.Read(stream,Limit,140);
                }
            }
        }
        internal static void Serve(TcpListener listener,ScpiInstrument instrument,WaitHandle stop,Action<string,string> traffic=null){
            int clients=0;
            while(!stop.WaitOne(0)){
                if(!listener.Pending()){stop.WaitOne(35);continue;}
                var client=listener.AcceptTcpClient();
                if(Interlocked.Increment(ref clients)>16){Interlocked.Decrement(ref clients);client.Close();continue;}
                bool queued=ThreadPool.QueueUserWorkItem(_=>{
                    try{ServeClient(client,instrument,stop,traffic);}
                    catch(IOException){}catch(SocketException){}catch(ObjectDisposedException){}
                    finally{client.Close();Interlocked.Decrement(ref clients);}
                });
                if(!queued){client.Close();Interlocked.Decrement(ref clients);}
            }
        }
        static void ServeClient(TcpClient client,ScpiInstrument instrument,WaitHandle stop,Action<string,string> traffic){
            var peer=client.Client.RemoteEndPoint?.ToString()??"istemci";
            var local=client.Client.LocalEndPoint?.ToString()??"sunucu";
            using(var stream=client.GetStream()){
                stream.ReadTimeout=90000;stream.WriteTimeout=5000;
                var chunk=new byte[1024];var line=new byte[4096];int length=0,n;
                while(!stop.WaitOne(0)&&(n=stream.Read(chunk,0,chunk.Length))>0){
                    for(int i=0;i<n;i++){
                        var octet=chunk[i];
                        if(octet==10){
                            string request;
                            try{request=Utf8.GetString(line,0,length);}catch(DecoderFallbackException){return;}
                            length=0;
                            traffic?.Invoke("RX  "+peer+" → "+local,request);
                            string response;
                            lock(instrument)response=instrument.ProcessLine(request);
                            if(response!=null){var bytes=Utf8.GetBytes(response);stream.Write(bytes,0,bytes.Length);traffic?.Invoke("TX  "+local+" → "+peer,response);}
                        }else{
                            if(length==line.Length)return;
                            line[length++]=octet;
                        }
                    }
                }
            }
        }
    }
    internal sealed class ScpiInstrument {
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
        const double MaxFrequency=110e9;
        const string Range="-222,\"Data out of range\"",Invalid="-104,\"Data type error\"",Unknown="-113,\"Undefined header\"";
        readonly ScpiModel model;
        bool output,modulation,continuous,marker,resolutionAuto;
        int points,markerIndex;
        double freq,start,stop,power,rbw;
        readonly Queue<string> errors=new Queue<string>();
        internal ScpiInstrument(ScpiModel model){this.model=model;Reset();}
        void Reset(){
            output=modulation=marker=false;continuous=resolutionAuto=true;points=201;markerIndex=100;
            freq=1e9;start=.9e9;stop=1.1e9;power=-20;rbw=10000;errors.Clear();
        }
        string Error(string error,bool query){if(errors.Count<16)errors.Enqueue(error);return query?"":null;}
        static bool MeasuredArg(string arg,bool frequency,double min,double max,out double value){
            double scale=1;
            if(frequency){
                foreach(var unit in new[]{"GHZ","MHZ","KHZ","HZ"}){
                    if(!arg.EndsWith(unit,StringComparison.Ordinal))continue;
                    scale=unit=="GHZ"?1e9:unit=="MHZ"?1e6:unit=="KHZ"?1e3:1;
                    arg=arg.Substring(0,arg.Length-unit.Length).TrimEnd();break;
                }
            }else if(arg.EndsWith("DBM",StringComparison.Ordinal))arg=arg.Substring(0,arg.Length-3).TrimEnd();
            if(!double.TryParse(arg,NumberStyles.Float,Invariant,out value))return false;
            value*=scale;return value>=min&&value<=max;
        }
        static bool TryOnOff(string arg,out bool on){on=arg=="1"||arg=="ON";return on||arg=="0"||arg=="OFF";}
        static string Number(double value)=>value.ToString("G",Invariant);
        static bool Is(string head,params string[] spellings)=>Array.IndexOf(spellings,head)>=0;
        double FrequencyAt(int index)=>start+(stop-start)*index/(points-1d);
        double PeakAt(int index){
            double z=(FrequencyAt(index)-freq)/(.06*(stop-start));
            return Math.Exp(-z*z);
        }
        double SpectrumAt(int index)=>-95+(index*29%37)/30d+65*PeakAt(index);
        string Trace(bool complex){
            var b=new StringBuilder(points*(complex?21:9));
            for(int i=0;i<points;i++){
                if(i>0)b.Append(',');
                double x=(double)i/(points-1),peak=PeakAt(i);
                if(complex){
                    double mag=.1+.8*peak,phi=x*2*Math.PI;
                    b.Append((mag*Math.Cos(phi)).ToString("F6",Invariant)).Append(',').Append((mag*Math.Sin(phi)).ToString("F6",Invariant));
                }else if(model.Kind==ScpiModel.Family.Network)b.Append((20*Math.Log10(.1+.8*peak)).ToString("F4",Invariant));
                else b.Append(SpectrumAt(i).ToString("F3",Invariant));
            }
            return b.ToString();
        }
        string ProcessCommand(string input){
            var text=input.Trim().TrimStart(':').ToUpperInvariant();
            if(text.Length==0)return null;
            int split=0;while(split<text.Length&&!char.IsWhiteSpace(text[split]))split++;
            var path=text.Substring(0,split);var arg=text.Substring(split).Trim();
            bool query=path.EndsWith("?",StringComparison.Ordinal);var head=query?path.Substring(0,path.Length-1):path;
            bool generator=(model.Kind==ScpiModel.Family.Generator||model.Kind==ScpiModel.Family.Waveform);
            if(head=="*IDN"&&query)return "Keysight Technologies,"+model.Id+",SIM0000001,PCMANAGER-1.0";
            if(head=="*RST"&&!query){Reset();return null;}
            if(head=="*CLS"&&!query){errors.Clear();return null;}
            if(head=="*OPC"&&query)return "1";
            if(!query&&Is(head,"*OPC","*WAI","INIT","INIT:IMM","INITIATE:IMMEDIATE","ABOR","ABORT"))return null;
            if(query&&Is(head,"SYST:ERR","SYSTEM:ERROR","SYST:ERR:NEXT","SYSTEM:ERROR:NEXT"))
                return errors.Count==0?"0,\"No error\"":errors.Dequeue();
            if(query&&Is(head,"SYST:VERS","SYSTEM:VERSION"))return "1999.0";
            if(query&&model.Kind==ScpiModel.Family.Network&&Is(head,"CALC:DATA","CALCULATE:DATA","CALC1:DATA","CALCULATE1:DATA"))
                return Is(arg,"","FDATA")?Trace(false):arg=="SDATA"?Trace(true):Error(Invalid,true);
            if(query&&model.Kind==ScpiModel.Family.Spectrum&&Is(head,"TRAC:DATA","TRACE:DATA","TRAC","TRACE"))
                return Is(arg,"","TRACE1","TRAC1")?Trace(false):Error(Invalid,true);
            if(generator&&Is(head,"FREQ:MODE","FREQUENCY:MODE","SOUR:FREQ:MODE","SOURCE:FREQUENCY:MODE",
                "POW:MODE","POWER:MODE","SOUR:POW:MODE","SOURCE:POWER:MODE"))
                return query?"CW":Is(arg,"CW","FIX","FIXED")?null:Error(Invalid,false);
            if(generator&&Is(head,"OUTP:MOD","OUTPUT:MODULATION","OUTP:MOD:STAT","OUTPUT:MODULATION:STATE")){
                if(query)return modulation?"1":"0";
                if(!TryOnOff(arg,out var next))return Error(Invalid,false);
                modulation=next;
                return null;
            }
            if(generator&&Is(head,"POW:OFFS","POWER:OFFSET","SOUR:POW:OFFS","SOURCE:POWER:OFFSET")){
                if(query)return "0";
                return MeasuredArg(arg,false,0,0,out _)?null:Error(Range,false);
            }
            if(model.Kind==ScpiModel.Family.Spectrum){
                if(Is(head,"INIT:CONT","INITIATE:CONTINUOUS")){
                    if(query)return continuous?"1":"0";
                    if(!TryOnOff(arg,out var next))return Error(Invalid,false);
                    continuous=next;return null;
                }
                if(Is(head,"TRIG:SOUR","TRIGGER:SOURCE"))return query?"IMM":Is(arg,"IMM","IMMEDIATE")?null:Error(Invalid,false);
                if(Is(head,"UNIT:POW","UNIT:POWER"))return query?"DBM":arg=="DBM"?null:Error(Invalid,false);
                if(Is(head,"BAND:AUTO","BAND:RES:AUTO","BANDWIDTH:RESOLUTION:AUTO","SENS:BAND:RES:AUTO")){
                    if(query)return resolutionAuto?"1":"0";
                    if(!TryOnOff(arg,out var next))return Error(Invalid,false);
                    resolutionAuto=next;return null;
                }
                if(Is(head,"BAND","BAND:RES","BANDWIDTH:RESOLUTION","SENS:BAND:RES","SENSE:BANDWIDTH:RESOLUTION")){
                    if(query)return Number(rbw);
                    if(!MeasuredArg(arg,true,1,1e9,out double next))return Error(Range,false);
                    rbw=next;return null;
                }
                if(Is(head,"TRAC1:TYPE","TRACE1:TYPE","TRAC:TYPE","TRACE:TYPE"))
                    return query?"WRIT":Is(arg,"WRIT","WRITE")?null:Error(Invalid,false);
                if(Is(head,"CALC:MARK1:STAT","CALCULATE:MARKER1:STATE","CALC:MARK:STAT")){
                    if(query)return marker?"1":"0";
                    if(!TryOnOff(arg,out var next))return Error(Invalid,false);
                    marker=next;return null;
                }
                if(Is(head,"CALC:MARK1:TRAC","CALCULATE:MARKER1:TRACE"))
                    return query?"1":Is(arg,"1","TRACE1")?null:Error(Invalid,false);
                if(!query&&Is(head,"CALC:MARK1:MAX","CALCULATE:MARKER1:MAXIMUM","CALC:MARK:MAX")){
                    marker=true;
                    markerIndex=0;
                    for(int i=1;i<points;i++)if(SpectrumAt(i)>SpectrumAt(markerIndex))markerIndex=i;
                    return null;
                }
                if(Is(head,"CALC:MARK1:X","CALCULATE:MARKER1:X","CALC:MARK:X")){
                    if(query)return Number(FrequencyAt(Math.Min(markerIndex,points-1)));
                    if(!MeasuredArg(arg,true,start,stop,out double next))return Error(Range,false);
                    marker=true;markerIndex=(int)Math.Round((next-start)*(points-1)/(stop-start));return null;
                }
                if(query&&Is(head,"CALC:MARK1:Y","CALCULATE:MARKER1:Y","CALC:MARK:Y"))
                    return Number(SpectrumAt(Math.Min(markerIndex,points-1)));
            }
            if(generator&&Is(head,"OUTP","OUTPUT","OUTP:STAT","OUTPUT:STATE")){
                if(query)return output?"1":"0";
                if(Is(arg,"1","ON"))output=true;
                else if(Is(arg,"0","OFF"))output=false;
                else return Error(Invalid,false);
                return null;
            }
            if(generator&&Is(head,"POW","POWER","POW:LEV","POWER:LEVEL","SOUR:POW","SOURCE:POWER","SOUR:POW:LEV","SOURCE:POWER:LEVEL")){
                if(query)return Is(arg,"MAX","MAXIMUM")?"30":Is(arg,"MIN","MINIMUM")?"-160":arg==""?Number(power):Error(Invalid,true);
                if(!MeasuredArg(arg,false,-160,30,out var n))return Error(Range,false);
                power=n;return null;
            }
            if(Is(head,"FREQ","FREQUENCY","FREQ:CENT","FREQUENCY:CENTER","SOUR:FREQ","SOURCE:FREQUENCY","SENS:FREQ:CENT","SENSE:FREQUENCY:CENTER")||
                generator&&Is(head,"FREQ:CW","FREQUENCY:CW","SOUR:FREQ:CW","SOURCE:FREQUENCY:CW")){
                if(query)return Number(freq);
                if(!MeasuredArg(arg,true,1,MaxFrequency,out var n))return Error(Range,false);
                if(!generator){
                    double half=(stop-start)/2;
                    if(n-half<1||n+half>MaxFrequency)return Error(Range,false);
                    start=n-half;stop=n+half;
                }
                freq=n;return null;
            }
            if(!generator&&Is(head,"FREQ:STAR","FREQUENCY:START","SENS:FREQ:STAR","SENSE:FREQUENCY:START")){
                if(query)return Number(start);
                if(!MeasuredArg(arg,true,1,MaxFrequency,out var n)||n>=stop)return Error(Range,false);
                start=n;freq=(start+stop)/2;return null;
            }
            if(!generator&&Is(head,"FREQ:STOP","FREQUENCY:STOP","SENS:FREQ:STOP","SENSE:FREQUENCY:STOP")){
                if(query)return Number(stop);
                if(!MeasuredArg(arg,true,1,MaxFrequency,out var n)||n<=start)return Error(Range,false);
                stop=n;freq=(start+stop)/2;return null;
            }
            if(!generator&&Is(head,"FREQ:SPAN","FREQUENCY:SPAN","SENS:FREQ:SPAN","SENSE:FREQUENCY:SPAN")){
                if(query)return Number(stop-start);
                if(!MeasuredArg(arg,true,1,MaxFrequency,out var n)||freq-n/2<1||freq+n/2>MaxFrequency)return Error(Range,false);
                start=freq-n/2;stop=freq+n/2;return null;
            }
            if(!generator&&Is(head,"SWE:POIN","SWEEP:POINTS","SENS:SWE:POIN","SENSE:SWEEP:POINTS")){
                if(query)return points.ToString(Invariant);
                if(!int.TryParse(arg,NumberStyles.None,Invariant,out var n)||n<2||n>4001)return Error(Range,false);
                points=n;return null;
            }
            return Error(Unknown,query);
        }
        internal string ProcessLine(string line){
            var responses=new List<string>();
            foreach(var part in line.Split(';').Take(64)){
                var response=ProcessCommand(part);
                if(response!=null)responses.Add(response);
                if(responses.Count>=16)break;
            }
            return responses.Count==0?null:string.Join(";",responses)+"\n";
        }
    }
}
