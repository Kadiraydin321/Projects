using System;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using PCManager;

static class Program {
    static void Check(bool condition,string message){
        if(!condition)throw new Exception(message);
        Console.WriteLine("PASS "+message);
    }
    static void Exchange(X509Certificate2 clientCert,X509Certificate2 serverCert,bool wrongPin,int status){
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        try{
            byte[] offer=Encoding.UTF8.GetBytes("{\"files\":{}}");
            var port=((IPEndPoint)listener.LocalEndpoint).Port;
            var server=Task.Run(()=>{
                using(var c=listener.AcceptTcpClient()){
                    c.ReceiveTimeout=5000;
                    using(var tls=new SslStream(c.GetStream(),false,(x,cert,chain,errors)=>
                        LocalSendClient.Fingerprint(cert)==LocalSendClient.Fingerprint(clientCert))){
                        try{tls.AuthenticateAsServer(serverCert,true,SslProtocols.Tls12,false);}
                        catch(AuthenticationException)when(wrongPin){return false;}
                        var header=new StringBuilder();int b;
                        try{
                            while((b=tls.ReadByte())>=0){
                                header.Append((char)b);
                                if(header.ToString().EndsWith("\r\n\r\n",StringComparison.Ordinal))break;
                                if(header.Length>4096)throw new Exception("Invalid smoke HTTP request.");
                            }
                        }catch(IOException)when(wrongPin){return false;}
                        if(wrongPin)return header.Length!=0;
                        if(!header.ToString().StartsWith("POST /api/localsend/v2/prepare-upload?pin=0097 HTTP/1.1\r\n",StringComparison.Ordinal))
                            throw new Exception("Wrong HTTP target.");
                        foreach(var expect in offer)if(tls.ReadByte()!=expect)throw new Exception("Wrong HTTP body.");
                        const string json="{\"sessionId\":\"session1\"}";
                        string response=status==200?"HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n"+
                            json.Length.ToString("X")+"\r\n"+json+"\r\n0\r\n\r\n":
                            "HTTP/1.1 401 Unauthorized\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                        byte[] reply=Encoding.ASCII.GetBytes(response);tls.Write(reply,0,reply.Length);tls.Flush();
                        return true;
                    }
                }
            });
            Dictionary<string,object> answer=null;Exception failed=null;
            try{
                answer=LocalSendClient.PostOnInterface(IPAddress.Loopback,IPAddress.Loopback,port,
                    wrongPin?new string('0',64):LocalSendClient.Fingerprint(serverCert),"prepare-upload?pin=0097",
                    "application/json",offer.Length,s=>s.Write(offer,0,offer.Length),clientCert,5000,true,CancellationToken.None);
            }catch(IOException e){failed=e;}
            bool got=server.GetAwaiter().GetResult();
            if(wrongPin)Check(failed!=null&&!got,"wrong server pin blocks HTTP body");
            else if(status==401)Check(got&&failed!=null&&failed.Message.Contains("PIN"),"HTTP PIN rejection translated");
            else Check(got&&failed==null&&LocalSendClient.Text(answer,"sessionId")=="session1",
                "mutual TLS client cert, HTTP request, and chunked response");
        }finally{listener.Stop();}
    }
    static int Main(){
        using(var cert=LocalSendClient.CreateCertificate()){
            var ip=IPAddress.Parse("192.168.77.12");
            var identity=LocalSendClient.Info("PC Test",53317,cert);
            var json=LocalSendClient.Json();
            var parsed=json.DeserializeObject(json.Serialize(identity)) as Dictionary<string,object>;
            var peer=LocalSendDiscovery.ParsePeer(ip,parsed);
            Check(peer!=null&&peer.Address==ip.ToString()&&peer.Alias=="PC Test"&&peer.Port==53317&&
                peer.Fingerprint==LocalSendClient.Fingerprint(cert),"well-formed v2.2 HTTPS announcement");
            Check(cert.HasPrivateKey&&cert.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single().EnhancedKeyUsages
                .Cast<System.Security.Cryptography.Oid>().Count()==2,"session cert has both server and client EKU");
            Check(LocalSendDiscovery.ParsePeer(IPAddress.Parse("8.8.8.8"),parsed)==null,"public IP rejected");
            parsed["protocol"]="http";
            Check(LocalSendDiscovery.ParsePeer(ip,parsed)==null,"HTTP downgrade rejected");
            parsed["protocol"]="https";parsed["fingerprint"]="AA";
            Check(LocalSendDiscovery.ParsePeer(ip,parsed)==null,"truncated TLS fingerprint rejected");
            parsed["fingerprint"]=LocalSendClient.Fingerprint(cert);parsed["port"]=22;
            Check(LocalSendDiscovery.ParsePeer(ip,parsed)==null,"privileged port rejected");
            parsed["port"]=53317;parsed["version"]="1.0";
            Check(LocalSendDiscovery.ParsePeer(ip,parsed)==null,"unsupported v1 protocol rejected");
            parsed["version"]="2.2";parsed["alias"]="Name\u202Etest";
            Check(LocalSendDiscovery.ParsePeer(ip,parsed).Alias=="Nametest","misleading bidi controls removed from names");
            using(var serverCert=LocalSendClient.CreateCertificate()){
                Exchange(cert,serverCert,false,200);
                Exchange(cert,serverCert,false,401);
                Exchange(cert,serverCert,true,200);
            }
        }
        return 0;
    }
}
