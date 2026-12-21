using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace RenderX.Setup
{
    internal sealed class SetupForm : Form
    {
        static readonly Color Ink=Color.FromArgb(27,43,61), Accent=Color.FromArgb(15,99,113),
            Sub=Color.FromArgb(73,92,111), Pale=Color.FromArgb(240,245,248);
        bool zh=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh";
        readonly Label heading,location,loader,section,gpu,note,tip,status,subheading;
        readonly TextBox folder;
        readonly Button lang,browse,bepFile,modelFile,apply,launch,check,recover,diagnostics,uninstall,help,cancel;
        readonly RadioButton nvidia,sf,skip;
        readonly ProgressBar progress;
        readonly Panel content;
        string bep="online",model="online",adapter;
        bool busy,hasBep,hasNvidia,hasSf,installed,current,valid;
        CancellationTokenSource stop;
        string L(string cn,string en) { return zh?cn:en; }

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Display
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string desc;
            public int flags;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string id;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string key;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string device,int i,ref Display d,int flags);
        static string Gpu()
        {
            var d=new Display { size=Marshal.SizeOf(typeof(Display)) };
            string found="";
            for (int i=0;i<64 && EnumDisplayDevices(null,i,ref d,0);i++)
                if (d.desc.IndexOf("RTX",StringComparison.OrdinalIgnoreCase)>=0)
                {
                    if ((d.flags&4)!=0) return d.desc;
                    if (found=="") found=d.desc;
                }
            return found;
        }
        int Recommendation()
        {
            if (Regex.IsMatch(adapter,@"RTX\s*50\d\d\b",RegexOptions.IgnoreCase)) return 1;
            if (Regex.IsMatch(adapter,@"RTX\s*(?:[234]0\d\d|A\d{4}|[2-6]000 Ada)\b",RegexOptions.IgnoreCase)) return 2;
            return 0;
        }

        T Place<T>(Control parent,T item,int x,int y,int w,int h) where T:Control
        {
            item.SetBounds(x,y,w,h);
            parent.Controls.Add(item);
            return item;
        }
        Label Line(Control parent,int x,int y,int w,int h,bool bold=false)
        {
            var l=Place(parent,new Label {TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,ForeColor=bold?Ink:Sub},x,y,w,h);
            if (bold) l.Font=new Font(Font,FontStyle.Bold);
            return l;
        }
        Button Btn(Control parent,int x,int y,int w,int h,Action click,bool primary=false)
        {
            var b=Place(parent,new Button { FlatStyle=FlatStyle.Flat,ForeColor=primary?Color.White:Accent,
                BackColor=primary?Accent:Color.White,Cursor=Cursors.Hand },x,y,w,h);
            b.FlatAppearance.BorderSize=primary?0:1;
            b.FlatAppearance.BorderColor=Color.FromArgb(208,220,226);
            b.EnabledChanged+=(s,e)=>{
                b.BackColor=!b.Enabled?Pale:primary?Accent:Color.White;
                b.ForeColor=!b.Enabled?Sub:primary?Color.White:Accent;
            };
            b.Click+=(s,e)=>click();
            return b;
        }
        internal SetupForm()
        {
            AutoScaleMode=AutoScaleMode.Dpi;
            AutoScaleDimensions=new SizeF(96,96);
            Font=new Font("Microsoft YaHei UI",9.5f);
            ForeColor=Ink; BackColor=Pale;
            StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            Text="VaM.RenderX   "+BuildVersion.Display;
            AutoScroll=true;
            ClientSize=new Size(636,628);
            heading=Line(this,24,9,238,39,true);
            heading.Font=new Font("Segoe UI",17,FontStyle.Bold);
            heading.Text="VaM.RenderX";
            subheading=Line(this,24,46,420,23);
            lang=Btn(this,472,20,140,36,()=>{zh=!zh;RefreshLabels();});
            content=Place(this,new Panel {BackColor=Color.White},24,82,588,320);
            location=Line(content,18,10,400,26,true);
            folder=Place(content,new TextBox {ReadOnly=true,BackColor=Color.White,BorderStyle=BorderStyle.FixedSingle},20,44,425,29);
            browse=Btn(content,454,39,114,34,Browse);
            loader=Line(content,18,81,404,32);
            bepFile=Btn(content,430,81,138,32,()=>Pick(true));
            Place(content,new Panel {BackColor=Pale},20,126,548,2);
            section=Line(content,18,138,225,28,true);
            gpu=Line(content,243,138,325,28);
            gpu.TextAlign=ContentAlignment.MiddleRight;
            nvidia=Place(content,new RadioButton(),20,172,380,29);
            sf=Place(content,new RadioButton(),20,205,380,29);
            skip=Place(content,new RadioButton {Checked=true},20,238,380,29);
            modelFile=Btn(content,430,174,138,34,()=>Pick(false));
            note=Line(content,18,270,550,43);
            tip=Line(this,24,407,440,38);
            help=Btn(this,472,411,140,32,Help);
            progress=Place(this,new ProgressBar {Maximum=100},24,454,588,6);
            status=Line(this,24,465,460,54);
            cancel=Btn(this,498,474,114,32,()=>stop.Cancel());
            cancel.Visible=false;
            apply=Btn(this,24,525,288,44,()=>Start("setup"),true);
            launch=Btn(this,324,525,288,44,()=>Start("launch"));
            check=Btn(this,24,580,138,33,()=>Start("check"));
            recover=Btn(this,174,580,138,33,()=>Start("recover"));
            diagnostics=Btn(this,324,580,138,33,()=>Start("diagnostics"));
            uninstall=Btn(this,474,580,138,33,()=>Start("uninstall"));
            adapter=Gpu();
            foreach (var r in new[]{nvidia,sf,skip})
                r.CheckedChanged+=(s,e)=>{if (((RadioButton)s).Checked){model="online";RefreshLabels();}};
            FormClosing+=(s,e)=>{if(busy){e.Cancel=true;if(cancel.Visible)stop.Cancel();}};
            RefreshLabels();
        }

        void RefreshLabels()
        {
            lang.Text=L("Switch to English","切换为中文");
            subheading.Text=L("安装与启动    /    ","Install && launch    /    ")+BuildVersion.Display;
            location.Text=L("VaM 安装目录","VaM installation");
            browse.Text=L("选择 VaM.exe","Browse…");
            bool chosen=folder.Text.Length>0;
            loader.Text=!chosen?L("选择 VaM.exe 后检测 BepInEx 5","Select VaM.exe to check for BepInEx 5"):
                hasBep?L("已检测到 BepInEx，保留现有版本","BepInEx detected · keep current version"):
                bep=="online"?L("将安装 BepInEx 5.4.23.6    ·    0.6 MB","Install BepInEx 5.4.23.6    ·    0.6 MB"):
                    L("本地文件    ","Local    ")+Path.GetFileName(bep);
            bepFile.Text=bep=="online"?L("本地 BepInEx","Local BepInEx"):L("改用在线下载","Use download");
            bepFile.Enabled=chosen&&!hasBep;
            section.Text=L("神经渲染运行库","Neural Rendering");
            gpu.Text=adapter==""?L("未识别 RTX 显卡","RTX GPU not detected"):adapter;
            var rec=L("    推荐","    Recommended");
            nvidia.Text="NVIDIA   ·   "+(hasNvidia?L("已安装","Installed"):"188 MB")+(Recommendation()==1?rec:"");
            sf.Text="ShortFuse   ·   "+(hasSf?L("已安装","Installed"):"198 MB")+(Recommendation()==2?rec:"");
            skip.Text=L("跳过，保留现有选择","Skip and keep existing settings");
            modelFile.Text=model=="online"?L("本地 ZIP / DLL","Local ZIP / DLL"):L("改用在线下载","Use download");
            modelFile.Enabled=chosen&&!skip.Checked&&!(sf.Checked?hasSf:hasNvidia);
            note.Text=(model=="online"?"":Path.GetFileName(model)+"   ")+(sf.Checked?
                L("未签名的社区版，来自 janblade / GitHub。非 NVIDIA 官方发行。","Unsigned community build from janblade on GitHub. Unofficial."):
                nvidia.Checked?L("NVIDIA 签名版，取自 RTX Remix 1.6.1。","NVIDIA-signed runtime from RTX Remix 1.6.1."):
                L("无需 NR 即可使用菜单及可用的插帧功能。","The menu and supported frame generation modes work without NR."));
            tip.Text=L("组件来自 GitHub，国内用户可能需要 VPN。","Downloads use GitHub. A VPN may be needed in China.");
            help.Text=L("离线安装指南","Offline guide");
            apply.Text=installed && !current ? L("升级到 ","Upgrade to ")+BuildVersion.Display : installed?L("更新或应用设置","Update or apply"):L("安装 RenderX","Install RenderX");
            launch.Text=L("启动 VR","Launch VR");
            check.Text=L("检查","Check");recover.Text=L("中断恢复","Recover");
            diagnostics.Text=L("导出诊断","Diagnostics");uninstall.Text=L("卸载","Uninstall");
            cancel.Text=L("取消下载","Cancel");
            foreach (var b in new[]{apply,launch,check,recover,diagnostics,uninstall})
                b.Enabled=!busy && chosen && (b==recover || b==diagnostics || (valid && (b==apply || (b==uninstall ? installed : current))));
            foreach (var r in new[]{sf,nvidia,skip}) r.Enabled=chosen;
        }

        void Browse()
        {
            using (var dlg=new OpenFileDialog {Filter="VaM|VaM.exe",Title=L("选择 VaM.exe","Select VaM.exe")})
            {
                if (dlg.ShowDialog(this)!=DialogResult.OK) return;
                if (!String.Equals(Path.GetFileName(dlg.FileName),"VaM.exe",StringComparison.OrdinalIgnoreCase)) return;
                SetRoot(Path.GetDirectoryName(dlg.FileName));
            }
        }

        internal void SetRoot(string path)
        {
            folder.Text=path;
            status.Text=""; bep=model="online";
            Inspect(true);
        }

        void Inspect(bool select)
        {
            valid=current=hasBep=installed=hasSf=hasNvidia=false;
            try
            {
                var state=new Installation(folder.Text);
                hasBep=state.HasLoader;installed=state.IsInstalled;current=state.Current;
                hasSf=state.HasModel(true);hasNvidia=state.HasModel(false);
                valid=true;
                if (select)
                {
                    if (state.Selected=="shortfuse") sf.Checked=true;
                    else if (state.Selected=="nvidia") nvidia.Checked=true;
                    else if (installed) skip.Checked=true;
                    else if (Recommendation()==1) nvidia.Checked=true;
                    else if (Recommendation()==2) sf.Checked=true;
                    else skip.Checked=true;
                }
            }
            catch(Exception ex) { status.Text=ex.Message; }
            RefreshLabels();
        }
        void Pick(bool loaderFile)
        {
            if ((loaderFile?bep:model)!="online")
            {
                if (loaderFile) bep="online"; else model="online";
            }
            else using (var pick=new OpenFileDialog {Filter=loaderFile?"BepInEx 5.4.23.6 x64|*.zip":"NR|*.zip;*.dll"})
            {
                if (pick.ShowDialog(this)!=DialogResult.OK) return;
                if (loaderFile) bep=pick.FileName; else model=pick.FileName;
            }
            RefreshLabels();
        }
        void Help()
        {
            MessageBox.Show(this,L(
                "1. 在随包的 GUIDE.zh-CN.md 中打开对应的下载链接。缺少加载器时选择本地 BepInEx ZIP。\n\n2. 选择 NVIDIA 或 ShortFuse，再选择本地 ZIP / DLL，无需解压。\n\n3. 点击安装。上游版本改变时请用指南中指定的版本，或跳过 NR。",
                "1. See GUIDE.md in the package for download links. If needed, select the local BepInEx ZIP.\n\n2. Select NVIDIA or ShortFuse, then Local ZIP / DLL. No extraction needed.\n\n3. Install. Use the pinned versions if upstream files change, or skip NR."),help.Text);
        }

        void Start(string action)
        {
            if (busy) return;
            string[] input={action,folder.Text};
            if (action=="setup")
            {
                input=new[]{action,folder.Text,skip.Checked?"none":sf.Checked?"shortfuse":"nvidia",bep,model};
                string what=L("备份并替换 OpenVR，安装或更新 RenderX。","Back up and replace OpenVR, install or update RenderX.");
                if (!hasBep) what+=L("\n安装共享 BepInEx 5，卸载 RenderX 时保留。","\nInstall shared BepInEx 5. Uninstall retains it.");
                if (sf.Checked) what+=L("\n启用未签名的 ShortFuse 社区版，仅在信任来源时继续。","\nUse unsigned ShortFuse. Continue only if you trust this source.");
                if (nvidia.Checked) what+=L("\n启用 NVIDIA NR 运行库。","\nSelect the NVIDIA NR runtime.");
                if (!Confirm(what)) return;
            }
            if (action=="recover" && !Confirm(L("恢复中断前的文件？","Restore files from before the interruption?"))) return;
            if (action=="uninstall" && !Confirm(L("恢复原版 OpenVR，保留 BepInEx、配置和 NR。","Restore stock OpenVR. Keep BepInEx, settings and NR."))) return;
            if (action=="diagnostics")
                using (var save=new SaveFileDialog {Filter="Text|*.txt",FileName="RenderX-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".txt",OverwritePrompt=false})
                {
                    if (save.ShowDialog(this)!=DialogResult.OK) return;
                    if (File.Exists(save.FileName)) { status.Text=L("请选择新文件名","Choose a new filename."); return; }
                    input=new[]{action,folder.Text,save.FileName};
                }
            busy=true;
            content.Enabled=lang.Enabled=false;
            progress.Value=0;
            RefreshLabels();
            status.Text=action=="launch"?L("等待游戏退出…","Waiting for VaM to exit…"):L("处理中…","Working…");
            stop=new CancellationTokenSource();
            Program.CancelToken=stop.Token;
            Program.Report=(percent,label)=>BeginInvoke(new Action(()=>{
                cancel.Visible=percent<100 && label!="RenderX";
                progress.Value=percent;
                status.Text=label;
            }));
            Program.VrUnavailable=()=>BeginInvoke(new Action(()=>{
                string hint=L("VR 初始化失败。请连接头显并检查 OpenXR，退出游戏后重试。桌面模式可继续使用。",
                    "VR could not start. Connect your headset, check OpenXR and restart VaM. You can continue in desktop mode.");
                status.Text=hint;
                MessageBox.Show(this,hint,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
            }));
            bool optional=false;
            ThreadPool.QueueUserWorkItem(_=>{
                string error=null;
                Program.Optional=()=>optional=true;
                try { Program.Execute(input); }
                catch (Exception ex) { error=stop.IsCancellationRequested?L("下载已取消","Download cancelled"):ex.Message; }
                BeginInvoke(new Action(()=>{
                    stop.Dispose();
                    busy=false;
                    content.Enabled=lang.Enabled=true;
                    cancel.Visible=false;
                    progress.Value=error==null?100:0;
                    if (error==null) bep=model="online";
                    Inspect(false);
                    if (error==null)
                        status.Text=action=="uninstall"?L("已还原 OpenVR","OpenVR restored"):
                            action=="diagnostics"?L("诊断已保存，请检查后再分享。","Saved. Review diagnostics before sharing."):
                            L("完成","Done")+"    "+BuildVersion.Display;
                    else
                    {
                        status.Text=error;
                        if (action=="setup" && !stop.IsCancellationRequested)
                        {
                            string detail=error;
                            if (error.Contains("SHA-256")) detail+=L("\n上游文件可能已更改，未安装此文件。","\nUpstream files may have changed. This file was rejected.");
                            if (optional)
                                detail+=L("\n已检测到核心安装。可选本地文件，或跳过 NR 后启动。","\nCore detected. Choose a local file or skip NR and launch.");
                            else detail+=L("\n可改用本地文件。","\nYou can choose a local file.");
                            Failure(detail,optional);
                        }
                        else MessageBox.Show(this,error,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    }
                }));
            });
        }
        void Failure(string detail,bool optional)
        {
            using (var d=new Form { Text=Text,ClientSize=new Size(532,224),Font=Font,BackColor=Pale,
                StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
                MaximizeBox=false,MinimizeBox=false })
            {
                Place(d,new TextBox {ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Text=detail,
                    BorderStyle=BorderStyle.None,BackColor=Pale},20,18,492,133);
                Btn(d,20,165,144,38,()=>d.DialogResult=DialogResult.Retry,true).Text=L("重试","Retry");
                Btn(d,176,165,164,38,()=>d.DialogResult=DialogResult.Yes).Text=L("从本地导入","Use local file");
                if (optional) Btn(d,352,165,160,38,()=>d.DialogResult=DialogResult.Ignore).Text=L("跳过 NR","Skip NR");
                switch(d.ShowDialog(this))
                {
                    case DialogResult.Retry: BeginInvoke(new Action(()=>Start("setup"))); break;
                    case DialogResult.Yes:
                        if (optional) model="online"; else bep="online";
                        Pick(!optional);
                        if ((optional?model:bep)!="online") BeginInvoke(new Action(()=>Start("setup")));
                        break;
                    case DialogResult.Ignore: skip.Checked=true; status.Text=L("已保留核心组件，未更改运行库选择。","Core installed. Runtime selection unchanged."); break;
                }
            }
        }

        bool Confirm(string what)
        {
            return MessageBox.Show(this,what+"\n\n"+folder.Text,Text,MessageBoxButtons.OKCancel,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.OK;
        }
    }
}
