using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace RenderX
{
    // UIAssist-style entry on VaM's main menu (mainHUD, B/Y in VR). Both canvases live under mainHUD, so they
    // show, move and hide with it. Canvases are registered with SuperController.AddCanvas so the laser and mouse reach
    // them, and removed with RemoveCanvas before they are destroyed. Main thread only. Any failure tears the shell down
    // and stops retrying; the game keeps working without it.
    public sealed class MenuShell : MonoBehaviour
    {
        public ManualLogSource Log;
        public GameObject Root { get; private set; }
        public Canvas EntryCanvas { get; private set; }
        public Canvas PanelCanvas { get; private set; }
        public Button EntryButton { get; private set; }
        public SettingsController Control;
        public OfxrClient Ofxr => Control.Ofxr;
        internal MenuOptions Options;
        internal MenuPanel Panel;
        private bool dirty;
        private bool meterBound;
        private void Refresh() { dirty=true; }
        private void LateUpdate()
        {
            if (failed || !Control) return;
            if (Ofxr.HasMeter && !meterBound) { Options.Apply(Ofxr); meterBound=true; }
            if (Panel==null) return;
            try {
                Panel.Tick();
                FitDesktopPanel();
                if (dirty && PanelOpen) { dirty=false; Panel.Refresh(); }
            }
            catch(Exception ex) { Log.LogError("menu update failed: "+ex); Teardown(); failed=true; }
        }
        // Entry placement, persisted in BepInEx/config: side of the menu and a nudge in canvas units (1 = 1 mm).
        public BepInEx.Configuration.ConfigEntry<string> Side;
        public BepInEx.Configuration.ConfigEntry<float> OffsetX, OffsetY;
        private const float EntryW = 90f, EntryH = 40f;
        public bool PanelOpen => PanelCanvas && PanelCanvas.gameObject.activeSelf;

        private readonly List<Canvas> registered = new List<Canvas>();
        private SuperController owner;
        private Transform hud;
        private bool failed;
        private Font font;



        private void Update()
        {
            if (failed) return;
            var sc = SuperController.singleton;
            if (Root)
            {
                if (sc == owner && sc.mainHUD == hud && hud) { TrackHud(sc); return; }
                Log.LogWarning("menu owner changed; rebuilding");
                Teardown();
            }
            if (!sc || !sc.mainHUD || sc.isLoading) return;
            try { Build(sc); }
            catch (Exception ex) { Log.LogError("menu build failed: " + ex); Teardown(); failed = true; }
        }

        // The panel stays open while the native menu is hidden (it hides with mainHUD) and shows again when the menu
        // reopens; only Close, the entry or a native sub-menu opening closes it.
        private void TrackHud(SuperController sc)
        {
            // Diagnostics for panels that close right after opening: every activeUI change and HUD visibility change
            // is logged with time and frame while the menu exists.
            var ui = sc.activeUI;
            bool shown = sc.mainHUD && sc.mainHUD.gameObject.activeInHierarchy;
            if (ui != lastUi || shown != lastShown)
            {
                Log.LogInfo("menu trace t=" + Time.realtimeSinceStartup.ToString("F2") + " frame=" + Time.frameCount + " activeUI " + lastUi + "->" + ui +
                    " hud=" + shown + " panel=" + PanelOpen + " selected=" + (sc.GetSelectedController() ? sc.GetSelectedController().name : "none"));
                lastUi = ui;
                lastShown = shown;
            }
            if (PanelOpen && ui != SuperController.ActiveUI.None) { Log.LogInfo("menu panel closing: activeUI=" + ui); SetPanel(false); }
        }
        private SuperController.ActiveUI lastUi = SuperController.ActiveUI.None;
        private bool lastShown;
        private float lastEntryClick = -1f;
        public void SetPanel(bool open)
        {
            if (!PanelCanvas) return;
            if (open && owner) owner.activeUI = SuperController.ActiveUI.None; // close native sub-menus first
            PanelCanvas.gameObject.SetActive(open);
            if (open) Refresh();
            Log.LogInfo("menu panel " + (open ? "open" : "closed") + " t=" + Time.realtimeSinceStartup.ToString("F2") + " frame=" + Time.frameCount);
        }

        public bool IsRegistered(Canvas c)
        {
            var field = typeof(SuperController).GetField("allCanvases", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var list = field == null || !owner ? null : field.GetValue(owner) as List<Canvas>;
            return list != null && list.Contains(c);
        }

        private void Build(SuperController sc)
        {
            owner = sc;
            hud = sc.mainHUD;
            Canvas reference = FindReference(hud);
            Log.LogInfo("menu hud layer=" + hud.gameObject.layer + (reference ? " font from " + Path(reference.transform, hud) : ""));

            // Same frame as UIAssist's launch canvas: a child of mainHUD turned to face the user and tilted like the
            // native panels, 1 mm per canvas unit. UIAssist puts its button at (+-380, -65); ours sits right above it,
            // on the side chosen in the config, so native sub-menus (which open in the middle) never cover it.
            Root = new GameObject("RenderX.Menu");
            Root.layer = hud.gameObject.layer;
            Root.transform.SetParent(hud, false);
            Root.transform.localEulerAngles = new Vector3(32f, 180f, 0f);
            Root.transform.localScale = Vector3.one * 0.001f;
            font = (reference ? FindFont(reference) : null) ?? Resources.GetBuiltinResource<Font>("Arial.ttf");

            DumpGeometry(sc);
            EntryCanvas = MakeHudCanvas("Entry", new Vector2(EntryW, EntryH));
            EntryButton = MakeButton(EntryCanvas.transform, "RenderX", new Vector2(EntryW, EntryH), Vector2.zero, 18);
            EntryButton.onClick.AddListener(() =>
            {
                float now = Time.realtimeSinceStartup;
                Log.LogInfo("menu entry click t=" + now.ToString("F2") + " frame=" + Time.frameCount + " panel=" + PanelOpen);
                // Under OpenComposite one trigger press sometimes arrives as two clicks on consecutive frames
                // (2026-12-17: 30-40 ms apart, also seen on B). Ignore a second click within 150 ms.
                if (now - lastEntryClick < 0.15f) { lastEntryClick = now; Log.LogInfo("menu entry click ignored (repeat)"); return; }
                lastEntryClick = now;
                SetPanel(!PanelOpen);
            });
            PlaceEntry();

            // The panel takes the native sub-menu's place (MainUICanvas: 660 x 830 mm, tilted against the toolbar);
            // opening it closes the sub-menu, and a sub-menu opening closes the panel.
            PanelCanvas = MakeHudCanvas("Panel", new Vector2(660,830));
            PlacePanel();
            panelOrigin = PanelCanvas.transform.localPosition;
            Panel = new MenuPanel(this,PanelCanvas.transform,font);
            Panel.Show(0);
            Control.Changed -= Refresh;
            Ofxr.Changed -= Refresh;
            Control.Changed += Refresh;
            Ofxr.Changed += Refresh;
            Refresh();
            PanelCanvas.gameObject.SetActive(false);
            Log.LogInfo("menu built canvases=" + registered.Count + " font=" + font.name);
        }

        // Where the native canvases sit in the entry frame (canvas units), to place the shell in VR and on the monitor.
        private void DumpGeometry(SuperController sc)
        {
            Log.LogInfo("menu geometry vr=" + UnityEngine.XR.XRSettings.enabled + " pivot=" + (sc.mainHUDPivot ? sc.mainHUDPivot.localEulerAngles.ToString() : "none") +
                " pivotVR=" + sc.mainHUDPivotXRotationVR + " pivotMonitor=" + sc.mainHUDPivotXRotationMonitor);
            var c = new Vector3[4];
            foreach (var canvas in hud.GetComponentsInChildren<Canvas>(true))
            {
                if (canvas.name != "MainUICanvas" && canvas.name != "Scene Control Canvas" && canvas.name != "Canvas") continue;
                ((RectTransform)canvas.transform).GetWorldCorners(c);
                for (int i = 0; i < 4; i++) c[i] = Root.transform.InverseTransformPoint(c[i]);
                Log.LogInfo("menu geometry " + Path(canvas.transform, hud) + " bl=" + (Vector2)c[0] + " tr=" + (Vector2)c[2] + " z=" + c[0].z.ToString("F0") + "/" + c[2].z.ToString("F0"));
            }
        }

        // Preserve the toolbar anchor on small monitor windows. Project the unscaled
        // corners so repeated resizes cannot compound the scale. Leave VR geometry alone.
        private Vector3 panelOrigin;
        private void FitDesktopPanel()
        {
            if (!PanelOpen || UnityEngine.XR.XRSettings.enabled || !PanelCanvas.gameObject.activeInHierarchy) return;
            var cam = PanelCanvas.worldCamera;
            if (!cam || cam.pixelHeight < 32 || cam.pixelWidth < 32) return;
            var rect = (RectTransform)PanelCanvas.transform;
            var down = rect.localRotation * new Vector3(0, -rect.rect.height * .5f, 0);
            var bottom = panelOrigin + down;
            var anchor = cam.WorldToScreenPoint(rect.parent.TransformPoint(bottom));
            if (anchor.z <= 0) return;
            float scale = 1f;
            var bounds = cam.pixelRect;
            for (int i = 0; i < 4; ++i)
            {
                var offset = new Vector3((i%2-.5f)*rect.rect.width, (i/2)*rect.rect.height, 0);
                var corner = cam.WorldToScreenPoint(rect.parent.TransformPoint(bottom + rect.localRotation * offset));
                if (corner.z <= 0) return;
                // Screen distance is divided by depth. Use signed edge distances
                // multiplied by depth to interpolate in the panel plane.
                Limit(ref scale, (anchor.y-bounds.yMax+10)*anchor.z, (corner.y-bounds.yMax+10)*corner.z);
                Limit(ref scale, (anchor.x-bounds.xMax+10)*anchor.z, (corner.x-bounds.xMax+10)*corner.z);
                Limit(ref scale, (bounds.xMin+10-anchor.x)*anchor.z, (bounds.xMin+10-corner.x)*corner.z);
            }
            if (Mathf.Abs(rect.localScale.x-scale) < .0001f) return;
            rect.localScale = Vector3.one * scale;
            rect.localPosition = bottom - down * scale;
        }

        private static void Limit(ref float scale, float anchor, float corner)
        {
            if (anchor < 0 && corner > 0) scale = Mathf.Min(scale, -anchor / (corner - anchor));
        }

        private void PlacePanel()
        {
            var rect = (RectTransform)PanelCanvas.transform;
            foreach (var c in hud.GetComponentsInChildren<Canvas>(true))
            {
                if (c.name != "MainUICanvas" || c.transform.IsChildOf(Root.transform)) continue;
                var native = (RectTransform)c.transform;
                rect.rotation = native.rotation;
                rect.position = native.TransformPoint(native.rect.center);
                Log.LogInfo("menu panel placed on MainUICanvas");
                return;
            }
            rect.anchoredPosition3D = new Vector3(0f, 420f, 0f); // fallback: above the toolbar, in the entry frame
            Log.LogWarning("menu panel fallback placement (no MainUICanvas)");
        }

        internal void PlaceEntry()
        {
            if (!EntryCanvas) return;
            float x = (Side.Value == "Left" ? -380f : 380f) + OffsetX.Value;
            float y = -65f + 40f + 10f + OffsetY.Value; // UIAssist's 40-unit button at y=-65, then a 10-unit gap
            ((RectTransform)EntryCanvas.transform).anchoredPosition3D = new Vector3(x, y, 0f);
            Log.LogInfo("menu entry side=" + Side.Value + " x=" + x + " y=" + y);
        }

        // The toolbar (Scene Control Canvas) is shown with every page of the menu. Fallback: largest world canvas.
        private static Canvas FindReference(Transform hud)
        {
            foreach (var c in hud.GetComponentsInChildren<Canvas>(true))
                if (c.renderMode == RenderMode.WorldSpace && c.name == "Scene Control Canvas") return c;
            Canvas best = null;
            float bestArea = 0f;
            foreach (var c in hud.GetComponentsInChildren<Canvas>(true))
            {
                if (c.renderMode != RenderMode.WorldSpace || c.transform.name.StartsWith("RenderX.")) continue;
                var r = (RectTransform)c.transform;
                float area = r.rect.width * r.lossyScale.x * r.rect.height * r.lossyScale.y;
                if (area > bestArea) { bestArea = area; best = c; }
            }
            return best;
        }

        private static Font FindFont(Canvas reference)
        {
            foreach (var t in reference.GetComponentsInChildren<Text>(true)) if (t.font) return t.font;
            return null;
        }

        private Canvas MakeHudCanvas(string name, Vector2 size)
        {
            var go = new GameObject("RenderX." + name, typeof(RectTransform));
            go.layer = Root.layer;
            go.transform.SetParent(Root.transform, false);
            ((RectTransform)go.transform).sizeDelta = size;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            go.AddComponent<GraphicRaycaster>();
            owner.AddCanvas(canvas);
            registered.Add(canvas);
            return canvas;
        }

        private Button MakeButton(Transform parent, string label, Vector2 size, Vector2 position, int fontSize = 30)
        {
            var go = new GameObject("Button", typeof(RectTransform));
            go.layer = Root.layer;
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            var image = go.AddComponent<Image>();
            image.color = Color.white;
            var button = go.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = new Color(0.85f, 0.85f, 0.88f);
            colors.highlightedColor = new Color(1f, 1f, 1f);
            colors.pressedColor = new Color(0.65f, 0.75f, 0.95f);
            colors.disabledColor = new Color(0.45f, 0.45f, 0.48f);
            button.colors = colors;
            button.targetGraphic = image;
            var text = MakeText(go.transform, label, fontSize, FontStyle.Normal, size, Vector2.zero);
            text.color = Color.black;
            return button;
        }

        private Text MakeText(Transform parent, string value, int size, FontStyle style, Vector2 box, Vector2 position)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.layer = Root.layer;
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = box;
            rect.anchoredPosition = position;
            var text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        private static string Path(Transform t, Transform stop)
        {
            string p = t.name;
            for (t = t.parent; t && t != stop; t = t.parent) p = t.name + "/" + p;
            return p;
        }

        private void Teardown()
        {
            foreach (var c in registered) if (owner && c) owner.RemoveCanvas(c);
            int removed = registered.Count;
            registered.Clear();
            if (Root) Destroy(Root);
            Panel?.Dispose();
            Panel=null;
            Root = null; EntryCanvas = PanelCanvas = null; EntryButton = null;
            if (removed > 0 && Log != null) Log.LogInfo("menu removed canvases=" + removed);
        }

        private void OnDestroy()
        {
            if (Control)
            {
                if (Ofxr.HasMeter) Ofxr.Meter(0,false,0,0);
                Control.Changed -= Refresh;
                Ofxr.Changed -= Refresh;
            }
            Teardown();
        }
    }
}
