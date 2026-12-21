using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RenderX
{
    // Use the HUD event camera for both the monitor and the VR pointer.
    public sealed class MenuSlider : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler,
        IPointerUpHandler, IEndDragHandler, IInitializePotentialDragHandler
    {
        internal Func<bool> Begin;
        internal Action<float> Preview;
        internal Action<bool> Finish;
        internal const float Span = 166;
        private int pointer;
        private bool held;
        internal float ThumbX;
        private float grabOffset;
        private bool LocalX(PointerEventData e,out float x)
        {
            Vector2 point;
            bool ok=RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,
                e.position, e.pressEventCamera ?? GetComponentInParent<Canvas>().worldCamera, out point);
            x=point.x;
            return ok;
        }

        public void OnInitializePotentialDrag(PointerEventData e) { e.useDragThreshold = false; }
        public void OnPointerDown(PointerEventData e)
        {
            float x;
            if (held || e.button != PointerEventData.InputButton.Left || !LocalX(e,out x) || !Begin()) return;
            // Grabbing the edge keeps the thumb under the same part of the pointer.
            grabOffset=Mathf.Abs(x-ThumbX)<=12f ? x-ThumbX : 0f;
            pointer = e.pointerId;
            held = true;
            OnDrag(e);
        }
        public void OnBeginDrag(PointerEventData e) { OnDrag(e); }
        public void OnDrag(PointerEventData e)
        {
            if (!held || e.pointerId != pointer) return;
            float x;
            if (LocalX(e,out x)) Preview(Mathf.Clamp01((x-grabOffset)/Span+.5f));
        }
        public void OnPointerUp(PointerEventData e)
        {
            if (held && e.pointerId == pointer) Stop(true);
        }
        public void OnEndDrag(PointerEventData e) { OnPointerUp(e); }
        private void OnDisable() { Stop(false); }
        private void OnApplicationFocus(bool focused) { if (!focused) Stop(false); }
        internal void Stop(bool commit)
        {
            if (!held) return;
            held = false;
            Finish(commit);
        }
    }

    internal sealed class SliderThumb : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            mesh.AddVert(Vector3.zero, color, Vector2.zero);
            for (int i=0; i<32; ++i)
            {
                float a = Mathf.PI*i/16;
                mesh.AddVert(new Vector3(Mathf.Cos(a),Mathf.Sin(a))*12, color, Vector2.zero);
                mesh.AddTriangle(0, (i+1)%32+1, i+1);
            }
        }
    }

    internal sealed partial class MenuPanel
    {
        MenuSlider dragging;
        readonly System.Collections.Generic.Dictionary<int,MenuSlider> sliders =
            new System.Collections.Generic.Dictionary<int,MenuSlider>();
        internal MenuSlider SliderAt(int row) => sliders[row];

        // Values are hundredths (NR) or percentage points. One stop is always five units.
        void Range(int row, string title, float value, int min, int max, int normal,
                   ulong mask, bool locked, bool percent = false, bool absent = false)
        {
            float y=Y(row);
            const float center=146, left=center-MenuSlider.Span/2;
            Label(title,-185,y,212,21,White,true);
            var number=Label("",-42,y,72,20,locked?Muted:White);
            bool overlay=page==6;
            Action<int> nudge=sign=>{
                if (overlay) {
                    var setting=row==0?O.Opacity:O.Size;
                    setting.Value=Mathf.Clamp(setting.Value+sign*5,min,max);
                    UpdateMeter();
                } else Adjust(mask,sign);
            };
            Key("minus"+row,()=>nudge(-1),"−",20,y,50,locked?2:0,RowHeight,29);
            Key("plus"+row,()=>nudge(1),"+",270,y,50,locked?2:0,RowHeight,29);
            Box(center,y,MenuSlider.Span,8,C(80,100,132),true);
            var fill=Box(left,y,1,8,locked?C(101,120,145):C(49,184,173),true).rectTransform;
            if (!absent)
                Box(left+MenuSlider.Span*(normal-min)/(max-min),y,3,20,Muted);
            var knob=Rect(panel,"Thumb",center,y,24,24).gameObject.AddComponent<SliderThumb>();
            knob.raycastTarget=false;
            knob.color=locked?Muted:White;
            knob.enabled=!absent;
            Action<float> draw=v=>{
                number.text=absent?"—":percent?Mathf.RoundToInt(v)+"%":(v/100f).ToString("F2");
                float width=absent?0:MenuSlider.Span*Mathf.InverseLerp(min,max,v);
                fill.sizeDelta=new Vector2(width,8);
                fill.anchoredPosition=new Vector2(left+width*.5f,-y);
                knob.rectTransform.anchoredPosition=new Vector2(left+width,-y);
            };
            draw(value);
            if (locked || fixture) return;

            var hit=Box(center,y,192,46,Color.clear);
            hit.raycastTarget=true;
            var slider=hit.gameObject.AddComponent<MenuSlider>();
            slider.ThumbX=knob.rectTransform.anchoredPosition.x-center;
            sliders.Add(row,slider);
            ulong start=0;
            int next=int.MinValue;
            slider.Begin=()=>{
                if (dragging || (!overlay && (Locked || draftMask!=0 || revision!=Api.Current.revision))) return false;
                dragging=slider;
                start=Api.Current.revision;
                next=int.MinValue;
                knob.color=Gold;
                return true;
            };
            slider.Preview=t=>{
                int v=min+5*Mathf.RoundToInt(t*((max-min)/5));
                if (v==next) return;
                next=v;
                draw(v);
                if (overlay) O.Preview(Api,row,v);
            };
            slider.Finish=commit=>{
                dragging=null;
                dirty=true;
                if (overlay) {
                    if (commit && next!=int.MinValue) (row==0?O.Opacity:O.Size).Value=next;
                    UpdateMeter();
                } else if (commit && next!=int.MinValue && Mathf.Abs(next-value)>.001f) {
                    if (Locked || Api.Current.revision!=start || (mask!=OfxrClient.NativeScale && Api.NrMissing))
                        Notify(L("设置已变化，请重试","Settings changed. Retry."));
                    else Adjust(mask,0,next);
                }
            };
        }
    }
}
