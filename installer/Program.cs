using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace RenderX.Setup
{
    internal static class Program
    {
        internal static Action VrUnavailable;
        internal static Action Optional=delegate {};
        internal static Action<int,string> Report=delegate {};
        internal static CancellationToken CancelToken=CancellationToken.None;
        internal static void Execute(string[] args)
        {
            if (args.Length < 2) throw new ArgumentException("Expected operation and VaM directory.");
            using (var mutex = new Mutex(false, @"Local\RenderX.Setup"))
            {
                try { if (!mutex.WaitOne(0)) throw new IOException("RenderX Setup is busy."); }
                catch (AbandonedMutexException) { }
                try { Run(args); }
                finally { mutex.ReleaseMutex(); }
            }
        }

        static void Run(string[] args)
        {
            if (args[0]=="fetch")
            {
                Package package=args[1]=="bep"?Package.Bep:args[1]=="nvidia"?Package.Nvidia:
                    args[1]=="shortfuse"?Package.Community:null;
                if (package==null) throw new ArgumentException("Unknown package.");
                Console.WriteLine(package.Fetch(Report,CancelToken));
                return;
            }
            var install = new Installation(args[1],args[0]=="recover" || args[0]=="diagnostics");
            switch (args[0])
            {
                case "setup":
                    if (args.Length!=5 || (args[2]!="none" && args[2]!="nvidia" && args[2]!="shortfuse"))
                        throw new ArgumentException("setup DIR none|nvidia|shortfuse online|BEP_ZIP online|NR_FILE");
                    if (!install.HasLoader)
                    {
                        var bep=args[3]=="online"?Package.Bep.Fetch(Report,CancelToken):args[3];
                        CancelToken.ThrowIfCancellationRequested();
                        install.Bootstrap(bep);
                    }
                    CancelToken.ThrowIfCancellationRequested();
                    Report(0,"RenderX");
                    install.Change(false);
                    if (args[2]=="none") break;
                    Optional();
                    install=new Installation(args[1]);
                    bool sf=args[2]=="shortfuse";
                    string source=args[4];
                    if (!install.HasModel(sf) && source=="online")
                        source=(sf?Package.Community:Package.Nvidia).Fetch(Report,CancelToken);
                    CancelToken.ThrowIfCancellationRequested();
                    Report(100,"NR");
                    install.SelectModel(sf,source);
                    break;
                case "recover": install.Recover(); break;
                case "diagnostics":
                    if (args.Length!=3) throw new ArgumentException("Choose a new diagnostics file.");
                    install.Diagnostics(args[2]); break;
                case "status": Console.WriteLine(install.Status); break;
                case "install": install.Change(false); break;
                case "uninstall": install.Change(true); break;
                case "nvidia":
                case "shortfuse":
                    if (args.Length != 3) throw new ArgumentException("Select a runtime file.");
                    install.SelectModel(args[0]=="shortfuse",args[2]);
                    break;
                case "launch":
                case "check":
                    var info = install.Prepare();
                    try
                    {
                        if (args[0] == "launch")
                            Launch(info);
                    }
                    finally { Installation.CleanSession(info); }
                    break;
                default: throw new ArgumentException("Unknown operation.");
            }
        }

        // The bridge can report a failed VR start while Unity continues in desktop mode.
        static void Launch(ProcessStartInfo info)
        {
            string name=@"Local\RenderX.VR."+Guid.NewGuid().ToString("N");
            using (var failure=new EventWaitHandle(false,EventResetMode.ManualReset,name))
            {
                info.EnvironmentVariables["RENDERX_VR_FAILURE_EVENT"]=name;
                using (Process game=Process.Start(info))
                {
                    while (!game.WaitForExit(400) && !failure.WaitOne(0)) { }
                    bool failed=failure.WaitOne(0);
                    if (failed && VrUnavailable!=null) VrUnavailable();
                    game.WaitForExit();
                    if (game.ExitCode!=0) throw new IOException("VaM exit code "+game.ExitCode);
                    if (failed && VrUnavailable==null)
                        throw new IOException("VR startup failed. Connect your headset, check OpenXR and restart VaM.");
                }
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
            if (args.Length > 0)
            {
                try { Execute(args); return 0; }
                catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
            }
            Application.EnableVisualStyles();
            Application.Run(new SetupForm());
            return 0;
        }
    }
}
