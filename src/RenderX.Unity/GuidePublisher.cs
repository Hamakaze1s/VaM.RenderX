using System;
using System.IO;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace RenderX
{
    // Publishes motion vectors and depth to OFXR (fork provider API V5) through RenderXGuides.dll.
    // Camera mode (P7.1): a command buffer on the VR camera (CameraEvent.AfterForwardAlpha, while its MSAA depth buffer is
    // still bound) runs the native pass, which resolves that depth and derives camera motion vectors from it with this
    // frame's and the previous frame's per-eye view and projection; objects moving on
    // their own (people, hair, cloth) get camera motion only. Synthetic mode (P7.0): publishes zero vectors and far
    // depth, for plumbing checks only.
    // Main thread only. Reset: first frame, after Stop, when the eye texture changes, and on camera jumps (teleport,
    // scene load). Bypass: not adding the component, or Stop(); rendering is never modified either way.
    // Lifecycle (P7.6b, resident): waiting for XR and a stereo main camera -> publishing <-> paused (user). While
    // running it follows the main camera: a destroyed or replaced camera is rebound (command buffer moved, new native
    // registration and history); the XR device going inactive suspends (command buffer removed, stream retired) and
    // the publisher starts again once XR and a camera are back. A native stop (fault) is retried (see Monitor).
    // Without a consumer (no OFXR layer, or OFXR declining guides) the native side skips the pass (Idle).
    public sealed class GuidePublisher : MonoBehaviour
    {
        public enum Source { Camera, Synthetic }

        [StructLayout(LayoutKind.Sequential)]
        public struct Status
        {
            public long events, published, notLoaded, notReady, disabled, invalid, failed;
            public int lastResult, layerVersion;
            public ulong lastPublication;
            public int intakeValid, registryValid;
            public ulong intakeCalls, intakePublished, intakeFailed, intakeTransports;
            public int intakeLastResult;
            public uint intakeLastHresult;
            public ulong regPublished, regDepth, regInvalid, regSnapshotFailures, regResolveCalls, regMissing, regStale,
                regQueueMismatches, regMatched, regTemporal, regInvalidRejections, regUsed;
            public uint regStatus;
            public uint sourceFormat, sourceSamples, sourceBind, sourceWidth, sourceHeight, lastHresult;
            public int step, faults;
            public uint passUs, publishUs;
            public int mode, stopReason;
            public long consecutiveFailures, sinceLastPublishMs, staleRetires;
            public int generation, inject;
            public uint eventThread, registerThread;
            public long idle;
            public uint copyUs;
            public int depthHookInstalled;
            public long depthSeen, depthHooked, depthHookRefused;
            public uint lastDepthWidth, lastDepthHeight, lastDepthBind;
            public uint cameraUs;
        }

        public const int GridX = 16, GridY = 8;
        public static readonly string[] RegistryStatus = { "disabled", "waiting_for_dlss", "output_not_direct", "queue_mismatch",
            "invalid_input", "temporal_mismatch", "used", "waiting_for_depth", "native_unavailable", "multi_frame_unsupported",
            "native_evaluate_failed", "native_resizing", "half_rate_guides" };

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SetupFn(IntPtr motion, IntPtr depth, uint width, uint height, int inverted);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CameraFn(IntPtr deviceTexture, int flip);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void FrameFn(int slot, float dt, float near, float far, int reset, float[] reproj);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr EventFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int IdFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void VoidFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void IntFn(int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void RenderEventFn(int id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int SamplesFn(float[] motion, float[] depth);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int StatusFn(out Status s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] private static extern IntPtr GetProcAddress(IntPtr module, string name);

        public ManualLogSource Log;
        public Source Mode = Source.Camera;
        public bool StartPaused;
        public bool DepthHook = true;   // -renderxNoDepthHook turns it off
        public bool MeasureCamera;      // tests: time the VR camera's rendering on the GPU (Status.cameraUs)
        private CommandBuffer timingBegin, timingEnd;
        private Camera timingCamera;

        private void AttachTiming(Camera c)
        {
            DetachTiming();
            timingBegin = new CommandBuffer { name = "RenderX camera timing begin" };
            timingEnd = new CommandBuffer { name = "RenderX camera timing end" };
            timingBegin.IssuePluginEvent(renderEvent, 1000);
            timingEnd.IssuePluginEvent(renderEvent, 1001);
            c.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, timingBegin);
            c.AddCommandBuffer(CameraEvent.AfterEverything, timingEnd);
            timingCamera = c;
        }

        private void DetachTiming()
        {
            if (timingCamera)
            {
                timingCamera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, timingBegin);
                timingCamera.RemoveCommandBuffer(CameraEvent.AfterEverything, timingEnd);
            }
            if (timingBegin != null) timingBegin.Release();
            if (timingEnd != null) timingEnd.Release();
            timingBegin = timingEnd = null;
            timingCamera = null;
        }       // the user's saved Guides OFF: start registered but paused
        public bool FlipRows = true;   // OpenComposite's patch copies Unity's eye texture upside down into the swapchain

        private CameraFn cameraFn;
        private FrameFn frameFn;
        private SamplesFn samplesFn;
        private StatusFn statusFn;
        private VoidFn sampleFn;
        private IntPtr renderEvent;
        private IdFn retireFn;
        private IdFn sampleSlotFn;
        private readonly float[] slotAngle = new float[256], slotTranslation = new float[256], slotPixels = new float[256];
        private readonly float[] slotReproj = new float[256 * 32];
        private Camera eye;
        private CommandBuffer commands;
        private int slot;
        private bool reset = true, running, stopped;
        private readonly Matrix4x4[] previousView = new Matrix4x4[2], previousProjection = new Matrix4x4[2];
        private bool havePrevious;
        private readonly float[] reproj = new float[32];

        public string Error { get; private set; }
        // Initialised and not stopped. It says nothing about whether guides reach OFXR: see Publishing.
        public bool Running => running;
        public Camera Eye => eye;
        public int Resets { get; private set; }

        // Camera mode only. Pausing retires the OFXR stream (OFXR falls back as without guides); resuming starts a new
        // history with a reset.
        public bool Paused
        {
            get { return paused; }
            set
            {
                if (value == paused || !running || Mode != Source.Camera) return;
                paused = value;
                publishedAt = matchedAt = -1f;   // Publishing again needs a publication after this change
                if (paused)
                {
                    commands.Clear();
                    GL.IssuePluginEvent(renderEvent, retireFn());
                }
                else Register();
                Log.LogInfo("guides " + (paused ? "paused" : "resumed"));
            }
        }
        private bool paused;

        private void Awake()
        {
            string dll = Path.Combine(Path.GetDirectoryName(typeof(GuidePublisher).Assembly.Location), "RenderXGuides.dll");
            IntPtr module = LoadLibraryW(dll);
            if (module == IntPtr.Zero) { Error = "cannot load " + dll + " error " + Marshal.GetLastWin32Error(); return; }

            cameraFn = Bind<CameraFn>(module, "RxGuidesCamera");
            frameFn = Bind<FrameFn>(module, "RxGuidesFrame");
            samplesFn = Bind<SamplesFn>(module, "RxGuidesSamples");
            statusFn = Bind<StatusFn>(module, "RxGuidesStatus");
            sampleFn = Bind<VoidFn>(module, "RxGuidesSample");
            var eventFn = Bind<EventFn>(module, "RxGuidesEvent");
            retireFn = Bind<IdFn>(module, "RxGuidesRetireId");
            sampleSlotFn = Bind<IdFn>(module, "RxGuidesSampleSlot");
            if (cameraFn == null || frameFn == null || samplesFn == null || statusFn == null || sampleFn == null ||
                eventFn == null || retireFn == null) { Error = "RenderXGuides.dll exports missing"; return; }
            renderEvent = eventFn();
            hookFn = Bind<CameraFn>(module, "RxGuidesInstallDepthHook");
            hookSizeFn = Bind<SizeFn>(module, "RxGuidesSetDepthHookSize");
            Camera.onPreRender += OnPre;
        }

        private CameraFn hookFn;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SizeFn(int width, int height);
        private SizeFn hookSizeFn;
        private int hookW, hookH;

        // The hook changes depth buffers of the double-wide eye size only; kept current as the eye size changes.
        private void UpdateHookSize()
        {
            if (hookSizeFn == null || !DepthHook || Mode != Source.Camera) return;
            int w = 2 * XRSettings.eyeTextureWidth, h = XRSettings.eyeTextureHeight;
            if (w == hookW && h == hookH) return;
            hookW = w; hookH = h;
            hookSizeFn(w, h);
        }

        // Fields are set right after AddComponent (Awake has run by then). The depth SRV hook must be in place before
        // Unity creates the VR eye buffers.
        private void Start()
        {
            if (Error != null || !DepthHook || Mode != Source.Camera) return;
            UpdateHookSize();
            int installed = hookFn != null ? hookFn(Texture2D.whiteTexture.GetNativeTexturePtr(), 0) : 0;
            Log.LogInfo("guides depth hook " + (installed != 0 ? "installed" : "not installed") + " (XR active=" + XRSettings.isDeviceActive +
                " eye=" + XRSettings.eyeTextureWidth + "x" + XRSettings.eyeTextureHeight + ")");
        }

        private static T Bind<T>(IntPtr module, string name) where T : class
        {
            IntPtr p = GetProcAddress(module, name);
            return p == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        private bool waitingForStereo;
        private void Update()
        {
            UpdateHookSize();
            if (running) { if (Follow()) Monitor(); return; }
            if (Error != null || stopped) return;
            if (!XRSettings.enabled || !XRSettings.isDeviceActive) return;
            Camera c = Camera.main;
            if (!c || !c.stereoEnabled) return;
            var desc = XRSettings.eyeTextureDesc;
            if (desc.width != 2 * XRSettings.eyeTextureWidth || desc.dimension != UnityEngine.Rendering.TextureDimension.Tex2D)
            {
                // Unity can change the reported eye size one update before replacing the
                // render target. Do not permanently disable guides during that transition.
                if (!waitingForStereo)
                    Log.LogWarning("guides waiting for double-wide stereo: " + desc.width + "x" + desc.height +
                        " " + desc.dimension + " eye=" + XRSettings.eyeTextureWidth + "x" + XRSettings.eyeTextureHeight);
                waitingForStereo = true;
                return;
            }
            waitingForStereo = false;
            if (Mode == Source.Camera)
            {
                if (cameraFn(Texture2D.whiteTexture.GetNativeTexturePtr(), FlipRows ? 1 : 0) == 0) { Error = "camera mode refused"; return; }
                commands = new CommandBuffer { name = "RenderX guides" };
                c.AddCommandBuffer(CameraEvent.AfterForwardAlpha, commands);
                if (MeasureCamera) AttachTiming(c);
            }
            eye = c;
            running = true;
            if (Mode == Source.Camera && StartPaused) { paused = true; StartPaused = false; commands.Clear(); }
            Starts++;
            reset = true;
            havePrevious = false;
            lastPublished = -1;
            lastMatched = 0;
            publishedAt = matchedAt = -1f;
            Log.LogInfo("guides start mode=" + Mode + " eye=" + desc.width + "x" + desc.height + " camera=" + c.name + " near=" + c.nearClipPlane +
                " far=" + c.farClipPlane + " reversedZ=" + SystemInfo.usesReversedZBuffer + " flip=" + FlipRows);
        }

        // ---- lifecycle ----
        public int Starts { get; private set; }
        public int Rebinds { get; private set; }
        public int Suspends { get; private set; }
        // No consumer: the native side skips its pass (OFXR declined guides, or no OFXR layer).
        public bool Idle => running && !paused && (Last.lastResult == -3 || Last.lastResult == -100);

        // Keeps the command buffer on the current stereo main camera. Returns false when it suspended.
        private bool Follow()
        {
            if (Mode != Source.Camera) return true;
            if (!XRSettings.enabled || !XRSettings.isDeviceActive) { Suspend("XR device inactive"); return false; }
            Camera c = Camera.main;
            bool lost = !eye || !eye.isActiveAndEnabled;
            if (!lost && (!c || c == eye || !c.stereoEnabled)) return true;
            if (!c || !c.stereoEnabled) { Suspend("main camera lost"); return false; }
            var desc = XRSettings.eyeTextureDesc;
            if (desc.width != 2 * XRSettings.eyeTextureWidth) { Suspend("eye texture no longer double-wide"); return false; }
            if (eye && commands != null) eye.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, commands);
            Log.LogWarning("guides rebinding from " + (eye ? eye.name : "destroyed camera") + " to " + c.name);
            eye = c;
            if (commands != null) eye.AddCommandBuffer(CameraEvent.AfterForwardAlpha, commands);
            Rebinds++;
            if (!paused) Register();
            return true;
        }

        // Back to waiting: the command buffer comes off the camera and the stream is retired; Update starts again
        // when XR and a stereo main camera are back. The user's pause is kept.
        private void Suspend(string why)
        {
            if (commands != null)
            {
                if (eye) eye.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, commands);
                commands.Release();
                commands = null;
            }
            GL.IssuePluginEvent(renderEvent, retireFn());
            running = false;
            Faulted = false;
            publishedAt = matchedAt = -1f;
            StartPaused = paused;
            paused = false;
            Suspends++;
            Log.LogWarning("guides suspended: " + why);
        }

        // ---- health ----
        // Read from the native status at 4 Hz. Publishing: the native side runs and its published count grew within the
        // last second. Matched: OFXR matched a publication within the last 2 s (it only matches while a generator asks
        // for guides). Faulted: running and not paused, but the native side stopped publishing (caught fault); after
        // 10 s the registration is retried, at most 3 times until it has published healthily for 30 s again.
        public bool Publishing => running && !paused && publishedAt >= 0f && Time.realtimeSinceStartup - publishedAt < 1f;
        public bool Matched => Publishing && matchedAt >= 0f && Time.realtimeSinceStartup - matchedAt < 2f;
        public bool Faulted { get; private set; }
        public int Retries { get; private set; }
        public Status Last;
        private long lastPublished = -1;
        private ulong lastMatched;
        private float publishedAt = -1f, matchedAt = -1f, nextMonitor, faultedAt, healthySince = -1f;
        private int retryBudget = 3;
        private string lastState;

        private void Monitor()
        {
            float now = Time.realtimeSinceStartup;
            if (now < nextMonitor) return;
            nextMonitor = now + 0.25f;
            if (!ReadStatus(out Last)) return;
            if (Last.published != lastPublished) { if (lastPublished >= 0) publishedAt = now; lastPublished = Last.published; }
            if (Last.regMatched != lastMatched) { if (lastMatched != 0) matchedAt = now; lastMatched = Last.regMatched; }
            if (paused) { Faulted = false; healthySince = -1f; lastState = "paused"; return; }
            bool down = Last.mode == 0 && Mode == Source.Camera;
            if (down && !Faulted)
            {
                Faulted = true;
                faultedAt = now;
                healthySince = -1f;
                Log.LogError("guides stopped by the native side: reason=" + Last.stopReason + " faults=" + Last.faults + " step=" + Last.step +
                    " hr=0x" + Last.lastHresult.ToString("x8") + (retryBudget > 0 ? "; retrying in 10 s" : "; no retries left"));
            }
            if (Faulted && retryBudget > 0 && now - faultedAt >= 10f)
            {
                retryBudget--;
                Retries++;
                Faulted = false;
                Log.LogWarning("guides retry " + Retries + " (left " + retryBudget + ")");
                Register();
            }
            string state = Faulted ? "faulted" : Publishing ? "publishing" : Idle ? "idle (no consumer)" : "starting";
            if (state != lastState)
            {
                lastState = state;
                Log.LogInfo("guides state " + state + " published=" + Last.published + " idleFrames=" + Last.idle + " passUs=" + Last.passUs + " copyUs=" + Last.copyUs +
                    " depth seen=" + Last.depthSeen + " hooked=" + Last.depthHooked + " refused=" + Last.depthHookRefused + " last=" + Last.lastDepthWidth + "x" +
                    Last.lastDepthHeight + " bind=0x" + Last.lastDepthBind.ToString("x") + " source bind=0x" + Last.sourceBind.ToString("x") +
                    " publishUs=" + Last.publishUs + " last=" + Last.lastResult);
            }
            if (Publishing)
            {
                if (healthySince < 0f) healthySince = now;
                if (now - healthySince >= 30f && retryBudget < 3) { retryBudget = 3; Log.LogInfo("guides healthy for 30 s; retry budget restored"); }
            }
            else healthySince = -1f;
        }

        // A new native registration (new generation: a retire still queued for the old one is ignored) and a new history.
        private void Register()
        {
            if (Mode == Source.Camera) cameraFn(Texture2D.whiteTexture.GetNativeTexturePtr(), FlipRows ? 1 : 0);
            publishedAt = matchedAt = -1f;
            reset = true;
            havePrevious = false;
        }

        // Largest per-eye camera change between the last two frames: degrees and metres (tests use it to tell a
        // static headset from a moving one).
        public float FrameAngle { get; private set; }
        public float FrameTranslation { get; private set; }
        // Largest motion in output pixels the last frame's reprojection gives static content at 1 m and at the far
        // plane, over the centre and four points at +-0.8 NDC of both eyes. It includes projection changes, which the
        // angle and translation above do not.
        public float FramePixels { get; private set; }

        // Camera mode: this frame's matrices and the event go into the command buffer before the camera renders.
        private void OnPre(Camera c)
        {
            if (!running || paused || c != eye || Mode != Source.Camera || commands == null) return;
            float[] matrices = Reprojection(c);
            slot = (slot + 1) & 255;
            if (reset) Resets++;
            frameFn(slot, Time.unscaledDeltaTime * 1000f, c.nearClipPlane, c.farClipPlane, reset ? 1 : 0, matrices);
            slotAngle[slot] = FrameAngle;
            slotTranslation[slot] = FrameTranslation;
            slotPixels[slot] = FramePixels;
            Array.Copy(matrices, 0, slotReproj, slot * 32, 32);
            reset = false;
            commands.Clear();
            commands.IssuePluginEvent(renderEvent, slot);
        }

        // Per eye: previous clip = Pprev * (Vprev * Vcur^-1) * Pcur^-1 * current clip, in double precision, with Unity's
        // GPU projection for a non-flipped target (D3D depth range, y up). Large camera jumps reset the history.
        private float[] Reprojection(Camera c)
        {
            bool jump = false;
            float angle = 0f, translation = 0f, pixels = 0f;
            for (int e = 0; e < 2; e++)
            {
                var which = e == 0 ? Camera.StereoscopicEye.Left : Camera.StereoscopicEye.Right;
                Matrix4x4 view = c.GetStereoViewMatrix(which);
                Matrix4x4 projection = GL.GetGPUProjectionMatrix(c.GetStereoProjectionMatrix(which), false);
                if (!havePrevious) { previousView[e] = view; previousProjection[e] = projection; }
                var relative = D4.From(previousView[e]) * D4.From(view).Inverse();
                if (relative.Translation() > 0.5 || relative.Angle() > 30.0) jump = true;
                angle = Mathf.Max(angle, (float)relative.Angle());
                translation = Mathf.Max(translation, (float)relative.Translation());
                var m = D4.From(previousProjection[e]) * relative * D4.From(projection).Inverse();
                m.CopyTo(reproj, e * 16);
                Vector4 metre = projection * new Vector4(0f, 0f, -1f, 1f);
                pixels = Mathf.Max(pixels, m.MaxPixelShift(metre.z / metre.w, XRSettings.eyeTextureWidth, XRSettings.eyeTextureHeight));
                previousView[e] = view;
                previousProjection[e] = projection;
            }
            if (jump && havePrevious)
            {
                reset = true;
                for (int i = 0; i < 2; i++) D4.Identity().CopyTo(reproj, i * 16);
            }
            havePrevious = true;
            FrameAngle = angle;
            FrameTranslation = translation;
            FramePixels = jump ? 0f : pixels;
            return reproj;
        }

        public bool ReadStatus(out Status s)
        {
            s = default(Status);
            return statusFn != null && statusFn(out s) != 0;
        }

        public void RequestSamples() { if (sampleFn != null) sampleFn(); }

        // The two row-major reprojection matrices the native pass used for the frame of the last grid sample.
        public bool SampledFrameReprojection(float[] target)
        {
            int s = sampleSlotFn != null ? sampleSlotFn() : -1;
            if (s < 0) return false;
            Array.Copy(slotReproj, (s & 255) * 32, target, 0, 32);
            return true;
        }

        // Camera change of the frame the last grid sample was taken from: degrees, metres, and the largest motion in
        // pixels its reprojection gives static content (FramePixels); false when unknown.
        public bool SampledFrameMotion(out float degrees, out float metres, out float pixels)
        {
            degrees = metres = pixels = 0f;
            int s = sampleSlotFn != null ? sampleSlotFn() : -1;
            if (s < 0) return false;
            degrees = slotAngle[s & 255];
            metres = slotTranslation[s & 255];
            pixels = slotPixels[s & 255];
            return true;
        }

        public int ReadSamples(float[] motion, float[] depth) { return samplesFn != null ? samplesFn(motion, depth) : 0; }

        // Stops publishing; the native side retires the OFXR stream on the render thread and releases its references.
        public void Stop()
        {
            if (!running) return;
            running = false;
            stopped = true;   // stays stopped; a new component starts again
            if (commands != null)
            {
                if (eye) eye.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, commands);
                commands.Release();
                commands = null;
            }
            GL.IssuePluginEvent(renderEvent, retireFn());
            Log.LogInfo("guides stopped");
        }

        private void OnDestroy()
        {
            DetachTiming();
            Camera.onPreRender -= OnPre;
            Stop();
        }

        // Minimal double 4x4 (row-major) for the reprojection products.
        private struct D4
        {
            private double[] m;

            public static D4 Identity()
            {
                var r = new D4 { m = new double[16] };
                r.m[0] = r.m[5] = r.m[10] = r.m[15] = 1;
                return r;
            }

            public static D4 From(Matrix4x4 a)
            {
                var r = new D4 { m = new double[16] };
                for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) r.m[i * 4 + j] = a[i, j];
                return r;
            }

            public static D4 operator *(D4 a, D4 b)
            {
                var r = new D4 { m = new double[16] };
                for (int i = 0; i < 4; i++)
                    for (int j = 0; j < 4; j++)
                    {
                        double s = 0;
                        for (int k = 0; k < 4; k++) s += a.m[i * 4 + k] * b.m[k * 4 + j];
                        r.m[i * 4 + j] = s;
                    }
                return r;
            }

            public D4 Inverse()
            {
                var a = (double[])m.Clone();
                var r = Identity();
                for (int col = 0; col < 4; col++)
                {
                    int pivot = col;
                    for (int row = col + 1; row < 4; row++) if (Math.Abs(a[row * 4 + col]) > Math.Abs(a[pivot * 4 + col])) pivot = row;
                    if (pivot != col)
                        for (int k = 0; k < 4; k++)
                        {
                            double t = a[col * 4 + k]; a[col * 4 + k] = a[pivot * 4 + k]; a[pivot * 4 + k] = t;
                            t = r.m[col * 4 + k]; r.m[col * 4 + k] = r.m[pivot * 4 + k]; r.m[pivot * 4 + k] = t;
                        }
                    double d = a[col * 4 + col];
                    if (Math.Abs(d) < 1e-300) return Identity();
                    for (int k = 0; k < 4; k++) { a[col * 4 + k] /= d; r.m[col * 4 + k] /= d; }
                    for (int row = 0; row < 4; row++)
                    {
                        if (row == col) continue;
                        double f = a[row * 4 + col];
                        if (f == 0) continue;
                        for (int k = 0; k < 4; k++) { a[row * 4 + k] -= f * a[col * 4 + k]; r.m[row * 4 + k] -= f * r.m[col * 4 + k]; }
                    }
                }
                return r;
            }

            public float MaxPixelShift(float metreDepth, double eyeWidth, double height)
            {
                double best = 0;
                double[] xs = { 0, -0.8, 0.8, -0.8, 0.8 }, ys = { 0, -0.8, -0.8, 0.8, 0.8 }, zs = { metreDepth, 0 };
                for (int i = 0; i < 5; i++)
                    foreach (double z in zs)
                    {
                        double x = m[0] * xs[i] + m[1] * ys[i] + m[2] * z + m[3];
                        double y = m[4] * xs[i] + m[5] * ys[i] + m[6] * z + m[7];
                        double w = m[12] * xs[i] + m[13] * ys[i] + m[14] * z + m[15];
                        if (Math.Abs(w) < 1e-12) continue;
                        double dx = (x / w - xs[i]) * eyeWidth * 0.5, dy = (y / w - ys[i]) * height * 0.5;
                        best = Math.Max(best, Math.Sqrt(dx * dx + dy * dy));
                    }
                return (float)best;
            }

            public double Translation() { return Math.Sqrt(m[3] * m[3] + m[7] * m[7] + m[11] * m[11]); }

            public double Angle()
            {
                double trace = m[0] + m[5] + m[10];
                return Math.Acos(Math.Max(-1.0, Math.Min(1.0, (trace - 1.0) / 2.0))) * 180.0 / Math.PI;
            }

            public void CopyTo(float[] target, int offset)
            {
                for (int i = 0; i < 16; i++) target[offset + i] = (float)m[i];
            }
        }
    }
}
