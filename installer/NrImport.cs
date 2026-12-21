using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Runtime.InteropServices;

namespace RenderX.Setup
{
    // Stage a pinned local input. Never load the model or extract paths from a ZIP.
    // The caller owns deployment, backups, and the choice of a private staging directory.
    internal static class NrImport
    {
        internal const string RemixSha256 = "7DD1D44492A609050E44B0E3581CEC31135D1ED88B4A91123B4FAAE91955716A";
        internal const string NvidiaSha256 = "2BC19BC09A7B89DD44F73E2AC0108FCC586E2154BDD0830F242F4F040E28789F";
        internal const string ShortFuseSha256 = "CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED";
        internal const string RangeHash="01349BEDC2AC31F2F1ABCD1B8DDF6104C3D2FDAAEDEAD1E47EF29B871A1E2FA8";
        internal const string CommunityZip="4D0966C87676312B6468CC513EC7EE28618BE068104FD97AF9FE58CA663A8437";
        internal const string NvidiaZip="E5A47DF515EEB7BDC6540A610AB20635DCE3481C321B134393F7A297FEBBBA1B";
        const string Model = "nvngx_dlssnr.dll";

        static string Digest(Stream stream)
        {
            stream.Position = 0;
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct TrustFile { public int size; public string path; public IntPtr handle,subject; }
        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public int size;
            public IntPtr callbacks,client;
            public int ui,revocation,choice;
            public IntPtr file;
            public int action;
            public IntPtr state,url;
            public int flags,context;
            public IntPtr settings;
        }
        [DllImport("wintrust.dll",ExactSpelling=true)]
        static extern int WinVerifyTrust(IntPtr window,ref Guid id,ref TrustData data);

        // Verify the pinned file offline, without opening consent dialogs or fetching certificate data.
        internal static void VerifyNvidia(string path)
        {
            var id=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var file=new TrustFile { size=Marshal.SizeOf(typeof(TrustFile)),path=path };
            IntPtr ptr=Marshal.AllocHGlobal(file.size);
            try
            {
                Marshal.StructureToPtr(file,ptr,false);
                var data=new TrustData { size=Marshal.SizeOf(typeof(TrustData)),ui=2,choice=1,file=ptr,flags=0x1010 };
                if (WinVerifyTrust(new IntPtr(-1),ref id,ref data)!=0)
                    throw new InvalidDataException("无法验证 NVIDIA 签名 / NVIDIA signature verification failed.");
                using (var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))
                    if (cert.GetNameInfo(X509NameType.SimpleName,false)!="NVIDIA Corporation")
                        throw new InvalidDataException("Unexpected NVIDIA signer.");
            }
            finally { Marshal.DestroyStructure(ptr,typeof(TrustFile)); Marshal.FreeHGlobal(ptr); }
        }

        internal static string Stage(string source, string directory, bool shortFuse)
        {
            string expected = shortFuse ? ShortFuseSha256 : NvidiaSha256;
            long length = shortFuse ? 276162560 : 266424944;
            string dest = Path.Combine(directory, Model);
            string temp = Path.Combine(directory, Path.GetRandomFileName());
            bool created = false;
            try
            {
                using (var input = File.OpenRead(source))
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    created = true;
                    string hash=Digest(input);
                    input.Position=0;
                    if (!shortFuse && input.Length==188402948 && hash==RangeHash)
                    {
                        using (var stream=new DeflateStream(input,CompressionMode.Decompress,true)) stream.CopyTo(output);
                    }
                    else if ((!shortFuse && (hash==RemixSha256 || hash==NvidiaZip)) ||
                        (shortFuse && hash==CommunityZip))
                    {
                        input.Position = 0;
                        using (var zip = new ZipArchive(input, ZipArchiveMode.Read, true))
                        {
                            var entry = zip.GetEntry(Model);
                            if (entry == null || entry.Length != length) throw new InvalidDataException("Missing NR model.");
                            using (var stream = entry.Open()) stream.CopyTo(output);
                        }
                    }
                    else if (input.Length == length) input.CopyTo(output);
                    else throw new InvalidDataException("文件版本或哈希不符 / Unexpected NR package or runtime (SHA-256).");
                    if (Digest(output) != expected) throw new InvalidDataException("NR model hash mismatch.");
                }
                if (!shortFuse) VerifyNvidia(temp);
                File.Move(temp, dest);
                created = false;
                return dest;
            }
            finally { if (created) File.Delete(temp); }
        }
    }
}
