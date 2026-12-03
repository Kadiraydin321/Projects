using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PCManager {
    internal sealed class UpdateTransfer : IDisposable {
        readonly HttpClient client;
        internal UpdateTransfer(HttpMessageHandler handler=null){
            client=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,
                AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate});
            client.DefaultRequestHeaders.UserAgent.ParseAdd("PC-Manager-Windows");
            client.Timeout=TimeSpan.FromSeconds(20);
        }
        internal async Task<string> ReleasePage(int page,CancellationToken token){
            var url=new Uri(UpdateCatalog.ApiRoot+"?per_page=100&page="+page);
            using(var request=new HttpRequestMessage(HttpMethod.Get,url)){
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                request.Headers.Add("X-GitHub-Api-Version","2022-11-28");
                using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                    if(response.StatusCode==HttpStatusCode.Forbidden||(int)response.StatusCode==429)
                        throw new IOException("GitHub geçici olarak isteği sınırladı. Daha sonra tekrar dene.");
                    if(response.StatusCode==HttpStatusCode.NotFound)
                        throw new IOException("GitHub deposu bulunamadı veya herkese açık değil.");
                    response.EnsureSuccessStatusCode();
                    using(var reg=token.Register(response.Dispose))
                    using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(var output=new MemoryStream()){
                        await CopyBounded(input,output,8L*1024*1024,null,token).ConfigureAwait(false);
                        return Encoding.UTF8.GetString(output.ToArray());
                    }
                }
            }
        }
        internal async Task<string> Download(UpdatePackage package,string root,IProgress<int> progress,CancellationToken token){
            // A fresh, private, per-attempt folder avoids overwriting anything.
            Directory.CreateDirectory(root);
            string folder=Path.Combine(root,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string partial=Path.Combine(folder,"paket.iniyor"), final=Path.Combine(folder,package.Name);
            try{
                using(var response=await OpenDownload(package.Download,token).ConfigureAwait(false))
                using(var reg=token.Register(response.Dispose))
                using(var source=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using(var stream=new FileStream(partial,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true)){
                    if(response.Content.Headers.ContentLength is long length&&length!=package.Size)
                        throw new InvalidDataException("Gelen paket boyutu GitHub kaydıyla eşleşmedi.");
                    var bytes=await CopyBounded(source,stream,package.Size,n=>progress?.Report((int)(n*100/package.Size)),token).ConfigureAwait(false);
                    if(bytes!=package.Size)throw new InvalidDataException("İndirilen paket eksik.");
                    stream.Position=0;
                    Verify(stream,package);
                }
                token.ThrowIfCancellationRequested();
                File.Move(partial,final);
                // Keep Windows' normal downloaded-file/security prompts where the file system supports it.
                try{File.WriteAllText(final+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n",Encoding.ASCII);}
                catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}
                return final;
            }catch{
                try{if(File.Exists(partial))File.Delete(partial);Directory.Delete(folder);}catch(IOException){}catch(UnauthorizedAccessException){}
                throw;
            }
        }
        async Task<HttpResponseMessage> OpenDownload(Uri url,CancellationToken token){
            for(int hop=0;hop<5;hop++){
                if(!UpdateCatalog.AllowedDownloadUri(url))
                    throw new IOException("İndirme GitHub dışındaki bir adrese yönlendirildi; durduruldu.");
                var response=await client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
                int code=(int)response.StatusCode;
                if(code>=300&&code<400){
                    try{
                        var location=response.Headers.Location;
                        if(location==null)throw new IOException("GitHub geçerli indirme adresi döndürmedi.");
                        url=location.IsAbsoluteUri?location:new Uri(url,location);
                    }finally{response.Dispose();}
                    continue;
                }
                try{response.EnsureSuccessStatusCode();return response;}
                catch{response.Dispose();throw;}
            }
            throw new IOException("GitHub indirmesi çok fazla yönlendirme döndürdü.");
        }
        internal static void Verify(Stream file,UpdatePackage package){
            if(!file.CanSeek||file.Length!=package.Size)
                throw new InvalidDataException("Paket boyutu doğrulanamadı.");
            using(var sha=SHA256.Create()){
                file.Position=0;
                var hex=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
                if(!string.Equals(hex,package.Sha256,StringComparison.Ordinal))
                    throw new InvalidDataException("Paket SHA-256 doğrulamasından geçmedi. Dosya açılmadı.");
                file.Position=0;
            }
        }
        static async Task<long> CopyBounded(Stream source,Stream destination,long limit,Action<long> report,CancellationToken token){
            var buffer=new byte[65536];long total=0;
            for(;;){
                int n=await source.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false);
                if(n==0) return total;
                total+=n;
                if(total>limit)throw new InvalidDataException("GitHub yanıtı beklenen boyutu aştı.");
                await destination.WriteAsync(buffer,0,n,token).ConfigureAwait(false);
                report?.Invoke(total);
            }
        }
        public void Dispose()=>client.Dispose();
    }
}
