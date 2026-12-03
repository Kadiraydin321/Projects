using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace PCManager {
    internal sealed class ScpiIpClient : IDisposable {
        internal const int DefaultPort=5025;
        const int Timeout=3500,MaxReply=262144;
        readonly TcpClient client;
        readonly NetworkStream stream;
        readonly object gate=new object();
        readonly byte[] readBuffer=new byte[4096];
        int have, used, disposed;
        internal string Host{get;}
        internal int Port{get;}
        internal string Identity{get;private set;}
        internal string Model{get;private set;}
        ScpiIpClient(TcpClient client,string ip,int port){
            this.client=client;Host=ip;Port=port;stream=client.GetStream();stream.WriteTimeout=Timeout;
        }
        internal static IPAddress ParseAddress(string input){
            var fields=(input??"").Trim().Split('.');
            var bytes=new byte[4];
            if(fields.Length!=4||fields.Where((v,i)=>v.Length<1||v.Length>3||
                v.Any(c=>c<'0'||c>'9')||!byte.TryParse(v,NumberStyles.None,CultureInfo.InvariantCulture,out bytes[i])).Any())
                throw new ArgumentException("Port veya VISA yazmadan dört parçalı bir IPv4 adresi gir (ör. 127.0.0.3).");
            if(bytes[0]==0||bytes[0]>=224)throw new ArgumentException("Bir simülatöre ait tekil bir IPv4 adresi gir.");
            return new IPAddress(bytes);
        }
        internal static string[] LocalAddresses(){
            var output=new System.Collections.Generic.List<string>{"127.0.0.1"};
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
                if(n.OperationalStatus!=OperationalStatus.Up||n.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;
                try{
                    foreach(var u in n.GetIPProperties().UnicastAddresses){
                        if(u.Address.AddressFamily!=AddressFamily.InterNetwork||IPAddress.IsLoopback(u.Address)||u.Address.Equals(IPAddress.Any))continue;
                        if(!output.Contains(u.Address.ToString()))output.Add(u.Address.ToString());
                    }
                }catch(NetworkInformationException){}
            }
            return output.ToArray();
        }
        internal static IPEndPoint ParseTarget(string input){
            var fields=(input??"").Trim().Split(':');
            int port=DefaultPort;
            if(fields.Length>2||fields.Length==2&&
                (!int.TryParse(fields[1].Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out port)||port<1||port>65535))
                throw new ArgumentException("Bir IPv4:Port adresi yapıştır (ör. 127.0.0.1:5026).");
            return new IPEndPoint(ParseAddress(fields[0]),port);
        }
        internal static ScpiIpClient Open(string input,string expectedModel=null){
            var endpoint=ParseTarget(input);var ip=endpoint.Address;int port=endpoint.Port;
            var c=new TcpClient(AddressFamily.InterNetwork){NoDelay=true};
            ScpiIpClient connection=null;
            try{
                var pending=c.BeginConnect(ip,port,null,null);
                using(var signal=pending.AsyncWaitHandle){
                    if(!signal.WaitOne(Timeout))throw new TimeoutException("TCP "+port+" bağlantısı zaman aşımına uğradı.");
                    c.EndConnect(pending);
                }
                connection=new ScpiIpClient(c,ip.ToString(),port);
                var id=connection.Exchange("*IDN?");
                var parts=id.Split(',');string model=parts.Length==4?parts[1].Trim():"";
                if(parts.Length!=4||!parts[0].Trim().Equals("Keysight Technologies",StringComparison.OrdinalIgnoreCase)||
                    !parts[2].Trim().Equals("SIM0000001",StringComparison.OrdinalIgnoreCase)||
                    !parts[3].Trim().Equals("PCMANAGER-1.0",StringComparison.OrdinalIgnoreCase)||
                    !ScpiPlatform.Models.Any(m=>m.Id.Equals(model,StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("TCP "+port+" yanıt verdi ama PC Manager simülatörü doğrulanamadı.");
                if(expectedModel!=null&&!model.Equals(expectedModel,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Seçilen cihaz yerine "+model+" yanıt verdi. Listeyi yenile.");
                connection.Identity=id;connection.Model=model;return connection;
            }catch{if(connection!=null)connection.Dispose();else c.Dispose();throw;}
        }
        internal static string ValidateQuery(string input){
            var q=(input??"").Trim();
            if(q.Length<2||q.Length>4096||q.Any(c=>c<' '||c>'~')||q.Contains(";"))
                throw new ArgumentException("Tek bir SCPI sorgusu gir (ör. *IDN? veya FREQ?).");
            string first=q.Split(' ')[0];
            if(first.Length<2||!first.EndsWith("?",StringComparison.Ordinal))
                throw new ArgumentException("Bu panel yalnız sorgu gönderir; komut başlığı ? ile bitmeli.");
            return q;
        }
        internal string Query(string input)=>Exchange(ValidateQuery(input));
        string Exchange(string query){
            lock(gate){
                if(Volatile.Read(ref disposed)!=0)throw new IOException("Bağlantı kapalı.");
                byte[] data=Encoding.ASCII.GetBytes(query+"\n");
                stream.Write(data,0,data.Length);
                var clock=Stopwatch.StartNew();
                using(var line=new MemoryStream()){
                    while(clock.ElapsedMilliseconds<Timeout){
                        if(used==have){
                            stream.ReadTimeout=Math.Max(1,Timeout-(int)clock.ElapsedMilliseconds);
                            have=stream.Read(readBuffer,0,readBuffer.Length);used=0;
                            if(have==0)throw new EndOfStreamException("Simülatör bağlantıyı kapattı.");
                        }
                        int end=Array.IndexOf(readBuffer,(byte)10,used,have-used);
                        int count=(end<0?have:end)-used;
                        if(line.Length+count>MaxReply)throw new InvalidDataException("Simülatör yanıtı görüntüleme sınırını aştı.");
                        line.Write(readBuffer,used,count);
                        used=end<0?have:end+1;
                        if(end>=0)return Encoding.ASCII.GetString(line.ToArray()).TrimEnd('\r');
                    }
                }
                throw new TimeoutException("Simülatör yanıtı zaman aşımına uğradı.");
            }
        }
        public void Dispose(){
            if(Interlocked.Exchange(ref disposed,1)==0)client.Dispose();
        }
    }
}
