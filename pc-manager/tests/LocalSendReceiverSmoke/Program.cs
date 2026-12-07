using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using PCManager;

static class Program {
    static void Check(bool condition,string name){
        if(!condition)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static Tuple<int,string> Request(LocalSendReceiver recv,IPAddress ip,string path,string verb,byte[] body,X509Certificate2 cert,bool chunked=false){
        using(var c=new TcpClient(AddressFamily.InterNetwork)){
            c.Connect(ip,recv.ServerPort);c.ReceiveTimeout=8000;c.SendTimeout=8000;
            using(var tls=new SslStream(c.GetStream(),false,
                (sender,remote,chain,e)=>LocalSendClient.Fingerprint(remote)==recv.Fingerprint,
                (sender,host,local,remote,issuers)=>cert)){
                var certificates=new X509CertificateCollection();
                if(cert!=null)certificates.Add(cert);
                tls.AuthenticateAsClient("PC Manager LocalSend",certificates,SslProtocols.Tls12,false);
                string framing=chunked?"Transfer-Encoding: chunked":"Content-Length: "+body.Length;
                Write(Encoding.ASCII.GetBytes(verb+" /api/localsend/v2/"+path+" HTTP/1.1\r\nHost: "+ip+"\r\n"+framing+"\r\nConnection: close\r\n\r\n"));
                if(chunked){
                    Write(Encoding.ASCII.GetBytes(body.Length.ToString("X")+"\r\n"));Write(body);
                    Write(Encoding.ASCII.GetBytes("\r\n0\r\n\r\n"));
                }else if(body.Length>0)Write(body);
                tls.Flush();
                // HTTP defines the body length. Do not wait for the TCP/TLS peer
                // to close after a complete response (not equivalent on Schannel).
                var fields=LocalSendClient.ReadResponse(tls,out int status);
                return Tuple.Create(status,Encoding.UTF8.GetString(LocalSendClient.ReadBody(tls,fields)));
                void Write(byte[] b){tls.Write(b,0,b.Length);}
            }
        }
    }
    static byte[] Json(string filename,byte[] body,string sha){
        return LocalSendHttp.Json(new LocalSendReceiver.Incoming{
            Sender=new LocalSendReceiver.Info{Alias="Telefon denemesi",Fingerprint=new string('A',64)},
            Files=new Dictionary<string,LocalSendReceiver.FileMeta>{{"f",new LocalSendReceiver.FileMeta{
                Id="f",Name=filename,Size=body.LongLength,Sha=sha
            }}}
        });
    }
    static string Query(Tuple<int,string> reply){
        var result=LocalSendHttp.Parse<LocalSendReceiver.Decision>(Encoding.UTF8.GetBytes(reply.Item2));
        return "sessionId="+result.Session+"&fileId=f&token="+result.Files["f"];
    }
    static string Digest(byte[] data){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(data)).Replace("-","");}
    static void Main(){
        var net=new LanShareProtocol.Network(IPAddress.Loopback,IPAddress.Parse("255.0.0.0"));
        var directory=Path.Combine(Path.GetTempPath(),"pcm-local-receive-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        bool allowed=false;int offers=0;
        var body=Encoding.UTF8.GetBytes("Merhaba, LocalSend");
        try{
            using(var recv=new LocalSendReceiver("PC Deneme",(offer,ip,ct)=>{
                offers++;Check(!Directory.EnumerateFiles(directory,"*.part").Any(),"no file bytes before approval");
                return allowed?directory:null;
            },null,null,new[]{net},0,false,(local,peer)=>IPAddress.IsLoopback(local)&&IPAddress.IsLoopback(peer)))
            using(var phone=LocalSendClient.CreateCertificate())
            using(var wrong=LocalSendClient.CreateCertificate()){
                var info=Request(recv,net.Address,"info","GET",Array.Empty<byte>(),null);
                Check(info.Item1==200&&info.Item2.Contains(recv.Fingerprint)&&info.Item2.Contains("PC Deneme"),"discoverable HTTPS v2 info, optional client certificate");
                var invalid=Request(recv,net.Address,"prepare-upload","POST",Json("../bozuk",body,null),phone);
                Check(invalid.Item1==400&&offers==0,"invalid upload name rejected before approval");
                var denied=Request(recv,net.Address,"prepare-upload","POST",Json("deneme.txt",body,Digest(body)),phone);
                Check(denied.Item1==403&&!Directory.EnumerateFiles(directory).Any(),"user denial leaves no output");
                allowed=true;
                Thread.Sleep(2100);
                var good=Request(recv,net.Address,"prepare-upload","POST",Json("deneme.txt",body,Digest(body)),phone);
                Check(good.Item1==200,"accepted offer gives session and file token");
                var query=Query(good);
                Check(Request(recv,net.Address,"upload?"+query,"POST",body,wrong).Item1==403,"session upload bound to original certificate");
                Check(Request(recv,net.Address,"upload?"+query+"X","POST",body,phone).Item1==403,"incorrect token rejected");
                Check(Request(recv,net.Address,"upload?"+query,"POST",body,phone,true).Item1==200&&
                    File.ReadAllBytes(Path.Combine(directory,"deneme.txt")).SequenceEqual(body),"chunked HTTPS upload committed with verified checksum");
                Thread.Sleep(2100);
                var bad=Request(recv,net.Address,"prepare-upload","POST",Json("bozuk.txt",body,new string('A',64)),phone);
                Check(Request(recv,net.Address,"upload?"+Query(bad),"POST",body,phone).Item1==422&&
                    !Directory.EnumerateFiles(directory,"*.part").Any()&&!File.Exists(Path.Combine(directory,"bozuk.txt")),
                    "checksum mismatch rejected and incomplete output cleaned");
                Thread.Sleep(2100);
                var duplicate=Request(recv,net.Address,"prepare-upload","POST",Json("deneme.txt",body,null),null);
                Check(Request(recv,net.Address,"upload?"+Query(duplicate),"POST",body,null).Item1==200&&
                    File.Exists(Path.Combine(directory,"deneme (1).txt")),"legacy HTTPS client and no-overwrite filename");
            }
        }finally{Directory.Delete(directory,true);}
    }
}
