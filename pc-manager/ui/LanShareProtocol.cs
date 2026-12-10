using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace PCManager {
    static class LanShareProtocol {
        internal const int TcpPort=49731, DiscoveryPort=49732;
        internal const long MaxSize=20L*1024*1024*1024;
        const int IoTimeout=25000, ApprovalTimeout=95000;
        internal const int TransferBuffer=256*1024, SocketBuffer=512*1024, DiskBuffer=64*1024;
        internal static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        static readonly byte[] Magic=Encoding.ASCII.GetBytes("PCMLAN1");
        static readonly byte[] AutomaticMagic=Encoding.ASCII.GetBytes("PCMLAN2");
        internal static readonly byte[] AutomaticQuery=Encoding.ASCII.GetBytes("PCMLAN2?").Concat(new byte[252]).ToArray();
        internal static readonly byte[] AutomaticReply=Encoding.ASCII.GetBytes("PCMLAN2!");
        internal static readonly byte[] Query=Encoding.ASCII.GetBytes("PCMLAN1?").Concat(new byte[252]).ToArray();
        internal static readonly byte[] Reply=Encoding.ASCII.GetBytes("PCMLAN1!");
        internal sealed class BusyException : Exception {}
        internal sealed class Offer {
            internal readonly string Name,Alias;
            internal readonly long Size;
            internal readonly bool Automatic;
            internal Offer(string name,long size,string alias,bool automatic=false){Name=name;Size=size;Alias=alias;Automatic=automatic;}
        }
        internal sealed class Invitation : IDisposable {
            internal readonly byte[] Fingerprint, Secret;
            internal readonly X509Certificate2 Certificate;
            internal Invitation(X509Certificate2 cert,byte[] secret) {
                Certificate=cert;Secret=secret;
                using(var hash=SHA256.Create())Fingerprint=hash.ComputeHash(cert.RawData);
            }
            internal string Code=>Hex(Fingerprint)+Hex(Secret);
            public void Dispose(){Certificate.Dispose();Array.Clear(Secret,0,Secret.Length);}
        }
        internal sealed class Network {
            internal readonly IPAddress Address,Mask,Broadcast;
            internal Network(IPAddress address,IPAddress mask) {
                Address=address;Mask=mask;
                var a=address.GetAddressBytes();var m=mask.GetAddressBytes();
                for(int i=0;i<4;i++)a[i]=(byte)(a[i]|~m[i]);
                Broadcast=new IPAddress(a);
            }
            internal bool Matches(IPAddress peer) {
                if(!PrivateIp(peer))return false;
                byte[] a=Address.GetAddressBytes(),b=peer.GetAddressBytes(),m=Mask.GetAddressBytes();
                for(int i=0;i<4;i++)if((a[i]&m[i])!=(b[i]&m[i]))return false;
                return true;
            }
        }
        internal static Network[] LocalNetworks() {
            var result=new List<Network>();
            foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()) {
                if(nic.OperationalStatus!=OperationalStatus.Up||nic.NetworkInterfaceType==NetworkInterfaceType.Tunnel)continue;
                try{
                    foreach(var addr in nic.GetIPProperties().UnicastAddresses) {
                        if(PrivateIp(addr.Address)&&addr.IPv4Mask!=null&&addr.IPv4Mask.AddressFamily==AddressFamily.InterNetwork
                            &&!addr.IPv4Mask.Equals(IPAddress.Any))result.Add(new Network(addr.Address,addr.IPv4Mask));
                    }
                }catch(NetworkInformationException){}
            }
            return result.ToArray();
        }
        internal static bool PrivateIp(IPAddress ip) {
            if(ip==null||ip.AddressFamily!=AddressFamily.InterNetwork)return false;
            var b=ip.GetAddressBytes();
            return b[0]==10||(b[0]==172&&b[1]>=16&&b[1]<=31)||(b[0]==192&&b[1]==168)||(b[0]==169&&b[1]==254);
        }
        internal static string SafeAlias(string value) {
            var clean=new string((value??"").Where(c=>!char.IsControl(c)&&!char.IsSurrogate(c)
                &&CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(60).ToArray()).Trim();
            return clean.Length==0?"Müdür":clean;
        }
        internal static string CheckedName(string name) {
            if(string.IsNullOrWhiteSpace(name)||name.Length>180||name=="."||name==".."
                ||name.Trim()!=name||name.EndsWith(".",StringComparison.Ordinal)
                ||name.IndexOfAny("<>:\"/\\|?*".ToCharArray())>=0
                ||name.Any(c=>char.IsControl(c)||CharUnicodeInfo.GetUnicodeCategory(c)==UnicodeCategory.Format))
                throw new IOException("Dosya adı Windows için geçersiz veya çok uzun.");
            string first=name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if(first=="CON"||first=="PRN"||first=="AUX"||first=="NUL"||first=="CONIN$"||first=="CONOUT$"
                ||(first.Length==4&&(first.StartsWith("COM",StringComparison.Ordinal)||first.StartsWith("LPT",StringComparison.Ordinal))
                    &&"0123456789¹²³".Contains(first[3])))throw new IOException("Bu dosya adı Windows'ta aygıt adı olarak ayrılmış.");
            return name;
        }
        internal static Invitation CreateInvitation() {
            byte[] secret=new byte[32];
            using(var random=RandomNumberGenerator.Create())random.GetBytes(secret);
            using(var rsa=RSA.Create(2048)) {
                var req=new CertificateRequest("CN=pcmanager.local",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
                req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
                req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid("1.3.6.1.5.5.7.3.1")},false));
                using(var generated=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-1),DateTimeOffset.UtcNow.AddDays(1))) {
                    // Windows Schannel requires a key accessible to its credential provider; no PersistKeySet.
                    var pfx=generated.Export(X509ContentType.Pfx);
                    try{return new Invitation(new X509Certificate2(pfx,(string)null,X509KeyStorageFlags.UserKeySet),secret);}
                    finally{Array.Clear(pfx,0,pfx.Length);}
                }
            }
        }
        internal static byte[] ParseCode(string code) {
            string normalized=new string((code??"").Where(c=>!char.IsWhiteSpace(c)&&c!='-').ToArray());
            if(normalized.Length!=128)throw new IOException("Alıcıdan kopyalanan 128 karakterlik davet kodunu gir.");
            var decoded=new byte[64];
            for(int i=0;i<decoded.Length;i++)if(!byte.TryParse(normalized.Substring(i*2,2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out decoded[i]))
                throw new IOException("Davet kodu geçersiz.");
            return decoded;
        }
        static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","");
        internal static bool Equal(byte[] a,byte[] b) {
            if(a==null||b==null||a.Length!=b.Length)return false;
            int d=0;for(int i=0;i<a.Length;i++)d|=a[i]^b[i];return d==0;
        }
        static bool CertificateMatches(X509Certificate cert,byte[] code) {
            if(cert==null)return false;
            using(var hash=SHA256.Create())return Equal(hash.ComputeHash(cert.GetRawCertData()),code.Length==32?code:code.Take(32).ToArray());
        }
        static Stream Secure(TcpClient client) {
            client.NoDelay=true;
            client.SendBufferSize=SocketBuffer;client.ReceiveBufferSize=SocketBuffer;
            client.ReceiveTimeout=IoTimeout;client.SendTimeout=IoTimeout;
            return client.GetStream();
        }
        internal static void Send(TcpClient client,string path,string alias,byte[] code,Action<long,long> progress,CancellationToken ct) {
            if(code==null||code.Length!=32&&code.Length!=64)throw new ArgumentException("Geçersiz alıcı kimliği.",nameof(code));
            bool automatic=code.Length==32;
            using(var src=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,DiskBuffer,FileOptions.SequentialScan))
            using(var tls=new SslStream(Secure(client),false,(sender,cert,chain,errors)=>CertificateMatches(cert,code)))
            using(var handshake=Deadline(client,20000))
            using(var transfer=Deadline(client,7300000)) {
                string name=CheckedName(Path.GetFileName(path));
                CheckSize(src.Length);
                tls.AuthenticateAsClient("pcmanager.local",null,SslProtocols.Tls12,false);
                handshake.Change(Timeout.Infinite,Timeout.Infinite);
                tls.ReadTimeout=ApprovalTimeout;
                Write(tls,automatic?AutomaticMagic:Magic);if(!automatic)tls.Write(code,32,32);
                WriteText(tls,SafeAlias(alias));WriteText(tls,name);
                Write(tls,BitConverter.GetBytes(src.Length));tls.Flush();
                int decision=tls.ReadByte();
                if(decision!=1)throw new IOException(decision==0?"Alıcı dosya isteğini reddetti.":
                    decision==2?"Alıcı başka bir dosyayla meşgul. Biraz sonra tekrar dene.":"Alıcı onay vermedi veya bağlantı kesildi.");
                tls.ReadTimeout=IoTimeout;
                byte[] digest=Copy(src,tls,src.Length,progress,ct);
                Write(tls,digest);tls.Flush();
                if(tls.ReadByte()!=1)throw new IOException("Dosyanın alıcıya kaydedildiği doğrulanamadı.");
            }
        }
        internal static string Receive(TcpClient client,Invitation invite,Func<Offer,string> approve,Action<long,long> progress,CancellationToken ct) {
            using(var tls=new SslStream(Secure(client),false))
            using(var header=Deadline(client,20000))
            using(var transfer=Deadline(client,7300000)) {
                tls.AuthenticateAsServer(invite.Certificate,false,SslProtocols.Tls12,false);
                byte[] version=Read(tls,Magic.Length);
                bool automatic=Equal(version,AutomaticMagic);
                if(!automatic&&(!Equal(version,Magic)||!Equal(Read(tls,invite.Secret.Length),invite.Secret)))
                    throw new AuthenticationException("Aktarım protokolü veya davet kodu geçersiz.");
                string alias=SafeAlias(ReadText(tls));string name=CheckedName(ReadText(tls));
                long size=BitConverter.ToInt64(Read(tls,8),0);CheckSize(size);
                header.Change(Timeout.Infinite,Timeout.Infinite);
                string dir;
                try{dir=approve(new Offer(name,size,alias,automatic));}
                catch(BusyException){tls.WriteByte(2);tls.Flush();return null;}
                if(dir==null){tls.WriteByte(0);tls.Flush();return null;}
                ct.ThrowIfCancellationRequested();
                string temp=Path.Combine(dir,".pcmanager-"+Guid.NewGuid().ToString("N")+".part");
                var target=ReserveTarget(dir,name);
                bool ownsTemp=false;
                try {
                    using(var dest=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,DiskBuffer,FileOptions.SequentialScan)) {
                        ownsTemp=true;
                        tls.WriteByte(1);tls.Flush();
                        byte[] digest=Copy(tls,dest,size,progress,ct);
                        if(!Equal(digest,Read(tls,32)))throw new IOException("Dosya bütünlük kontrolünü geçemedi.");
                        dest.Flush(true);
                    }
                    ct.ThrowIfCancellationRequested();
                    MarkAsDownloaded(temp);
                    File.Move(temp,target);ownsTemp=false;
                    // The committed file must survive even if the sender disconnects before acknowledgement.
                    try{tls.WriteByte(1);tls.Flush();}catch(IOException){}
                    return target;
                } finally {if(ownsTemp)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
            }
        }
        static Timer Deadline(TcpClient client,int milliseconds)=>new Timer(_=>{
            try{client.Close();}catch(SocketException){}
        },null,milliseconds,Timeout.Infinite);
        internal static void MarkAsDownloaded(string path) {
            // NTFS stores this as an alternate data stream and preserves it on same-directory rename.
            // FAT, some SMB shares and non-Windows test hosts do not implement NTFS alternate streams.
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return;
            try{
                using(var handle=CreateFileW(path+":Zone.Identifier",0x40000000,0,IntPtr.Zero,2,0x80,IntPtr.Zero)){
                    if(handle.IsInvalid)return;
                    using(var stream=new FileStream(handle,FileAccess.Write)){
                        byte[] zone=Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
                        stream.Write(zone,0,zone.Length);
                    }
                }
            }
            catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr attributes,uint disposition,uint flags,IntPtr template);
        static string ReserveTarget(string directory,string name) {
            string before=Path.GetFileNameWithoutExtension(name),ext=Path.GetExtension(name);
            for(int i=0;i<1000;i++){
                string next=Path.Combine(directory,i==0?name:before+" ("+i.ToString(CultureInfo.InvariantCulture)+")"+ext);
                if(!File.Exists(next)&&!Directory.Exists(next))return next;
            }
            throw new IOException("Bu adla kaydedilebilecek boş bir dosya adı bulunamadı.");
        }
        static void CheckSize(long size) {
            if(size<0||size>MaxSize)throw new IOException("Bir dosya en fazla 20 GB olabilir.");
        }
        static byte[] Copy(Stream source,Stream target,long size,Action<long,long> progress,CancellationToken ct) {
            byte[] b=new byte[TransferBuffer];long done=0;
            var watch=System.Diagnostics.Stopwatch.StartNew();long last=-200;
            using(var hash=SHA256.Create()) {
            while(done<size) {
                ct.ThrowIfCancellationRequested();
                if(watch.Elapsed>TimeSpan.FromHours(2))throw new IOException("Aktarım süresi sınırına ulaşıldı.");
                int block=(int)Math.Min(b.Length,size-done),n=0;
                // SslStream can return one TLS record per read; batch disk writes and hashing.
                while(n<block){
                    ct.ThrowIfCancellationRequested();
                    int read=source.Read(b,n,block-n);
                    if(read==0)throw new EndOfStreamException("Aktarım tamamlanmadan bağlantı kesildi.");
                    n+=read;
                }
                target.Write(b,0,n);done+=n;
                hash.TransformBlock(b,0,n,b,0);
                if(watch.ElapsedMilliseconds-last>=150){progress?.Invoke(done,size);last=watch.ElapsedMilliseconds;}
            }
            hash.TransformFinalBlock(b,0,0);progress?.Invoke(done,size);return hash.Hash;
            }
        }
        static byte[] Read(Stream stream,int size) {
            var b=new byte[size];int n=0;
            while(n<size){int k=stream.Read(b,n,size-n);if(k==0)throw new EndOfStreamException("Bağlantı yarıda kesildi.");n+=k;}
            return b;
        }
        static void Write(Stream s,byte[] b)=>s.Write(b,0,b.Length);
        static void WriteText(Stream s,string value) {
            byte[] b=Utf8.GetBytes(value);Write(s,BitConverter.GetBytes((ushort)b.Length));Write(s,b);
        }
        static string ReadText(Stream s) {
            int n=BitConverter.ToUInt16(Read(s,2),0);
            if(n>720)throw new IOException("İstek alanı çok uzun.");
            return Utf8.GetString(Read(s,n));
        }
    }
}
