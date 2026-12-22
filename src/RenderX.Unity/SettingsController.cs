using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;

namespace RenderX
{
    // Owns OFXR and guide safety independently of the HUD. One request at a time, including completion polling.
    public sealed class SettingsController : MonoBehaviour
    {
        public ManualLogSource Log;
        public readonly OfxrClient Ofxr = new OfxrClient();
        public event Action Changed;
        public string Message => message;
        private string message = "";
        private bool wasBusy;
        private int pendingPreference = -1;
        public bool Locked => wasBusy || Ofxr.Busy || pauseAfterRequest || pauseRevision != 0;
        private void Refresh() { Changed?.Invoke(); }
        // Set by the plugin when guide publication runs; the guides button stays disabled otherwise.
        public GuidePublisher Guides;
        // Persisted in BepInEx/config (P7.6b): the Guides switch, and whether the user wants DLSS FG. OFXR's own profile
        // is left on Hybrid when RenderX shuts down (so a start without RenderX never runs DLSS FG without guides);
        // RenderX switches to DLSS FG itself once its guides have been healthy for 3 s, and stops doing so for the
        // session after 3 fallbacks within 2 minutes.
        public BepInEx.Configuration.ConfigEntry<bool> GuidesEnabled, PreferDlssFg;

        private void Update()
        {
            bool completed = wasBusy && !Ofxr.Busy;
            var previous = Ofxr.Problem;
            Ofxr.Update(completed);
            if (Log != null && previous != Ofxr.Problem && Ofxr.Problem != OfxrClient.NrProblem.None)
                Log.LogWarning("NR failure=" + Ofxr.Problem + " runtime=" + Ofxr.ModelFile +
                    " init=0x" + Ofxr.InitResult.ToString("X8") + " create=0x" + Ofxr.CreateResult.ToString("X8"));
            if (completed) { wasBusy = false; OnRequestDone(); }
            // Guide safety runs whether or not the menu exists (it is built only once a scene is up).
            PauseWhenHybridApplied();
            ObserveBackendChange();
            if (completed && Ofxr.LastResult != 1) guardRequestedHybrid = false;
            GuardDlssFg();
            RestoreDlssFg();
            int guideState = !Guides ? 0 : Guides.Paused ? 1 : Guides.Faulted ? 2 : Guides.Publishing ? 3 : Guides.Idle ? 5 : Guides.Running ? 4 : 6;
            if (guideState != lastGuideState) { lastGuideState = guideState; Refresh(); }
        }

        private float dlssWithoutGuidesSince = -1f;

        // DLSS FG generates nothing without RenderX's guides, and OFXR's bypass then shows a black image in VaM
        // (2026-12-17). Guides count as present only on evidence: the native side published within the last second and,
        // while frame generation is on and not paused, OFXR matched a publication within the last 2 s, and OFXR does not
        // report a guide fallback state with DLSS FG applied. Without that for GuardSeconds under DLSS FG, fall back to Hybrid
        // (which works without guides).
        public bool GuidesHealthy
        {
            get
            {
                if (!Guides || !Guides.Publishing) return false;
                var s = Ofxr.Current;
                bool generating = Ofxr.HasStatus && s.desired.fgEnabled != 0 && s.generationState != OfxrClient.GenerationPaused;
                if (generating && Ofxr.AppliedGeneration == 2 && OfxrClient.IsGuideFallback(s.generationState)) return false;
                return Guides.Matched || !generating;
            }
        }
        public int Fallbacks { get; private set; }
        // Tests of OFXR's own watchdog switch these off (WatchdogTest); always on otherwise.
        public bool GuardEnabled = true, LeaveHybridOnExit = true;
        public int Restores { get; private set; }
        public bool RestoreBlocked => restoreBlocked;
        private readonly List<float> recentFallbacks = new List<float>();
        private bool restoreBlocked;
        private float healthyHybridSince = -1f;

        // Returns to DLSS FG when the user wants it, OFXR runs Hybrid, frame generation is on and the guides have been
        // healthy for 3 s: at start-up and after a fallback. Not after Guides on: turning Guides off clears the wish.
        private void RestoreDlssFg()
        {
            bool live = Ofxr.Available && Ofxr.HasStatus && Ofxr.Current.connected != 0 && Ofxr.Current.benchmark == 0;
            bool want = PreferDlssFg != null && PreferDlssFg.Value && !restoreBlocked;
            bool ready = live && want && Ofxr.Current.desired.fgEnabled != 0 && Ofxr.Current.desired.fgGeneration == 3 && Ofxr.AppliedGeneration == 3 &&
                Guides && !Guides.Paused && Guides.Publishing && GuidesHealthy && !Ofxr.Busy && pauseRevision == 0 && !pauseAfterRequest;
            if (!ready) { healthyHybridSince = -1f; return; }
            float now = Time.realtimeSinceStartup;
            if (healthyHybridSince < 0f) { healthyHybridSince = now; return; }
            if (now - healthyHybridSince < 3f) return;
            healthyHybridSince = -1f;
            Restores++;
            Log.LogInfo("menu returning to DLSS FG (guides healthy 3 s)");
            Send("generation=2 (preferred)", OfxrClient.FgGeneration, x => { x.fgGeneration = 2; return x; });
        }

        // Leaves OFXR's saved profile on Hybrid: without RenderX nothing would guard DLSS FG at the next start.
        private void OnApplicationQuit() { LeaveHybrid("quit"); }

        private bool leftHybrid;
        private void LeaveHybrid(string why)
        {
            if (leftHybrid || !LeaveHybridOnExit || !Ofxr.Available || !Ofxr.HasStatus || Ofxr.Current.desired.fgGeneration != 2) return;
            leftHybrid = true;
            lastRequestedGeneration = 3;
            int r = Ofxr.RequestNow(OfxrClient.FgGeneration, x => { x.fgGeneration = 3; return x; });
            if (Log != null) Log.LogInfo("menu left OFXR on Hybrid at " + why + " result=" + r);
        }
        // Health is judged on evidence (publications, OFXR matches and state), so the window can be short: about one
        // second to notice plus this.
        public const float GuardSeconds = 2f;
        private int lastGuideState = -1;

        // OFXR's own watchdog (fork 7bb7ea1) also leaves DLSS FG after 2 s without usable guides. A switch from DLSS FG
        // to Hybrid that RenderX did not ask for counts as a fallback too, so repeated losses still stop the
        // automatic return.
        private int lastSeenGeneration = -1;
        private int lastRequestedGeneration = -1;   // target of RenderX's latest backend request
        // Both guards can race. Count the observed transition once, never a queued or rejected request.
        private bool guardRequestedHybrid;
        private void ObserveBackendChange()
        {
            if (!Ofxr.HasStatus) return;
            int g = Ofxr.Current.desired.fgGeneration;
            if (lastSeenGeneration == 2 && g == 3 && guardRequestedHybrid)
            {
                CountFallback();
                message = "DLSS FG needs RenderX guides: switched to Hybrid";
            }
            else if (lastSeenGeneration == 2 && g == 3 && lastRequestedGeneration != 3)
            {
                // V4 lacks a watchdog reason. A healthy manual switch must not be undone by automatic restore.
                if (GuardEnabled && GuidesHealthy && dlssWithoutGuidesSince < 0f)
                {
                    if (PreferDlssFg != null) PreferDlssFg.Value = false;
                    lastSeenGeneration = g;
                    lastRequestedGeneration = -1;
                    return;
                }
                Log.LogWarning("menu OFXR left DLSS FG by itself (its guide watchdog)");
                CountFallback();
                message = "No usable guides: OFXR switched to Hybrid";
            }
            if (lastSeenGeneration != g)
            {
                lastRequestedGeneration = -1;
                guardRequestedHybrid = false;
            }
            lastSeenGeneration = g;
        }

        private void CountFallback()
        {
            Fallbacks++;
            float t0 = Time.realtimeSinceStartup;
            recentFallbacks.Add(t0);
            recentFallbacks.RemoveAll(x => t0 - x > 120f);
            if (recentFallbacks.Count >= 3 && !restoreBlocked)
            {
                restoreBlocked = true;
                Log.LogWarning("menu DLSS FG fell back 3 times within 2 minutes; no automatic return this session");
            }
        }

        private void GuardDlssFg()
        {
            bool live = Ofxr.Available && Ofxr.HasStatus && Ofxr.Current.connected != 0;
            if (!GuardEnabled || !live || Ofxr.Current.benchmark != 0 || Ofxr.Current.desired.fgEnabled == 0 || Ofxr.Current.desired.fgGeneration != 2 || GuidesHealthy || Ofxr.Busy || pauseRevision != 0) { dlssWithoutGuidesSince = -1f; return; }
            float now = Time.realtimeSinceStartup;
            if (dlssWithoutGuidesSince < 0f) { dlssWithoutGuidesSince = now; return; }
            if (now - dlssWithoutGuidesSince < GuardSeconds) return;
            dlssWithoutGuidesSince = -1f;
            Log.LogWarning("menu DLSS FG without guides; falling back to Hybrid" + (Guides ? " (publishing=" + Guides.Publishing + " matched=" +
                Guides.Matched + " faulted=" + Guides.Faulted + " paused=" + Guides.Paused + ")" : " (no publisher)"));
            guardRequestedHybrid = Send("generation=3 (no guides)", OfxrClient.FgGeneration, x => { x.fgGeneration = 3; return x; });
        }

        public void ToggleFrameGeneration()
        {
            bool on = Ofxr.Current.desired.fgEnabled != 0;
            Send("fg=" + (on ? 0 : 1), OfxrClient.FgEnabled, x => { x.fgEnabled = on ? 0 : 1; return x; });
        }

        public void ToggleNeuralRendering()
        {
            bool on = Ofxr.Current.desired.nr.enabled != 0;
            if (!on && Ofxr.NrMissing) return;
            Send("nr=" + (on ? 0 : 1), OfxrClient.NrEnabled, x => { x.nr.enabled = on ? 0 : 1; return x; });
        }

        // OFXR's performance meter (the same switch as its F6 key).
        public void ToggleOverlay()
        {
            bool on = Ofxr.Current.desired.overlay != 0;
            Send("overlay=" + (on ? 0 : 1), OfxrClient.OverlayEnabled, x => { x.overlay = on ? 0 : 1; return x; });
        }

        // Hybrid (3) <-> DLSS FG (2). OFXR rebuilds its generation resources: expect a short hitch. Each backend keeps its
        // own saved route settings (DLSS FG resolution, multiplier).
        public void ToggleBackend()
        {
            if (Locked) return;   // a pending request would make the toggle go the wrong way
            int next = Ofxr.Current.desired.fgGeneration == 2 ? 3 : 2;
            if (next == 2 && !(Guides && Guides.Publishing)) { message = "DLSS FG needs RenderX guides"; Refresh(); return; }
            if (Send("generation=" + next, OfxrClient.FgGeneration, x => { x.fgGeneration = next; return x; })) pendingPreference = next;
        }

        public void ToggleGuides()
        {
            if (!Guides || Locked || !Guides.Running || !Ofxr.HasStatus || Ofxr.Current.benchmark != 0 || Ofxr.AppliedGeneration < 0) return;
            // Turning guides off under DLSS FG switches to Hybrid first; the guides pause once the runtime has applied it.
            if (!Guides.Paused && (Ofxr.Current.desired.fgGeneration == 2 || Ofxr.AppliedGeneration == 2))
            {
                pauseAfterRequest = Send("generation=3 (guides off)", OfxrClient.FgGeneration, x => { x.fgGeneration = 3; return x; });
                return;
            }
            Guides.Paused = !Guides.Paused;
            if (GuidesEnabled != null) GuidesEnabled.Value = !Guides.Paused;
            Log.LogInfo("menu guides paused=" + Guides.Paused);
            Refresh();
        }

        // Applies to the active backend only; OFXR restores each backend's own multiplier when switching.
        public void SetMultiplier(int multiplier)
        {
            if (!Ofxr.HasMultiplier || multiplier < 2 || multiplier > 4) return;
            Send("multiplier=" + multiplier, OfxrClient.FrameMultiplier, x => { x.reserved = (uint)multiplier; return x; });
        }

        public void SetPreset(int preset)
        {
            Send("preset=" + preset, OfxrClient.NrPreset, x => { x.nr.preset = preset; return x; });
        }

        public bool Send(string what, ulong mask, Func<OfxrClient.Settings, OfxrClient.Settings> edit)
        {
            if (Locked) return false;
            bool queued = Ofxr.Request(mask, edit);
            if (queued && (mask & OfxrClient.FgGeneration) != 0) lastRequestedGeneration = edit(Ofxr.Current.desired).fgGeneration;
            Log.LogInfo("menu request " + what + " queued=" + queued + " base=" + Ofxr.Current.revision);
            message = queued ? "Applying..." : "Not available right now";
            wasBusy = queued;
            Refresh();
            return queued;
        }

        private bool pauseAfterRequest;
        private ulong pauseRevision;      // Hybrid request to wait for before pausing the guides; 0 none
        private float pauseDeadline, pauseAppliedAt = -1f;

        // OFXR's applied revision moves when the settings reach the layer; the session switches backends on its next
        // frame (V4 has no pending flag), so the guides keep publishing 0.5 s longer. Not applied within 5 s: keep them.
        private void PauseWhenHybridApplied()
        {
            if (pauseRevision == 0) return;
            float now = Time.realtimeSinceStartup;
            var s = Ofxr.Current;
            bool applied = Ofxr.HasStatus && s.connected != 0 && s.appliedRevision >= pauseRevision && Ofxr.AppliedGeneration == 3;
            if (applied)
            {
                if (pauseAppliedAt < 0f) pauseAppliedAt = now;
                if (now - pauseAppliedAt < 0.5f) return;
                pauseRevision = 0;
                pauseAppliedAt = -1f;
                if (Guides)
                {
                    Guides.Paused = true;
                    if (GuidesEnabled != null) GuidesEnabled.Value = false;
                    // Guides off under DLSS FG is the user leaving DLSS FG: turning them on again keeps Hybrid
                    // (user decision 2026-12-18); DLSS FG is chosen again from the menu.
                    if (PreferDlssFg != null) PreferDlssFg.Value = false;
                    Log.LogInfo("menu guides paused=True (Hybrid applied, revision " + s.appliedRevision + ")");
                }
                message = "";
                Refresh();
                return;
            }
            pauseAppliedAt = -1f;
            if (now < pauseDeadline) return;
            Log.LogWarning("menu Hybrid not applied within 5 s (applied " + s.appliedRevision + ", wanted " + pauseRevision + "); guides kept on");
            pauseRevision = 0;
            message = "Switch to Hybrid not confirmed; guides kept on";
            Refresh();
        }

        private void OnRequestDone()
        {
            int r = Ofxr.LastResult;
            if (pendingPreference >= 0)
            {
                if (r == 1)
                {
                    if (PreferDlssFg != null) PreferDlssFg.Value = pendingPreference == 2;
                    if (pendingPreference == 2) { restoreBlocked = false; recentFallbacks.Clear(); }
                }
                pendingPreference = -1;
            }
            if (r != 1) lastRequestedGeneration = -1;
            if (pauseAfterRequest)
            {
                pauseAfterRequest = false;
                if (r == 1 && Guides)
                {
                    pauseRevision = Math.Max(1ul, Ofxr.LastRevision);
                    pauseDeadline = Time.realtimeSinceStartup + 5f;
                    pauseAppliedAt = -1f;
                    Log.LogInfo("menu guides pause waits for revision " + pauseRevision);
                }
                else Log.LogWarning("menu Hybrid request failed (" + r + "); guides kept on");
            }
            Log.LogInfo("menu request result=" + r);
            message = r == 1 ? "" : r == -2 ? "Changed elsewhere; values refreshed, try again" :
                r == -3 ? "Benchmark running; settings locked" : "Request failed (" + r + ")";
            Refresh();
        }

        private void OnDestroy()
        {
            LeaveHybrid("unload");
            Ofxr.Dispose();
        }
    }
}
