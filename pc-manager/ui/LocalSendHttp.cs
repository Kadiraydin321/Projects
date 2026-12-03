using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace PCManager {
    // LocalSend accepts one request per connection. Framing is deliberately
    // narrow: no proxy/host routing, pipelining, compression, or mixed framing.
    internal sealed class LocalSendHttp {
        readonly Stream wire;
        readonly byte[] buffer=new byte[16384];
        int at,used;
        internal readonly string Method,Route;
        readonly string query;
        readonly long? length;
        readonly bool chunked;
        internal LocalSendHttp(Stream wire){
            this.wire=wire;
            var line=Line(2048).Split(' ');
            if(line.Length!=3||(line[0]!="GET"&&line[0]!="POST")||line[2]!="HTTP/1.1"&&!line[2].Equals("HTTP/1.0"))
                throw new InvalidDataException();
            Method=line[0];
            var path=line[1].Split(new[]{'?'},2);
            Route=path[0];query=path.Length==2?path[1]:"";
            if(!Route.StartsWith("/api/localsend/v2/",StringComparison.Ordinal)||Route.IndexOf('#')>=0)throw new InvalidDataException();
            var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            int bytes=0;
            while(true){
                var field=Line(4096);bytes+=field.Length+2;
                if(field.Length==0)break;
                if(bytes>16384||fields.Count>=48)throw new InvalidDataException();
                int colon=field.IndexOf(':');
                if(colon<=0)throw new InvalidDataException();
                string key=field.Substring(0,colon);
                if(key.Any(c=>!char.IsLetterOrDigit(c)&&c!='-')||fields.ContainsKey(key))throw new InvalidDataException();
                fields.Add(key,field.Substring(colon+1).Trim());
            }
            if(fields.TryGetValue("Content-Length",out string count)){
                if(!long.TryParse(count,NumberStyles.None,CultureInfo.InvariantCulture,out var n)||n<0)
                    throw new InvalidDataException();
                length=n;
            }
            if(fields.TryGetValue("Transfer-Encoding",out string encoding)){
                if(length.HasValue||!encoding.Equals("chunked",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                chunked=true;
            }
            if(fields.ContainsKey("Content-Encoding"))throw new InvalidDataException();
        }
        internal string Parameter(string key){
            string found=null;
            foreach(var item in query.Split('&')){
                int p=item.IndexOf('=');
                if(p<=0||!string.Equals(item.Substring(0,p),key,StringComparison.Ordinal))continue;
                if(found!=null||item.Length-p>250)throw new InvalidDataException();
                found=Uri.UnescapeDataString(item.Substring(p+1));
            }
            return found;
        }
        bool Fill(){
            if(at<used)return true;
            used=wire.Read(buffer,0,buffer.Length);at=0;return used>0;
        }
        int Octet(){if(!Fill())throw new EndOfStreamException();return buffer[at++];}
        string Line(int max){
            var line=new StringBuilder();
            while(line.Length<=max){
                int c=Octet();
                if(c==13){if(Octet()!=10)throw new InvalidDataException();return line.ToString();}
                if(c!=9&&(c<32||c>126))throw new InvalidDataException();
                line.Append((char)c);
            }
            throw new InvalidDataException();
        }
        internal byte[] Metadata(int limit){
            using(var output=new MemoryStream()){
                Body(limit,null,(data,offset,count)=>output.Write(data,offset,count));
                return output.ToArray();
            }
        }
        internal void Body(long limit,long? expected,Action<byte[],int,int> sink){
            if(length.HasValue&&length>limit||length.HasValue&&expected.HasValue&&length!=expected)throw new InvalidDataException();
            long received=0;
            void Consume(long count){
                if(count<0||count>limit-received)throw new InvalidDataException();
                while(count>0){
                    if(!Fill())throw new EndOfStreamException();
                    int take=(int)Math.Min(used-at,count);
                    sink(buffer,at,take);at+=take;received+=take;count-=take;
                }
            }
            if(chunked){
                int chunks=0;
                while(true){
                    var size=Line(128);
                    if(!long.TryParse(size,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out var n)||n<0)
                        throw new InvalidDataException();
                    if(n==0){if(Line(128).Length!=0)throw new InvalidDataException();break;}
                    if(++chunks>1000000)throw new InvalidDataException();
                    Consume(n);
                    if(Octet()!=13||Octet()!=10)throw new InvalidDataException();
                }
            }else if(length.HasValue)Consume(length.Value);
            if(expected.HasValue&&received!=expected.Value)throw new InvalidDataException();
        }
        internal static byte[] Json<T>(T value){
            using(var buffer=new MemoryStream()){
                Codec(typeof(T)).WriteObject(buffer,value);return buffer.ToArray();
            }
        }
        internal static T Parse<T>(byte[] input){
            var quotas=new XmlDictionaryReaderQuotas{MaxDepth=14,MaxStringContentLength=262144,
                MaxArrayLength=4096,MaxNameTableCharCount=32768,MaxBytesPerRead=8192};
            using(var reader=JsonReaderWriterFactory.CreateJsonReader(input,quotas))
                return (T)Codec(typeof(T)).ReadObject(reader);
        }
        static DataContractJsonSerializer Codec(Type t)=>new DataContractJsonSerializer(t,
            new DataContractJsonSerializerSettings{UseSimpleDictionaryFormat=true,MaxItemsInObjectGraph=8192});
        internal void Respond(int status,byte[] payload=null){
            string reason=status==200?"OK":status==400?"Bad Request":status==403?"Forbidden":status==404?"Not Found":
                status==409?"Conflict":status==422?"Unprocessable Content":status==429?"Too Many Requests":"Internal Server Error";
            payload=payload??Array.Empty<byte>();
            var head=Encoding.ASCII.GetBytes("HTTP/1.1 "+status.ToString(CultureInfo.InvariantCulture)+" "+reason+
                "\r\nConnection: close\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: "+
                payload.Length.ToString(CultureInfo.InvariantCulture)+"\r\n\r\n");
            wire.Write(head,0,head.Length);if(payload.Length>0)wire.Write(payload,0,payload.Length);wire.Flush();
        }
    }
}
