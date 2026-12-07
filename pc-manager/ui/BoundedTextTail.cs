using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PCManager {
    internal static class BoundedTextTail {
        // Logs are UTF-8 with ASCII line delimiters. Stop at a delimiter before
        // the requested tail so a multi-byte code point is never split at its start.
        internal static string Read(Stream stream,int maximumBytes,int keep){
            long position=Math.Min(stream.Length,maximumBytes);
            var chunks=new Stack<byte[]>();
            int lines=0;bool content=false,finished=false;
            while(position>0&&!finished){
                int size=(int)Math.Min(8192,position);
                position-=size;
                stream.Position=position;
                var chunk=new byte[size];
                int read=0,n;
                while(read<size&&(n=stream.Read(chunk,read,size-read))>0)read+=n;
                if(read==0)break;
                int start=0;
                for(int i=read-1;i>=0;i--){
                    if(chunk[i]!=10){content=true;continue;}
                    if(content&&++lines>=keep){start=i+1;finished=true;break;}
                    content=false;
                }
                if(start!=0||read!=size){
                    var slice=new byte[read-start];Buffer.BlockCopy(chunk,start,slice,0,slice.Length);
                    chunks.Push(slice);
                }else chunks.Push(chunk);
                if(read!=size)break;
            }
            var buffer=new byte[chunks.Sum(c=>c.Length)];int offset=0;
            foreach(var chunk in chunks){Buffer.BlockCopy(chunk,0,buffer,offset,chunk.Length);offset+=chunk.Length;}
            var split=Encoding.UTF8.GetString(buffer).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
            return string.Join(Environment.NewLine,split.Skip(Math.Max(0,split.Length-keep)).Select(x=>x.TrimEnd('\r')));
        }
    }
}
