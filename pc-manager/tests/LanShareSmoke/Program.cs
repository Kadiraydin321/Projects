using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PCManager;

static class Program {
    static void Check(bool success,string test) {
        if(!success)throw new Exception("Failed: "+test);
        Console.WriteLine("PASS "+test);
    }
    static bool RejectName(string name) {
        try{LanShareProtocol.CheckedName(name);return false;}catch(IOException){return true;}
    }
    sealed class Result {
        public string Saved;
        public Exception SenderFailure,ReceiverFailure;
        public int Offers;
    }
    static async Task<Result> Exchange(LanShareProtocol.Invitation invite,Func<LanShareProtocol.Offer,string> approve,
        Action<TcpClient> send,CancellationToken receiveToken=default(CancellationToken)) {
        var result=new Result();
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        try {
            var receiving=Task.Run(async ()=>{
                using(var conn=await listener.AcceptTcpClientAsync()){
                    try{
                        result.Saved=LanShareProtocol.Receive(conn,invite,o=>{result.Offers++;return approve(o);},null,receiveToken);
                    }catch(Exception e){result.ReceiverFailure=e;}
                }
            });
            using(var conn=new TcpClient()) {
                await conn.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
                try{await Task.Run(()=>send(conn));}catch(Exception e){result.SenderFailure=e;}
            }
            await receiving;
            return result;
        }finally{listener.Stop();}
    }
    static void Craft(TcpClient conn,LanShareProtocol.Invitation invite,string filename,bool truncated) {
        using(var tls=new SslStream(conn.GetStream(),false,(sender,cert,chain,errors)=>{
            using(var hash=SHA256.Create())return LanShareProtocol.Equal(hash.ComputeHash(cert.GetRawCertData()),invite.Fingerprint);
        })){
            tls.AuthenticateAsClient("pcmanager.local",null,SslProtocols.Tls12,false);
            Action<byte[]> Write=b=>tls.Write(b,0,b.Length);
            Action<string> Text=value=>{var x=Encoding.UTF8.GetBytes(value);Write(BitConverter.GetBytes((ushort)x.Length));Write(x);};
            Write(Encoding.ASCII.GetBytes("PCMLAN1"));Write(invite.Secret);Text("Test PC");Text(filename);
            Write(BitConverter.GetBytes(256L));tls.Flush();
            if(tls.ReadByte()!=1)throw new IOException("Test receiver declined.");
            Write(new byte[truncated?23:256]);
            if(!truncated)Write(new byte[32]);
            tls.Flush();
        }
    }
    static async Task Main(){
        var root=Path.Combine(Path.GetTempPath(),"pcm-lan-test-"+Guid.NewGuid().ToString("N"));
        var dest=Directory.CreateDirectory(Path.Combine(root,"out")).FullName;
        var source=Path.Combine(root,"Türkçe test.bin");var empty=Path.Combine(root,"zero.bin");
        var bytes=new byte[1024*1024+13];new Random(17).NextBytes(bytes);
        File.WriteAllBytes(source,bytes);File.WriteAllBytes(empty,new byte[0]);
        try{
            Check(new[]{"../outside","C:ads","CON.txt","LPT¹.bin","x.","x\u202Eexe"}.All(RejectName),"Windows unsafe filenames rejected");
            var n=new LanShareProtocol.Network(IPAddress.Parse("10.10.87.245"),IPAddress.Parse("255.255.255.0"));
            Check(n.Matches(IPAddress.Parse("10.10.87.21"))&&!n.Matches(IPAddress.Parse("10.10.86.21"))
                &&!n.Matches(IPAddress.Parse("8.8.8.8"))&&n.Broadcast.ToString()=="10.10.87.255","private subnet and directed broadcast");
            using(var identity=LanShareProtocol.CreateInvitation()) {
                var code=LanShareProtocol.ParseCode(identity.Code);
                Action<TcpClient> sender=c=>LanShareProtocol.Send(c,source,"Eş A",code,null,CancellationToken.None);
                var result=await Exchange(identity,o=>{
                    Check(o.Name=="Türkçe test.bin"&&o.Size==bytes.Length&&o.Alias=="Eş A","receiver sees correct offer metadata");
                    Check(!Directory.EnumerateFileSystemEntries(dest).Any(),"no file created before approval");
                    return dest;
                },sender);
                Check(result.SenderFailure==null&&result.ReceiverFailure==null&&result.Offers==1&&File.ReadAllBytes(result.Saved).SequenceEqual(bytes),
                    "verified TLS transfer with identical file bytes and atomic receipt");
                File.WriteAllText(result.Saved,"existing");
                result=await Exchange(identity,o=>dest,sender);
                Check(result.SenderFailure==null&&result.ReceiverFailure==null&&Path.GetFileName(result.Saved)=="Türkçe test (1).bin"&&
                    File.ReadAllText(Path.Combine(dest,"Türkçe test.bin"))=="existing"&&File.ReadAllBytes(result.Saved).SequenceEqual(bytes),"existing file not overwritten");
                result=await Exchange(identity,o=>dest,c=>LanShareProtocol.Send(c,empty,"Test",code,null,CancellationToken.None));
                Check(result.SenderFailure==null&&result.ReceiverFailure==null&&new FileInfo(result.Saved).Length==0,"empty file supported");
                result=await Exchange(identity,o=>null,sender);
                Check(result.SenderFailure is IOException&&result.ReceiverFailure==null&&result.Saved==null&&result.Offers==1,"recipient rejection");
                result=await Exchange(identity,o=>throw new LanShareProtocol.BusyException(),sender);
                Check(result.SenderFailure is IOException&&result.SenderFailure.Message.Contains("meşgul")&&result.ReceiverFailure==null
                    &&result.Saved==null,"busy recipient returns explicit nonacceptance");
                var ip=IPAddress.Parse("10.10.87.21");
                var hello=LanShareProtocol.AutomaticReply.Concat(identity.Fingerprint).Concat(Encoding.UTF8.GetBytes("Eş B")).ToArray();
                var discovered=LanShareService.ReadDiscoveryReply(hello,ip);
                Check(discovered.Name=="Eş B"&&discovered.Address==ip.ToString()&&
                    LanShareProtocol.Equal(discovered.Fingerprint,identity.Fingerprint)&&
                    LanShareService.ReadDiscoveryReply(hello.Take(40).ToArray(),ip)==null,
                    "automatic discovery advertises only certificate fingerprint and label; malformed reply rejected");
                var oldPeer=LanShareService.ReadDiscoveryReply(LanShareProtocol.Reply.Concat(new[]{(byte)'B'}).ToArray(),ip);
                Check(oldPeer.Fingerprint==null,"legacy discovery cannot silently become a code-free transfer");
                Action<TcpClient> direct=c=>LanShareProtocol.Send(c,source,"Kodsuz",discovered.Fingerprint,null,CancellationToken.None);
                var before=Directory.GetFiles(dest).Length;
                result=await Exchange(identity,o=>{
                    Check(o.Automatic&&o.Alias=="Kodsuz"&&Directory.GetFiles(dest).Length==before,
                          "automatic request requires recipient consent before writing");
                    return null;
                },direct);
                Check(result.Offers==1&&result.Saved==null&&Directory.GetFiles(dest).Length==before,
                    "automatic rejection leaves destination untouched");
                result=await Exchange(identity,o=>dest,direct);
                Check(result.SenderFailure==null&&result.ReceiverFailure==null&&
                    bytes.SequenceEqual(File.ReadAllBytes(result.Saved)),"code-free accepted transfer preserves exact bytes");
                var badAuto=(byte[])identity.Fingerprint.Clone();badAuto[0]^=1;
                result=await Exchange(identity,o=>dest,c=>LanShareProtocol.Send(c,source,"Wrong",badAuto,null,CancellationToken.None));
                Check(result.SenderFailure is AuthenticationException&&result.Offers==0,"unexpected TLS identity blocks automatic transfer");
                var limit=new LanShareOfferLimit();
                Check(limit.Allow(ip,0)&&limit.Allow(ip,0)&&limit.Allow(ip,0)&&!limit.Allow(ip,0),
                    "repeated unsolicited offers are throttled");
                limit.MarkApproved(ip);
                Check(limit.Allow(ip,0)&&!limit.Allow(ip,0)&&limit.Allow(ip,1),"approved transfers release budget and rate interval expires");
                const int mib=1024*1024;
                var large=Path.Combine(root,"large.bin");
                var block=new byte[mib];new Random(177).NextBytes(block);
                using(var fs=File.Create(large))for(int i=0;i<128;i++){block[i]=(byte)i;fs.Write(block,0,block.Length);}
                var clock=System.Diagnostics.Stopwatch.StartNew();
                long finalProgress=0;
                result=await Exchange(identity,o=>o.Size==128L*mib?dest:null,
                    c=>LanShareProtocol.Send(c,large,"Large",discovered.Fingerprint,(done,total)=>finalProgress=done,CancellationToken.None));
                clock.Stop();
                string Digest(string path){using(var fs=File.OpenRead(path))using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(fs));}
                Check(result.SenderFailure==null&&result.ReceiverFailure==null&&finalProgress==128L*mib&&Digest(large)==Digest(result.Saved),
                    "128 MiB TLS stream arrived intact, loopback "+(128/clock.Elapsed.TotalSeconds).ToString("N1")+" MiB/s");
                var wrongPin=(byte[])code.Clone();wrongPin[0]^=1;
                result=await Exchange(identity,o=>dest,c=>LanShareProtocol.Send(c,source,"Test",wrongPin,null,CancellationToken.None));
                Check(result.SenderFailure is AuthenticationException&&result.Saved==null&&result.Offers==0,"wrong certificate pin rejected without offer");
                var wrongSecret=(byte[])code.Clone();wrongSecret[40]^=1;
                result=await Exchange(identity,o=>dest,c=>LanShareProtocol.Send(c,source,"Test",wrongSecret,null,CancellationToken.None));
                Check(result.SenderFailure!=null&&result.ReceiverFailure is AuthenticationException&&result.Offers==0&&result.Saved==null,"wrong secret never creates prompt");
                result=await Exchange(identity,o=>dest,c=>Craft(c,identity,"invalid-digest.bin",false));
                Check(result.ReceiverFailure is IOException&&result.Saved==null&&!File.Exists(Path.Combine(dest,"invalid-digest.bin")),"invalid SHA256 file not committed");
                result=await Exchange(identity,o=>dest,c=>Craft(c,identity,"truncated.bin",true));
                Check(result.ReceiverFailure is IOException&&result.Saved==null&&!File.Exists(Path.Combine(dest,"truncated.bin")),"truncated file not committed");
                using(var cts=new CancellationTokenSource()){
                    result=await Exchange(identity,o=>{cts.Cancel();return dest;},sender,cts.Token);
                    Check(result.ReceiverFailure is OperationCanceledException&&result.Saved==null,"cancel before persistence");
                }
                Check(!Directory.EnumerateFiles(dest,"*.part").Any(),"incomplete temp file cleanup");
            }
        }finally{Directory.Delete(root,true);}
    }
}
