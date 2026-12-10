using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Web.Script.Serialization;

namespace PCManager {
    static class LocalSendClient {
        internal const int DefaultPort=53317;
        const string Base="/api/localsend/v2/";
        internal static X509Certificate2 CreateCertificate() {
            using(var rsa=RSA.Create(2048)){
                var request=new CertificateRequest("CN=PC Manager LocalSend",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
                request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{
                    new Oid("1.3.6.1.5.5.7.3.1"),new Oid("1.3.6.1.5.5.7.3.2")},false));
                using(var cert=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-1),DateTimeOffset.UtcNow.AddDays(7))){
                    byte[] pfx=cert.Export(X509ContentType.Pfx);
                    try{return new X509Certificate2(pfx,(string)null,X509KeyStorageFlags.UserKeySet);}
                    finally{Array.Clear(pfx,0,pfx.Length);}
                }
            }
        }
        internal static string Fingerprint(X509Certificate cert) {
            if(cert==null)return null;
            using(var sha=SHA256.Create())return Hex(sha.ComputeHash(cert.GetRawCertData()));
        }
        static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","");
        internal static bool ValidFingerprint(string value) {
            if(value==null||value.Length!=64)return false;
            foreach(char c in value)if(!(c>='0'&&c<='9')&&!(c>='A'&&c<='F')&&!(c>='a'&&c<='f'))return false;
            return true;
        }
        internal static Dictionary<string,object> Info(string alias,int port,X509Certificate2 cert) =>
            new Dictionary<string,object>{
                ["alias"]=LanShareProtocol.SafeAlias(alias),["version"]="2.2",["deviceModel"]="Müdür / Windows",
                ["deviceType"]="desktop",["fingerprint"]=Fingerprint(cert),["port"]=port,["protocol"]="https",["download"]=false
            };
        internal static JavaScriptSerializer Json()=>new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=12};
        static byte[] Serialize(object value)=>LanShareProtocol.Utf8.GetBytes(Json().Serialize(value));
        internal static string Text(Dictionary<string,object> obj,string key) =>
            obj!=null&&obj.TryGetValue(key,out var value)?value as string:null;

        internal static void Register(LocalSendDiscovery.Peer target,Dictionary<string,object> info,X509Certificate2 cert,CancellationToken ct){
            byte[] body=Serialize(info);
            Post(target,"register","application/json",body.Length,d=>d.Write(body,0,body.Length),cert,5000,false,ct);
        }
        internal static void Send(LocalSendDiscovery.Peer peer,string path,string alias,X509Certificate2 clientCertificate,
            string pin,Action<long,long> progress,CancellationToken ct) {
            if(clientCertificate==null||!clientCertificate.HasPrivateKey)throw new IOException("LocalSend kimliği hazır değil.");
            if(!string.IsNullOrWhiteSpace(pin)){
                pin=pin.Trim();if(pin.Length>16)throw new IOException("LocalSend PIN'i çok uzun.");
                foreach(char c in pin)if(c<'0'||c>'9')throw new IOException("LocalSend PIN'i yalnızca rakam olabilir.");
            }
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan)){
                var name=LanShareProtocol.CheckedName(Path.GetFileName(path));
                if(file.Length>LanShareProtocol.MaxSize)throw new IOException("Bir dosya en fazla 20 GB olabilir.");
                var id=Guid.NewGuid().ToString("N");
                var item=new Dictionary<string,object>{{"id",id},{"fileName",name},{"size",file.Length},
                    {"fileType","application/octet-stream"},{"sha256",HashFile(file,ct)}};
                file.Position=0;
                var offer=new Dictionary<string,object>{
                    {"info",Info(alias,DefaultPort,clientCertificate)},{"files",new Dictionary<string,object>{{id,item}}}};
                var body=Serialize(offer);
                var reply=Post(peer,"prepare-upload"+(string.IsNullOrWhiteSpace(pin)?"":"?pin="+Uri.EscapeDataString(pin)),
                    "application/json",body.Length,d=>d.Write(body,0,body.Length),clientCertificate,110000,true,ct);
                var session=Text(reply,"sessionId");
                if(!ValidToken(session)||!reply.TryGetValue("files",out var filesObject)||
                    !(filesObject is Dictionary<string,object> files)||!ValidToken(Text(files,id)))
                    throw new IOException("LocalSend karşı taraftan geçerli bir dosya onayı veya aktarım kodu almadı.");
                var sessionQuery="?sessionId="+Uri.EscapeDataString(session);
                try{
                    Post(peer,"upload"+sessionQuery+"&fileId="+id+"&token="+Uri.EscapeDataString(Text(files,id)),
                         "application/octet-stream",file.Length,d=>Copy(file,d,progress,ct),clientCertificate,7300000,false,ct);
                }catch{
                    try{Post(peer,"cancel"+sessionQuery,"application/json",0,null,clientCertificate,3500,false,CancellationToken.None);}catch(Exception){}
                    throw;
                }
            }
        }
        static bool ValidToken(string value) {
            if(string.IsNullOrEmpty(value)||value.Length>512)return false;
            foreach(char c in value)if(char.IsControl(c))return false;
            return true;
        }
        static string HashFile(FileStream file,CancellationToken ct){
            using(var hash=SHA256.Create()){
                byte[] b=new byte[LanShareProtocol.TransferBuffer];int n;
                while((n=file.Read(b,0,b.Length))>0){ct.ThrowIfCancellationRequested();hash.TransformBlock(b,0,n,b,0);}
                hash.TransformFinalBlock(b,0,0);return Hex(hash.Hash).ToLowerInvariant();
            }
        }
        static void Copy(FileStream file,Stream target,Action<long,long> progress,CancellationToken ct){
            var clock=System.Diagnostics.Stopwatch.StartNew();
            byte[] b=new byte[LanShareProtocol.TransferBuffer];int n;long count=0,last=-150;
            while((n=file.Read(b,0,b.Length))>0){
                ct.ThrowIfCancellationRequested();target.Write(b,0,n);count+=n;
                if(clock.ElapsedMilliseconds-last>=150){progress?.Invoke(count,file.Length);last=clock.ElapsedMilliseconds;}
            }
            progress?.Invoke(count,file.Length);
        }
        static Dictionary<string,object> Post(LocalSendDiscovery.Peer target,string route,string contentType,long length,
            Action<Stream> write,X509Certificate2 cert,int timeout,bool readJson,CancellationToken ct) {
            ct.ThrowIfCancellationRequested();
            if(target==null||!ValidFingerprint(target.Fingerprint)||!IPAddress.TryParse(target.Address,out var ep))
                throw new IOException("LocalSend alıcısı aynı özel IPv4 alt ağında ve doğrulanabilir HTTPS kullanan bir cihaz olmalı.");
            foreach(var link in LanShareProtocol.LocalNetworks())if(link.Matches(ep))
                return PostOnInterface(link.Address,ep,target.Port,target.Fingerprint,route,contentType,length,write,cert,timeout,readJson,ct);
            throw new IOException("LocalSend alıcısı aynı özel IPv4 alt ağında değil.");
        }
        // Called only after the production subnet check above; also exercised by loopback smoke tests.
        internal static Dictionary<string,object> PostOnInterface(IPAddress local,IPAddress target,int port,string pin,
            string route,string contentType,long length,Action<Stream> write,X509Certificate2 cert,int timeout,bool readJson,CancellationToken ct) {
            using(var client=new TcpClient(new IPEndPoint(local,0)))
            using(ct.Register(client.Close))
            using(var timer=new Timer(_=>client.Close(),null,timeout,Timeout.Infinite)){
                try{
                    if(!client.ConnectAsync(target,port).Wait(Math.Min(timeout,6000),ct))
                        throw new IOException("LocalSend alıcısı bağlantı isteğine yanıt vermedi.");
                    client.NoDelay=true;
                    if(length>65536){client.SendBufferSize=LanShareProtocol.SocketBuffer;client.ReceiveBufferSize=LanShareProtocol.SocketBuffer;}
                    client.ReceiveTimeout=Math.Min(timeout,readJson?110000:25000);
                    client.SendTimeout=Math.Min(timeout,25000);
                    using(var tls=new SslStream(client.GetStream(),false,(s,c,chain,errors)=>
                        string.Equals(Fingerprint(c),pin,StringComparison.OrdinalIgnoreCase),
                        (s,host,candidates,c,issuers)=>cert)){
                        // Explicit selection intentionally sends our self-signed device credential even when the
                        // LocalSend server advertises only its own self-signed issuer in the TLS request.
                        tls.AuthenticateAsClient(target.ToString(),new X509CertificateCollection{cert},SslProtocols.Tls12,false);
                        byte[] headers=Encoding.ASCII.GetBytes("POST "+Base+route+" HTTP/1.1\r\nHost: "+target+":"+
                            port.ToString(CultureInfo.InvariantCulture)+"\r\nConnection: close\r\nContent-Type: "+contentType+
                            "\r\nContent-Length: "+length.ToString(CultureInfo.InvariantCulture)+"\r\n\r\n");
                        tls.Write(headers,0,headers.Length); if(length>0)write(tls);tls.Flush();
                        var fields=ReadResponse(tls,out var code);
                        if(code!=200)throw ResponseError(code);
                        if(!readJson)return null;
                        var body=ReadBody(tls,fields);
                        var obj=Json().DeserializeObject(LanShareProtocol.Utf8.GetString(body)) as Dictionary<string,object>;
                        return obj??throw new IOException("LocalSend yanıtı geçersiz.");
                    }
                }catch(AuthenticationException e){
                    throw new IOException("LocalSend cihazının TLS sertifikası doğrulanamadı. Listeyi yenileyip yeniden seç.",e);
                }catch(Exception e)when(e is SocketException||e is AggregateException||e is ObjectDisposedException){
                    ct.ThrowIfCancellationRequested();
                    throw new IOException("LocalSend alıcısına ulaşılamadı veya onay zaman aşımına uğradı.",e);
                }
            }
        }
        static IOException ResponseError(int status) {
            switch(status){
                case 401:return new IOException("Alıcı LocalSend PIN'i istiyor veya girilen PIN yanlış.");
                case 403:return new IOException("Alıcı gönderimi reddetti.");
                case 409:return new IOException("Alıcı başka bir dosya aktarımıyla meşgul.");
                case 422:return new IOException("Alıcı dosya bütünlüğünü doğrulayamadı.");
                case 429:return new IOException("Alıcı çok fazla deneme nedeniyle isteği geçici olarak engelledi.");
                default:return new IOException("LocalSend HTTP isteğini kabul etmedi: "+status.ToString(CultureInfo.InvariantCulture));
            }
        }
        internal static Dictionary<string,string> ReadResponse(Stream stream,out int status){
            for(int loop=0;loop<4;loop++){
                var first=ReadLine(stream,1024).Split(' ');
                if(first.Length<2||(first[0]!="HTTP/1.1"&&first[0]!="HTTP/1.0")
                    ||first[1].Length!=3||!int.TryParse(first[1],NumberStyles.None,CultureInfo.InvariantCulture,out status))
                    throw new IOException("LocalSend HTTP yanıtı geçersiz.");
                var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);int total=0;
                while(true){
                    string line=ReadLine(stream,4096);total+=line.Length+2;
                    if(total>16384)throw new IOException("LocalSend HTTP üst bilgileri çok uzun.");
                    if(line.Length==0)break;
                    int at=line.IndexOf(':');
                    if(at<1)throw new IOException("LocalSend HTTP üst bilgisi geçersiz.");
                    string name=line.Substring(0,at);
                    if(!fields.ContainsKey(name))fields.Add(name,line.Substring(at+1).Trim());
                    else if(name.Equals("Content-Length",StringComparison.OrdinalIgnoreCase)||name.Equals("Transfer-Encoding",StringComparison.OrdinalIgnoreCase))
                        throw new IOException("LocalSend HTTP gövde uzunluğu belirsiz.");
                }
                if(status>=200)return fields;
            }
            throw new IOException("LocalSend HTTP yanıtı eksik.");
        }
        static string ReadLine(Stream stream,int limit){
            var b=new byte[limit];int length=0;
            while(length<b.Length){
                int c=stream.ReadByte();
                if(c=='\r'&&stream.ReadByte()=='\n')return Encoding.ASCII.GetString(b,0,length);
                if(c<0||c=='\r'||c=='\n')throw new IOException("LocalSend HTTP yanıtı eksik veya geçersiz.");
                b[length++]=(byte)c;
            }
            throw new IOException("LocalSend HTTP satırı çok uzun.");
        }
        internal static byte[] ReadBody(Stream stream,Dictionary<string,string> fields){
            const int max=65536;
            using(var output=new MemoryStream()){
                if(fields.TryGetValue("Transfer-Encoding",out var te)){
                    if(!string.Equals(te,"chunked",StringComparison.OrdinalIgnoreCase)||fields.ContainsKey("Content-Length"))
                        throw new IOException("LocalSend HTTP gövde uzunluğu belirsiz.");
                    for(int chunks=0;chunks<=max;chunks++){
                        string size=ReadLine(stream,256).Split(';')[0];
                        if(!int.TryParse(size,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out var n)||n<0||n>max-output.Length)
                            throw new IOException("LocalSend yanıtı çok uzun veya geçersiz.");
                        if(n==0)return output.ToArray();
                        CopyExact(stream,output,n);
                        if(ReadLine(stream,2).Length!=0)throw new IOException("LocalSend HTTP blok sınırı geçersiz.");
                    }
                    throw new IOException("LocalSend yanıtı çok fazla blok içeriyor.");
                }
                if(fields.TryGetValue("Content-Length",out var contentLength)){
                    if(!int.TryParse(contentLength,NumberStyles.None,CultureInfo.InvariantCulture,out var length)||length>max)
                        throw new IOException("LocalSend yanıtı çok uzun veya geçersiz.");
                    CopyExact(stream,output,length);return output.ToArray();
                }
                var b=new byte[4096];int read;
                while((read=stream.Read(b,0,b.Length))>0){
                    if(read>max-output.Length)throw new IOException("LocalSend yanıtı çok uzun.");
                    output.Write(b,0,read);
                }
                return output.ToArray();
            }
        }
        static void CopyExact(Stream source,Stream output,int remaining){
            var b=new byte[Math.Min(4096,remaining)];
            while(remaining>0){
                int n=source.Read(b,0,Math.Min(remaining,b.Length));
                if(n==0)throw new IOException("LocalSend HTTP yanıtı yarıda kesildi.");
                output.Write(b,0,n);remaining-=n;
            }
        }
    }
}
