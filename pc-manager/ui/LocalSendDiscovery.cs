using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace PCManager {
    sealed class LocalSendDiscovery : IDisposable {
        static readonly IPAddress Group=IPAddress.Parse("224.0.0.167");
        readonly LanShareProtocol.Network[] networks;
        readonly UdpClient socket;
        readonly X509Certificate2 certificate;
        readonly string alias, ownFingerprint;
        readonly int port;
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        readonly Timer announcements;
        readonly object gate=new object();
        readonly Dictionary<string,Peer> peers=new Dictionary<string,Peer>(StringComparer.Ordinal);
        readonly Dictionary<string,DateTime> nextReply=new Dictionary<string,DateTime>(StringComparer.Ordinal);
        int disposed,pendingReplies,announcing;
        internal sealed class Peer {
            public string Alias {get;}
            public string Address {get;}
            public int Port {get;}
            public string Fingerprint {get;}
            internal DateTime SeenUtc {get;}
            internal Peer(string alias,IPAddress address,int port,string fingerprint) {
                Alias=alias;Address=address.ToString();Port=port;Fingerprint=fingerprint;SeenUtc=DateTime.UtcNow;
            }
        }
        internal LocalSendDiscovery(string alias,int port,X509Certificate2 certificate) {
            this.alias=alias;this.certificate=certificate;this.port=port;ownFingerprint=LocalSendClient.Fingerprint(certificate);
            networks=LanShareProtocol.LocalNetworks();
            if(networks.Length==0)throw new IOException("LocalSend keşfi için özel bir yerel IPv4 adresi gerekir.");
            socket=new UdpClient(AddressFamily.InterNetwork);
            try{
                socket.ExclusiveAddressUse=false;
                socket.Client.SetSocketOption(SocketOptionLevel.Socket,SocketOptionName.ReuseAddress,true);
                socket.Client.Bind(new IPEndPoint(IPAddress.Any,LocalSendClient.DefaultPort));
                int joined=0;
                foreach(var n in networks.GroupBy(x=>x.Address).Select(g=>g.First())){
                    try{socket.JoinMulticastGroup(Group,n.Address);joined++;}
                    catch(SocketException){}
                }
                if(joined==0)throw new IOException("Ağ bağdaştırıcılarında LocalSend multicast aboneliği açılamadı.");
            }catch{socket.Close();lifetime.Dispose();throw;}
            Task.Factory.StartNew(Listen,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            announcements=new Timer(_=>Announce(),null,300,25000);
        }
        internal Dictionary<string,object> Info()=>LocalSendClient.Info(alias,port,certificate);
        internal void Announce(){
            if(Volatile.Read(ref disposed)!=0||Interlocked.Exchange(ref announcing,1)!=0)return;
            try{
                var info=LocalSendClient.Info(alias,port,certificate);info["announce"]=true;
                byte[] bytes=LanShareProtocol.Utf8.GetBytes(LocalSendClient.Json().Serialize(info));
                foreach(var n in networks.GroupBy(x=>x.Address).Select(g=>g.First())){
                    if(Volatile.Read(ref disposed)!=0)break;
                    try{
                        using(var udp=new UdpClient(new IPEndPoint(n.Address,0))){
                            udp.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastTimeToLive,1);
                            udp.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastInterface,n.Address.GetAddressBytes());
                            udp.Send(bytes,bytes.Length,new IPEndPoint(Group,LocalSendClient.DefaultPort));
                        }
                    }catch(SocketException){}
                }
            }catch(ObjectDisposedException){}
            finally{Volatile.Write(ref announcing,0);}
        }
        internal Peer[] Snapshot(){
            lock(gate){
                Prune();
                return peers.Values.OrderBy(p=>p.Alias,StringComparer.CurrentCultureIgnoreCase).ThenBy(p=>p.Address).ToArray();
            }
        }
        void Prune(){
            DateTime now=DateTime.UtcNow;
            foreach(var k in peers.Where(x=>now-x.Value.SeenUtc>TimeSpan.FromSeconds(90)).Select(x=>x.Key).ToArray())peers.Remove(k);
            foreach(var k in nextReply.Where(x=>now>=x.Value).Select(x=>x.Key).ToArray())nextReply.Remove(k);
        }
        bool IsLocal(IPAddress source)=>networks.Any(n=>n.Matches(source));
        internal static Peer ParsePeer(IPAddress source,Dictionary<string,object> info){
            if(!LanShareProtocol.PrivateIp(source)||!string.Equals(LocalSendClient.Text(info,"protocol"),"https",StringComparison.Ordinal)
                ||!LocalSendClient.ValidFingerprint(LocalSendClient.Text(info,"fingerprint"))
                ||!Version.TryParse(LocalSendClient.Text(info,"version"),out var version)||version.Major!=2
                ||!info.TryGetValue("port",out var portValue)||!(portValue is int port)||port<1024||port>65535
                ||string.IsNullOrWhiteSpace(LocalSendClient.Text(info,"alias")))return null;
            return new Peer(LanShareProtocol.SafeAlias(LocalSendClient.Text(info,"alias")),source,port,
                LocalSendClient.Text(info,"fingerprint").ToUpperInvariant());
        }
        internal void Register(IPAddress source,Dictionary<string,object> info,string authenticatedFingerprint){
            if(Volatile.Read(ref disposed)!=0||!IsLocal(source))return;
            var peer=ParsePeer(source,info);
            if(peer==null||!string.Equals(peer.Fingerprint,authenticatedFingerprint,StringComparison.OrdinalIgnoreCase))return;
            Remember(peer);
        }
        void Remember(Peer peer){
            if(peer.Fingerprint==ownFingerprint)return;
            string key=peer.Address+":"+peer.Port.ToString(CultureInfo.InvariantCulture);
            lock(gate){
                Prune();
                if(peers.Count>=128&&!peers.ContainsKey(key))return;
                peers[key]=peer;
            }
        }
        void Listen(){
            while(!lifetime.IsCancellationRequested){
                try{
                    var source=new IPEndPoint(IPAddress.Any,0);
                    var packet=socket.Receive(ref source);
                    if(packet.Length<2||packet.Length>2048||!IsLocal(source.Address))continue;
                    var message=LocalSendClient.Json().DeserializeObject(LanShareProtocol.Utf8.GetString(packet)) as Dictionary<string,object>;
                    var peer=ParsePeer(source.Address,message);
                    if(peer==null||peer.Fingerprint==ownFingerprint)continue;
                    Remember(peer);
                    // Legacy v2 responses set announce:false. For v2.2, only announcements are multicast.
                    if(message.TryGetValue("announce",out var announce)&&announce is bool mark&&!mark)continue;
                    Reply(peer);
                }catch(ObjectDisposedException){return;}
                catch(SocketException){if(!lifetime.IsCancellationRequested)Thread.Sleep(100);}
                catch(ArgumentException){}
                catch(InvalidOperationException){}
            }
        }
        void Reply(Peer peer){
            var source=peer.Address;
            lock(gate){
                Prune();
                if(pendingReplies>=4||nextReply.Count>=64||nextReply.ContainsKey(source))return;
                nextReply[source]=DateTime.UtcNow.AddSeconds(10);pendingReplies++;
            }
            var token=lifetime.Token;
            Task.Run(()=>{
                try{LocalSendClient.Register(peer,Info(),certificate,token);}
                catch(Exception){}
                finally{lock(gate)pendingReplies--;}
            });
        }
        public void Dispose(){
            if(Interlocked.Exchange(ref disposed,1)!=0)return;
            lifetime.Cancel();announcements.Dispose();socket.Close();
            // Pending callbacks already have their token, and the owning receiver controls cert lifetime.
        }
    }
}
