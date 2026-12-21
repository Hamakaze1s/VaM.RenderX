using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

namespace RenderX.Setup
{
    internal sealed partial class Installation
    {
        const string LoaderMarker="RenderX-loader.pending";
        const string Choice="BepInEx/RenderX.NR/use-shortfuse";
        internal bool HasLoader { get { return File.Exists(At("BepInEx/core/BepInEx.dll")) &&
            File.Exists(At("winhttp.dll")) && File.Exists(At("doorstop_config.ini")) && !File.Exists(At(LoaderMarker)); } }
        internal bool IsInstalled { get { return installed; } }
        internal string Selected
        {
            get {
                if (File.Exists(At(Choice))) return "shortfuse";
                return File.Exists(At(ModelPath(false))) ? "nvidia" : "none";
            }
        }
        static string ModelPath(bool community)
        {
            return "BepInEx/RenderX.NR/"+(community?"ShortFuse":"NVIDIA")+"/nvngx_dlssnr.dll";
        }
        internal bool HasModel(bool community) { return File.Exists(At(ModelPath(community))); }

        void ValidateDoorstop()
        {
            using (var file=new BinaryReader(File.OpenRead(At("winhttp.dll"))))
            {
                if (file.ReadUInt16()!=0x5a4d) throw new IOException("Invalid winhttp.dll");
                file.BaseStream.Position=60;
                file.BaseStream.Position=file.ReadUInt32();
                if (file.ReadUInt32()!=0x4550 || file.ReadUInt16()!=0x8664)
                    throw new IOException("Requires x64 Doorstop.");
            }
            var ini=File.ReadAllText(At("doorstop_config.ini"));
            if (!Regex.IsMatch(ini,@"(?im)^\s*enabled\s*=\s*true\s*$") ||
                !Regex.IsMatch(ini,@"(?im)^\s*target_?assembly\s*=\s*BepInEx[\\/]core[\\/]BepInEx\.Preloader\.dll\s*$") ||
                !File.Exists(At("BepInEx/core/BepInEx.Preloader.dll")))
                throw new IOException("请检查 Doorstop 配置 / Check Doorstop and BepInEx.Preloader.dll.");
        }

        // A shared prerequisite. Install only into a clean root. Never replace a proxy or remove a shared loader.
        internal void Bootstrap(string archive)
        {
            if (HasLoader) { Prerequisites(); return; }
            string marker=At(LoaderMarker);
            bool resume=File.Exists(marker);
            if (resume && File.ReadAllText(marker)!=Package.BepHash) throw new IOException("Unexpected loader record.");
            if (!resume && (Directory.Exists(At("BepInEx/core")) ||
                new[]{"winhttp.dll","doorstop_config.ini",".doorstop_version","version.dll","dinput8.dll","dxgi.dll"}
                    .Any(f=>File.Exists(At(f)))))
                throw new IOException("已有加载器或代理文件，已停止。 Existing loader or proxy detected. Check BepInEx manually.");
            var folder=At("RenderX-loader-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var staged=new Dictionary<string,string>();
            try
            {
                using (var input=File.OpenRead(archive))
                {
                    if (input.Length!=642076 || Hash(archive)!=Package.BepHash)
                        throw new InvalidDataException("BepInEx SHA-256 mismatch.");
                    using (var zip=new ZipArchive(input,ZipArchiveMode.Read))
                    foreach (var entry in zip.Entries)
                    {
                        var key=entry.FullName;
                        if (key=="changelog.txt") continue;
                        if (key!="winhttp.dll" && key!="doorstop_config.ini" && key!=".doorstop_version" &&
                            !Regex.IsMatch(key,@"^BepInEx/core/[\w.]+\.(dll|xml)$"))
                            throw new InvalidDataException("Unexpected BepInEx archive.");
                        string target=At(key);
                        string tmp=Path.Combine(folder,entry.Name);
                        staged.Add(key,tmp);
                        using (var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        using (var src=entry.Open()) src.CopyTo(file);
                        if (File.Exists(target) && (!resume || Hash(target)!=Hash(tmp)))
                            throw new IOException("Loader file conflict: "+key);
                    }
                }
                if (ProcessRunning()) throw new IOException("Close VaM first.");
                if (!resume)
                    using (var file=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    using (var writer=new StreamWriter(file)) writer.Write(Package.BepHash);
                Directory.CreateDirectory(At("BepInEx/core"));
                foreach (var pair in staged.OrderBy(x=>x.Key=="winhttp.dll"?1:0))
                {
                    var path=At(pair.Key);
                    if (!File.Exists(path)) File.Move(pair.Value,path);
                    else if (Hash(path)!=Hash(pair.Value)) throw new IOException("Loader conflict: "+pair.Key);
                }
                Prerequisites();
                File.Delete(marker);
            }
            finally
            {
                foreach (var tmp in staged.Values) File.Delete(tmp);
                Directory.Delete(folder);
            }
        }

        static bool ProcessRunning() { return System.Diagnostics.Process.GetProcessesByName("VaM").Length!=0; }

        internal void SelectModel(bool community,string source)
        {
            if (!installed || ProcessRunning()) throw new IOException("Close VaM and install RenderX first.");
            var path=At(ModelPath(community));
            var marker=At(Choice);
            if (File.Exists(marker) && new FileInfo(marker).Length>0 &&
                File.ReadAllText(marker).Trim()!="1") throw new IOException("Unknown runtime marker.");
            if (!File.Exists(path))
            {
                if (String.IsNullOrEmpty(source)) throw new IOException("Missing NR runtime.");
                Import(source,community);
            }
            if (Hash(path)!=(community?NrImport.ShortFuseSha256:NrImport.NvidiaSha256))
                throw new IOException("已有模型与预期不符，未覆盖 / Existing model SHA-256 mismatch. No overwrite.");
            if (!community) NrImport.VerifyNvidia(path);
            if (ProcessRunning()) throw new IOException("Close VaM first.");
            if (community && !File.Exists(marker)) File.Open(marker,FileMode.CreateNew).Dispose();
            if (!community && File.Exists(marker)) File.Delete(marker);
        }
    }
}
