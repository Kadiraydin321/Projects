using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PCManager;

static class Program {
    sealed class Fake : HttpMessageHandler {
        readonly Func<HttpRequestMessage,HttpResponseMessage> response;
        internal int Calls;
        internal Fake(Func<HttpRequestMessage,HttpResponseMessage> response){this.response=response;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
            token.ThrowIfCancellationRequested();Calls++;return Task.FromResult(response(request));
        }
    }
    static void Check(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS "+name);}
    static async Task Throws<T>(Func<Task> action,string label) where T:Exception{
        try{await action();}catch(T){Console.WriteLine("PASS "+label);return;}
        throw new Exception("Missing exception: "+label);
    }
    static UpdateRelease Release(string tag,params UpdateAsset[] assets)=>new UpdateRelease{tag_name=tag,assets=assets};
    static async Task Main(){
        var stable=Release("pc-manager-v0.7.11");
        var preview=Release("pc-manager-v0.8.0");preview.prerelease=true;
        var draft=Release("pc-manager-v0.9.0");draft.draft=true;
        var releases=new[]{Release("v9.9.9"),preview,draft,Release("pc-manager-v0.07.13"),stable,Release("pc-manager-v0.7.9")};
        Check(UpdateCatalog.Latest(releases)==stable,"only highest stable PC Manager tag selected, numerically");
        Check(UpdateCatalog.IsCurrent(new Version(0,7,11),new Version(0,7,11,0))&&
              UpdateCatalog.IsCurrent(new Version(0,7,9),new Version(0,7,11,0)), "same version and downgrade ignored");

        byte[] bytes={1,3,5,7,9};
        var checksum=BitConverter.ToString(SHA256.HashData(bytes)).Replace("-","").ToLowerInvariant();
        const string name="PC-Manager-v0.7.11-Setup-x64.exe";
        string expected=UpdateCatalog.ReleasesPage+"/download/"+stable.tag_name+"/"+name;
        var asset=new UpdateAsset{name=name,state="uploaded",size=bytes.Length,digest="sha256:"+checksum,browser_download_url=expected};
        var portable=new UpdateAsset{name="PC-Manager-v0.7.11-Portable-x64.zip",state="uploaded",size=bytes.Length,digest="sha256:"+checksum,
            browser_download_url=UpdateCatalog.ReleasesPage+"/download/"+stable.tag_name+"/PC-Manager-v0.7.11-Portable-x64.zip"};
        stable.assets=new[]{asset,portable};
        Check(UpdateCatalog.Package(stable,false,true).Name.EndsWith("Portable-x64.zip"),"portable mode chooses zip instead of setup");
        var package=UpdateCatalog.Package(stable,true,true);
        Check(package.Name==name&&package.Sha256==checksum.ToUpperInvariant(),"installed mode uses exact setup and digest");
        asset.browser_download_url="https://github.com/Another/Repository/releases/download/n/setup.exe";
        await Throws<InvalidOperationException>(()=>Task.FromResult(UpdateCatalog.Package(stable,true,true)),"reject asset from another repository");
        asset.browser_download_url=expected;
        asset.digest=null;
        await Throws<InvalidOperationException>(()=>Task.FromResult(UpdateCatalog.Package(stable,true,true)),"reject missing digest");
        asset.digest="sha256:"+checksum;
        stable.assets=new[]{asset,asset};
        await Throws<InvalidOperationException>(()=>Task.FromResult(UpdateCatalog.Package(stable,true,true)),"reject ambiguous duplicate package names");
        stable.assets=new[]{asset,portable};
        await Throws<InvalidOperationException>(()=>Task.FromResult(UpdateCatalog.Package(stable,true,false)),"32-bit OS must not receive a legacy x64 installer");
        var universal=new UpdateAsset{name="PC-Manager-v0.7.11-Setup-x86-x64.exe",state="uploaded",size=bytes.Length,digest="sha256:"+checksum,
            browser_download_url=UpdateCatalog.ReleasesPage+"/download/"+stable.tag_name+"/PC-Manager-v0.7.11-Setup-x86-x64.exe"};
        stable.assets=new[]{asset,portable,universal};
        Check(UpdateCatalog.Package(stable,true,false).Name==universal.name&&
              UpdateCatalog.Package(stable,true,true).Name==universal.name,"both architectures prefer the universal installer");
        await Throws<InvalidOperationException>(()=>Task.FromResult(UpdateCatalog.Package(stable,false,false)),"32-bit OS must not receive a legacy x64 Portable");
        Check(!UpdateCatalog.AllowedDownloadUri(new Uri("http://github.com"))&&
            !UpdateCatalog.AllowedDownloadUri(new Uri("https://release-assets.githubusercontent.com.example.org/"))&&
            !UpdateCatalog.AllowedDownloadUri(new Uri("https://someone@objects.githubusercontent.com/")),
            "reject HTTP, look-alike host and embedded credentials");

        string root=Path.Combine(Path.GetTempPath(),"PCManagerUpdateTest-"+Guid.NewGuid().ToString("N"));
        try{
            using(var transfer=new UpdateTransfer(new Fake(request=>{
                if(request.RequestUri.Host=="github.com")
                    return new HttpResponseMessage(HttpStatusCode.Redirect){Headers={Location=new Uri("https://release-assets.githubusercontent.com/short-lived")}};
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)};
            }))){
                var path=await transfer.Download(package,root,null,CancellationToken.None);
                Check(File.Exists(path)&&File.ReadAllBytes(path).SequenceEqual(bytes),"GitHub CDN redirect and verified package saved");
            }
            int folders=Directory.GetDirectories(root).Length;
            using(var transfer=new UpdateTransfer(new Fake(r=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(new byte[5])}))){
                await Throws<InvalidDataException>(()=>transfer.Download(package,root,null,CancellationToken.None),"changed bytes rejected even at expected size");
                Check(Directory.GetDirectories(root).Length==folders,"failed package and partial directory removed");
            }
            var rejected=new Fake(r=>new HttpResponseMessage(HttpStatusCode.Redirect){Headers={Location=new Uri("https://example.org/package")}});
            using(var transfer=new UpdateTransfer(rejected)){
                await Throws<IOException>(()=>transfer.Download(package,root,null,CancellationToken.None),"external CDN redirect blocked");
                Check(rejected.Calls==1,"no request reaches untrusted host");
            }
            using(var transfer=new UpdateTransfer(new Fake(r=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(new byte[10])})))
                await Throws<InvalidDataException>(()=>transfer.Download(package,root,null,CancellationToken.None),"unexpected content length rejected");
            using(var transfer=new UpdateTransfer(new Fake(r=>{
                Check(r.RequestUri.Host=="api.github.com"&&r.RequestUri.Query=="?per_page=100&page=2","pinned release endpoint and pagination");
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("[]")};
            })))Check(await transfer.ReleasePage(2,CancellationToken.None)=="[]","bounded GitHub release JSON read");
        }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
