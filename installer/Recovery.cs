using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace RenderX.Setup
{
    internal sealed partial class Installation
    {
        static string[] Managed { get { return new[]{Backup,Targets[0],Targets[1],Api,Receipt}; } }
        static string Digest(string path) { return File.Exists(path) ? Hash(path) : "-"; }

        IEnumerable<string> Pending()
        {
            foreach (var path in Directory.EnumerateDirectories(root,"RenderX-stage-*"))
            {
                var dir = Path.GetFileName(path);
                if (Regex.IsMatch(dir,@"^RenderX-stage-[0-9a-f]{32}$") && File.Exists(At(dir+"/active")))
                    yield return dir;
            }
        }

        // Only hashes and a directory ownership flag come from disk. Replaying a partial recovery is safe.
        internal void Recover()
        {
            var dir = Pending().SingleOrDefault();
            if (dir == null) throw new IOException("No interrupted operation.");
            var journal = At(dir+"/active");
            var plan = File.ReadAllLines(journal);
            if (plan.Length != Managed.Length+1 || (plan[0]!="new" && plan[0]!="existing"))
                throw new IOException("Invalid recovery record.");
            var actions = new List<Action>();
            for (int i=0;i<Managed.Length;i++)
            {
                var rel = Managed[i];
                var target = At(rel);
                var old = At(dir+"/old-"+Path.GetFileName(target));
                var values = plan[i+1].Split(':');
                if (values.Length!=2 || values.Any(v=>!Regex.IsMatch(v,@"^(?:-|[0-9A-F]{64})$")))
                    throw new IOException("Invalid recovery hash.");
                var before = values[0];
                var after = values[1];
                if ((rel==Api && (before!=Original && before!=Bridge && before!=Alpha1Bridge && before!=Alpha2Bridge ||
                                  after!=Original && after!=Bridge && after!=Alpha1Bridge && after!=Alpha2Bridge)) ||
                    (rel==Backup && before!="-" && before!=Original))
                    throw new IOException("Unknown OpenVR recovery file.");
                var now = Digest(target);
                if (now==before) continue;
                if ((now!="-" && now!=after) || (before!="-" && Digest(old)!=before))
                    throw new IOException("Recovery conflict: "+rel);
                actions.Add(() => {
                    if (Digest(target)!=now) throw new IOException("File changed during recovery.");
                    if (now!="-") File.Move(target,At(dir+"/discard-"+Path.GetFileName(target)));
                    if (before!="-") {
                        if (Digest(old)!=before) throw new IOException("Backup changed during recovery.");
                        File.Move(old,target);
                    }
                });
            }
            var pluginDir = Path.GetDirectoryName(At(Receipt));
            if (plan[0]=="existing") Directory.CreateDirectory(pluginDir);
            foreach (var action in actions) action();
            for (int i=0;i<Managed.Length;i++)
                if (Digest(At(Managed[i]))!=plan[i+1].Split(':')[0]) throw new IOException("Recovery incomplete.");
            File.Delete(journal);
            foreach (var rel in Managed)
            {
                var name = Path.GetFileName(rel);
                File.Delete(At(dir+"/old-"+name));
                File.Delete(At(dir+"/discard-"+name));
                File.Delete(At(dir+"/"+(rel==Backup?"original":rel==Receipt?"new.txt":name)));
            }
            File.Delete(At(dir+"/restore"));
            if (!Directory.EnumerateFileSystemEntries(At(dir)).Any()) Directory.Delete(At(dir));
            if (plan[0]=="new" && Directory.Exists(pluginDir) && !Directory.EnumerateFileSystemEntries(pluginDir).Any())
                Directory.Delete(pluginDir);
        }

        // Never include input strings, raw logs, paths, configuration values or unknown file hashes.
        internal void Diagnostics(string destination)
        {
            var lines = new List<string> { "RenderX setup "+BuildVersion.Display,
                "Pending recovery: "+Pending().Any() };
            try {
                var state = new Installation(root);
                lines.Add("Integrity: OK");
                var version = state.installed ? state.previous[1] : "";
                lines.Add("Plugin: "+(!state.installed ? "absent" :
                    Regex.IsMatch(version,@"\Av[0-9]+\.[0-9]+\.[0-9]+(?:-(alpha|beta|rc)\.[0-9]+)?\z") ? version : "unknown"));
            } catch { lines.Add("Integrity: check required"); }
            try { Prerequisites(); lines.Add("BepInEx 5: detected"); }
            catch { lines.Add("BepInEx 5: check required"); }
            foreach (var key in new[]{"NVIDIA","ShortFuse"})
            {
                var model = Digest(At("BepInEx/RenderX.NR/"+key+"/nvngx_dlssnr.dll"));
                lines.Add(key+": "+(model=="-"?"missing":model==(key=="NVIDIA"?NrImport.NvidiaSha256:NrImport.ShortFuseSha256)?"verified":"unknown"));
            }
            lines.Add("Runtime sessions remaining: "+(Directory.Exists(At("BepInEx/RenderX.Runtime")) &&
                Directory.EnumerateDirectories(At("BepInEx/RenderX.Runtime")).Any()));
            using (var file = new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using (var writer = new StreamWriter(file))
                foreach (var line in lines) writer.WriteLine(line);
        }
    }
}
