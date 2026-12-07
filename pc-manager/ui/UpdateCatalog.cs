using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace PCManager {
    public sealed class UpdateRelease {
        public string tag_name {get;set;}
        public bool draft {get;set;}
        public bool prerelease {get;set;}
        public UpdateAsset[] assets {get;set;}
    }
    public sealed class UpdateAsset {
        public string name {get;set;}
        public string state {get;set;}
        public string browser_download_url {get;set;}
        public string digest {get;set;}
        public long size {get;set;}
    }
    internal sealed class UpdatePackage {
        internal Version Version;
        internal string Name, Sha256;
        internal Uri Download;
        internal long Size;
    }
    internal static class UpdateCatalog {
        internal const string Repository="Kadiraydin321/Projects";
        internal const string WebRoot="https://github.com/"+Repository;
        internal const string ReleasesPage=WebRoot+"/releases";
        internal const string ApiRoot="https://api.github.com/repos/"+Repository+"/releases";
        internal const string Prefix="pc-manager-v";
        internal const long MaxPackageBytes=64L*1024*1024;
        static readonly Regex Tag=new Regex(@"\Apc-manager-v(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z",RegexOptions.CultureInvariant);
        static readonly Regex Digest=new Regex(@"\Asha256:([0-9a-fA-F]{64})\z",RegexOptions.CultureInvariant);
        internal static Version StableVersion(string tag){
            if(tag==null||!Tag.IsMatch(tag))return null;
            return Version.TryParse(tag.Substring(Prefix.Length),out var v)?v:null;
        }
        internal static Version ThreeParts(Version v)=>new Version(v.Major,v.Minor,Math.Max(0,v.Build));

        // Choose the highest stable PC Manager version, not the newest release of
        // some other project in the same repository.
        internal static UpdateRelease Latest(IEnumerable<UpdateRelease> releases){
            return releases.Where(x=>x!=null&&!x.draft&&!x.prerelease)
                .Select(x=>new{Release=x,Version=StableVersion(x.tag_name)})
                .Where(x=>x.Version!=null).OrderByDescending(x=>x.Version)
                .Select(x=>x.Release).FirstOrDefault();
        }
        internal static bool IsCurrent(Version latest,Version current)=>latest<=ThreeParts(current);
        internal static UpdatePackage Package(UpdateRelease release,bool installed)=>
            Package(release,installed,Environment.Is64BitOperatingSystem);

        internal static UpdatePackage Package(UpdateRelease release,bool installed,bool os64){
            var version=StableVersion(release?.tag_name);
            if(version==null||release.draft||release.prerelease)
                throw new InvalidOperationException("GitHub sürümü kararlı PC Manager etiketi taşımıyor.");
            string stem="PC-Manager-v"+version.ToString(3)+(installed?"-Setup-":"-Portable-");
            string ext=installed?".exe":".zip";
            string asset=stem+"x86-x64"+ext;
            var assets=release.assets??Array.Empty<UpdateAsset>();
            var items=assets.Where(a=>a?.name==asset).ToArray();
            // Older releases were x64-only. Never offer one on a 32-bit OS.
            if(items.Length==0&&os64){
                asset=stem+"x64"+ext;
                items=assets.Where(a=>a?.name==asset).ToArray();
            }
            if(items.Length!=1||items[0].state!="uploaded")
                throw new InvalidOperationException(os64?"Bu sürümün uygun Windows paketi bulunamadı.":
                    "Bu sürümün 32 bit Windows paketi henüz yayımlanmamış.");
            var entry=items[0];
            var checksum=Digest.Match(entry.digest??"");
            if(!checksum.Success||entry.size<=0||entry.size>MaxPackageBytes)
                throw new InvalidOperationException("GitHub paketinin boyutu veya SHA-256 bilgisi doğrulanamadı.");
            string expected=ReleasesPage+"/download/"+release.tag_name+"/"+asset;
            if(!string.Equals(entry.browser_download_url,expected,StringComparison.Ordinal))
                throw new InvalidOperationException("GitHub paket adresi beklenen adresle eşleşmedi.");
            return new UpdatePackage{Version=version,Name=asset,Download=new Uri(expected),Size=entry.size,
                Sha256=checksum.Groups[1].Value.ToUpperInvariant()};
        }
        internal static bool AllowedDownloadUri(Uri url){
            if(url==null||!url.IsAbsoluteUri||url.Scheme!=Uri.UriSchemeHttps||!url.IsDefaultPort||
               url.UserInfo.Length!=0||url.Fragment.Length!=0)return false;
            return url.Host=="release-assets.githubusercontent.com"||url.Host=="objects.githubusercontent.com"||
                url.Host=="github.com"&&url.AbsolutePath.StartsWith("/"+Repository+"/releases/download/",StringComparison.Ordinal);
        }
    }
}
