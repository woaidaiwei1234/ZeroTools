using System;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace ZeroLens
{
    internal sealed class Live : IDisposable
    {
        readonly Dispatcher ui;
        readonly DispatcherTimer timer;
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly Layer layer=new Layer();
        readonly Translator translator;
        internal Action Notify=delegate{};
        internal Action<string> Ended=delegate{};
        Probe controls,optical;
        Frame uia,ocr,popup;
        Rectangle lastWindow;
        List<Rectangle> menus=new List<Rectangle>();
        string menuKey="",labelKey="";
        long nextUi,nextImage,nextNotice,offSince;
        int generation;
        bool readBusy,ocrBusy,dirty,force,active;
        string note="";
        Point pointer;
        float factor=1;
        int hover=-1;
        internal int OcrMode; // 0 fill missing, 1 always, 2 off
        internal int Look; // 0 native colours, 1 lavender, 2 indigo
        bool NeedText {get{return uia!=null&&!uia.Protected&&(OcrMode==1||OcrMode==0&&uia.NeedOcr);}}
        bool NeedStyle {get{return Look==0 && OcrMode!=2 && uia!=null && !uia.Protected && uia.Items.Any(item=>!item.Menu);}}
        internal float Zoom=1f;
        internal bool Ai=true;
        internal Target Root {get;private set;}
        internal Target Current {get;private set;}
        internal bool FollowDialogs;
        internal bool InDialog {get{return Running&&Current!=Root;}}
        internal bool Paused {get;private set;}
        internal bool Running {get{return Current!=null;}}
        internal bool InFront {get{return active;}}
        internal bool Protected {get{return uia!=null&&uia.Protected;}}
        internal bool Ready {get{return translator.ModelReady;}}
        internal bool Failed {get{return translator.ModelFailed;}}
        internal int Shown {get{return active&&!Paused?layer.Count:0;}}
        internal bool UsingOcr {get{return ocr!=null&&ocr.Items.Count>0;}}
        internal bool ReadingOcr {get{return ocrBusy;}}
        internal string EngineStatus {get{return Ai?translator.Status:"仅词典";}}
        internal int Terms {get{return translator.TotalTerms;}}
        internal Glossary Personal {get{return translator.Personal;}}
        internal List<Mark> Review {get{return translator.Review;}}
        internal int Learned {get{return translator.Session.Count;}}
        internal int Waiting {get;private set;}
        internal int Found {get;private set;}
        internal int UiCount {get{return uia==null?0:uia.Items.Count;}}
        internal int OcrCount {get{return (ocr==null?0:ocr.Items.Count)+(popup==null?0:popup.Items.Count);}}
        internal int UiMs {get{return uia==null?0:uia.Cost;}}
        internal int OcrMs {get{return popup!=null?popup.Cost:ocr==null?0:ocr.Cost;}}
        internal List<Mark> Marks {get;private set;}
        internal IntPtr LayerWindow {get{return layer.Handle;}}
        internal string Info{
            get{
                if(Current==null)return "";
                if(Paused)return "已显示原文，按 F8 恢复汉化";
                if(!active)return "目标在后台，切回该窗口继续汉化";
                if(!String.IsNullOrEmpty(note))return note;
                if(uia==null)return "正在读取窗口控件";
                if(uia.Protected)return "检测到敏感输入，已暂停此窗口的汉化";
                if(Failed)return EngineStatus+"，已保留词典翻译";
                if(Ai&&Waiting>0&&!Ready)return "已显示词典译文，正在准备本地模型";
                if(Waiting>0&&translator.Busy)return "正由 35B 翻译 "+Waiting+" 条文字";
                if(translator.LastError.Length>0)return translator.LastError;
                if(Shown==0 && ocrBusy)return "正在识别英文画面";
                if(Shown==0 && Found==0)return "没有找到可翻译的英文，请尝试增强识别";
                if(Shown==0 && !Ai)return "词典未匹配，请开启本地模型";
                return "译文跟随窗口 · 可直接点击原按钮";
            }
        }
        internal Live(Dispatcher owner){
            ui=owner;Marks=new List<Mark>();
            translator=new Translator(ui);
            translator.Changed=()=>{dirty=true;nextNotice=0;};
            timer=new DispatcherTimer(DispatcherPriority.Background,ui){Interval=TimeSpan.FromMilliseconds(52)};
            timer.Tick+=(s,e)=>Tick();
        }
        internal void Start(Target t){
            if(t==null||!t.Alive)return;
            bool reuse=Running && !Failed;
            if(reuse && Root.Alive && t.Pid==Root.Pid && (t.Window==Root.Window ||
                FollowDialogs && t.Window==Current.Window && Win.IsOwnedDialog(Root,t.Window))){
                if(t.Window==Root.Window)Root.Title=t.Title;else Current.Title=t.Title;
                Paused=false;offSince=clock.ElapsedMilliseconds;
                Refresh();Tick();Notify();return;
            }
            ClearReaders();Root=Current=t; Paused=false; active=false;
            translator.Scope=Root.App;
            Marks.Clear();Found=0;Waiting=0;
            controls=new Probe(false);optical=new Probe(true);
            if(reuse)translator.NewTarget();else translator.Begin(Ai);
            offSince=clock.ElapsedMilliseconds;
            timer.Start();Tick();Notify();
        }
        internal void ShowTarget(){
            if(!Running||!Current.Alive)return;
            if(Win.IsIconic(Current.Window))Win.ShowWindow(Current.Window,9);
            var next=Win.ResolveActive(Current.Window);
            if(next!=IntPtr.Zero)Win.SetForegroundWindow(next);
        }
        internal void ChangeRecognition(){
            OcrMode=(OcrMode+1)%3;
            if(!Running)return;
            if(OcrMode==2 && optical!=null){
                optical.Dispose();optical=new Probe(true);ocrBusy=false;
            }
            Refresh();ShowTarget();
        }
        internal void ChangeModel(bool value){
            if(Ai==value && !Failed)return;
            Ai=value;
            if(Running){translator.Begin(Ai);dirty=true;}
            Notify();
        }
        internal void Toggle(){
            if(!Running)return;
            Paused=!Paused;
            if(Paused){active=false;offSince=clock.ElapsedMilliseconds;Invalidate();}else Refresh();
            Notify();
        }
        internal void Refresh(){
            if(!Running)return;
            force=true;translator.Retry();Invalidate();nextNotice=0;
        }
        internal void Restyle(){dirty=true;labelKey="";nextImage=nextNotice=0;}
        internal void Stop(){
            timer.Stop();ClearReaders();translator.Reset();
            Root=Current=null;active=false;Paused=false;note="";
            Marks.Clear();Found=0;Waiting=0;Notify();
        }
        void Invalidate(){
            generation++;
            layer.Clear();uia=ocr=popup=null;nextUi=nextImage=0;dirty=true;note="";
            labelKey=menuKey="";menus.Clear();hover=-1;
        }
        void ClearReaders(){
            Invalidate();
            if(controls!=null)controls.Dispose();
            if(optical!=null)optical.Dispose();
            controls=null;optical=null;readBusy=ocrBusy=false;
        }
        internal void DisposeNow(){
            timer.Stop();Root=Current=null;ClearReaders();translator.Dispose();layer.Dispose();
        }
        public void Dispose(){DisposeNow();}
        void Tick(){
            if(!Running)return;
            try{Step();}catch(Exception){layer.Clear();labelKey="";note="窗口变化，正在重新定位";nextUi=0;}
        }
        void Publish(long now){
            if(now<nextNotice)return;
            nextNotice=now+275;Notify();
        }
        void Step(){
            long now=clock.ElapsedMilliseconds;
            var fg=Win.GetForegroundWindow();
            var route=Win.DialogRoute(Root,Current,fg,FollowDialogs);
            if(route==IntPtr.Zero){
                Stop();Ended("目标窗口已关闭，本地模型已释放");return;
            }
            if(route!=Current.Window || !Current.Alive){
                var candidate=route==Root.Window?Root:Win.Describe(route);
                if(candidate==null || candidate.Pid!=Root.Pid)candidate=Root;
                if(candidate.Window!=Current.Window){
                    Invalidate();Current=candidate;active=false;
                    Marks.Clear();Review.Clear();Found=Waiting=0;nextNotice=0;
                    if(!Paused)offSince=now;
                }
            }
            var target=Current;
            if(!target.Foreground||Paused){
                if(active){active=false;offSince=now;Invalidate();nextNotice=0;}
                if(now-offSince>300000 && Ai){Stop();Ended("目标窗口已闲置 5 分钟，已释放模型");return;}
                Publish(now);return;
            }
            var bounds=Win.Bounds(target.Window);
            if(!Win.Valid(bounds) || !bounds.IntersectsWith(Win.Desktop)){layer.Hide();return;}
            float dpi=Math.Max(1f,Win.GetDpiForWindow(target.Window)/96f);
            if(!active || bounds.Size!=lastWindow.Size || Math.Abs(factor-dpi)>.02f){
                active=true;factor=dpi;Invalidate();
            }
            lastWindow=bounds;
            var pop=Win.Menus(target.Pid);
            var regions=pop.Select(m=>Win.At(Win.Bounds(m),bounds)).ToList();
            var key=String.Join(",",pop)+String.Join(",",regions);
            if(key!=menuKey){
                generation++;menuKey=key;menus=regions;
                popup=null;
                if(uia!=null){uia.Items.RemoveAll(x=>x.Popup);uia.Slots.Clear();}
                dirty=true;nextUi=0;nextImage=now+45;
            }
            if(!readBusy && now>=nextUi)Scan(false);
            bool needMenu=menus.Count!=0 && uia!=null && !uia.Protected && uia.Slots.Count>0 && OcrMode!=2;
            if(!ocrBusy && now>=nextImage && (needMenu || menus.Count==0 && (NeedText||NeedStyle)))Scan(true);
            pointer=Win.Pointer();
            var local=new Point(pointer.X-bounds.Left,pointer.Y-bounds.Top);
            int over=Marks.FindIndex(m=>m.From.Area.Contains(local));
            if(hover!=over){hover=over;dirty=true;labelKey="";}
            if(dirty && uia!=null)Rebuild();
            if(Current!=null && Current.Foreground)layer.Follow(bounds,false);
            else layer.Hide();
            Publish(now);
        }
        void Rebuild(){
            dirty=false;
            var labels=Words.Merge(uia,ocr,menus.Count>0);
            if(menus.Count>0 && popup!=null && !uia.Protected && OcrMode!=2)
                foreach(var hit in popup.Items)Words.Add(labels,hit);
            Found=labels.Count;
            int waiting;
            Marks=translator.Match(labels,Ai&&active&&!Paused,out waiting);Waiting=waiting;
            string key=String.Join(";",Marks.Select(m=>m.From.Id+m.To+m.From.Paper+"/"+m.From.Ink+"/"+m.From.Indent+"/"+m.From.InkHeight+"/"+m.From.InkWidth))+"#"+menuKey;
            if(key==labelKey)return;
            if(Current!=null && Current.Foreground && !Paused){
                layer.Draw(Marks,lastWindow,menus,factor,Look,pointer,Zoom);labelKey=key;
            }
        }
        static bool CopyColors(List<Box> old,List<Box> current){
            bool changed=old.Count!=current.Count;
            var map=new Dictionary<string,Box>();
            foreach(var b in old)map[b.Id]=b;
            foreach(var b in current){
                Box found;
                if(map.TryGetValue(b.Id,out found))b.CopyStyle(found);else changed=true;
            }
            return changed;
        }
        void Scan(bool image){
            var reader=image?optical:controls;
            var ticket=generation;
            var q=new ReadRequest{Handle=Current.Window.ToInt64(),Pid=Current.Pid,Force=force};
            if(image){
                ocrBusy=true;force=false;
                q.Mask=uia.Mask.ToList();
                if(menus.Count!=0)q.MenuSlots=uia.Slots.ToList();
                else{
                    q.StyleOnly=!NeedText;
                    if(NeedStyle)q.Hints=uia.Items.Where(e=>!e.Menu).ToList();
                }
            }else readBusy=true;
            Task.Run(()=>{
                Frame result;
                try{result=reader.Fetch(q);}catch(Exception){result=new Frame{Note="读取失败，正在重试"};}
                if(ui.HasShutdownStarted)return;
                ui.BeginInvoke(new Action(()=>{
                    if(!Running||reader!=(image?optical:controls))return;
                    if(image)ocrBusy=false;else readBusy=false;
                    long now=clock.ElapsedMilliseconds;
                    if(ticket!=generation || Paused || !Current.Foreground || result==null)return;
                    if(image)nextImage=now+(q.MenuSlots.Count>0?3500:q.StyleOnly?2400:Math.Max(760,Math.Min(3200,result.Cost*2)));
                    else nextUi=now+(menus.Count==0?330:155);
                    if(!String.IsNullOrEmpty(result.Note) && !q.StyleOnly)note=result.Note;
                    else if(result.Note.Length==0 && (!image || note.Contains("识别")))note="";
                    if(result.Window.Size!=lastWindow.Size){
                        if(!image){layer.Clear();labelKey="";uia=ocr=popup=null;}
                        return;
                    }
                    if(result.Protected){
                        if(!Protected){
                            generation++;layer.Clear();labelKey="";
                            ocr=popup=null;Marks.Clear();Review.Clear();Found=Waiting=0;
                            if(optical!=null){optical.Dispose();optical=new Probe(true);ocrBusy=false;}
                        }
                        uia=result;dirty=false;nextNotice=0;return;
                    }
                    if(image){
                        if(uia==null || uia.Protected || OcrMode==2)return;
                        if(q.MenuSlots.Count>0){
                            if(menus.Count==0||uia.Slots.Count==0)return;
                            popup=result;
                        }else{
                            if(menus.Count!=0)return;
                            if(!q.StyleOnly && NeedText)ocr=result;
                            if(NeedStyle)CopyColors(result.Hints,uia.Items);
                        }
                    }else{
                        if(uia!=null && !result.Protected){
                            bool changed=CopyColors(uia.Items,result.Items);
                            if(changed || uia.NeedOcr!=result.NeedOcr || uia.Protected)nextImage=0;
                        }
                        uia=result;
                        if(!NeedText)ocr=null;
                        if(uia.Protected || uia.Slots.Count==0 || OcrMode==2)popup=null;
                    }
                    dirty=true;
                }),DispatcherPriority.Background);
            });
        }
    }
}
