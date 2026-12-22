using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.IO;
using UnityEngine;

namespace RenderX
{
    // Talks to the OFXR fork's provider API V4 (include/xrfg/provider_api.hpp, Hamakaze1s/OFXR-Bridge renderx/v1344).
    // The OpenXR layer lives in this process only while an XR session runs, so resolution is retried; when it is
    // missing or reports another version, Available stays false and nothing is written.
    // Status is read on the main thread (a short shared-memory copy). Requests may wait on the settings lock and
    // write the profile to disk, so they run on one worker thread, in order, and are never retried automatically.
    public sealed class OfxrClient : IDisposable
    {
        public const ulong FgEnabled = 1, NrEnabled = 1ul << 8, NrPreset = 1ul << 9, OverlayEnabled = 1ul << 32;
        public const ulong FgGeneration = 1ul << 1;   // fgGeneration: 0 OFXR, 1 FSR 3, 2 DLSS FG, 3 Hybrid, 4 RIFE

        [StructLayout(LayoutKind.Sequential)]
        public struct Neural
        {
            public uint size;
            public int enabled, preset, style;
            public float intensity, localStructure, localTone, globalTone, skinStructure;
            public int injectPoint;
            public float workingScale;
            public int secondPass, foveated;
            public float centerWidth, centerHeight, transition;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Settings
        {
            public uint size, reserved;
            public ulong mask, baseRevision;
            public int fgEnabled, fgGeneration, fgMultiplier, fgAuto, fgAutoMax, overlay;
            public Neural nr;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Status
        {
            public uint size, api;
            public Settings desired;
            public ulong revision, appliedRevision;
            public int connected, benchmark, afwOnly, independent, nrRunning, nrMissing, nrFallback;
            public uint generationState, frameMultiplier;
            public int telemetryValid;
            public float gameFps, outputFps, generatedFps, displayHz, gpuMs, ofxrMs;
            public ulong telemetryMs;
        }

        public const uint GenerationPaused = 2, MultiFrameUnsupported = 16;

        // OFXR's GenerationState values in which a guided generator falls back for lack of usable guides
        // (xrfg::is_guide_fallback_state): missing_motion, missing_depth, invalid_guides, invalid_stereo,
        // temporal_mismatch, output_mismatch, queue_mismatch. Under DLSS FG these mean no generated frames.
        public static bool IsGuideFallback(uint state) { return state == 3 || state == 4 || state == 5 || state == 6 || state == 13 || state == 14 || state == 15; }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint VersionFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int StatusFn(ref Status s);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int RequestFn(ref Settings s, out ulong revision);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr module, string name);

        private const string Layer = "XR_APILAYER_XRFrameBridge_diagnostic.dll";
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ScaleFn(int value, ulong expected, out ulong revision);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int MeterFn(int mask,int zh,int x,int y);
        private ScaleFn scaleFn;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int MeterStyleFn(int mask,int zh,int x,int y,int opacity,int size);
        private MeterStyleFn styleFn;
        public bool HasMeterStyle => styleFn != null;
        private MeterFn meterFn;
        public bool HasMeter => meterFn != null;
        public int Scale { get; private set; }
        public int Meter(int mask,bool zh,int x,int y,int opacity=100,int size=100) => HasMeterStyle ? styleFn(mask,zh?1:0,x,y,opacity,size) : HasMeter ? meterFn(mask,zh?1:0,x,y) : -1;
        // Private queue discriminators, never passed to the V4 ABI.
        public const ulong NativeScale = 1ul << 63, FrameMultiplier = 1ul << 62;
        // V10: multiplier of the active backend (OFXR stores one per backend) and the DLSS FG limit the session queried.
        private ScaleFn multiplierFn;
        public bool HasMultiplier => multiplierFn != null;
        public int Multiplier { get; private set; }   // requested; 0 without V10
        public int DlssMax { get; private set; }      // 0 until a DLSS FG session reports its limit
        private StatusFn statusFn;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NrStatusFn(out uint init, out uint create);
        private NrStatusFn nrStatusFn;
        public bool HasNrStatus => nrStatusFn != null;
        public enum NrProblem { None, Create, Evaluation, Other }
        internal NrProblem Problem;
        internal uint InitResult, CreateResult;
        internal bool Starting;
        internal string LayerFile { get; private set; }
        private float nrSince;

        // V4 still owns running/missing. Query the optional V9 only while an applied
        // request is inactive. A busy render thread must not turn a failure into success.
        private bool UpdateNr(Status s, float now)
        {
            var old = Problem;
            bool wasStarting = Starting;
            if (!HasStatus || s.desired.nr.preset != Current.desired.nr.preset ||
                Current.desired.nr.enabled == 0 || Current.nrRunning != 0 ||
                Current.nrMissing != 0 || Current.connected == 0 || Current.appliedRevision != Current.revision)
            {
                nrSince = now;
                Problem = NrProblem.None;
                InitResult = CreateResult = 0;
            }
            if (s.connected == 0 || s.desired.nr.enabled == 0 || s.nrRunning != 0 ||
                s.nrMissing != 0 || s.appliedRevision != s.revision)
            {
                Problem = NrProblem.None;
                Starting = false;
                InitResult = CreateResult = 0;
            }
            else
            {
                if (nrStatusFn != null)
                {
                    uint init, create;
                    int code = nrStatusFn(out init, out create);
                    if (code >= 0)
                    {
                        Problem = code <= 3 ? (NrProblem)code : NrProblem.Other;
                        InitResult = init;
                        CreateResult = create;
                    }
                }
                Starting = Problem == NrProblem.None && now - nrSince < 5f;
            }
            return old != Problem || wasStarting != Starting;
        }
        private RequestFn requestFn;
        private float nextResolve, nextPoll;
        private readonly Queue<Settings> pending = new Queue<Settings>();
        private Thread worker;
        private volatile bool stopping;
        private volatile int lastResult = 1;
        private long lastRevision;
        private int busy;

        public bool Available { get; private set; }
        public string Missing { get; private set; } = "not checked";
        public Status Current;
        public bool HasStatus { get; private set; }
        public bool Busy => Thread.VolatileRead(ref busy) > 0;
        // Last request result: 1 applied, 0 failed, -1 invalid, -2 changed elsewhere, -3 benchmark running.
        public int LastResult => lastResult;
        // Revision the last successful request was saved as; it is in effect once Current.appliedRevision reaches it.
        public ulong LastRevision => (ulong)Interlocked.Read(ref lastRevision);
        // The generation backend the runtime has applied, or -1 while a change is still being applied.
        public int AppliedGeneration => HasStatus && Current.appliedRevision == Current.revision ? Current.desired.fgGeneration : -1;
        public event Action Changed;

        // Main thread, every frame. Resolves the layer every 2 s until found, then reads status at 4 Hz.
        public void Update(bool force = false)
        {
            float now = Time.realtimeSinceStartup;
            if (!Available)
            {
                if (now < nextResolve) return;
                nextResolve = now + 2f;
                Resolve();
                if (!Available) return;
            }
            if (!force && now < nextPoll) return;
            nextPoll = now + 0.25f;
            var s = new Status { size = (uint)Marshal.SizeOf(typeof(Status)) };
            bool ok = statusFn(ref s) != 0;
            if (!ok) { HasStatus = false; Changed?.Invoke(); return; }
            bool differs = !HasStatus || s.revision != Current.revision || s.appliedRevision != Current.appliedRevision ||
                s.benchmark != Current.benchmark || s.afwOnly != Current.afwOnly || s.independent != Current.independent ||
                s.nrMissing != Current.nrMissing || s.nrFallback != Current.nrFallback || s.frameMultiplier != Current.frameMultiplier ||
                s.telemetryValid != Current.telemetryValid || s.connected != Current.connected || s.nrRunning != Current.nrRunning || s.generationState != Current.generationState ||
                Mathf.Abs(s.gameFps - Current.gameFps) >= 0.5f || Mathf.Abs(s.outputFps - Current.outputFps) >= 0.5f;
            ulong ignored;
            int scale = scaleFn == null ? 0 : scaleFn(0,s.revision,out ignored);
            differs |= scale != Scale;
            int packed = multiplierFn == null ? 0 : multiplierFn(0, s.revision, out ignored);
            if (packed >= 0)
            {
                int m = packed & 0xff, max = packed >> 8;
                differs |= m != Multiplier || max != DlssMax;
                Multiplier = m;
                DlssMax = max;
            }
            differs |= UpdateNr(s, now);
            Scale = scale;
            Current = s;
            HasStatus = true;
            if (differs) Changed?.Invoke();
        }

        public enum Model { Checking, Official, Community, Missing, Unknown, CommunityFp16, OfficialLegacy }
        public volatile Model ModelFile;
        public bool NrMissing => Current.nrMissing != 0 || ModelFile == Model.Missing;
        public static int ModelIndex(int preset)
        {
            // Default and C observed B output on 310.9.16, but are distinct stored requests.
            return preset == 1 || preset == 2 ? preset - 1 : -1;
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        private static extern uint GetModuleFileNameW(IntPtr module,System.Text.StringBuilder path,int size);
        public volatile int RuntimeMask;
        public int ActiveRuntime = -1, NextRuntime = -1;
        private string marker;
        public bool RuntimePending => RuntimeMask != 0 && ActiveRuntime != NextRuntime;
        private static Model Identify(string file)
        {
            if(!File.Exists(file)) return Model.Missing;
            try
            {
                using(var stream=File.OpenRead(file))
                using(var hash=System.Security.Cryptography.SHA256.Create())
                {
                    string hex=BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","");
                    return hex=="2BC19BC09A7B89DD44F73E2AC0108FCC586E2154BDD0830F242F4F040E28789F" ? Model.Official :
                            hex=="E16BCF15E16E13F527491CDF7845B2FE6521A738D8F7C9C721866A8496E1FC8E" ? Model.OfficialLegacy :
                            hex=="CDFA6C1EC784867182164C7836F324F087B5C9F374D0C9FE46F54999FEABF3ED" ? Model.CommunityFp16 :
                            hex=="984BEE0F775C277D5829B8FD6775D53A7B0F75396C852B3AAF06A18375F81014" ? Model.Community : Model.Unknown;
                }
            }
            catch(IOException) { return Model.Unknown; }
            catch(UnauthorizedAccessException) { return Model.Unknown; }
        }

        public bool SelectRuntime(int index)
        {
            if(index<0 || index>1 || (RuntimeMask & (1<<index))==0) return false;
            try
            {
                if(index==1)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(marker));
                    if(!File.Exists(marker)) using(File.Create(marker)) {}
                }
                else File.Delete(marker);
                NextRuntime=index;
                return true;
            }
            catch(IOException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }

        private void IdentifyModel(IntPtr module)
        {
            var path=new System.Text.StringBuilder(2048);
            uint length=GetModuleFileNameW(module,path,path.Capacity);
            if(length==0 || length>=path.Capacity){ModelFile=Model.Unknown;return;}
            LayerFile=path.ToString();
            string root=Path.Combine(BepInEx.Paths.BepInExRootPath,"RenderX.NR");
            marker=Path.Combine(root,"use-shortfuse");
            string file=Path.Combine(Path.GetDirectoryName(path.ToString()),"nvngx_dlssnr.dll");
            if(!File.Exists(file)) file=Path.Combine(BepInEx.Paths.GameRootPath,"nvngx_dlssnr.dll");
            var entry=GetProcAddress(module,"OFXR_RenderXRuntimeV8");
            // Freeze this process's choice before enabling buttons. Hashing stays off the UI thread.
            new Thread(()=>{
                try
                {
                    bool sf=entry!=IntPtr.Zero && ((VersionFn)Marshal.GetDelegateForFunctionPointer(entry,typeof(VersionFn)))()!=0;
                    Model primary=Identify(file);
                    bool official=primary==Model.Official || primary==Model.OfficialLegacy;
                    ModelFile=sf?Model.CommunityFp16:primary;
                    if(entry==IntPtr.Zero) return;
                    bool installed=sf || Identify(Path.Combine(Path.Combine(root,"ShortFuse"),"nvngx_dlssnr.dll"))==Model.CommunityFp16;
                    ActiveRuntime=sf?1:official?0:-1;
                    NextRuntime=ActiveRuntime;
                    RuntimeMask=(official?1:0)|(installed?2:0);
                }
                catch(Exception){ModelFile=Model.Unknown;}
            }){IsBackground=true,Name="RenderX model check"}.Start();
        }

        private void Resolve()
        {
            IntPtr module = GetModuleHandleW(Layer);
            if (module == IntPtr.Zero) { Missing = "OFXR layer not loaded"; return; }
            IntPtr version = GetProcAddress(module, "OFXR_GetProviderApiVersionV4");
            IntPtr status = GetProcAddress(module, "OFXR_GetStatusV4");
            IntPtr request = GetProcAddress(module, "OFXR_RequestSettingsV4");
            if (version == IntPtr.Zero || status == IntPtr.Zero || request == IntPtr.Zero) { Missing = "OFXR without RenderX API (official build?)"; return; }
            uint api = ((VersionFn)Marshal.GetDelegateForFunctionPointer(version, typeof(VersionFn)))();
            if (api != 4) { Missing = "OFXR API version " + api; return; }
            statusFn = (StatusFn)Marshal.GetDelegateForFunctionPointer(status, typeof(StatusFn));
            requestFn = (RequestFn)Marshal.GetDelegateForFunctionPointer(request, typeof(RequestFn));
            var scale = GetProcAddress(module,"OFXR_RenderXScaleV6");
            var nrStatus = GetProcAddress(module,"OFXR_RenderXNrStatusV9");
            if (nrStatus != IntPtr.Zero) nrStatusFn = (NrStatusFn)Marshal.GetDelegateForFunctionPointer(nrStatus,typeof(NrStatusFn));
            var style = GetProcAddress(module,"OFXR_RenderXMeterV7");
            if (style != IntPtr.Zero) styleFn = (MeterStyleFn)Marshal.GetDelegateForFunctionPointer(style,typeof(MeterStyleFn));
            var meter = GetProcAddress(module,"OFXR_RenderXMeterV6");
            if (scale != IntPtr.Zero) scaleFn = (ScaleFn)Marshal.GetDelegateForFunctionPointer(scale,typeof(ScaleFn));
            var multiplier = GetProcAddress(module,"OFXR_RenderXMultiplierV10");
            if (multiplier != IntPtr.Zero) multiplierFn = (ScaleFn)Marshal.GetDelegateForFunctionPointer(multiplier,typeof(ScaleFn));
            if (meter != IntPtr.Zero) meterFn = (MeterFn)Marshal.GetDelegateForFunctionPointer(meter,typeof(MeterFn));
            IdentifyModel(module);
            Available = true;
            Missing = null;
            nextPoll = 0f;
        }

        // Queue a masked change based on the last status read; a newer revision elsewhere makes it fail with -2.
        public bool Request(ulong mask, Func<Settings, Settings> edit)
        {
            if (!Available || !HasStatus || Current.benchmark != 0) return false;
            var next = edit(Current.desired);
            next.size = (uint)Marshal.SizeOf(typeof(Settings));
            next.nr.size = (uint)Marshal.SizeOf(typeof(Neural));
            next.mask = mask;
            next.baseRevision = Current.revision;
            lock (pending)
            {
                pending.Enqueue(next);
                Interlocked.Increment(ref busy);
                if (worker == null)
                {
                    worker = new Thread(Work) { IsBackground = true, Name = "RenderX OFXR requests" };
                    worker.Start();
                }
                Monitor.Pulse(pending);
            }
            nextPoll = 0f;
            return true;
        }

        // Blocking request on the calling thread (shutdown only: the worker may already be gone). Reads a fresh status
        // first. Returns the result code, 0 when unavailable.
        public int RequestNow(ulong mask, Func<Settings, Settings> edit)
        {
            if (!Available) return 0;
            var s = new Status { size = (uint)Marshal.SizeOf(typeof(Status)) };
            try
            {
                if (statusFn(ref s) == 0 || s.benchmark != 0) return 0;
                var next = edit(s.desired);
                next.size = (uint)Marshal.SizeOf(typeof(Settings));
                next.nr.size = (uint)Marshal.SizeOf(typeof(Neural));
                next.mask = mask;
                next.baseRevision = s.revision;
                ulong revision;
                return requestFn(ref next, out revision);
            }
            catch (Exception) { return 0; }
        }

        private void Work()
        {
            while (true)
            {
                Settings next;
                lock (pending)
                {
                    while (pending.Count == 0 && !stopping) Monitor.Wait(pending);
                    if (stopping) return;
                    next = pending.Dequeue();
                }
                ulong revision = 0;
                int r;
                try
                {
                    r = next.mask == NativeScale ? scaleFn((int)next.reserved,next.baseRevision,out revision) :
                        next.mask == FrameMultiplier ? multiplierFn((int)next.reserved,next.baseRevision,out revision) :
                        requestFn(ref next, out revision);
                }
                catch (Exception) { r = 0; }
                if (r == 1) Interlocked.Exchange(ref lastRevision, (long)revision);
                lastResult = r;
                Interlocked.Decrement(ref busy);
            }
        }

        public void Dispose()
        {
            lock (pending) { stopping = true; pending.Clear(); Monitor.Pulse(pending); }
            if (worker != null && !worker.Join(2000)) Debug.LogWarning("[RenderX] OFXR request thread still busy at shutdown");
            worker = null;
            Available = false;
        }
    }
}
