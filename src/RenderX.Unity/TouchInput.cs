using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using Valve.VR;
using Hand = Valve.VR.SteamVR_Input_Sources;
using Axis = JoystickControl.Axis;
using Mode = SuperController.ThumbstickFunction;

namespace RenderX
{
    // VaM's default Touch profile uses different actions than the native Oculus path.
    // Keep SteamVR's mappings intact. Adapt only the VaM queries that consume them.
    internal static class TouchInput
    {
        const string Id = "local.renderx.touch";
        const string Manifest = "5E521514284E713EF87427450F5E916A33B9EDC8B015CE82C480B50ACE17AE14";
        const string Touch = "27F02320E482A220C521D76E18A3E55333BE717F8F4BFFF684EDDC81FDA743EE";
        static Harmony hooks;
        static ManualLogSource log;
        static int frame = -1, swapFrame = -1;
        static uint state;
        static bool menuDown, menuUp;
        static bool failed;
        static string mode;
        [DllImport("openvr_api",CallingConvention=CallingConvention.Cdecl)]
        static extern uint RenderXTouchStateV1();

        static bool Matches(string path, string expected)
        {
            using (var file=File.OpenRead(path))
            using (var sha=SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==expected;
        }

        internal static void Install(ManualLogSource logger, string preference)
        {
            if (hooks!=null) return;
            log=logger;
            mode=preference;
            try {
                string dir=Path.Combine(Paths.GameRootPath,"Assets/VaMAssets/SteamVR_Bindings");
                if (!Matches(Path.Combine(dir,"actions.json"),Manifest) ||
                    !Matches(Path.Combine(dir,"bindings_oculus_touch.json"),Touch)) {
                    log.LogInfo("Touch compatibility skipped: custom action manifest or bindings.");
                    return;
                }
                hooks=new Harmony(Id);
                After("CheckSwapAxis",nameof(Swap));
                After("GetFreeNavigateVector",nameof(Navigate));
                foreach (var side in new[]{"Left","Right"}) {
                    After("GetGrabNavigate"+side,nameof(World));
                    After("GetGrabNavigateStart"+side,nameof(World));
                    After("Get"+side+"ToggleHand",nameof(Toggle));
                    After("Get"+side+"GrabVal",nameof(Pressure));
                    foreach (var action in new[]{"Grab","RemoteGrab","HoldGrab","RemoteHoldGrab","GrabRelease","RemoteGrabRelease"})
                        After("Get"+side+action,nameof(Grab));
                    foreach (var action in new[]{"Start","Show","Finish"})
                        After("GetTeleport"+action+side,nameof(Teleport));
                }
                var adjust=AccessTools.Method(typeof(LookInputModule),"TryAdjustSliderByThumbstick");
                hooks.CreateProcessor(adjust).AddPrefix(Patch(nameof(BeforeScroll))).AddFinalizer(Patch(nameof(AfterScroll))).Patch();
                log.LogInfo("Touch compatibility ready, stick="+mode);
            } catch(Exception ex) {
                Remove();
                log.LogWarning("Touch compatibility unavailable: "+ex);
            }
        }

        // Go through PatchProcessor: calls to Harmony.Patch bind to a six-argument overload
        // that the Harmony in older BepInEx 5 (5.4.5) does not have.
        static HarmonyMethod Patch(string method) { return new HarmonyMethod(typeof(TouchInput),method); }
        static void After(string name,string callback)
        {
            hooks.CreateProcessor(AccessTools.Method(typeof(SuperController),name)).AddPostfix(Patch(callback)).Patch();
        }
        internal static void Remove()
        {
            if (hooks!=null) hooks.UnpatchSelf();
            menuDown=menuUp=false;
            hooks=null;
            failed=false;
            frame=swapFrame=-1;
            state=0;
        }

        // Read one atomic snapshot per Unity frame. Disconnection must not look like
        // a menu release: that could accidentally complete a teleport.
        static bool Active(SuperController sc)
        {
            if (failed || !sc || !sc.isOpenVR || sc.isOVR) return false;
            if (frame!=Time.frameCount) {
                frame=Time.frameCount;
                uint old=state;
                try { state=RenderXTouchStateV1(); }
                catch(Exception ex) {
                    failed=true;
                    log.LogWarning("Touch bridge unavailable: "+ex.Message);
                    return false;
                }
                bool continuous=(old&21)==5 && (state&21)==5;
                menuDown=continuous && (old&8)==0 && (state&8)!=0;
                menuUp=continuous && (old&8)!=0 && (state&8)==0;
                if ((old&23)!=(state&23)) log.LogInfo("Touch hands="+(state&3)+" menu available="+((state&4)!=0)+" mixed="+((state&16)!=0));
            }
            return (state&3)!=0 && (state&16)==0;
        }
        static bool Connected(Hand h) { return (state & (h==Hand.LeftHand?1u:2u))!=0; }
        static Hand Side(MethodBase method)
        {
            return method.Name.Contains("Left")?Hand.LeftHand:Hand.RightHand;
        }
        static Mode Stick(SuperController sc)
        {
            switch(mode) {
                case "SwapAxis":return Mode.SwapAxis;
                case "GrabWorld":return Mode.GrabWorld;
                case "Both":return Mode.Both;
                default:return sc.oculusThumbstickFunction;
            }
        }
        static void Swap(SuperController __instance,ref bool ____swapAxis)
        {
            var s=__instance;
            if (!Active(s) || swapFrame==frame || Stick(s)==Mode.GrabWorld ||
                s.swapFreeMoveAxis.GetStateDown(Hand.Any)) return;
            // Native Oculus ORs per-hand GetDown. The merged Any source misses a press
            // while the other hand holds the stick.
            if (!s.grabNavigateAction.GetStateDown(Hand.LeftHand) && !s.grabNavigateAction.GetStateDown(Hand.RightHand)) return;
            swapFrame=frame;
            ____swapAxis=!____swapAxis;
            log.LogInfo("Touch stick swapped="+____swapAxis);
        }
        static void World(SuperController __instance,ref bool __result)
        {
            if (__result && Active(__instance) && Stick(__instance)==Mode.SwapAxis) __result=false;
        }

        static bool Combo(SuperController s,Hand h)
        {
            return s.grabAction.GetState(h) && s.holdGrabAction.GetState(h);
        }
        static void Toggle(MethodBase __originalMethod,SuperController __instance,ref bool __result)
        {
            var s=__instance;
            if (__result || !Active(s) || !s.allowGrabPlusTriggerHandToggle) return;
            Hand h=Side(__originalMethod);
            __result=Connected(h) && Combo(s,h) && (s.grabAction.GetStateDown(h) || s.holdGrabAction.GetStateDown(h));
        }
        static void Grab(MethodBase __originalMethod,SuperController __instance,ref bool __result,
                         bool ___leftGUIInteract,bool ___rightGUIInteract)
        {
            var s=__instance;
            if (!Active(s) || !UserPreferences.singleton || !UserPreferences.singleton.oculusSwapGrabAndTrigger) return;
            Hand h=Side(__originalMethod);
            string name=__originalMethod.Name;
            bool remote=name.Contains("Remote"), up=name.EndsWith("Release",StringComparison.Ordinal);
            if (remote && !up && (h==Hand.LeftHand?___leftGUIInteract:___rightGUIInteract)) return;
            var action=name.Contains("Hold")
                ? (remote?s.remoteGrabAction:s.grabAction)
                : (remote?s.remoteHoldGrabAction:s.holdGrabAction);
            __result=up?action.GetStateUp(h):action.GetStateDown(h);
        }
        static void Pressure(MethodBase __originalMethod,SuperController __instance,ref float __result)
        {
            if (!Active(__instance) || !UserPreferences.singleton || !UserPreferences.singleton.oculusSwapGrabAndTrigger) return;
            Hand h=Side(__originalMethod);
            uint grip=(state>>(h==Hand.LeftHand?8:20))&4095;
            __result=!Connected(h)?0f:grip==4095?(__instance.holdGrabAction.GetState(h)?1f:0f):grip/4094f;
        }

        static void Teleport(MethodBase __originalMethod,SuperController __instance,bool __0,ref bool __result,
                             bool ___GUIhitLeft,bool ___GUIhitRight)
        {
            var s=__instance;
            if (!Active(s)) return;
            Hand h=Side(__originalMethod);
            bool left=h==Hand.LeftHand;
            if ((left?___GUIhitLeft:___GUIhitRight) || !Connected(h)) { __result=false; return; }
            string action=__originalMethod.Name;
            if (__0) {
                // VaM's dedicated teleport mode uses touch to aim and X/A to commit.
                __result=action.Contains("Finish")?s.selectAction.GetStateDown(h):
                    action.Contains("Start")?s.targetShowAction.GetStateDown(h):s.targetShowAction.GetState(h);
            } else if (left && (state&4)!=0) {
                __result|=action.Contains("Finish")?menuUp:action.Contains("Start")?menuDown:(state&8)!=0;
            }
        }

        static float Read(Axis axis,Vector2 left,Vector2 right)
        {
            switch(axis) {
                case Axis.LeftStickX:return left.x;
                case Axis.LeftStickY:return left.y;
                case Axis.RightStickX:return right.x;
                case Axis.RightStickY:return right.y;
                default:return 0;
            }
        }
        static void Navigate(SuperController __instance,SteamVR_Action_Vector2 __0,bool __1,
                             bool ____swapAxis,ref Vector4 __result)
        {
            var s=__instance;
            if (!Active(s)) return;
            if (!__1 && UserPreferences.singleton && UserPreferences.singleton.oculusDisableFreeMove) {
                __result=Vector4.zero;
                return;
            }
            if (s.navigationSideAxis>Axis.RightStickY || s.navigationForwardAxis>Axis.RightStickY ||
                s.navigationTurnAxis>Axis.RightStickY || s.navigationUpAxis>Axis.RightStickY) return;
            Vector2 l=LookInputModule.leftThumbstickConsumedByUI?Vector2.zero:__0.GetAxis(Hand.LeftHand);
            Vector2 r=LookInputModule.rightThumbstickConsumedByUI?Vector2.zero:__0.GetAxis(Hand.RightHand);
            // JoystickControl negates Oculus Y before VaM applies its per-axis inversion.
            l.y=-l.y;
            r.y=-r.y;
            Vector2 move=new Vector2(Read(s.navigationSideAxis,l,r),Read(s.navigationForwardAxis,l,r));
            Vector2 turn=new Vector2(Read(s.navigationTurnAxis,l,r),Read(s.navigationUpAxis,l,r));
            bool lc=Combo(s,Hand.LeftHand), rc=Combo(s,Hand.RightHand);
            Vector2 a=lc?Vector2.zero:(____swapAxis?turn:move);
            Vector2 b=rc?Vector2.zero:(____swapAxis?move:turn);
            if (lc) b+=l;
            if (rc) a+=r;
            __result=new Vector4(s.invertNavigationSideAxis?-a.x:a.x,s.invertNavigationForwardAxis?-a.y:a.y,
                s.invertNavigationTurnAxis?-b.x:b.x,s.invertNavigationUpAxis?-b.y:b.y);
        }

        // Limit the alias to VaM's slider/scroll view calculation. Restoring it
        // before the separate wheel dispatch avoids a second scroll event.
        static void BeforeScroll(LookInputModule __instance,bool __1,out SteamVR_Action_Vector2 __state)
        {
            __state=null;
            var sc=SuperController.singleton;
            if (!Active(sc) || !Connected(__1?Hand.RightHand:Hand.LeftHand) || ReferenceEquals(sc.freeMoveAction,null) || ReferenceEquals(__instance.scrollAction,null)) return;
            __state=__instance.scrollAction;
            __instance.scrollAction=sc.freeMoveAction;
        }
        static void AfterScroll(LookInputModule __instance,SteamVR_Action_Vector2 __state)
        {
            if (!ReferenceEquals(__state,null)) __instance.scrollAction=__state;
        }
    }
}
