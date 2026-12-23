using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace RenderX.Setup
{
    // Only fixed paths below a verified game root are writable. Install records never supply paths.
    internal sealed partial class Installation
    {
        const string Original = "74EEB0C989D10E8AAF20DA5AE2BC1FA7DD34E74FD3C54F9CCE40544878E4E157";
        const string Alpha1Bridge = "E5DB6B9E0CDD0F08E42042285516D09ABF2BE3FF5AE15E25B065E3B18A1379DD";
        const string Alpha2Bridge = "90F907F7F3DA646D59C74738976EB244ADC3C887154145DE8F37415764C2F08E";
        const string Bridge = "FA764C81298213943D683F8A78E488BE9248AA0531B621721820619AA6BAC2EE";
        const string Plugin = "BepInEx/plugins/RenderX/";
        const string Api = "VaM_Data/Plugins/openvr_api.dll";
        const string Backup = Plugin + "openvr_api.original";
        const string Receipt = Plugin + "install.txt";
        static readonly string[] Targets = {Plugin+"RenderX.dll", Plugin+"RenderXGuides.dll", Api};
        static readonly string[] LayerFiles = {"XR_APILAYER_XRFrameBridge_diagnostic.dll","ofxr_bridge.ini",
            "nvngx_dlssg.dll","nvngx.dll_dlssg.dll","nvngx.dll_dlssnr.dll"};
        readonly string root;
        readonly string[] previous;
        readonly bool installed;
        readonly string receiptHash;

        internal static string Hash(string path)
        {
            using (var s = File.OpenRead(path))
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","");
        }

        string At(string relative)
        {
            var path = root;
            foreach (var part in relative.Split('/'))
            {
                if (part == "" || part == "." || part == ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new IOException("Unexpected path component");
                path = Path.Combine(path,part);
                RejectLink(path);
            }
            return path;
        }

        static void RejectLink(string path)
        {
            try {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked path requires manual review: " + path);
            } catch (FileNotFoundException) { } catch (DirectoryNotFoundException) { }
        }

        public Installation(string game, bool inspect = false)
        {
            if (String.IsNullOrWhiteSpace(game)) throw new ArgumentException("Select a VaM folder.");
            root = Path.GetFullPath(game);
            for (var d = new DirectoryInfo(root); d != null; d = d.Parent) RejectLink(d.FullName);
            if (!File.Exists(At("VaM.exe")) || !File.Exists(At("VaM_Data/Managed/Assembly-CSharp.dll")))
                throw new IOException("Select the folder containing VaM.exe.");
            if (Process.GetProcessesByName("VaM").Length != 0) throw new IOException("Close VaM first.");
            if (inspect) return;
            if (Pending().Any()) throw new IOException("安装中断，请恢复 / Interrupted installation. Choose Recover.");
            installed = File.Exists(At(Receipt));
            if (installed)
            {
                receiptHash = Hash(At(Receipt));
                previous = File.ReadAllLines(At(Receipt));
                if (previous.Length != 5 || previous[0] != "RenderX/1" ||
                    !((previous[1] == BuildVersion.Display && previous[4] == Bridge) ||
                      (previous[1] == "v0.1.0-alpha.5" && previous[4] == Bridge) ||
                      (previous[1] == "v0.1.0-alpha.4" && previous[4] == Bridge) ||   // local test build, never published
                      (previous[1] == "v0.1.0-alpha.3" && previous[4] == Bridge) ||
                      (previous[1] == "v0.1.0-alpha.2" && previous[4] == Alpha2Bridge) ||
                      (previous[1] == "v0.1.0-alpha.1" && previous[4] == Alpha1Bridge)) ||
                    Hash(At(Backup)) != Original) throw new IOException("Invalid install record or original backup.");
                for (int i=0; i<Targets.Length; i++)
                    if (Hash(At(Targets[i])) != previous[i+2])
                        throw new IOException("File changed outside RenderX: " + Targets[i]);
            }
            else
            {
                if (Hash(At(Api)) != Original) throw new IOException("Unknown OpenVR replacement. Restore the original first.");
                if (File.Exists(At(Backup)) || Targets.Take(2).Any(f => File.Exists(At(f))))
                    throw new IOException("Unmanaged RenderX files found. No changes made.");
            }
        }

        internal bool Current { get { return installed && previous[1] == BuildVersion.Display && previous[4] == Bridge; } }
        internal string Status { get { return installed ? "Installed " + previous[1] : "Original OpenVR"; } }
        void Prerequisites()
        {
            if (!File.Exists(At("BepInEx/core/BepInEx.dll")) || !File.Exists(At("winhttp.dll")) ||
                !File.Exists(At("doorstop_config.ini"))) throw new IOException("Requires BepInEx 5 x64 with Doorstop.");
            ValidateDoorstop();
            if (AssemblyName.GetAssemblyName(At("BepInEx/core/BepInEx.dll")).Version.Major != 5)
                throw new IOException("Unsupported BepInEx version.");
        }

        static void Extract(string name, string file)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new IOException("Missing embedded resource: " + name);
                using (var output = new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    s.CopyTo(output);
            }
        }

        // Publish pre-staged files with reversible moves. Never recursively remove the game folder.
        internal void Change(bool remove)
        {
            if (remove && !installed) throw new IOException("No managed installation.");
            if (!remove) Prerequisites();
            var pluginDir = Path.GetDirectoryName(At(Receipt));
            bool created = !Directory.Exists(pluginDir);
            var temp = At("RenderX-stage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            var undo = new Stack<Action>();
            bool cleanup = true;
            try
            {
                var newFiles = new Dictionary<string,string>();
                if (!remove)
                {
                    var lines = new List<string> { "RenderX/1", BuildVersion.Display };
                    foreach (var rel in Targets)
                    {
                        var name = Path.GetFileName(rel);
                        var path = Path.Combine(temp,name);
                        Extract(name,path);
                        newFiles.Add(rel,path);
                        lines.Add(Hash(path));
                    }
                    if (lines[4] != Bridge) throw new IOException("Incorrect OpenComposite build.");
                    var record = Path.Combine(temp,"new.txt");
                    File.WriteAllLines(record,lines.ToArray());
                    newFiles.Add(Receipt,record);
                    if (!installed)
                    {
                        var backup = Path.Combine(temp,"original");
                        File.Copy(At(Api),backup);
                        if (Hash(backup) != Original) throw new IOException("OpenVR changed.");
                        newFiles.Add(Backup,backup);
                    }
                }
                else
                {
                    var original = Path.Combine(temp,"restore");
                    File.Copy(At(Backup),original);
                    if (Hash(original) != Original) throw new IOException("Backup changed.");
                    newFiles.Add(Api,original);
                }
                var journal = Path.Combine(temp,"active");
                var plan = new List<string> { created ? "new" : "existing" };
                foreach (var rel in Managed)
                {
                    var old = Digest(At(rel));
                    string staged;
                    var next = newFiles.TryGetValue(rel,out staged) ? Hash(staged) :
                        (rel == Backup && !remove ? old : "-");
                    int index = Array.IndexOf(Targets,rel);
                    if (old != (index >= 0 ? (installed ? previous[index+2] : rel == Api ? Original : "-")
                        : !installed ? "-" : rel == Backup ? Original : receiptHash))
                        throw new IOException("Installation changed. Check again.");
                    plan.Add(old + ":" + next);
                }
                var pending = Path.Combine(temp,"pending");
                File.WriteAllLines(pending,plan);
                File.Move(pending,journal);
                if (created) Directory.CreateDirectory(pluginDir);
                if (Process.GetProcessesByName("VaM").Length != 0) throw new IOException("Close VaM first.");
                foreach (var rel in Managed)
                {
                    if (rel == Backup && installed && !remove) continue;
                    var target = At(rel);
                    if (installed || rel == Api)
                    {
                        var old = Path.Combine(temp,"old-" + Path.GetFileName(target));
                        File.Move(target,old);
                        undo.Push(() => File.Move(old,target));
                        int index = Array.IndexOf(Targets, rel);
                        if (index >= 0 && Hash(old) != (installed ? previous[index+2] : Original))
                            throw new IOException("File changed while installing: " + rel);
                    }
                    string staged;
                    if (!newFiles.TryGetValue(rel,out staged)) continue;
                    File.Move(staged,target);
                    undo.Push(() => File.Move(target,staged));
                }
                File.Delete(journal);
            }
            catch (Exception error)
            {
                while (undo.Count > 0)
                {
                    try { undo.Pop()(); } catch { cleanup = false; }
                }
                if (!cleanup) throw new IOException("Recovery files retained in " + temp,error);
                if (created && Directory.Exists(pluginDir) && !Directory.EnumerateFileSystemEntries(pluginDir).Any())
                    Directory.Delete(pluginDir);
                throw;
            }
            finally
            {
                if (cleanup)
                {
                    foreach (var name in new[]{"active","pending","original","restore","new.txt","RenderX.dll","RenderXGuides.dll","openvr_api.dll",
                        "old-openvr_api.original","old-RenderX.dll","old-RenderXGuides.dll","old-openvr_api.dll","old-install.txt"})
                        File.Delete(Path.Combine(temp,name));
                    Directory.Delete(temp);
                }
            }
            if (remove && !Directory.EnumerateFileSystemEntries(pluginDir).Any()) Directory.Delete(pluginDir);
        }

        internal void Import(string source, bool sf)
        {
            if (!installed) throw new IOException("Install RenderX first.");
            var folder = At("BepInEx/RenderX.NR/" + (sf ? "ShortFuse" : "NVIDIA"));
            Directory.CreateDirectory(folder);
            NrImport.Stage(source,folder,sf);
        }

        internal ProcessStartInfo Prepare()
        {
            if (!Current)
                throw new IOException("Install this RenderX version before launching.");
            Prerequisites();
            var profile = At("BepInEx/config/RenderX/OFXR");
            Directory.CreateDirectory(profile);
            var ini = At("BepInEx/config/RenderX/OFXR/ofxr-bridge.ini");
            At("BepInEx/config/RenderX/OFXR/Profiles/VaM.exe.ini");
            if (!File.Exists(ini)) File.WriteAllLines(ini,new[]{"[ofxr]","enabled=1","frame_generation=3","motion_vectors=1",
                "native_scale=70","nr_enabled=0","nr_preset=1","nr_working_scale=0.5","overlay_enabled=1","overlay_position=6"});
            var dir = At("BepInEx/RenderX.Runtime/" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try { return PrepareSession(dir,profile); }
            catch { CleanDirectory(dir); throw; }
        }

        ProcessStartInfo PrepareSession(string dir, string profile)
        {
            foreach (var item in LayerFiles) Extract(item,Path.Combine(dir,item));
            var model = At("BepInEx/RenderX.NR/NVIDIA/nvngx_dlssnr.dll");
            if (File.Exists(model))
            {
                var copy = Path.Combine(dir,"nvngx_dlssnr.dll");
                File.Copy(model,copy);
                if (Hash(copy) != NrImport.NvidiaSha256) throw new IOException("Unexpected NR runtime.");
            }
            var json = new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {
                file_format_version="1.0.0", api_layer=new { name="XR_APILAYER_OFXRBridge", library_path=Path.Combine(dir,LayerFiles[0]),
                    api_version="1.0", implementation_version="1344", description="RenderX" } });
            File.WriteAllText(Path.Combine(dir,"renderx.json"),json,new UTF8Encoding(false));
            var psi = new ProcessStartInfo(At("VaM.exe"),"-vrmode OpenVR") { WorkingDirectory=root,UseShellExecute=false };
            var env = psi.EnvironmentVariables;
            env["XR_API_LAYER_PATH"]=dir;
            env["XR_ENABLE_API_LAYERS"]="XR_APILAYER_OFXRBridge";
            env["XRFG_DISABLE_OFXR_BRIDGE"]="1";
            env["XRFG_DISABLE_OFXR_BRIDGE_X86"]="1";
            env["OFXR_DISABLE_FOVEATED_LAYER"]="1";
            env["OFXR_BRIDGE_PROFILE_DIR"]=profile;
            return psi;
        }

        internal static void CleanSession(ProcessStartInfo psi)
        {
            CleanDirectory(psi.EnvironmentVariables["XR_API_LAYER_PATH"]);
        }

        static void CleanDirectory(string dir)
        {
            RejectLink(dir);
            foreach (var item in LayerFiles.Concat(new[]{"nvngx_dlssnr.dll","renderx.json"}))
                File.Delete(Path.Combine(dir,item));
            Directory.Delete(dir);
        }
    }
}
