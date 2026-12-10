using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace PCManager {
    sealed class LanShareService : IDisposable {
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        readonly LanShareProtocol.Invitation invite;
        readonly LanShareProtocol.Network[] networks;
        readonly TcpListener listener;
        readonly UdpClient discovery;
        readonly object gate=new object();
        readonly Func<LanShareProtocol.Offer,IPAddress,CancellationToken,string> approve;
        readonly Action<long,long> progress;
        readonly Action<string> notify;
        readonly string alias;
        readonly HashSet<TcpClient> connections=new HashSet<TcpClient>();
        int receiving;
        readonly LanShareOfferLimit offerLimit=new LanShareOfferLimit();
        int disposed;
        internal string Code=>invite.Code;
        internal string Addresses=>string.Join(" · ",networks.Select(n=>n.Address.ToString()).Distinct());
        internal LanShareService(string alias,Func<LanShareProtocol.Offer,IPAddress,CancellationToken,string> approve,
            Action<long,long> progress,Action<string> notify) {
            this.alias=LanShareProtocol.SafeAlias(alias);this.approve=approve;this.progress=progress;this.notify=notify;
            networks=LanShareProtocol.LocalNetworks();
            if(networks.Length==0)throw new IOException("Özel yerel IPv4 adresi bulunamadı. Aynı Ethernet veya Wi-Fi ağına bağlan.");
            invite=LanShareProtocol.CreateInvitation();
            try {
                listener=new TcpListener(IPAddress.Any,LanShareProtocol.TcpPort);
                listener.ExclusiveAddressUse=true;listener.Start(4);
                discovery=new UdpClient(AddressFamily.InterNetwork);
                discovery.ExclusiveAddressUse=true;
                discovery.Client.Bind(new IPEndPoint(IPAddress.Any,LanShareProtocol.DiscoveryPort));
            }catch{
                listener?.Stop();discovery?.Close();invite.Dispose();lifetime.Dispose();throw;
            }
            var workers=new List<Task>();
            for(int i=0;i<4;i++)workers.Add(Task.Factory.StartNew(AcceptLoop,CancellationToken.None,
                TaskCreationOptions.LongRunning,TaskScheduler.Default));
            workers.Add(Task.Factory.StartNew(AnswerDiscovery,CancellationToken.None,
                TaskCreationOptions.LongRunning,TaskScheduler.Default));
            Task.WhenAll(workers).ContinueWith(t=>{invite.Dispose();},TaskScheduler.Default);
        }
        void AcceptLoop() {
            while(!lifetime.IsCancellationRequested) {
                TcpClient peer=null;
                try {
                    peer=listener.AcceptTcpClient();
                    var endpoint=(IPEndPoint)peer.Client.RemoteEndPoint;
                    var local=(IPEndPoint)peer.Client.LocalEndPoint;
                    if(!networks.Any(n=>n.Address.Equals(local.Address)&&n.Matches(endpoint.Address))
                        ||!LanShareProtocol.LocalNetworks().Any(n=>n.Address.Equals(local.Address)&&n.Matches(endpoint.Address)))continue;
                    lock(gate){
                        if(lifetime.IsCancellationRequested)break;connections.Add(peer);
                    }
                    bool offered=false;
                    try {
                        var saved=LanShareProtocol.Receive(peer,invite,offer=>{
                            if(Interlocked.CompareExchange(ref receiving,1,0)!=0)throw new LanShareProtocol.BusyException();
                            if(offer.Automatic&&!offerLimit.Allow(endpoint.Address)){
                                Volatile.Write(ref receiving,0);throw new LanShareProtocol.BusyException();
                            }
                            offered=true;
                            string dir=approve(offer,endpoint.Address,lifetime.Token);
                            if(dir!=null&&offer.Automatic)offerLimit.MarkApproved(endpoint.Address);
                            return dir;
                        },progress,lifetime.Token);
                        if(saved!=null)notify("Alındı: "+saved);
                        else if(offered)notify("Gelen dosya kabul edilmedi.");
                    }catch(Exception e) when(!lifetime.IsCancellationRequested){
                        // Unauthenticated network traffic must not create dialogs or status spam.
                        if(offered)notify("Dosya alınamadı: "+e.Message);
                    }finally{if(offered)Volatile.Write(ref receiving,0);}
                }catch(Exception){
                    if(!lifetime.IsCancellationRequested)Thread.Sleep(100);
                }finally {
                    lock(gate){if(peer!=null)connections.Remove(peer);}
                    peer?.Close();
                }
            }
        }
        void AnswerDiscovery() {
            byte[] label=LanShareProtocol.Utf8.GetBytes(alias);
            byte[] reply=LanShareProtocol.Reply.Concat(label).ToArray();
            byte[] automaticReply=LanShareProtocol.AutomaticReply.Concat(invite.Fingerprint).Concat(label).ToArray();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            long window=-1;int grants=0;
            var replied=new HashSet<Tuple<IPAddress,bool>>();
            while(!lifetime.IsCancellationRequested){
                try {
                    var source=new IPEndPoint(IPAddress.Any,0);
                    byte[] packet=discovery.Receive(ref source);
                    bool automatic=LanShareProtocol.Equal(packet,LanShareProtocol.AutomaticQuery);
                    if(source.Port<1024||(!automatic&&!LanShareProtocol.Equal(packet,LanShareProtocol.Query))
                        ||!networks.Any(n=>n.Matches(source.Address)))continue;
                    long now=clock.ElapsedMilliseconds/1000;
                    if(now!=window){window=now;grants=0;replied.Clear();}
                    if(grants>=12||!replied.Add(Tuple.Create(source.Address,automatic)))continue;
                    grants++;
                    if(!LanShareProtocol.LocalNetworks().Any(n=>n.Matches(source.Address)))continue;
                    var message=automatic?automaticReply:reply;
                    discovery.Send(message,message.Length,source);
                }catch(Exception){if(!lifetime.IsCancellationRequested)Thread.Sleep(100);}
            }
        }
        public void Dispose(){
            if(Interlocked.Exchange(ref disposed,1)!=0)return;
            lifetime.Cancel();
            listener.Stop();discovery.Close();
            lock(gate){foreach(var client in connections)client.Close();}
        }
        internal sealed class Peer {
            public string Name {get;}
            public string Address {get;}
            internal readonly byte[] Fingerprint;
            internal Peer(string name,IPAddress address,byte[] fingerprint=null){Name=name;Address=address.ToString();Fingerprint=fingerprint;}
        }
        internal static Peer[] Discover(IPAddress target=null) {
            var peers=new Dictionary<string,Peer>();
            var own=LanShareProtocol.LocalNetworks();
            foreach(var group in own.Where(n=>target==null||n.Matches(target)).GroupBy(n=>n.Address)){
                using(var udp=new UdpClient(new IPEndPoint(group.Key,0))) {
                    udp.EnableBroadcast=true;udp.Client.ReceiveTimeout=180;
                    foreach(var address in (target==null?group.Select(n=>n.Broadcast).Distinct():new[]{target})) {
                        if(group.Key.Equals(address))continue;
                        var endpoint=new IPEndPoint(address,LanShareProtocol.DiscoveryPort);
                        try{
                            udp.Send(LanShareProtocol.AutomaticQuery,LanShareProtocol.AutomaticQuery.Length,endpoint);
                            udp.Send(LanShareProtocol.Query,LanShareProtocol.Query.Length,endpoint);
                        }catch(SocketException){}
                    }
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    while(watch.ElapsedMilliseconds<420&&peers.Count<128){
                        try {
                            var ep=new IPEndPoint(IPAddress.Any,0);
                            byte[] reply=udp.Receive(ref ep);
                            if(ep.Port!=LanShareProtocol.DiscoveryPort||!group.Any(n=>n.Matches(ep.Address))
                                ||own.Any(n=>n.Address.Equals(ep.Address))||(target!=null&&!target.Equals(ep.Address)))continue;
                            var peer=ReadDiscoveryReply(reply,ep.Address);
                            if(peer==null)continue;
                            if(!peers.TryGetValue(peer.Address,out var previous)||previous.Fingerprint==null)
                                peers[peer.Address]=peer;
                            if(target!=null&&peer.Fingerprint!=null)return new[]{peer};
                        }catch(SocketException){break;}catch(System.Text.DecoderFallbackException){}
                    }
                }
            }
            return peers.Values.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Address).ToArray();
        }
        internal static Peer ReadDiscoveryReply(byte[] reply,IPAddress address){
            int prefix=LanShareProtocol.Reply.Length;
            if(reply.Length<=prefix||reply.Length>260)return null;
            byte[] header=reply.Take(prefix).ToArray();
            bool automatic=LanShareProtocol.Equal(header,LanShareProtocol.AutomaticReply);
            int start=prefix+(automatic?32:0);
            if(reply.Length<=start||(!automatic&&!LanShareProtocol.Equal(header,LanShareProtocol.Reply)))return null;
            try{
                string alias=LanShareProtocol.Utf8.GetString(reply,start,reply.Length-start);
                return new Peer(LanShareProtocol.SafeAlias(alias),address,automatic?reply.Skip(prefix).Take(32).ToArray():null);
            }catch(System.Text.DecoderFallbackException){return null;}
        }
        internal static void Send(string address,string path,string alias,byte[] code,Action<long,long> progress,CancellationToken ct) {
            if(!IPAddress.TryParse(address,out var ip)||ip.ToString()!=address)
                throw new IOException("Alıcının IPv4 adresini gir (örnek: 192.168.1.42).");
            var local=LanShareProtocol.LocalNetworks().FirstOrDefault(n=>n.Matches(ip));
            if(local==null)throw new IOException("Alıcı aynı özel yerel IPv4 alt ağında değil.");
            using(var client=new TcpClient(new IPEndPoint(local.Address,0)))
            using(ct.Register(client.Close)){
                var t=client.ConnectAsync(ip,LanShareProtocol.TcpPort);
                if(!t.Wait(6000,ct))throw new IOException("Alıcıya ulaşılamadı. IP'yi, alımın açık olduğunu ve Özel ağ izinlerini kontrol et.");
                LanShareProtocol.Send(client,path,alias,code,progress,ct);
            }
        }
    }
}
