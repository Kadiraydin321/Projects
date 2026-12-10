using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography.X509Certificates;

namespace PCManager {
    internal sealed class LocalSendReceiver:IDisposable {
        const int Port=53317,MaxFiles=32,MaxMetadata=256*1024;
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        readonly TcpListener listener;
        readonly X509Certificate2 certificate;
        readonly LocalSendDiscovery discovery;
        readonly LanShareProtocol.Network[] networks;
        readonly Func<IPAddress,IPAddress,bool> localConnection;
        readonly Func<LanShareProtocol.Offer,IPAddress,CancellationToken,string> approve;
        readonly Action<string> notify;
        readonly Action<long,long> progress;
        readonly Info info;
        readonly object gate=new object();
        readonly HashSet<TcpClient> clients=new HashSet<TcpClient>();
        Session active;
        DateTime nextPrompt=DateTime.MinValue;
        bool disposed;
        [DataContract] internal sealed class Info {
            [DataMember(Name="alias")] public string Alias;
            [DataMember(Name="version")] public string Version="2.2";
            [DataMember(Name="deviceModel")] public string DeviceModel="Müdür";
            [DataMember(Name="deviceType")] public string DeviceType="desktop";
            [DataMember(Name="fingerprint")] public string Fingerprint;
            [DataMember(Name="port")] public int Port=LocalSendReceiver.Port;
            [DataMember(Name="protocol")] public string Protocol="https";
            [DataMember(Name="download")] public bool Download=false;
            [DataMember(Name="announce",EmitDefaultValue=false)] public bool Announce=false;
        }
        [DataContract] internal sealed class Incoming {
            [DataMember(Name="info",IsRequired=true)] public Info Sender=null;
            [DataMember(Name="files",IsRequired=true)] public Dictionary<string,FileMeta> Files=null;
        }
        [DataContract] internal sealed class FileMeta {
            [DataMember(Name="id",IsRequired=true)] public string Id=null;
            [DataMember(Name="fileName",IsRequired=true)] public string Name=null;
            [DataMember(Name="size",IsRequired=true)] public long Size=0;
            [DataMember(Name="sha256")] public string Sha=null;
            internal string Token;
            internal int State;
        }
        [DataContract] internal sealed class Decision {
            [DataMember(Name="sessionId")] public string Session;
            [DataMember(Name="files")] public Dictionary<string,string> Files;
        }
        sealed class Session {
            internal readonly string Id=Nonce();
            internal readonly CancellationTokenSource Stop=new CancellationTokenSource();
            internal readonly IPAddress Address;
            internal readonly Dictionary<string,FileMeta> Files;
            internal DateTime LastActivity=DateTime.UtcNow;
            internal readonly string Certificate;
            internal string Directory;
            internal long Total,Received;
            internal Session(IPAddress address,string certificate,Dictionary<string,FileMeta> files){Address=address;Certificate=certificate;Files=files;}
        }
        internal LocalSendReceiver(string alias,Func<LanShareProtocol.Offer,IPAddress,CancellationToken,string> approve,
            Action<long,long> progress,Action<string> notify)
            :this(alias,approve,progress,notify,LanShareProtocol.LocalNetworks(),Port,true){}
        internal LocalSendReceiver(string alias,Func<LanShareProtocol.Offer,IPAddress,CancellationToken,string> approve,
            Action<long,long> progress,Action<string> notify,LanShareProtocol.Network[] networks,int bindPort,bool advertise,
            Func<IPAddress,IPAddress,bool> testFilter=null){
            if(networks.Length==0)throw new IOException("Etkin bir yerel IPv4 ağı yok.");
            this.networks=networks;this.approve=approve;this.progress=progress;this.notify=notify;
            localConnection=testFilter??((local,peer)=>networks.Any(n=>n.Address.Equals(local)&&n.Matches(peer)));
            certificate=LocalSendClient.CreateCertificate();
            listener=new TcpListener(networks.Select(n=>n.Address).Distinct().Count()==1?networks[0].Address:IPAddress.Any,bindPort);
            try{listener.ExclusiveAddressUse=true;listener.Start(10);}
            catch{listener.Stop();certificate.Dispose();lifetime.Dispose();throw;}
            info=new Info{Alias=LanShareProtocol.SafeAlias(alias),Fingerprint=LocalSendClient.Fingerprint(certificate),
                Port=((IPEndPoint)listener.LocalEndpoint).Port};
            try{if(advertise)discovery=new LocalSendDiscovery(info.Alias,info.Port,certificate);}
            catch{listener.Stop();certificate.Dispose();lifetime.Dispose();throw;}
            var tasks=Enumerable.Range(0,5).Select(_=>Task.Factory.StartNew(AcceptLoop,CancellationToken.None,
                TaskCreationOptions.LongRunning,TaskScheduler.Default)).ToList();
            Task.WhenAll(tasks).ContinueWith(t=>{var failure=t.Exception;certificate.Dispose();lifetime.Dispose();},TaskScheduler.Default);
        }
        internal int ServerPort=>info.Port;
        internal string Fingerprint=>info.Fingerprint;
        static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","");
        static string Nonce(){
            var bytes=new byte[24];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
            return Hex(bytes);
        }
        internal LocalSendDiscovery.Peer[] Snapshot()=>discovery?.Snapshot()??Array.Empty<LocalSendDiscovery.Peer>();
        internal void Announce()=>discovery?.Announce();
        internal string Addresses=>string.Join(" · ",networks.Select(n=>n.Address.ToString()).Distinct());
        internal X509Certificate2 CopyIdentity(){
            lock(gate){
                if(disposed)throw new IOException("LocalSend alımı kapatıldı.");
                return new X509Certificate2(certificate);
            }
        }
        void AcceptLoop(){
            while(!lifetime.IsCancellationRequested){
                TcpClient connection=null;
                try{
                    connection=listener.AcceptTcpClient();
                    var local=((IPEndPoint)connection.Client.LocalEndPoint).Address;
                    var peer=((IPEndPoint)connection.Client.RemoteEndPoint).Address;
                    if(!localConnection(local,peer))continue;
                    lock(gate){if(disposed)break;clients.Add(connection);}
                    Handle(connection,peer);
                }catch(Exception)when(lifetime.IsCancellationRequested){return;}
                catch(SocketException){Thread.Sleep(40);}
                catch(IOException){}
                catch(AuthenticationException){}
                catch(ObjectDisposedException){}
                finally{
                    if(connection!=null){lock(gate)clients.Remove(connection);connection.Close();}
                }
            }
        }
        static Timer KillAfter(TcpClient connection,int due)=>new Timer(_=>{
            try{connection.Close();}catch(SocketException){}
        },null,due,Timeout.Infinite);
        void Handle(TcpClient connection,IPAddress peer){
            connection.NoDelay=true;connection.ReceiveTimeout=20000;connection.SendTimeout=20000;
            using(var deadline=KillAfter(connection,16000))
            using(var tls=new SslStream(connection.GetStream(),false,(sender,remote,chain,errors)=>{
                if(remote==null)return true;
                using(var presented=new X509Certificate2(remote)){
                    var now=DateTime.Now;return now>=presented.NotBefore&&now<=presented.NotAfter;
                }
            })){
                tls.AuthenticateAsServer(certificate,true,SslProtocols.Tls12,false);
                var fingerprint=tls.RemoteCertificate==null?null:LocalSendClient.Fingerprint(tls.RemoteCertificate);
                LocalSendHttp req=null;
                try{
                    req=new LocalSendHttp(tls);
                    switch(req.Route){
                        case "/api/localsend/v2/info":
                            if(req.Method=="GET"){req.Respond(200,LocalSendHttp.Json(info));return;}
                            break;
                        case "/api/localsend/v2/register":
                            if(req.Method=="POST"){
                                var body=req.Metadata(16384);
                                var advertised=LocalSendClient.Json().DeserializeObject(LanShareProtocol.Utf8.GetString(body)) as Dictionary<string,object>;
                                discovery?.Register(peer,advertised,fingerprint);
                                req.Respond(200,LocalSendHttp.Json(info));return;
                            }
                            break;
                        case "/api/localsend/v2/prepare-upload":
                            if(req.Method=="POST"){Prepare(req,peer,fingerprint,deadline);return;}
                            break;
                        case "/api/localsend/v2/upload":
                            if(req.Method=="POST"){connection.ReceiveBufferSize=LanShareProtocol.SocketBuffer;
                                deadline.Change(7300000,Timeout.Infinite);Upload(req,peer,fingerprint);return;}
                            break;
                        case "/api/localsend/v2/cancel":
                            if(req.Method=="POST"){Cancel(req,peer,fingerprint);return;}
                            break;
                    }
                    req.Respond(404);
                }catch(Exception e)when(e is InvalidDataException||e is SerializationException||e is FormatException||
                    e is System.Xml.XmlException||e is ArgumentException){
                    if(req!=null)req.Respond(400);
                }
            }
        }
        internal static Incoming ReadOffer(byte[] payload){
            var input=LocalSendHttp.Parse<Incoming>(payload);
            if(input?.Sender==null||input.Files==null||input.Files.Count<1||input.Files.Count>MaxFiles)throw new InvalidDataException();
            long total=0;
            foreach(var p in input.Files){
                var file=p.Value;
                if(file==null||string.IsNullOrWhiteSpace(p.Key)||p.Key.Length>120||p.Key.Any(char.IsControl)||file.Id!=p.Key||
                    file.Size<0||file.Size>LanShareProtocol.MaxSize-total||
                    file.Sha!=null&&(file.Sha.Length!=64||file.Sha.Any(c=>!Uri.IsHexDigit(c))))throw new InvalidDataException();
                try{LanShareProtocol.CheckedName(file.Name);}catch(IOException){throw new InvalidDataException();}
                total+=file.Size;
            }
            return input;
        }
        void Prepare(LocalSendHttp req,IPAddress peer,string fingerprint,Timer deadline){
            var input=ReadOffer(req.Metadata(MaxMetadata));
            var session=new Session(peer,fingerprint,input.Files);
            int status=200;
            lock(gate){
                if(active!=null&&active.LastActivity.AddMinutes(3)<DateTime.UtcNow&&
                    !active.Files.Values.Any(f=>f.State==1))End(active);
                if(disposed||active!=null)status=409;
                else if(DateTime.UtcNow<nextPrompt)status=429;
                else{active=session;nextPrompt=DateTime.UtcNow.AddSeconds(2);}
            }
            if(status!=200){session.Stop.Dispose();req.Respond(status);return;}
            bool issued=false;
            try{
                deadline.Change(85000,Timeout.Infinite);
                session.Total=input.Files.Values.Sum(x=>x.Size);
                var list=input.Files.Values.Select(f=>f.Name).Take(5).ToArray();
                string caption=list.Length==1?list[0]:input.Files.Count+" dosya: "+string.Join(", ",list)+(input.Files.Count>list.Length?"…":"");
                var offer=new LanShareProtocol.Offer(caption,session.Total,LanShareProtocol.SafeAlias(input.Sender.Alias)+" (LocalSend)");
                string directory=approve(offer,peer,session.Stop.Token);
                if(string.IsNullOrEmpty(directory)||session.Stop.IsCancellationRequested){req.Respond(403);return;}
                Dictionary<string,string> files;
                lock(gate){
                    files=null;
                    if(active==session&&!disposed){
                        session.LastActivity=DateTime.UtcNow;session.Directory=directory;
                        foreach(var file in session.Files.Values)file.Token=Nonce();
                        files=session.Files.ToDictionary(p=>p.Key,p=>p.Value.Token);
                    }
                }
                if(files==null){req.Respond(403);return;}
                req.Respond(200,LocalSendHttp.Json(new Decision{Session=session.Id,Files=files}));issued=true;
            }catch(OperationCanceledException){if(!lifetime.IsCancellationRequested)req.Respond(403);}
            finally{if(!issued){lock(gate)End(session);}}
        }
        void Upload(LocalSendHttp req,IPAddress peer,string fingerprint){
            string id=req.Parameter("sessionId"),fileId=req.Parameter("fileId"),token=req.Parameter("token");
            if(id==null||fileId==null||token==null){req.Respond(400);return;}
            Session session;FileMeta file=null;
            lock(gate){
                session=active;
                if(session!=null&&session.Id==id&&session.Address.Equals(peer)&&string.Equals(session.Certificate,fingerprint,StringComparison.OrdinalIgnoreCase)&&session.Directory!=null&&
                    session.Files.TryGetValue(fileId,out var chosen)&&chosen.Token==token&&chosen.State==0){
                    file=chosen;file.State=1;session.LastActivity=DateTime.UtcNow;
                }
            }
            if(file==null){req.Respond(403);return;}
            string temp=null;
            bool committed=false;
            int response=200;
            try{
                string path=Path.Combine(session.Directory,".pcmanager-"+Guid.NewGuid().ToString("N")+".part");
                var clock=System.Diagnostics.Stopwatch.StartNew();long last=-300;
                using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,LanShareProtocol.TransferBuffer,FileOptions.SequentialScan))
                using(var hash=SHA256.Create()){
                    temp=path;
                    req.Body(file.Size,file.Size,(bytes,offset,count)=>{
                        if(session.Stop.IsCancellationRequested||lifetime.IsCancellationRequested)throw new OperationCanceledException();
                        output.Write(bytes,offset,count);
                        if(file.Sha!=null)hash.TransformBlock(bytes,offset,count,null,0);
                        long done=Interlocked.Add(ref session.Received,count);
                        if(clock.ElapsedMilliseconds-last>250){
                            progress?.Invoke(done,session.Total);
                            last=clock.ElapsedMilliseconds;
                        }
                    });
                    if(file.Sha!=null){
                        hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
                        if(!string.Equals(file.Sha,Hex(hash.Hash),StringComparison.OrdinalIgnoreCase)){
                            response=422;
                        }
                    }
                    if(response==200)output.Flush(true);
                }
                if(response==200){
                    LanShareProtocol.MarkAsDownloaded(temp);
                    lock(gate){
                        if(active!=session||disposed||session.Stop.IsCancellationRequested)throw new OperationCanceledException();
                        MoveUnique(temp,session.Directory,file.Name);committed=true;
                        session.LastActivity=DateTime.UtcNow;file.State=2;
                    }
                }
            }catch(InvalidDataException){response=400;}
            catch(OperationCanceledException){response=lifetime.IsCancellationRequested?0:403;}
            catch(Exception e)when(e is IOException||e is UnauthorizedAccessException){
                response=500;notify?.Invoke("LocalSend dosyası kaydedilemedi.");
            }finally{
                if(!committed&&temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
                lock(gate){
                    if(!committed&&active==session){End(session);notify?.Invoke("LocalSend aktarımı tamamlanamadı.");}
                    if(active==session&&session.Files.Values.All(f=>f.State==2)){
                        notify?.Invoke("LocalSend: "+session.Files.Count+" dosya alındı.");
                        End(session);
                    }
                }
            }
            // A response is terminal: the receiver has already closed and cleaned
            // its temporary file, and the session state is safe for the next request.
            if(response!=0)req.Respond(response);
        }
        static void MoveUnique(string temp,string folder,string filename){
            for(int i=0;i<1000;i++){
                string name=i==0?filename:Path.GetFileNameWithoutExtension(filename)+" ("+i.ToString(CultureInfo.InvariantCulture)+")"+Path.GetExtension(filename);
                string target=Path.Combine(folder,name);
                if(File.Exists(target)||Directory.Exists(target))continue;
                try{File.Move(temp,target);return;}
                catch(IOException)when(File.Exists(target)||Directory.Exists(target)){}
            }
            throw new IOException("Boş bir dosya adı bulunamadı.");
        }
        void Cancel(LocalSendHttp req,IPAddress peer,string fingerprint){
            string id=req.Parameter("sessionId");bool ok;
            lock(gate){
                ok=active!=null&&active.Address.Equals(peer)&&string.Equals(active.Certificate,fingerprint,StringComparison.OrdinalIgnoreCase)&&
                    (id==active.Id||id==null&&active.Directory==null);
                if(ok)End(active);
            }
            if(ok)notify?.Invoke("LocalSend aktarımı iptal edildi.");
            req.Respond(ok?200:403);
        }
        void End(Session session){
            if(active==session)active=null;
            if(!session.Stop.IsCancellationRequested)session.Stop.Cancel();
        }
        public void Dispose(){
            lock(gate){
                if(disposed)return;disposed=true;
                if(active!=null)End(active);
                lifetime.Cancel();discovery?.Dispose();listener.Stop();
                foreach(var client in clients)client.Close();
            }
        }
    }
}
