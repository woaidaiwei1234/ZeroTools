using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Zero
{
    internal sealed class FavoriteRow : INotifyPropertyChanged
    {
        public Favorite Entry { get; private set; }
        public string Mode { get; private set; }
        public bool Saved { get; private set; }
        public bool Precise { get; private set; }
        public string Destination { get { return Precise?Entry.Coordinates:Entry.Address; } }
        public string Detail { get { return Precise?Entry.Address+"  ·  "+Entry.Coordinates:Entry.Address; } }
        public event PropertyChangedEventHandler PropertyChanged;
        internal FavoriteRow(Favorite item,bool official,bool saved,bool amap)
        {
            Entry=item;
            Mode=item.IsPlace?"Place":official?"Official":"Personal";
            Saved=saved;
            SelectMap(amap);
        }
        internal void SelectMap(bool amap)
        {
            bool precise=amap && Entry.Coordinates.Length!=0;
            if(Precise==precise)return;
            Precise=precise;
            Changed("");
        }
        internal void MarkSaved()
        {
            Saved=true;
            Changed("Saved");
        }
        void Changed(string property)
        {
            var changed=PropertyChanged;
            if(changed!=null)changed(this,new PropertyChangedEventArgs(property));
        }
        public override string ToString() { return Entry.Name+"  "+Entry.Address; }
    }

    internal sealed partial class FavoritesPane : EfficiencyPane
    {
        readonly FavoriteContext context;
        readonly FavoriteStore store;
        readonly bool places;
        readonly ListBox entries;
        readonly ComboBox groups,provider;
        readonly TextBox query,from,to;
        bool official,updating;
        string loadError,mode="driving",region;
        Favorite editing;

        internal FavoritesPane(Desk owner,FavoriteContext context,bool places) : base(owner,"Favorites")
        {
            this.context=context;
            this.places=places;
            store=new FavoriteStore(context.Root,places);
            official=!places;
            entries=Part<ListBox>("Entries");
            groups=Part<ComboBox>("GroupFilter");
            provider=Part<ComboBox>("Provider");
            query=Field("Query"); from=Field("From"); to=Field("To");
            Show("RouteBox",places);Show("PlaceTitle",places);Show("Lookup",places);
            Show("Tabs",!places);Show("GroupFilter",!places);
            Show("PlaceFields",places);Show("SiteFields",!places);
            Text("NewLabel").Text=places?"添加地点":"添加网址";
            AutomationProperties.SetName(Btn("New"),Text("NewLabel").Text);
            Part<System.Windows.Shapes.Path>("EmptyIcon").Data=Geometry.Parse(
                EfficiencyPage.Tools.First(t=>t.Id==(places?"maps":"sites")).Icon);
            if(places)
            {
                Text("AddressLabel").Text="地点或详细地址（建议写明城市）";
                Field("Address").MaxLength=200;
                AutomationProperties.SetName(Field("Address"),"地点或详细地址");
                Click("Car",()=>Travel("driving"));Click("Bus",()=>Travel("transit"));Click("Walk",()=>Travel("walking"));
                Click("Swap",Swap);
                Click("RoutePicker",()=>Open(()=>MapLinks.Picker));
                Click("EditPicker",()=>Open(()=>MapLinks.Picker));
                Click("Route",()=>Open(()=>MapLinks.Route(Amap,mode,from.Text,to.Text),
                    "已将路线交给默认浏览器。如有同名地点，请在网页确认起终点。"));
                Click("Lookup",()=>Open(()=>MapLinks.Search(Amap,query.Text)));
                from.TextChanged+=delegate { from.Tag=null;RouteState(); };
                to.TextChanged+=delegate { to.Tag=null;RouteState(); };
                provider.SelectionChanged+=delegate {
                    Use(from,from.Tag as Favorite);
                    Use(to,to.Tag as Favorite);
                    foreach(FavoriteRow row in entries.Items)row.SelectMap(Amap);
                    RouteState();
                    Status(loadError??Privacy,loadError!=null);
                };
                Travel("driving");
                RouteState();
            }
            Click("Builtin",()=>Select(true)); Click("Personal",()=>Select(false));
            if(!places)WireBookmarks();
            Click("RegionAll",()=>SelectRegion(null));
            Click("Domestic",()=>SelectRegion("国内"));
            Click("International",()=>SelectRegion("国外"));
            Click("ResetFilters",()=>{ Refresh(true);query.Focus(); });
            Click("Clear",()=>{query.Clear();query.Focus();});
            Click("New",()=>Edit(null,false));Click("Save",Save);Click("Delete",Delete);
            Click("Cancel",()=>CancelEditor());
            entries.AddHandler(Button.ClickEvent,new RoutedEventHandler(RowClick));
            groups.SelectionChanged+=delegate { if(!updating)Filter(); };
            query.TextChanged+=delegate { if(!updating)Filter(); };
        }
        bool Amap { get { return provider.SelectedIndex==1; } }
        string Privacy
        {
            get
            {
                if(places && !String.IsNullOrWhiteSpace(query.Text))
                    return "正在本机筛选。点“在地图搜索”会把框内文字交给"+(Amap?"高德地图":"百度地图")+"。";
                return places?"地点保存在本机。点击打开后才交给地图网站，不发送备注。":
                    "收藏保存在本机。只有点击“打开”时才会启动默认浏览器。";
            }
        }
        IEnumerable<Favorite> Source { get { return official?OfficialSites.All:store.Items; } }

        internal override void Enter(string id)
        {
            if(Part<Grid>("Editor").Visibility==Visibility.Visible || BooksVisible || loadingBooks)return;
            try { store.Load();loadError=null; }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex))throw;
                loadError="无法读取本机收藏，未改动原文件。"+Ui.Line(ex.Message);
            }
            if(places){ Reconnect(from);Reconnect(to); }
            Btn("New").IsEnabled=loadError==null;
            Refresh(false);
        }
        void Reconnect(TextBox field)
        {
            var old=field.Tag as Favorite;
            if(old==null)return;
            // Another instance may have changed the library while this pane was away.
            var current=loadError==null?store.Items.FirstOrDefault(x=>x.Name==old.Name &&
                x.Address==old.Address && x.Coordinates==old.Coordinates):null;
            field.Tag=current;
            if(current==null)field.Clear();
        }
        void Select(bool builtin)
        {
            if(builtin==official)return;
            official=builtin;
            Refresh(true);
        }
        void SelectRegion(string value)
        {
            if(!official || region==value)return;
            region=value;
            Filter();
        }
        void Refresh(bool reset)
        {
            updating=true;
            if(reset){ query.Clear();region=null;reviewing=false; }
            Text("QueryHint").Text=places?"搜索名称、地址或备注":official?"搜索名称、域名或别名":"搜索名称、网址或备注";
            AutomationProperties.SetName(query,Text("QueryHint").Text);
            Show("Regions",official);
            Show("LibraryActions",!places && !official);
            bool hasBooks=loadError==null && store.Items.Any();
            Btn("ImportBookmarks").IsEnabled=loadError==null;
            Btn("ManageGroups").IsEnabled=Btn("ExportBookmarks").IsEnabled=hasBooks;
            if(!hasBooks)reviewing=false;
            Btn("ReviewSimilar").IsEnabled=hasBooks;
            Btn("ReviewSimilar").Content=reviewing?"显示全部收藏":"检查重复";
            if(!places)
            {
                Btn("Builtin").Content="内置官网  "+OfficialSites.All.Length;
                Btn("Personal").Content="我的收藏  "+store.Items.Count();
                Ui.SelectTab(Btn(official?"Builtin":"Personal"),Btn("Builtin"),Btn("Personal"));
                string old=reset?null:groups.SelectedItem as string;
                var names=Source.Select(x=>x.Category).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                names.Insert(0,"全部分类");
                groups.ItemsSource=names;
                groups.SelectedIndex=Math.Max(0,names.IndexOf(old));
            }
            updating=false;
            Filter();
        }
        IEnumerable<Favorite> FilterDirectory(IEnumerable<Favorite> candidates,string term)
        {
            // Count before applying the region so the other tab can reveal hidden matches.
            var matches=candidates.ToList();
            int domestic=matches.Count(x=>x.Region=="国内");
            Btn("RegionAll").Content="全部  "+matches.Count;
            Btn("Domestic").Content="国内  "+domestic;
            Btn("International").Content="国外  "+(matches.Count-domestic);
            Text("EmptyHint").Text=matches.Count==0?"换个关键词，或点“重置筛选”查看全部官网。":
                "切换到“"+(region=="国内"?"国外":"国内")+"”可查看 "+matches.Count+" 个匹配的官网。";
            Ui.SelectTab(Btn(region=="国内"?"Domestic":region=="国外"?"International":"RegionAll"),
                Btn("RegionAll"),Btn("Domestic"),Btn("International"));
            var visible=matches.Where(x=>region==null || x.Region==region);
            return term.Length==0?visible:visible.OrderBy(x=>x.DirectoryRank(term));
        }
        void Filter()
        {
            string[] words=query.Text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            string category=groups.SelectedIndex>0?groups.SelectedItem as string:null;
            var saved=official?new HashSet<string>(store.Items.Select(x=>x.Address),StringComparer.Ordinal):null;
            var source=reviewing?BookmarkExchange.Similar(store.Items):Source;
            var matches=source.Where(x=>(category==null || String.Equals(x.Category,category,StringComparison.OrdinalIgnoreCase)) &&
                x.Matches(words));
            if(official)matches=FilterDirectory(matches,query.Text.Trim());
            var rows=matches.Select(x=>new FavoriteRow(x,official,official && saved.Contains(x.Address),Amap)).ToList();
            entries.ItemsSource=rows;
            if(rows.Count!=0)entries.ScrollIntoView(rows[0]);
            bool filtered=words.Length!=0 || category!=null || region!=null;
            Show("ExportVisible",!places && !official && (filtered || reviewing) && rows.Count!=0);
            Btn("ResetFilters").IsEnabled=filtered;
            Show("QueryHint",query.Text.Length==0);
            Show("Clear",query.Text.Length!=0);
            Btn("Lookup").IsEnabled=words.Length!=0;
            Text("Count").Text=filtered?rows.Count+" / "+Source.Count()+" 项":rows.Count+" 项";
            Show("Empty",rows.Count==0);
            Text("EmptyTitle").Text=official?"没有匹配的官网":filtered?"没有匹配的收藏":places?"还没有收藏地点":"还没有收藏网址";
            if(!official)
                Text("EmptyHint").Text=filtered?(places?"试试更短的关键词，或点“在地图搜索”查询地点。":"试试更短的关键词，或清空搜索。"):places?
                    "添加常用地点，以后就能一键填入起点和终点。":"从内置官网点“收藏”，或点击“添加网址”。";
            Status(loadError??Privacy,loadError!=null);
            if(reviewing)
            {
                Text("EmptyTitle").Text=filtered?"没有匹配的相似网址":"未发现相似网址";
                Text("EmptyHint").Text="点击“显示全部收藏”返回列表。";
                Text("Count").Text=rows.Count+" 项相似";
                Status("忽略页面锚点和常见跟踪参数后比较。请核对用途，再决定是否手动删除。");
            }
        }
        void RowClick(object sender,RoutedEventArgs e)
        {
            var button=e.OriginalSource as Button;
            var row=button==null?null:button.DataContext as FavoriteRow;
            if(row==null || !button.IsEnabled)return;
            Favorite item=row.Entry;
            switch(button.Tag as string)
            {
                case "Open": Open(()=>places?MapLinks.Search(Amap,row.Destination):item.Address); break;
                case "Start": Use(from,item); break;
                case "End": Use(to,item); break;
                case "Bookmark":
                    if(!official || row.Saved)return;
                    if(loadError!=null){Status(loadError,true);return;}
                    try
                    {
                        store.Save(null,Favorite.Site(item.Name,item.Address,item.Category,""));
                        row.MarkSaved();
                        Btn("Personal").Content="我的收藏  "+store.Items.Count();
                        Status("已将“"+item.Name+"”加入我的收藏。");
                    }
                    catch(Exception ex) { if(!Ui.FileError(ex))throw; Status(Ui.Line(ex.Message),true); }
                    break;
                case "Edit": if(!official && loadError==null)Edit(item,false);break;
                case "Remove": if(!official && loadError==null)Edit(item,true);break;
            }
        }

        void Open(Func<string> build,string messageOnSuccess="已将链接交给默认浏览器。")
        {
            try
            {
                context.Open(build());
                Status(messageOnSuccess);
            }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex) && !(ex is InvalidOperationException))throw;
                string message=ex is ArgumentException?ex.Message:"无法打开链接，请检查默认浏览器设置。";
                if(Part<Grid>("Editor").IsVisible)Text("Error").Text=message;
                else Status(message,true);
            }
        }
        void Edit(Favorite item,bool remove)
        {
            editing=item;
            string kind=places?"地点":"网址";
            Text("EditorTitle").Text=(remove?"删除":item==null?"添加":"编辑")+kind;
            Text("EditorHint").Text=remove?"确定从本机收藏中删除“"+item.Name+"”吗？\n"+item.Address:
                places?"高德路线需要坐标。仅查地点或用百度按地址查路线时可留空。":
                "保存到“我的收藏”。网址可直接输入域名，省略协议时使用 HTTPS。";
            Text("Error").Text="";
            Part<ScrollViewer>("HintScroll").ScrollToTop();
            Show("Fields",!remove);Show("Save",!remove);Show("Delete",remove);
            Field("NameField").Text=item==null?"":item.Name;
            Field("Address").Text=item==null?"":item.Address;
            Field("Category").Text=item!=null?item.Category:groups.SelectedIndex>0?(string)groups.SelectedItem:"";
            Field("Memo").Text=item==null?"":item.Note;
            Field("Coordinates").Text=item==null?"":item.Coordinates;
            Show("Browse",false);Show("Editor",true);
            if(remove)Btn("Cancel").Focus();
            else { Field("NameField").Focus();Field("NameField").SelectAll(); }
        }
        internal bool Dismiss()
        {
            if(BooksVisible)
            {
                var source=Part<ComboBox>("OldGroup");
                if(source.IsDropDownOpen)source.IsDropDownOpen=false;
                else CloseBooks();
                return true;
            }
            // Focus can be on a ComboBoxItem in a separate popup window.
            var chooser=places?provider:groups;
            if(chooser.IsDropDownOpen)
            {
                chooser.IsDropDownOpen=false;
                chooser.Focus();
                return true;
            }
            return CancelEditor();
        }
        bool CancelEditor()
        {
            if(Part<Grid>("Editor").Visibility!=Visibility.Visible)return false;
            Show("Editor",false);Show("Browse",true);
            editing=null;
            query.Focus();
            return true;
        }
        internal bool Shortcut(Key key)
        {
            if(Part<Grid>("Editor").Visibility==Visibility.Visible || BooksVisible || loadingBooks)return false;
            if(key==Key.L){ query.Focus();query.SelectAll();return true; }
            if(key==Key.N && Btn("New").IsEnabled){ Edit(null,false);return true; }
            return false;
        }
        void Save()
        {
            try
            {
                string name=Field("NameField").Text,address=Field("Address").Text,note=Field("Memo").Text;
                var next=places?Favorite.Place(name,address,note,Field("Coordinates").Text):
                    Favorite.Site(name,address,Field("Category").Text,note);
                store.Save(editing,next);
                ReplaceStops(editing,next);
                official=false;
                CancelEditor();
                Refresh(true);
                var match=entries.Items.Cast<FavoriteRow>().First(r=>r.Entry==next);
                entries.SelectedItem=match;
                entries.ScrollIntoView(match);
                Status(places?"已保存地点。":"已保存到我的收藏。");
            }
            catch(Exception ex){ if(!Ui.FileError(ex))throw; Text("Error").Text=Ui.Line(ex.Message); }
        }
        void Delete()
        {
            try
            {
                store.Remove(editing);
                ReplaceStops(editing,null);
                CancelEditor();
                Refresh(false);
                Status("已从本机收藏中删除。");
            }
            catch(Exception ex){ if(!Ui.FileError(ex))throw; Text("Error").Text=Ui.Line(ex.Message); }
        }
        void ReplaceStops(Favorite old,Favorite next)
        {
            if(!places || old==null)return;
            foreach(var field in new[]{from,to})
                if(field.Tag==old)
                {
                    if(next==null)field.Clear();
                    else Use(field,next);
                }
        }
        void Travel(string value)
        {
            mode=value;
            Ui.SelectTab(Btn(value=="driving"?"Car":value=="transit"?"Bus":"Walk"),Btn("Car"),Btn("Bus"),Btn("Walk"));
        }
        void Use(TextBox field,Favorite point)
        {
            if(point==null)return;
            field.Text=Amap && point.Coordinates.Length!=0?point.Coordinates:point.Address;
            field.Tag=point;
            field.CaretIndex=0;
            field.ScrollToHome();
            RouteState();
        }
        void Swap()
        {
            string text=from.Text;
            object start=from.Tag,end=to.Tag;
            from.Text=to.Text; to.Text=text;
            from.Tag=end;to.Tag=start;
            RouteState();
        }
        void RouteState()
        {
            Show("FromHint",from.Text==""); Show("ToHint",to.Text=="");
            Show("RoutePicker",Amap);
            Text("FromHint").Text=Text("ToHint").Text=Amap?"经度,纬度 或选择收藏":"输入地址或选择收藏";
            bool validFrom=MapLinks.ValidStop(Amap,from.Text),validTo=MapLinks.ValidStop(Amap,to.Text);
            string hint=Amap?"高德路线需两端的 GCJ-02 坐标（经度,纬度）。只有地址时可切回百度地图。":
                "可填地名、地址或高德坐标（经度,纬度），也可从下方收藏选择。不会自动定位。";
            if(!Amap && ((!validFrom && !String.IsNullOrWhiteSpace(from.Text)) ||
                (!validTo && !String.IsNullOrWhiteSpace(to.Text))))
                hint="请检查高德坐标，按“经度,纬度”填写，例如 116.407428,39.904178。";
            Btn("Swap").IsEnabled=from.Text.Length+to.Text.Length!=0;
            Btn("Route").IsEnabled=validFrom && validTo;
            Text("RouteHint").Text=hint;
        }
    }
}
