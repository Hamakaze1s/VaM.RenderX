using System;
using BepInEx;
using UnityEngine;

namespace RenderX
{
    // Product entry point: the in-game menu shell and the resident guide publisher (motion vectors and depth for OFXR;
    // rendering itself is never changed).
    // Disabled entirely with -renderxDisable so a broken build can be bypassed without removing files.
    [BepInPlugin("local.renderx", "RenderX", BuildVersion.Numeric)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private MenuShell menu;
        private SettingsController control;

        private System.Collections.IEnumerator InstallTouch(string mode)
        {
            while (!SuperController.singleton) yield return null;
            if (!SuperController.singleton.isOpenVR || SuperController.singleton.isOVR) yield break;
            // An API missing from an older loader fails while Install itself is compiled, before its own handler.
            try { TouchInput.Install(Logger,mode); }
            catch(Exception ex) { Logger.LogWarning("Touch compatibility unavailable: "+ex); }
        }

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-renderxDisable") >= 0) { Logger.LogInfo("disabled by command line"); return; }
            if (Config.Bind("Input","TouchCompatibility",true,"Use VaM Oculus preferences on stock OpenVR Touch bindings. Restart VaM after changes.").Value)
                StartCoroutine(InstallTouch(Config.Bind("Input","Thumbstick","VaM","VaM, GrabWorld, SwapAxis or Both. VaM follows the saved game preference.").Value));
            menu = gameObject.AddComponent<MenuShell>();
            menu.Log = Logger;
            control = gameObject.AddComponent<SettingsController>();
            control.Log = Logger;
            menu.Control = control;
            menu.Options = new MenuOptions(Config);
            menu.Side = Config.Bind("Menu", "EntrySide", "Right", "Side of the native menu for the RenderX entry: Right or Left (UIAssist uses the same spots).");
            menu.OffsetX = Config.Bind("Menu", "EntryOffsetX", 0f, "Horizontal nudge of the entry in millimetres.");
            menu.OffsetY = Config.Bind("Menu", "EntryOffsetY", 0f, "Vertical nudge of the entry in millimetres.");
            control.GuidesEnabled = Config.Bind("Guides", "Enabled", true, "Publish RenderX motion vectors and depth to OFXR (Hybrid and DLSS FG use them). Set from the in-game menu.");
            control.PreferDlssFg = Config.Bind("Guides", "PreferDlssFg", false, "Use DLSS FG when the guides are healthy (RenderX switches OFXR to it after start-up and back to Hybrid on exit). Set from the in-game menu.");
            if (Array.IndexOf(args, "-renderxGuidesOff") >= 0) Logger.LogInfo("guides off by command line");
            else
            {
                var publisher = gameObject.AddComponent<GuidePublisher>();
                publisher.Log = Logger;
                publisher.StartPaused = !control.GuidesEnabled.Value;
                publisher.DepthHook = Array.IndexOf(args, "-renderxNoDepthHook") < 0;
                control.Guides = publisher;
            }
            Logger.LogInfo("start " + BuildVersion.Display);
        }

        // Unpatching regenerates managed methods. Avoid that work while Unity
        // is tearing down the process. Live plugin unload still needs cleanup.
        private bool quitting;
        private void OnApplicationQuit() { quitting = true; }

        private void OnDestroy()
        {
            if (!quitting) TouchInput.Remove();
            if (menu) Destroy(menu);
            if (control) Destroy(control);
        }
    }
}
