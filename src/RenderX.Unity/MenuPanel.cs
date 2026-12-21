using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RenderX
{
    internal sealed partial class MenuPanel : IDisposable
    {
        readonly MenuShell shell;
        readonly bool fixture = false;
        Font font;
        Sprite round;
        Transform panel;
        bool zh;
        static readonly Color Navy = C(34,49,80), Selected = C(32,111,115), Idle = C(210,213,220),
            Muted = C(160,178,203), White = Color.white, Ink = C(24,34,53), Gold = C(255,208,124);
        static Color C(byte r, byte g, byte b) => new Color32(r,g,b,255);
        string L(string cn,string en) => zh ? cn : en;

        public MenuPanel(MenuShell shell, Transform parent, Font fallback)
        {
            this.shell=shell;
            panel=parent;
            font=Font.CreateDynamicFontFromOSFont("Microsoft YaHei",24);
            if(!font) font=fallback; else ownsFont=true;
            foreach(var b in SuperController.singleton.mainHUD.GetComponentsInChildren<Button>(true))
            {
                if(!b.image || !b.image.sprite || b.image.sprite.border==Vector4.zero || b.transform.IsChildOf(shell.Root.transform)) continue;
                round=b.image.sprite;
                break;
            }
            shell.Log.LogInfo("menu font="+font.name+" sprite="+(round?round.name:"none")+" chinese="+O.Chinese);
        }
        readonly bool ownsFont;
        readonly Dictionary<string,Button> buttons=new Dictionary<string,Button>();
        public Button this[string id] => buttons[id];
        public void Dispose(){if(ownsFont && font)UnityEngine.Object.Destroy(font);}
        void Bind(Image image,string id,Action click,bool enabled)
        {
            if(fixture)return;
            image.raycastTarget=true;
            var b=image.gameObject.AddComponent<Button>();
            b.targetGraphic=image;
            var colors=b.colors;
            colors.normalColor=colors.disabledColor=Color.white;
            colors.highlightedColor=new Color(1.22f,1.22f,1.22f);
            colors.pressedColor=new Color(.68f,.8f,.92f);
            colors.fadeDuration=.06f;
            b.colors=colors;
            b.interactable=enabled;
            b.navigation=new Navigation {mode=Navigation.Mode.None};
            b.onClick.AddListener(()=>{if(b && b.interactable && b.gameObject.activeInHierarchy){dirty=true;click();}});
            buttons.Add(id,b);
        }
        RectTransform Rect(Transform parent, string name,float x,float y,float w,float h)
        {
            var obj = new GameObject(name,typeof(RectTransform));
            obj.layer = parent.gameObject.layer;
            var r=(RectTransform)obj.transform;
            r.SetParent(parent,false);
            r.sizeDelta=new Vector2(w,h);
            r.anchoredPosition=new Vector2(x,-y);
            return r;
        }
        Image Box(float x,float y,float w,float h,Color color,bool sliced=false)
        {
            var i=Rect(panel,"Surface",x,y,w,h).gameObject.AddComponent<Image>();
            if(sliced && round){i.sprite=round;i.type=Image.Type.Sliced;}
            i.color=color;
            i.raycastTarget=false;
            return i;
        }
        Text Label(string value,float x,float y,float w,int size,Color color,bool left=false)
        {
            var t=Rect(panel,value,x,y,w,78).gameObject.AddComponent<MenuText>();
            t.font=font; t.fontSize=size; t.color=color;
            t.alignment=left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            t.raycastTarget=false; t.text=value;
            t.horizontalOverflow=HorizontalWrapMode.Overflow;
            if(t.preferredWidth>w+1 || t.preferredHeight>78) shell.Log.LogWarning("layout overflow "+value+" "+t.preferredWidth+"/"+w);
            return t;
        }
        const float ActionHeight = 60f;
        const float TabHeight = 50f;

        void Tab(string text, int index, bool active)
        {
            float x=(index-2)*128;
            const float y=-282;
            Bind(Box(x,y,118,TabHeight,active ? Selected : C(54,75,111),true),"tab"+index,()=>Show(new[]{0,1,2,4,3}[index]),true);
            Label(text,x,y,112,21,active ? White : C(219,229,244));
            if(active) Box(x,y+TabHeight/2-2,108,4,C(151,229,221));
        }

        void OverlayAction(string text,float x,string id,Action click)
        {
            // Commands have no on/off state. Keep them distinct from the filled metric toggles.
            Bind(Box(x,350,192,60,C(144,174,201),true),id,click,fixture || id=="resetEntry" || Api.HasMeter);
            Box(x,350,188,56,Navy,true);
            Label(text,x,350,182,21,White);
        }

        void Key(string id,Action click,string text,float x,float y,float w,int state=0,float height=ActionHeight,int size=21)
        {
            Bind(Box(x,y,w,height,state==1 ? Selected : state==2 ? C(66,82,109) : Idle,true),id,click,state!=2);
            Label(text,x,y,w-6,size,state==1 ? White : state==2 ? Muted : Ink);
        }
        float Y(int row)
        {
            if(page==1)
            {
                // Keep existing control IDs stable. Runtime occupies the second row.
                int slot=row==10?1:row==0?0:row+1;
                return -216+slot*57+(slot>=4?11:0)+(slot>=7?11:0);
            }
            if(page==6)return -167+row*78;
            return -175+row*82+(row>=3?42:0);
        }
        float RowHeight => page==1?49:ActionHeight;
        void Section(string title,float y)
        {
            Label(title,-168,y,246,19,C(151,229,221),true);
            Box(117,y,346,1,C(75,100,130));
        }
        void Heading(int row,string title,string hint="")
        {
            Label(title,-134,Y(row)-(hint==""?0:12),314,22,White,true);
            if(hint!="") Label(hint,-134,Y(row)+16,314,17,Muted,true);
        }
        void Row(int n,string title,string choices,int active,Action<int> click,bool locked=false,string hint="",int available=4)
        {
            Heading(n,title,hint);
            var a=choices.Split('|');
            float pitch=a.Length==4?86:a.Length==3?108:119;
            for(int i=0;i<a.Length;i++)
            {
                int k=i;
                Key("row"+n+"."+i,()=>{if(k!=active) click(k);},a[i],295-pitch*(a.Length-i-.5f),Y(n),pitch-10,locked||i>=available?2:active==i?1:0,RowHeight,20);
            }
        }
        void Step(int n,string title,string value,Action<int> delta,bool locked=false)
        {
            Label(title,-169,Y(n),244,22,White,true);
            Key("minus"+n,()=>delta(-1),"−",62,Y(n),66,locked?2:0,RowHeight,31);
            Label(value,161,Y(n),128,22,locked?Muted:White);
            Key("plus"+n,()=>delta(1),"+",260,Y(n),66,locked?2:0,RowHeight,31);
        }
    }
}
