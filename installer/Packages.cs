using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;

namespace RenderX.Setup
{
    internal sealed class Package
    {
        internal const string BepHash="6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755";
        internal static readonly Package Bep=new Package("BepInEx", "BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip",642076,BepHash);
        internal static readonly Package Nvidia=new Package("NVIDIA", "NVIDIAGameWorks/rtx-remix/releases/download/remix-1.6.1/rtx-remix-for-x64-games-release-remix-1.6.1.zip",188402948,NrImport.RangeHash);
        internal static readonly Package Community=new Package("ShortFuse","janblade/dlssnr-runtimes/releases/download/310.9.16/nvngx_dlssnr_310.9.16-shortfuse.zip",198205592,NrImport.CommunityZip);
        readonly string name,url,sha;
        readonly int size;
        internal static readonly string Cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VaM.RenderX","Downloads");
        internal Package(string label,string path,int bytes,string hash)
        {
            name=label; url="https://github.com/"+path; size=bytes; sha=hash;
        }

        internal string Fetch(Action<int,string> report, CancellationToken cancel)
        {
            Directory.CreateDirectory(Cache);
            string dest=Path.Combine(Cache,sha+".bin");
            report(0,name);
            if (File.Exists(dest))
            {
                if (Installation.Hash(dest)==sha) { report(100,name+" (cache)"); return dest; }
                // Preserve an unexpected file for inspection.
                File.Move(dest,dest+"."+Guid.NewGuid().ToString("N")+".bad");
            }
            string part=dest+"."+Guid.NewGuid().ToString("N")+".part";
            try
            {
                var uri=new Uri(url);
                for (int redirect=0;redirect<6;redirect++)
                {
                    cancel.ThrowIfCancellationRequested();
                    var req=(HttpWebRequest)WebRequest.Create(uri);
                    req.UserAgent="VaM.RenderX/"+BuildVersion.Display;
                    req.Timeout=30000;
                    req.ReadWriteTimeout=30000;
                    req.AllowAutoRedirect=false;
                    req.Headers[HttpRequestHeader.AcceptEncoding]="identity";
                    if (this==Nvidia) req.AddRange(313080778,501483725);
                    using (cancel.Register(req.Abort))
                    using (var response=(HttpWebResponse)req.GetResponse())
                    {
                        int status=(int)response.StatusCode;
                        if (status>=300 && status<=399)
                        {
                            uri=new Uri(uri,response.Headers["Location"]);
                            if (uri.Scheme!="https" || !(uri.Host=="github.com" ||
                                uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))
                                throw new InvalidDataException("Unexpected download host.");
                            continue;
                        }
                        if (this==Nvidia && (status!=206 || response.Headers["Content-Range"]!="bytes 313080778-501483725/557087446"))
                            throw new InvalidDataException("服务器不支持分段下载，请导入完整 Remix ZIP。 Range unavailable. Import the full Remix ZIP.");
                        if ((this!=Nvidia && status!=200) || (response.ContentLength>=0 && response.ContentLength!=size))
                            throw new InvalidDataException("下载资源已改变 / Download size changed.");
                        using (var input=response.GetResponseStream())
                        using (var file=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        {
                            byte[] buf=new byte[131072];
                            var clock=Stopwatch.StartNew();
                            long last=0;
                            int n,total=0;
                            while ((n=input.Read(buf,0,buf.Length))>0)
                            {
                                cancel.ThrowIfCancellationRequested();
                                total+=n;
                                if (total>size) throw new InvalidDataException("Unexpected download length.");
                                file.Write(buf,0,n);
                                if (clock.ElapsedMilliseconds-last>250)
                                {
                                    last=clock.ElapsedMilliseconds;
                                    report(total*100L/size>99?99:(int)(total*100L/size),
                                        String.Format("{0}    {1:F1} / {2:F1} MB    {3:F1} MB/s",name,total/1e6,size/1e6,total/1000.0/last));
                                }
                            }
                            if (total!=size) throw new IOException("下载中断 / Incomplete download.");
                        }
                    }
                    cancel.ThrowIfCancellationRequested();
                    if (Installation.Hash(part)!=sha) throw new InvalidDataException("SHA-256 mismatch");
                    File.Move(part,dest);
                    report(100,name);
                    return dest;
                }
                throw new IOException("Too many redirects.");
            }
            catch (WebException e)
            {
                cancel.ThrowIfCancellationRequested();
                using (var response=e.Response as HttpWebResponse)
                {
                    if (response!=null && ((int)response.StatusCode==404 || (int)response.StatusCode==410))
                        throw new IOException("来源文件已移动或删除 / The upstream file moved or was removed.");
                    throw new IOException("无法下载，请检查网络或 VPN / Check the network or VPN. "+
                        (response==null?e.Status.ToString():"HTTP "+(int)response.StatusCode));
                }
            }
            finally { if (File.Exists(part)) File.Delete(part); }
        }
    }
}
