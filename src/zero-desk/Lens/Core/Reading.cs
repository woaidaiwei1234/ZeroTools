using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace ZeroLens
{
    internal sealed class Box
    {
        public string Text, Kind;
        public int X,Y,W,H,Score;
        public int Paper,Ink,Indent,InkWidth,InkHeight;
        public bool Bold;
        internal string Id {get{return Kind+Area.ToString()+"|"+Text;}}
        internal void CopyStyle(Box other){
            Paper=other.Paper;Ink=other.Ink;Indent=other.Indent;
            InkWidth=other.InkWidth;InkHeight=other.InkHeight;Bold=other.Bold;
        }
        internal Rectangle Area {get {return new Rectangle(X,Y,W,H);} set {X=value.X;Y=value.Y;W=value.Width;H=value.Height;}}
        internal bool Popup {get{return Kind=="popup"||Kind=="popocr";}}
        internal bool Pixel {get{return Kind=="ocr"||Kind=="popocr";}}
        internal bool Menu {get{return Popup || Kind=="menu";}}
        internal static Box Make(string text,string kind,Rectangle rect,int score){
            return new Box{Text=text,Kind=kind,Area=rect,Score=score};
        }
    }

    internal sealed class Frame
    {
        public List<Box> Items=new List<Box>();
        public List<Box> Mask=new List<Box>();
        public List<Box> Hints=new List<Box>();
        public List<Box> Slots=new List<Box>();
#if CHECKS
        public List<string> Geometry=new List<string>();
#endif
        public string Note="";
        public bool Protected, NeedOcr;
        internal void Protect(){
            Protected=true;NeedOcr=false;
            Items.Clear();Slots.Clear();Hints.Clear();Mask.Clear();
        }
        public int Cost,Width,Height,OffsetX,OffsetY;
        internal Rectangle Window {
            get {return new Rectangle(OffsetX,OffsetY,Width,Height);}
            set {Width=value.Width;Height=value.Height;OffsetX=value.X;OffsetY=value.Y;}
        }
    }

    internal sealed class ReadRequest
    {
        public long Handle;
        public int Pid;
        public List<Box> Mask=new List<Box>();
        public List<Box> Hints=new List<Box>();
        public List<Box> MenuSlots=new List<Box>();
        public bool Force,StyleOnly;
    }

    internal static class Words
    {
        static readonly Regex english=new Regex("[a-zA-Z]{2}",RegexOptions.Compiled);
        static readonly Regex reject=new Regex(@"[\u3040-\u30ff\u3400-\u9fff\uac00-\ud7af]|(:[/\\]|[/\\].*[/\\]|https?://|www\.|@\w|\w+\.(?:exe|dll|jpg|txt|json|zip|pdf|cs|py|js|docx|png|ini|bat|gguf|md)$)|\b(?:[A-F0-9]{12,}|[0-9]{6,}|[a-z0-9+/_=-]{30,})\b",RegexOptions.IgnoreCase|RegexOptions.Compiled);
        static readonly Regex keys=new Regex(@"^(?:(?:ctrl|alt|shift|win)\s*\+|https?[:/]|0x[0-9A-F]+$|(?:[0-9.]+ )?(KB|MB|GB|TB|KiB|MiB|GiB|Hz|MHz|GHz|ms|dpi|bits?)$)",RegexOptions.IgnoreCase|RegexOptions.Compiled);
        internal static string Clean(string value){
            if(String.IsNullOrWhiteSpace(value)||value.Length>280)return null;
            string s=value.Split('\t')[0].Trim();
            s=Regex.Replace(s,@"\(&[A-Za-z]\)$","").Trim();
            s=Regex.Replace(s,@"(?<!&)&(?=\w)","").Replace("&&","&");
            s=Regex.Replace(s,@"\s+"," ").Trim();
            if(s.Length<2||s.Length>140||!english.IsMatch(s)||reject.IsMatch(s)||keys.IsMatch(s)||s.IndexOf('|')>=0)return null;
            int contentLength=Regex.Replace(s,@"\s*:\s*[-—–]{3,}$","").Length;
            if(s.Count(Char.IsLetter)<contentLength*0.38 || s.Count(c=>c=='_')>=2)return null;
            return s;
        }
        internal static bool Close(Rectangle a,Rectangle b){
            Rectangle shared=Rectangle.Intersect(a,b);
            if(!Win.Valid(shared))return false;
            int smaller=Math.Min(a.Width*a.Height,b.Width*b.Height);
            return shared.Width*shared.Height>smaller*.56;
        }
        internal static void Add(List<Box> boxes,Box v){
            if(v.Text==null || v.W<8||v.H<6||v.H>180||v.W>5000 || boxes.Count>=200)return;
            for(int k=0;k<boxes.Count;k++){
                var old=boxes[k];
                if(!Close(old.Area,v.Area))continue;
                if(v.Popup&&!old.Popup || v.Kind!="ocr" && old.Kind=="ocr")boxes[k]=v;
                else if(v.Kind==old.Kind && v.Text==old.Text && v.W*v.H<old.W*old.H)boxes[k]=v;
                return;
            }
            boxes.Add(v);
        }
        internal static List<Box> Merge(Frame ui,Frame ocr,bool menuVisible){
            var result=new List<Box>();
            if(ui!=null)foreach(var item in ui.Items.OrderByDescending(x=>x.Popup)){
                if(item.Popup && !menuVisible) continue;
                Add(result,item);
            }
            if(ocr!=null && ui!=null && !ui.Protected){
                foreach(var item in ocr.Items){
                    if(ui.Mask.Any(mask=>mask.Area.IntersectsWith(item.Area)))continue;
                    Add(result,item);
                }
            }
            return result;
        }
    }

    internal sealed class Reader
    {
        readonly Stopwatch time=Stopwatch.StartNew();
        readonly Frame frame=new Frame();
        readonly List<Rectangle> popups=new List<Rectangle>();
        Rectangle root,client;
        int pid,visited,body;
        bool hasNativeMenu;
        internal static Frame Read(IntPtr h,int pid){return new Reader().Inspect(h,pid);}
        Frame Inspect(IntPtr h,int process){
            pid=process;frame.Window=root=Win.Bounds(h);client=Win.Client(h);
            if(!Win.Valid(root)||!Win.Valid(client))return frame;
            var menus=Win.Menus(pid);
            foreach(var menu in menus)popups.Add(Win.Bounds(menu));
            ReadNative(h);
            var request=new CacheRequest{TreeScope=TreeScope.Element,TreeFilter=Automation.RawViewCondition};
            foreach(var p in new[]{AutomationElement.NameProperty,AutomationElement.BoundingRectangleProperty,
                AutomationElement.ControlTypeProperty,AutomationElement.IsOffscreenProperty,
                AutomationElement.IsPasswordProperty,AutomationElement.ProcessIdProperty}) request.Add(p);
            using(request.Activate()){
                foreach(var menu in menus)InspectTree(menu,true);
                InspectTree(h,false);
            }
            if(frame.Protected)frame.Protect();
            else frame.NeedOcr=body<4;
            frame.Cost=(int)time.ElapsedMilliseconds;
            return frame;
        }
        void ReadNative(IntPtr h){
            var menu=Win.GetMenu(h);
            if(menu==IntPtr.Zero)return;
            int count=Math.Min(48,Win.GetMenuItemCount(menu));
            for(uint i=0;i<count;i++){
                var name=new StringBuilder(256); Win.Rect rect;
                if(Win.GetMenuString(menu,i,name,name.Capacity,0x400)==0 || !Win.GetMenuItemRect(h,menu,i,out rect))continue;
                string label=Words.Clean(name.ToString());var b=rect.AsRect();
                if(label==null || !Win.Valid(b) || !root.IntersectsWith(b))continue;
                Words.Add(frame.Items,Box.Make(label,"menu",Win.At(b,root),100)); hasNativeMenu=true;
            }
        }
        void InspectTree(IntPtr handle,bool menu){
            try{
                var start=AutomationElement.FromHandle(handle);
                if(start==null)return;
                var pending=new Queue<Tuple<AutomationElement,int>>();
                pending.Enqueue(Tuple.Create(start,0));
                while(pending.Count!=0 && visited<800 && frame.Items.Count<175 && time.ElapsedMilliseconds<1250){
                    var entry=pending.Dequeue();
                    if(entry.Item2>=16)continue;
                    AutomationElementCollection items;
                    try {items=entry.Item1.FindAll(TreeScope.Children,Condition.TrueCondition);}
                    catch(Exception){continue;}
                    int count=Math.Min(220,items.Count);
                    for(int j=0;j<count && visited++<800;j++){
                        try {
                            var el=items[j];
                            var info=el.Cached;
                            if(info.ProcessId!=0 && info.ProcessId!=pid)continue;
                            var type=info.ControlType;
                            if(type==ControlType.TitleBar || type==ControlType.ScrollBar || type==ControlType.Thumb || type==ControlType.Separator || type==ControlType.Window)continue;
                            var bb=info.BoundingRectangle;
                            bool known=!bb.IsEmpty && bb.Width>1 && bb.Height>1 && bb.Width<30000 && bb.Height<30000;
                            var area=known?new Rectangle((int)Math.Round(bb.X),(int)Math.Round(bb.Y),(int)Math.Round(bb.Width),(int)Math.Round(bb.Height)):Rectangle.Empty;
                            if (info.IsPassword && !info.IsOffscreen) {frame.Protected=true;continue;}
#if CHECKS
                            if(type==ControlType.ListItem||type==ControlType.List||type==ControlType.MenuItem||type==ControlType.Edit||type==ControlType.DataGrid||type==ControlType.DataItem||type==ControlType.Document||type==ControlType.Tree)
                                frame.Geometry.Add(type.ProgrammaticName+" "+Win.At(area,root)+" off="+info.IsOffscreen+" labelled="+!String.IsNullOrWhiteSpace(info.Name));
#endif
                            if(type==ControlType.DataGrid && known && !info.IsOffscreen && area.Height<=390 && area.Width<1100 && client.Contains(area))
                                ReadPropertyNames(el,area);
                            if (type==ControlType.Edit || type==ControlType.Document || type==ControlType.DataGrid || type==ControlType.DataItem || type==ControlType.Tree || type==ControlType.TreeItem){
                                if(known && root.IntersectsWith(area))frame.Mask.Add(Box.Make("","mask",Win.At(area,root),0));
                                continue;
                            }
                            bool leaf=type==ControlType.Button || type==ControlType.MenuItem || type==ControlType.Text ||
                                type==ControlType.Hyperlink || type==ControlType.RadioButton || type==ControlType.CheckBox || type==ControlType.Image ||
                                type==ControlType.ComboBox || type==ControlType.SplitButton;
                            if(!leaf || (type==ControlType.MenuItem && popups.Count>0) || (type==ControlType.Button && !known)){
                                if(pending.Count<420)pending.Enqueue(Tuple.Create(el,entry.Item2+1));
                            }
                            if(!known || info.IsOffscreen || area.Height<7 || type==ControlType.Image)continue;
                            if(type==ControlType.ComboBox){
                                frame.Mask.Add(Box.Make("","mask",Win.At(area,root),0));continue;
                            }
                            string kind=null;
                            if(type==ControlType.MenuItem){
                                bool inPopup=menu||popups.Any(r=>r.Contains(area.X+area.Width/2,area.Y+area.Height/2));
                                if(!inPopup && hasNativeMenu && area.Top<client.Top+3)continue;
                                kind=inPopup?"popup":"menu";
                            }
                            else if(type==ControlType.Button || type==ControlType.SplitButton)kind="button";
                            else if(type==ControlType.TabItem)kind="tab";
                            else if(type==ControlType.Text||type==ControlType.HeaderItem)kind="text";
                            else if(type==ControlType.Hyperlink)kind="link";
                            else if(type==ControlType.CheckBox || type==ControlType.RadioButton)kind="check";
                            else if(type==ControlType.Group)kind="group";
                            else if(type==ControlType.ListItem && area.Height<55)kind="list";
                            if(kind==null)continue;
                            if(kind!="popup"){
                                var crop=Rectangle.Intersect(area,kind=="menu"?root:client);
                                if(crop.Width<area.Width*0.75||crop.Height<Math.Min(area.Height*.65,32))continue;
                                area=crop;
                            }
                            if(kind=="button" && (area.Width<=area.Height*1.24 || area.Width<30))continue; // icon-only toolbars
                            string label=Words.Clean(info.Name);
                            if(label==null){
                                if(kind=="popup" && String.IsNullOrWhiteSpace(info.Name) && area.Height>=11 && area.Width>=42)
                                    Words.Add(frame.Slots,Box.Make("","popup",Win.At(area,root),0));
                                continue;
                            }
                            if(kind=="group"){
                                if(area.Height<42 || area.Width<36)continue;
                                area.X+=9;area.Width=Math.Min(area.Width-12,Math.Max(36,label.Length*8+3));area.Height=17;
                            }
                            if(area.Height>96 && kind!="text" || area.Height>135)continue;
                            if(kind!="menu"&&kind!="popup")body++;
                            Words.Add(frame.Items, Box.Make(label,kind,Win.At(area,root),100));
                        }catch(Exception){ /* Controls may be destroyed while enumerating. */ }
                    }
                }
            }catch(Exception){frame.Note="部分控件无法读取";}
        }
        // Small two-column property views often expose their left column as a
        // DataItem name. Keep the entire grid masked, and only accept known labels.
        static Lexicon properties;
        void ReadPropertyNames(AutomationElement grid,Rectangle area){
            try{
                var rows=grid.FindAll(TreeScope.Children,Condition.TrueCondition);
                if(rows.Count<1||rows.Count>25)return;
                if(properties==null)properties=new Lexicon();
                foreach(AutomationElement row in rows){
                    var meta=row.Cached;
                    if(meta.IsOffscreen||meta.IsPassword||meta.ProcessId!=pid)continue;
                    if(meta.ControlType!=ControlType.DataItem && meta.ControlType!=ControlType.ListItem)continue;
                    var label=Words.Clean(meta.Name);
                    if(label==null || label.Length>32 || properties.Get(label)==null)continue;
                    var cells=row.FindAll(TreeScope.Children,Condition.TrueCondition);
                    if(cells.Count!=2)continue;
                    var name=cells[0].Cached;
                    if(name.IsPassword || name.IsOffscreen || name.Name!=meta.Name)continue;
                    var bb=name.BoundingRectangle;
#if CHECKS
                    frame.Geometry.Add("property "+bb+" type="+meta.ControlType.ProgrammaticName);
#endif
                    if(bb.IsEmpty || bb.Height<9 || bb.Height>44 || bb.Width<24 || bb.Width>area.Width*.82)continue;
                    var rect=new Rectangle((int)bb.Left,(int)bb.Top,(int)bb.Width,(int)bb.Height);
                    rect.Inflate(1,-1);rect=Rectangle.Intersect(rect,area);
                    if(!Win.Valid(rect))continue;
                    var part=Box.Make(label,"list",Win.At(rect,root),100);
                    part.Paper=SystemColors.Window.ToArgb();part.Ink=SystemColors.WindowText.ToArgb();part.Indent=1;
                    Words.Add(frame.Items,part);body++;
                }
            }catch(Exception){}
        }
    }
}
