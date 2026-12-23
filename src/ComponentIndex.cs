using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace QuickDict {
    // Our signed index and signature are the last two entries in each ZIP.
    // ZipArchive seeks by absolute offsets. Never allocate the missing prefix.
    sealed class ComponentIndex : Stream {
        readonly long start;
        readonly MemoryStream tail;
        ComponentIndex(long offset,byte[] data) {start=offset;tail=new MemoryStream(data,false);}
        public override bool CanRead {get{return true;}}
        public override bool CanSeek {get{return true;}}
        public override bool CanWrite {get{return false;}}
        public override long Length {get{return start+tail.Length;}}
        public override long Position {
            get{return start+tail.Position;}
            set{if(value<start || value>Length)throw new InvalidDataException("组件清单不完整");tail.Position=value-start;}
        }
        public override long Seek(long offset,SeekOrigin origin) {
            Position=checked((origin==SeekOrigin.Begin?0:origin==SeekOrigin.End?Length:Position)+offset);
            return Position;
        }
        public override int Read(byte[] b,int offset,int count){return tail.Read(b,offset,count);}
        public override void Flush(){}
        public override void Write(byte[] b,int offset,int count){throw new NotSupportedException();}
        public override void SetLength(long len){throw new NotSupportedException();}
        protected override void Dispose(bool disposing){if(disposing)tail.Dispose();base.Dispose(disposing);}
        internal static async Task<string> Version(HttpClient http,string url,string kind,CancellationToken token){
            int limit=kind=="runtime"?16384:kind=="voice"?65536:262144;
            // The GitHub asset CDN accepts explicit byte offsets, but may
            // reject suffix-only ranges. Do not fall back to a full download.
            long length;
            using(var head=new HttpRequestMessage(HttpMethod.Head,url))
            using(var res=await http.SendAsync(head,HttpCompletionOption.ResponseHeadersRead,token)){
                res.EnsureSuccessStatusCode();
                length=res.Content.Headers.ContentLength??0;
                if(length<=limit)throw new IOException("无法确认组件包大小");
            }
            using(var req=new HttpRequestMessage(HttpMethod.Get,url)){
                req.Headers.Range=new RangeHeaderValue(length-limit,length-1);
                using(var res=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token)){
                    var r=res.Content.Headers.ContentRange;
                    if(res.StatusCode!=HttpStatusCode.PartialContent || r==null || !r.From.HasValue ||
                        r.Length!=length || r.From!=length-limit || r.To!=length-1)
                        throw new IOException("无法单独读取组件版本，已停止下载");
                    byte[] bytes=new byte[(int)(r.Length.Value-r.From.Value)];
                    using(var stream=await res.Content.ReadAsStreamAsync())
                    using(token.Register(stream.Dispose)){
                        for(int i=0;i<bytes.Length;){
                            int count=await stream.ReadAsync(bytes,i,bytes.Length-i,token);
                            if(count==0)throw new EndOfStreamException("组件版本信息不完整");
                            i+=count;
                        }
                    }
                    using(var data=new ComponentIndex(r.From.Value,bytes))
                    using(var zip=new ZipArchive(data,ZipArchiveMode.Read))
                        return Bundle.Read(zip,kind).Index.version;
                }
            }
        }
    }
}
