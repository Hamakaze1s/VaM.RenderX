using System;
using UnityEngine;
using UnityEngine.UI;

namespace RenderX
{
    internal sealed partial class MenuPanel
    {
        SettingsController Control => shell.Control;
        MenuOptions O => shell.Options;
        OfxrClient Api => shell.Ofxr;
        int page;
        Text statusLabel;
        bool dirty;
        ulong revision;
        int flags;
        string notice="";
        float until;
        public void Show(int target)
        {
            if(dragging) dragging.Stop(false);
            sliders.Clear();
            page=target;
            dirty=false;
            buttons.Clear();
            foreach(Transform t in panel) {t.gameObject.SetActive(false);UnityEngine.Object.Destroy(t.gameObject);}
            zh=O.Chinese && font.HasCharacter('镜');
            revision=Api.Current.revision;
            flags=Flags();
            Draw(0);
        }
        bool Live => Api.Available && Api.HasStatus && Api.Current.connected!=0;
        bool Applying => Control.Locked || (Live && Api.Current.appliedRevision!=Api.Current.revision);
        bool Locked => !Live || Api.Current.benchmark!=0 || Applying;
        int Flags()
        {
            var g=Control.Guides;
            return (Locked?1:0)|(Api.HasMeter?2:0)|(g&&g.Running?4:0)|(g&&g.Paused?8:0)|
                (g&&g.Publishing?16:0)|(Api.Current.afwOnly!=0?32:0)|(Api.Current.nrMissing!=0?64:0)|(Api.Scale>0?128:0)|((int)Api.ModelFile<<8)|(Api.RuntimeMask<<12)|
                (Api.Multiplier<<16)|(Api.DlssMax<<20);
        }
        public void Refresh()
        {
            if(dragging){dirty=true;return;}
            if(dirty||revision!=Api.Current.revision||flags!=Flags())Show(page);
            else Status();
        }
        string NrWarning()
        {
            switch (Api.Problem)
            {
                case OfxrClient.NrProblem.Create:
                    if (Api.InitResult == 0 && Api.CreateResult == 0)
                        return L("NR 启动失败，请检查运行库文件是否被占用或损坏","NR failed to start. Check for a locked or damaged DLL.");
                    if (Api.ActiveRuntime == 0 && (Api.RuntimeMask & 2) != 0)
                        return L("NR 启动失败，可尝试切换至 ShortFuse 并重启游戏","NR failed to start. Try ShortFuse and restart VaM.");
                    if (Api.ActiveRuntime == 0)
                        return L("NR 启动失败，官方运行库可能不兼容，请检查驱动或换用兼容版","NR failed to start. Check driver or try a compatible runtime.");
                    return L("NR 启动失败，请检查驱动和运行库兼容性","NR failed to start. Check driver and runtime compatibility.");
                case OfxrClient.NrProblem.Evaluation:
                    return L("NR 渲染失败，请关闭后重新开启 NR","NR rendering failed. Turn NR off and on to retry.");
                case OfxrClient.NrProblem.Other:
                    return L("NR 运行异常，请检查驱动和运行库，详见日志","NR error. Check driver, runtime and log.");
                default:
                    return Api.Starting ? L("正在启动神经渲染…","Starting neural rendering…") :
                        L("NR 尚未运行，若持续请检查运行库兼容性","NR inactive. Check runtime if this persists.");
            }
        }
        void Status()
        {
            var s=Api.Current;
            bool warn=true;
            string text;
            if(Time.realtimeSinceStartup<until)text=notice;
            else if(!Live)text=L("未连接 OFXR，渲染设置不可用","OFXR offline. Controls unavailable.");
            else if(s.benchmark!=0)text=L("基准测试中，设置已锁定","Benchmark in progress");
            else if(Applying)text=L("正在应用设置…","Applying changes…");
            else if(Api.LastResult!=1)text=L("设置未保存，请重试","Change rejected. Please retry.");
            else if(page==1 && Api.RuntimePending)
                text=Api.NextRuntime==1?L("重启 VaM 后使用 ShortFuse","Restart VaM to use ShortFuse"):L("重启 VaM 后使用 NVIDIA","Restart VaM to use NVIDIA");
            else if(page==1 && Api.NrMissing)text=L("缺少 NR 运行库，请安装后重启游戏","NR runtime missing. Install it and restart VaM.");
            else if(page==1 && s.desired.nr.enabled!=0 && s.nrRunning==0)
                text=NrWarning();
            else if(page==1 && OfxrClient.ModelIndex(s.desired.nr.preset)<0)
                text=L("沿用外部预设，选择 A 或 B 可切换","External preset. Select A or B to change.");
            else if(page==1 && (Api.ModelFile==OfxrClient.Model.OfficialLegacy || Api.ModelFile==OfxrClient.Model.Community))
                text=L("310.8 测试中 A、B 输出相同","310.8 tests showed identical A/B output.");
            else if(!Api.HasMeter && (page==4||page==6))text=L("需要支持 RenderX 的新版 OFXR","Update OFXR for custom metrics");
            else if(Control.RestoreBlocked || (Control.PreferDlssFg.Value && s.desired.fgGeneration==3 && s.desired.fgEnabled!=0))
                text=L("当前为混合插帧，等待镜头补偿","Hybrid active. Check camera data.");
            else if(s.desired.fgEnabled!=0 && s.generationState==OfxrClient.GenerationPaused)text=L("插帧已暂停","Frame generation paused");
            else if(s.desired.fgEnabled!=0 && s.generationState==OfxrClient.MultiFrameUnsupported)
                text=string.Format(L("显卡不支持该倍数，当前 {0}×","Multiplier unsupported by GPU, running {0}×"),s.frameMultiplier);
            else
            {
                warn=false;
                string backend=s.desired.fgEnabled==0?L("插帧关","FG off"):
                    (s.desired.fgGeneration==2?"DLSS FG":s.desired.fgGeneration==3?"Hybrid":"FG")+" "+s.frameMultiplier+"×";
                text=s.telemetryValid==0?backend:string.Format(L("游戏 {0:F0} 帧/秒    输出 {1:F0} 帧/秒    {2}","Game {0:F0} fps    Output {1:F0} fps    {2}"),s.gameFps,s.outputFps,backend);
            }
            statusLabel.text=text;
            statusLabel.color=warn?Gold:C(151,229,221);
        }
        void Notify(string text){notice=text;until=Time.realtimeSinceStartup+2f;dirty=true;}
        void UpdateMeter(){O.Apply(Api);dirty=true;}
        void SelectMode(int mode)
        {
            bool visible=Api.Current.desired.overlay!=0;
            if((mode!=0)!=visible)Control.ToggleOverlay();
            if(mode>0){O.Mode.Value=mode;UpdateMeter();}
        }
        void Metric(int bit)
        {
            int mask=O.Mask^(1<<bit);
            if(mask==0){Notify(L("至少保留一项，或关闭悬浮窗","Keep one metric or turn off overlay"));return;}
            O.Metrics.Value=mask;
            UpdateMeter();
        }
        void Move(int dx,int dy)
        {
            O.X.Value=Mathf.Clamp(O.X.Value+dx,-600,600);
            O.Y.Value=Mathf.Clamp(O.Y.Value+dy,-300,600);
            UpdateMeter();
        }
        // Debounce a burst against one revision. Never overwrite a concurrent F10 edit.
        ulong draftMask,baseRevision;
        float flushAt;
        OfxrClient.Settings draft;
        void Adjust(ulong mask,int sign,int? absolute=null)
        {
            if(Locked)return;
            if(draftMask==0){draft=Api.Current.desired;baseRevision=Api.Current.revision;draft.reserved=(uint)Math.Max(0,Api.Scale);}
            if((mask==OfxrClient.NativeScale)!=(draftMask==OfxrClient.NativeScale) && draftMask!=0)return;
            float step=sign*.05f;
            switch(mask)
            {
                case OfxrClient.NativeScale:draft.reserved=(uint)Mathf.Clamp(absolute ?? ((int)draft.reserved+sign*5),25,100);break;
                case 1ul<<11:draft.nr.intensity=Mathf.Clamp(absolute.HasValue?absolute.Value/100f:draft.nr.intensity+step,0,2);break;
                case 1ul<<12:draft.nr.localStructure=Mathf.Clamp(absolute.HasValue?absolute.Value/100f:draft.nr.localStructure+step,0,2);break;
                case 1ul<<13:draft.nr.localTone=Mathf.Clamp(absolute.HasValue?absolute.Value/100f:draft.nr.localTone+step,0,2);break;
                case 1ul<<14:draft.nr.globalTone=Mathf.Clamp(absolute.HasValue?absolute.Value/100f:draft.nr.globalTone+step,0,2);break;
                case 1ul<<15:draft.nr.skinStructure=Mathf.Clamp(absolute.HasValue?absolute.Value/100f:draft.nr.skinStructure+step,-1,2);break;
                case 1ul<<17:draft.nr.workingScale=Mathf.Clamp(absolute.HasValue?absolute.Value/100f:draft.nr.workingScale+sign*.05f,.25f,1);break;
            }
            draftMask|=mask;
            flushAt=Time.realtimeSinceStartup+(absolute.HasValue?0:.22f);
            dirty=true;
        }
        public void Tick()
        {
            if(dragging)return;
            if(draftMask!=0 && Time.realtimeSinceStartup>=flushAt)
            {
                ulong mask=draftMask;
                draftMask=0;
                if(Locked||baseRevision!=Api.Current.revision||
                    !Control.Send("step",mask,s=>{if(mask==OfxrClient.NativeScale)s.reserved=draft.reserved;else s.nr=draft.nr;return s;}))
                    Notify(L("设置已变化，请重试","Settings changed. Retry."));
                dirty=true;
            }
            if(shell.PanelOpen && (dirty || flags!=Flags() || (until>0 && Time.realtimeSinceStartup>=until)))
            {
                if(Time.realtimeSinceStartup>=until)until=0;
                Refresh();
            }
        }
        void RuntimeRow(bool busy,string current)
        {
            int mask=fixture?3:Api.RuntimeMask;
            int selected=fixture?0:Api.NextRuntime;
            string hint=fixture?L("重启后生效","Restart required"):Api.RuntimePending?L("当前：","Active: ")+current:
                !Live?"":mask==0?current:mask!=3?L("灰色项不可用","Gray option unavailable"):L("重启后生效","Restart required");
            Heading(10,L("运行库","Runtime"),hint);
            for(int i=0;i<2;i++)
            {
                int index=i;
                bool disabled=busy || (mask & (1<<i))==0;
                Key("runtime"+i,()=>{
                    if(index==Api.NextRuntime) return;
                    if(!Api.SelectRuntime(index)) Notify(L("无法保存运行库设置","Cannot save runtime selection"));
                    else { until=0; dirty=true; }
                },i==0?"NVIDIA":"ShortFuse",70+i*150,Y(10),140,disabled?2:selected==i?1:0,RowHeight,20);
            }
        }
        void Draw(int state)
        {
            var d=draftMask==0?Api.Current.desired:draft;
            bool off=fixture?state==1||state==3:Locked;
            bool busy=off||draftMask!=0;
            Box(0,0,660,830,Navy).raycastTarget=!fixture;
            Label("RenderX",-179,-376,240,28,White,true);
            Key("zh",()=>{O.Language.Value="zh";UpdateMeter();},"中文",76,-376,72,zh?1:0,46,20);
            Key("en",()=>{O.Language.Value="en";UpdateMeter();},"EN",156,-376,72,zh?0:1,46,20);
            Key("close",()=>shell.SetPanel(false),L("关闭","Close"),266,-376,86,0,54,20);
            string[] tabs=zh ? new[]{"插帧","DLSS NR","超分辨率","悬浮窗","菜单入口"} : new[]{"Frames","DLSS NR","Upscale","Overlay","Entry"};
            int tab=page==3?4:page>=4?3:page;
            for(int i=0;i<5;i++)Tab(tabs[i],i,i==tab);
            string status=state==1?L("未连接 OFXR，渲染设置不可用","OFXR offline. Controls unavailable."):
                state==2?L("镜头补偿中断，已切换到混合插帧","Camera data lost. Switched to Hybrid."):
                state==3?L("正在应用设置…","Applying changes…"):L("游戏 36 帧/秒    输出 72 帧/秒    DLSS FG  2×","Game 36 fps    Output 72 fps    DLSS FG  2×");
            statusLabel=Label(status,0,-334,598,18,state==0?C(151,229,221):Gold,true);
            if(!fixture)Status();
            string toggle=L("关|开","Off|On");
            var g=Control.Guides;
            string model=fixture||!Live?"":Api.ModelFile==OfxrClient.Model.Official?"NVIDIA":
                Api.ModelFile==OfxrClient.Model.OfficialLegacy?L("官方 310.8","Official 310.8"):
                Api.ModelFile==OfxrClient.Model.CommunityFp16?"ShortFuse":
                Api.ModelFile==OfxrClient.Model.Community?"Magpie 310.8":Api.ModelFile==OfxrClient.Model.Missing?L("缺失","Missing"):
                Api.ModelFile==OfxrClient.Model.Checking?"…":L("未知","Unknown");
            switch(page)
            {
                case 0:
                    Section(L("帧生成","Frame generation"),-227);
                    Section(L("生成参数","Output settings"),59);
                    Row(0,L("启用插帧","Frame generation"),toggle,fixture?1:d.fgEnabled,i=>Control.ToggleFrameGeneration(),busy||(!fixture&&Api.Current.afwOnly!=0));
                    int gen=fixture?(state==2?0:1):d.fgGeneration==2?1:d.fgGeneration==3?0:-1;
                    Row(1,L("生成方式","Method"),L("混合插帧|DLSS FG","Hybrid|DLSS FG"),gen,i=>Control.ToggleBackend(),busy||gen<0,"",!fixture&&gen==0&&(!g||!g.Publishing)?1:2);
                    Row(2,L("镜头运动补偿","Camera motion"),toggle,fixture||g&&!g.Paused?1:0,i=>Control.ToggleGuides(),busy||(!fixture&&(!g||!g.Running)),L("DLSS FG 需要开启","Required for DLSS FG"));
                    bool multi=fixture||Api.HasMultiplier;
                    int mult=fixture?2:Api.HasMultiplier?Api.Multiplier:d.fgMultiplier;
                    // 4× is withheld from releases: tearing at 4× through OFXR's D3D11 bridge (2026-12-22, under investigation).
                    const int widest=2;
                    int choices=!multi?1:gen==1&&Api.DlssMax>=2?Math.Min(widest,Api.DlssMax-1):widest;
                    float hz=fixture?0:Api.Current.displayHz;
                    string multHint=!multi?L("3× 需要新版 OFXR","Update OFXR for 3×"):
                        choices==1?L("显卡仅支持 2×","GPU supports 2× only"):
                        mult>=3&&hz>1?string.Format(L("游戏需达到 {0:F0} 帧/秒","Game needs {0:F0} fps"),hz/mult):
                        choices<3?L("4× 画面不稳定，暂不开放","4× unstable, not available"):"";
                    Row(3,L("插帧倍数","Multiplier"),"2×|3×|4×",Mathf.Clamp(mult-2,0,2),
                        i=>Control.SetMultiplier(i+2),busy||gen<0,multHint,choices);
                    int scale=fixture?70:draftMask==OfxrClient.NativeScale?(int)draft.reserved:Api.Scale;
                    Range(4,L("插帧处理分辨率","FG resolution"),scale,25,100,100,OfxrClient.NativeScale,off||gen!=1||scale<=0,true,gen!=1||scale<=0);
                    break;
                case 1:
                    bool missing=!fixture && Api.NrMissing;
                    Row(0,L("神经渲染","Neural rendering"),toggle,fixture?1:d.nr.enabled,i=>Control.ToggleNeuralRendering(),busy,"",missing?1:2);
                    RuntimeRow(busy,model);
                    busy|=missing;
                    off|=missing;
                    Row(1,L("模型","Model"),"A|B",fixture?0:OfxrClient.ModelIndex(d.nr.preset),i=>Control.SetPreset(i+1),busy,"",!fixture && (Api.ModelFile==OfxrClient.Model.Community || Api.ModelFile==OfxrClient.Model.OfficialLegacy)?1:2);
                    Row(2,L("风格","Style"),L("标准|自然|电影","Standard|Natural|Cinema"),fixture?1:d.nr.style,
                        i=>Control.Send("style",1ul<<10,s=>{s.nr.style=i;return s;}),busy);
                    Range(3,L("强度","Intensity"),fixture?100:d.nr.intensity*100,0,200,100,1ul<<11,off);
                    Box(0,-11,586,1,C(75,100,130));
                    Box(0,171,586,1,C(75,100,130));
                    Range(4,L("模型分辨率","NR resolution"),fixture?75:d.nr.workingScale*100,25,100,100,1ul<<17,off,true);
                    Row(5,L("仅中心区域","Center only"),toggle,fixture?1:d.nr.foveated,
                        i=>Control.Send("foveated",1ul<<19,s=>{s.nr.foveated=i;return s;}),busy);
                    Range(6,L("局部细节","Local detail"),fixture?100:d.nr.localStructure*100,0,200,100,1ul<<12,off);
                    Range(7,L("皮肤细节","Skin detail"),fixture?100:d.nr.skinStructure*100,-100,200,-100,1ul<<15,off);
                    Range(8,L("局部色调","Local tone"),fixture?100:d.nr.localTone*100,0,200,100,1ul<<13,off);
                    Range(9,L("整体色调","Global tone"),fixture?100:d.nr.globalTone*100,0,200,100,1ul<<14,off);
                    break;
                case 2:
                    Row(0,L("超分辨率","Upscaling"),toggle,0,null,true);
                    Range(1,L("游戏渲染分辨率","Render resolution"),67,25,100,100,0,true,true,!fixture);
                    Row(2,L("预设","Preset"),L("质量|均衡|性能","Quality|Balanced|Speed"),0,null,true);
                    Label(L("实验功能暂未开放","Experimental feature unavailable"),0,110,602,23,Gold);
                    Label(L("当前使用游戏原生分辨率","Using the native game resolution"),0,150,602,20,Muted);
                    break;
                case 3:
                    Section(L("主菜单入口位置","Menu entry position"),-227);
                    Row(0,L("显示侧","Side"),L("左侧|右侧","Left|Right"),fixture||shell.Side.Value=="Right"?1:0,
                        i=>{shell.Side.Value=i==0?"Left":"Right";shell.PlaceEntry();});
                    Step(1,L("左右偏移","Horizontal"),fixture?"0 mm":shell.OffsetX.Value+" mm",
                        i=>{shell.OffsetX.Value=Mathf.Clamp(shell.OffsetX.Value+10*i,-50,50);shell.PlaceEntry();});
                    Step(2,L("上下偏移","Vertical"),fixture?"−20 mm":shell.OffsetY.Value+" mm",
                        i=>{shell.OffsetY.Value=Mathf.Clamp(shell.OffsetY.Value+10*i,-300,300);shell.PlaceEntry();});
                    Label("RenderX " + BuildVersion.Display,0,204,560,18,Muted);
                    OverlayAction(L("偏移复位","Reset offsets"),0,"resetEntry",()=>{shell.OffsetX.Value=shell.OffsetY.Value=0;shell.PlaceEntry();});
                    break;
                case 4: case 5:
                    Section(L("悬浮窗","Overlay"),-227);
                    Heading(0,L("显示模式","Mode"));
                    var modes=L("关闭|精简|详细","Off|Compact|Detailed").Split('|');
                    bool full=fixture?page==5:O.Full;
                    int mode=!fixture&&d.overlay==0?0:full?2:1;
                    bool custom=fixture||Api.HasMeter;
                    for(int i=0;i<3;i++)
                    {
                        int k=i;
                        Key("mode"+k,()=>SelectMode(k),modes[i],-2+i*117,Y(0),107,busy||(!custom&&k==1)?2:k==mode?1:0,ActionHeight,20);
                    }
                    Label(full?L("详细模式 · 显示项","Detailed metrics"):L("精简模式 · 显示项","Compact metrics"),-78,-98,426,22,White,true);
                    int mask=fixture?(full?4095:15):O.Mask;
                    int count=0;
                    var metrics=L("游戏帧率|输出帧率|插帧方式|DLSS NR|生成帧率|头显刷新率|显卡负载|显存占用|处理器负载|插帧耗时|NR 耗时|提交延迟","Game FPS|Output FPS|Method|DLSS NR|Generated|Headset Hz|GPU load|VRAM|CPU load|FG time|NR time|Delivery").Split('|');
                    for(int i=0;i<metrics.Length;i++)
                    {
                        int bit=i;
                        bool shown=(mask&(1<<i))!=0;
                        if(shown)count++;
                        Key("metric"+i,()=>Metric(bit),metrics[i],(i%3-1f)*200,-35+80*(i/3),186,!custom?2:shown?1:0,64,21);
                    }
                    Label(count+" / 12",234,-98,130,20,Muted);
                    Box(0,289,586,1,C(72,96,128));
                    OverlayAction(L("外观与位置","Appearance"),-137,"position",()=>Show(6));
                    OverlayAction(L("恢复默认","Reset defaults"),137,"resetMetrics",()=>{O.Metrics.Value=O.Full?4095:15;UpdateMeter();});
                    break;
                case 6:
                    bool styleOff=!fixture&&!Api.HasMeterStyle;
                    Section(L("悬浮窗外观","Overlay appearance"),-227);
                    Range(0,L("背景不透明度","Background opacity"),fixture?80:O.Opacity.Value,0,100,80,0,styleOff,true);
                    Range(1,L("悬浮窗大小","Overlay size"),fixture?100:O.Size.Value,60,150,100,0,styleOff,true);
                    Section(L("悬浮窗位置","Overlay position"),-19);
                    Label(fixture?"X  0 mm      Y  −60 mm":"X  "+O.X.Value+" mm      Y  "+O.Y.Value+" mm",0,26,610,20,Muted);
                    Key("up",()=>Move(0,10),L("上","Up"),0,91,86);
                    Key("left",()=>Move(-10,0),L("左","Left"),-99,162,86);
                    Key("resetPos",()=>{O.X.Value=0;O.Y.Value=-60;UpdateMeter();},L("复位","Reset"),0,162,86);
                    Key("right",()=>Move(10,0),L("右","Right"),99,162,86);
                    Key("down",()=>Move(0,-10),L("下","Down"),0,233,86);
                    Box(0,289,586,1,C(75,100,130));
                    OverlayAction(L("外观复位","Reset style"),-137,"resetStyle",()=>{O.Opacity.Value=80;O.Size.Value=100;UpdateMeter();});
                    OverlayAction(L("返回","Back"),137,"back",()=>Show(4));
                    break;
            }
        }
    }
}
