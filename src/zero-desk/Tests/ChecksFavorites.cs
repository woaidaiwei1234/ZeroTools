using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Zero
{
    internal static partial class Tests
    {
        static void CheckLocalFavorites(string folder)
        {
            string root=Path.Combine(folder,"空 白 🐉");
            var sites=new FavoriteStore(root,false);
            var places=new FavoriteStore(root,true);
            sites.Load();places.Load();
            Check(!Directory.Exists(root) && !sites.Items.Any() && !places.Items.Any(),"empty libraries create nothing on read");
            var item=Favorite.Site(" 示例 "," EXAMPLE.org/Guide?topic=1&tag=2#part "," 参考 ","常用");
            sites.Save(null,item);
            var second=new FavoriteStore(root,false);
            second.Load();
            var saved=second.Items.Single();
            Check(saved.Name=="示例" && saved.Address=="https://example.org/Guide?topic=1&tag=2#part" &&
                saved.Category=="参考" && saved.Note=="常用","normalized URL and metadata survive a new instance");
            RequireFailure(()=>sites.Save(null,Favorite.Site("重复","https://example.org/Guide?topic=1&tag=2#part","","")),
                "duplicate canonical URL cannot overwrite an existing favorite");
            var changed=Favorite.Site("小龙","http://example.net:8081/中文","工具","新版");
            sites.Save(item,changed);
            RequireFailure(()=>second.Remove(saved),"a stale edit cannot erase another window's changes");
            second.Load();
            Check(second.Items.Single().Name=="小龙" && second.Items.Single().Address.StartsWith("http://example.net:8081/"),
                "reloading gets the latest saved version");
            var point=Favorite.Place("示例站","测试站 A+B & #2?/100% 西门","只在本机 🐉","116.400000， 39.90");
            places.Save(null,point);
            var placesAgain=new FavoriteStore(root,true);
            placesAgain.Load();
            Check(placesAgain.Items.Single().Address=="测试站 A+B & #2?/100% 西门" &&
                placesAgain.Items.Single().Coordinates=="116.4,39.9" && placesAgain.Items.Single().Note=="只在本机 🐉",
                "place and optional GCJ-02 coordinates round trip separately");
            var replacement=Favorite.Place("新站","北京市海淀区","备注","");
            places.Save(point,replacement);
            second.Remove(second.Items.Single());
            sites.Load();placesAgain.Load();
            Check(!sites.Items.Any() && placesAgain.Items.Single().Name=="新站","removing a site leaves edited places intact");
            places.Remove(replacement);
            placesAgain.Load();
            Check(!placesAgain.Items.Any(),"removed place stays removed after reloading");
            foreach(string invalid in new[]{"","file:///c:/test","javascript:alert(1)","data:text/html,hello","https:///missing",
                @"\\server\share",@"C:\Windows\test.exe","https://name:secret@example.org","https://bad url/","https://good.org\\@bad.org",
                "https://example.org/\r\nsomething","https://example.org/\" --bad","ftp://example.org","not a website"})
                RequireFailure(()=>Favorite.Site("测试",invalid,"",""),"only intentional web destinations can be saved");
            RequireFailure(()=>Favorite.Place("无地址"," ","备注",""),"place address is required");
            RequireFailure(()=>Favorite.Place("无效坐标","城市","备注","300,45"),"reject impossible coordinates");
            RequireFailure(()=>Favorite.Place("a\tb","测试","备注",""),"one record cannot create another column");
            string file=Path.Combine(root,"sites.tsv");
            File.WriteAllText(file,"unknown data");
            RequireFailure(sites.Load,"invalid local file is not treated as an empty library");
            RequireFailure(()=>sites.Save(null,item),"invalid file cannot be overwritten after a failed read");
            Check(File.ReadAllText(file)=="unknown data","damaged contents kept intact");
            File.WriteAllBytes(file,new byte[]{255,0,127});
            RequireFailure(sites.Load,"invalid UTF-8 cannot silently change data");
            using(var stream=File.Create(file))stream.SetLength(4*1024*1024+1);
            RequireFailure(sites.Load,"files larger than the library limit are left alone");
            Check(new FileInfo(file).Length==4*1024*1024+1,"a read failure did not truncate the user's file");
            var relative=new FavoriteStore("relative",false);
            RequireFailure(relative.Load,"no relative-path fallback to the working directory");
            File.Delete(file);
            sites.Load();
            sites.Save(null,item);
            File.WriteAllText(file,"incomplete");
            RequireFailure(sites.Load,"a broken reload does not trust the old snapshot");
            Check(!sites.Items.Any(),"a failed reload cannot expose a stale library");
        }

        static void CheckFavorites(Desk desk)
        {
            string root=Fixture();
            try
            {
                var opened=new List<string>();
                ((EfficiencyPage)desk.Current).Favorites=new FavoriteContext(root,opened.Add);
                CheckLocalFavorites(root);
                CheckMapLinks();
                CheckFavoriteViews(desk,opened);
            }
            finally { Directory.Delete(root,true); }
        }
        static void CheckMapLinks()
        {
            const string place="测试站 A+B & #2?/100% 西门";
            const string encoded="%E6%B5%8B%E8%AF%95%E7%AB%99%20A%2BB%20%26%20%232%3F%2F100%25%20%E8%A5%BF%E9%97%A8";
            const string nested="%E6%B5%8B%E8%AF%95%E7%AB%99%20A%252BB%20%2526%20%25232%253F%252F100%2525%20%E8%A5%BF%E9%97%A8";
            string baidu=MapLinks.Search(false,place),amap=MapLinks.Search(true,place);
            Check(baidu.StartsWith("https://api.map.baidu.com/place/search?query="+nested+"&") &&
                baidu.Contains("region=%E5%85%A8%E5%9B%BD") && baidu.Contains("output=html") &&
                baidu.Contains("src=webapp.") && !baidu.Contains("#"),"Baidu redirect must still have escaped delimiters after the gateway decodes the query");
            Check(amap.StartsWith("https://www.amap.com/search?query="+encoded+"&") &&
                !amap.Contains("#"),"special Amap names bypass the redirect that splits ampersands and fragments");
            Check(MapLinks.Search(true,"北京站").StartsWith("https://uri.amap.com/search?keyword=%E5%8C%97%E4%BA%AC%E7%AB%99&"),
                "ordinary Amap searches use the documented URI");
            foreach(var mode in new[]{new[]{"driving","car"},new[]{"transit","bus"},new[]{"walking","walk"}})
            {
                string route=MapLinks.Route(false,mode[0],place,"北京站");
                Check(route.StartsWith("https://api.map.baidu.com/direction?origin="+nested+"&destination=%E5%8C%97%E4%BA%AC%E7%AB%99&") &&
                    route.Contains("&mode="+mode[0]+"&") && route.Contains("&region=%E5%85%A8%E5%9B%BD&") &&
                    route.Contains("&output=html&") && route.Contains("src=webapp."),"Baidu keeps both endpoints and nationwide scope for "+mode[0]);
                string gps=MapLinks.Route(true,mode[0],"116.478346,39.997361","116.3246,39.966577");
                Check(gps.StartsWith("https://uri.amap.com/navigation?from=116.478346,39.997361&to=116.3246,39.966577&") &&
                    gps.Contains("&mode="+mode[1]+"&") && gps.Contains("callnative=0"),"Amap takes longitude first for "+mode[1]);
            }
            RequireFailure(()=>MapLinks.Route(false,"driving"," ","终点"),"missing origin cannot trigger geolocation");
            RequireFailure(()=>MapLinks.Route(true,"driving","甲","乙"),"no broken text-only Amap navigation");
            RequireFailure(()=>MapLinks.Route(true,"walking","116,39",""),"missing destination rejected");
            RequireFailure(()=>MapLinks.Route(false,"driving&bad=1","甲","乙"),"unknown mode rejected");
            RequireFailure(()=>MapLinks.Search(false," "),"empty search is local");
            string two=MapLinks.Route(false,"driving","116.478346,39.997361","116.3246，39.966577");
            Check(two.Contains("origin=39.997361,116.478346&destination=39.966577,116.3246&") &&
                two.Contains("&coord_type=gcj02&"),"Baidu reverses longitude and latitude in both GCJ-02 stops");
            string mixed=MapLinks.Route(false,"transit","北京站","116.378517,39.865246");
            Check(Uri.UnescapeDataString(mixed).Contains("origin=北京站&destination=39.865246,116.378517&") &&
                mixed.Contains("&coord_type=gcj02&"),"Baidu accepts a name paired with GCJ-02 coordinates");
            RequireFailure(()=>MapLinks.Route(false,"walking","北京站","39.8,116.4"),"invalid latitude cannot be sent as a different destination");
            string marker=MapLinks.Search(false,"116.378517，39.865246");
            Check(marker.StartsWith("https://api.map.baidu.com/marker?location=39.865246,116.378517&") &&
                marker.Contains("&coord_type=gcj02&") && Uri.UnescapeDataString(marker).Contains("title=选定位置&content=ZeroTools&"),
                "a manual coordinate query opens a Baidu marker with no private label");
            RequireFailure(()=>MapLinks.Search(true,"999,900"),"a malformed coordinate query cannot open an unintended search");
        }
        static IEnumerable<Button> RowActions(DependencyObject root)
        {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            {
                var child=VisualTreeHelper.GetChild(root,i);
                var button=child as Button;
                if(button!=null && button.IsVisible)yield return button;
                else foreach(var nested in RowActions(child))yield return nested;
            }
        }
        static Button RowButton(Grid view,int index,string action)
        {
            var list=Control<ListBox>(view,"Entries");
            list.ScrollIntoView(list.Items[index]);
            Dispatch();list.UpdateLayout();
            var container=list.ItemContainerGenerator.ContainerFromIndex(index);
            return RowActions(container).Single(b=>b.Tag as string==action);
        }
        static void NewPlace(Grid maps,string name,string address,string note,string point)
        {
            Click(Control<Button>(maps,"New"));
            Control<TextBox>(maps,"NameField").Text=name;
            Control<TextBox>(maps,"Address").Text=address;
            Control<TextBox>(maps,"Memo").Text=note;
            Control<TextBox>(maps,"Coordinates").Text=point;
            Click(Control<Button>(maps,"Save"));
        }
        static void CheckWebsiteFilters(Desk desk,Grid sites,ListBox list)
        {
            int total=list.Items.Count;
            var query=Control<TextBox>(sites,"Query");
            var group=Control<ComboBox>(sites,"GroupFilter");
            var all=Control<Button>(sites,"RegionAll");
            var domestic=Control<Button>(sites,"Domestic");
            var international=Control<Button>(sites,"International");
            var reset=Control<Button>(sites,"ResetFilters");
            Check(all.IsVisible && all.Tag as string=="selected" && group.Items.Count>=26,
                "all regions and common everyday categories are available immediately");
            var first=list.Items.Cast<FavoriteRow>().Take(8).Select(x=>x.Entry.Address).ToArray();
            Check(new[]{"https://www.google.com/","https://www.baidu.com/","https://www.youtube.com/",
                "https://www.bilibili.com/","https://chatgpt.com/","https://www.deepseek.com/",
                "https://mail.google.com/","https://mail.qq.com/"}.All(first.Contains),
                "show a mix of domestic and international services before scrolling");
            Click(international);
            int abroad=list.Items.Count;
            Check(abroad>=230 && international.Tag as string=="selected" && reset.IsVisible,
                "international directory is substantial and independently selectable");
            Snap(desk,"favorites-international");
            group.SelectedItem="视频直播";
            Check(group.SelectedIndex>0 && list.Items.Count>=7,"category and region work together");
            var videos=OfficialSites.All.Where(x=>x.Category=="视频直播").ToList();
            Check(all.Content as string=="全部  "+videos.Count &&
                domestic.Content as string=="国内  "+videos.Count(x=>x.Region=="国内") &&
                international.Content as string=="国外  "+list.Items.Count,
                "region totals reflect the selected category, not the entire directory");
            Snap(desk,"favorites-video");
            desk.Appearance(true,true);
            Capture(desk,"favorites-video-compact-night",870,548);
            desk.Appearance(false,false);
            query.Text="油管";
            Check(list.Items.Count==1 && ((FavoriteRow)list.Items[0]).Entry.Address=="https://www.youtube.com/",
                "find YouTube by its Chinese nickname within international videos");
            Check(domestic.Content as string=="国内  0" && international.Content as string=="国外  1" &&
                all.Content as string=="全部  1","typing a nickname also updates both region counts");
            Capture(desk,"favorites-alias",960,600);
            Click(domestic);
            Check(list.Items.Count==0 && Control<FrameworkElement>(sites,"Empty").IsVisible &&
                group.SelectedItem as string=="视频直播" && query.Text=="油管","region respects category and text filters");
            Check(international.Content as string=="国外  1" && reset.IsEnabled,
                "an empty region still points to matches on the other tab");
            Check(Control<TextBlock>(sites,"EmptyHint").Text.Contains("国外"),
                "empty result explains where the other region's matches are");
            Capture(desk,"favorites-empty-region",870,548);
            query.Text="B 站";
            Check(list.Items.Count!=0 && ((FavoriteRow)list.Items[0]).Entry.Address=="https://www.bilibili.com/",
                "find Bilibili by its short name");
            query.Clear();
            group.SelectedIndex=0;
            Check(list.Items.Count>=200 && list.Items.Count+abroad==total && domestic.Tag as string=="selected",
                "domestic and international lists partition the catalogue");
            Snap(desk,"favorites-domestic");
            group.SelectedItem="办公协作";
            query.Text="没有匹配的站点-zzzz";
            Check(list.Items.Count==0 && Control<TextBlock>(sites,"EmptyHint").Text.Contains("重置筛选"),
                "empty results across both regions suggest a full reset");
            Click(reset);
            Check(all.Content as string=="全部  "+total && !reset.IsEnabled,"reset restores region counts");
            Check(list.Items.Count==total && group.SelectedIndex==0 && query.Text=="" && all.Tag as string=="selected",
                "reset restores the complete directory in a single step");
            foreach(var expected in new[]{"推特|https://x.com/","谷歌邮箱|https://mail.google.com/",
                "国外 视频 油管|https://www.youtube.com/","国内 B站|https://www.bilibili.com/",
                "STEAM|https://store.steampowered.com/","giT|https://git-scm.com/",
                "OpenAI|https://openai.com/","X|https://x.com/","谷歌|https://www.google.com/",
                "海外 邮箱|https://mail.google.com/","小破站|https://www.bilibili.com/",
                "国外视频|https://www.youtube.com/","国内AI助手|https://www.deepseek.com/"})
            {
                var pair=expected.Split('|');
                query.Text=pair[0];
                Check(list.Items.Count>0 && ((FavoriteRow)list.Items[0]).Entry.Address==pair[1],
                    "search ranks the intended official homepage first for "+pair[0]);
            }
            query.Text="YouTube";
            Click(international);
            Click(Control<Button>(sites,"Personal"));
            Check(list.Items.Count==0 && query.Text=="" && !all.IsVisible,"switching to private websites clears all public filters");
            Click(Control<Button>(sites,"Builtin"));
            Check(list.Items.Count==total && all.IsVisible && all.Tag as string=="selected","return to a complete clean directory");
        }
        static void CheckFavoriteViews(Desk desk,List<string> opened)
        {
            var sites=Workspace(desk,"官网收藏");
            var list=Control<ListBox>(sites,"Entries");
            Check(list.Items.Count>=500 && Control<Button>(sites,"Builtin").Tag as string=="selected",
                "open a broad directory of domestic and international official sites");
            Check(OfficialSites.All.Select(x=>x.Address).Distinct().Count()==list.Items.Count &&
                OfficialSites.All.All(x=>x.Address.StartsWith("https://") && x.Category!="未分类"),
                "unique HTTPS destinations for every built-in");
            Check(OfficialSites.All.Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==list.Items.Count &&
                OfficialSites.All.All(x=>x.Note=="" && !x.IsPlace && (x.Region=="国内" || x.Region=="国外") &&
                    new Uri(x.Address).IsDefaultPort && new Uri(x.Address).UserInfo==""),
                "labelled, public first-party links have distinct names and no personal metadata");
            Check(OfficialSites.All.GroupBy(x=>x.Category).All(g=>g.Any(x=>x.Region=="国内") && g.Any(x=>x.Region=="国外")),
                "each category offers services in both regions");
            var targets=new List<string>();
            var capture=new FavoriteContext("",targets.Add);
            foreach(var site in OfficialSites.All)capture.Open(site.Address);
            Check(targets.SequenceEqual(OfficialSites.All.Select(x=>x.Address)),
                "all website addresses pass the real browser handoff validation unchanged via a local callback");
            Snap(desk,"favorites-sites");
            Capture(desk,"favorites-sites-compact",870,548);
            CheckWebsiteFilters(desk,sites,list);
            Check(opened.Count==0,"search and filter the entire directory offline");
            var filter=Control<ComboBox>(sites,"GroupFilter");
            CheckPopupEscape(desk,filter,list,"website category");
            filter.SelectedItem="开发学习";
            Check(list.Items.Count>=3 && list.Items.Cast<FavoriteRow>().All(x=>x.Entry.Category=="开发学习"),"category narrows directory");
            Capture(desk,"favorites-sites-category",960,600);
            var query=Control<TextBox>(sites,"Query");
            query.Text="giTHub.com";
            Check(list.Items.Count>0 && ((FavoriteRow)list.Items[0]).Entry.Address=="https://github.com/" &&
                list.Items.Cast<FavoriteRow>().All(x=>new Uri(x.Entry.Address).Host=="github.com"),
                "search built-ins by domain, case insensitive, starting with the home page");
            Check(desk.Handle(Key.L,ModifierKeys.Control) && query.SelectedText==query.Text && list.IsVisible,
                "Ctrl+L finds saved entries without leaving the workspace");
            Click(Control<Button>(sites,"Personal"));
            Check(list.Items.Count==0 && Control<FrameworkElement>(sites,"Empty").IsVisible &&
                !Control<FrameworkElement>(sites,"Regions").IsVisible,
                "an empty personal library does not display the official directory");
            Click(Control<Button>(sites,"New"));
            Control<TextBox>(sites,"NameField").Text="旧称";
            Control<TextBox>(sites,"Address").Text="file:///C:/invalid";
            Click(Control<Button>(sites,"Save"));
            Check(Control<FrameworkElement>(sites,"Editor").IsVisible && list.Items.Count==0 &&
                Control<TextBlock>(sites,"Error").Text.Length>0,"bad URLs leave the editor intact");
            Control<TextBox>(sites,"Address").Text="example.org/guide?x=1&lang=zh#intro";
            Control<TextBox>(sites,"Category").Text="日常";
            Click(Control<Button>(sites,"Save"));
            Check(list.Items.Count==1 && !Control<FrameworkElement>(sites,"Editor").IsVisible,
                "save a personal URL and return to a visible matching entry");
            Click(RowButton(sites,0,"Edit"));
            Control<TextBox>(sites,"NameField").Text="旅行清单";
            Control<TextBox>(sites,"Category").Text="旅行";
            Control<TextBox>(sites,"Memo").Text="出发前核对行李";
            Capture(desk,"favorites-edit-site",870,548);
            Click(Control<Button>(sites,"Save"));
            query.Text="行李 旅行";
            Check(list.Items.Count==1 && ((FavoriteRow)list.Items[0]).Entry.Name=="旅行清单" &&
                filter.Items.Contains("旅行") && !filter.Items.Contains("日常"),"edits refresh note search and custom groups");
            Click(RowButton(sites,0,"Remove"));
            Check(desk.Handle(Key.Escape,ModifierKeys.None) && list.IsVisible && list.Items.Count==1,
                "Esc cancels removal before navigating away");
            Click(Control<Button>(sites,"Builtin"));
            query.Text="GitHub";
            Click(RowButton(sites,0,"Bookmark"));
            Check(!RowButton(sites,0,"Bookmark").IsEnabled && !opened.Any(),"bookmark a copy without visiting the site");
            Click(Control<Button>(sites,"Personal"));
            Check(list.Items.Count==2 && ((FavoriteRow)list.Items[0]).Entry.Name=="GitHub","official entry joins the private list");
            Check(((FavoriteRow)list.Items[0]).Entry.Region=="" && !((FavoriteRow)list.Items[0]).Entry.Matches(new[]{"章鱼猫"}),
                "copying a website keeps directory-only aliases and regions out of personal notes");
            Click(RowButton(sites,0,"Edit"));
            Control<TextBox>(sites,"NameField").Text="项目协作";
            Click(Control<Button>(sites,"Save"));
            Click(Control<Button>(sites,"Builtin"));
            query.Text="GitHub";
            Check(((FavoriteRow)list.Items[0]).Entry.Name=="GitHub","editing a copy cannot alter built-ins");
            Click(RowButton(sites,0,"Open"));
            Check(opened.SequenceEqual(new[]{"https://github.com/"}),"open only the requested official site");
            Click(Control<Button>(sites,"Personal"));
            Snap(desk,"favorites-personal");
            Click(RowButton(sites,1,"Open"));
            Check(opened.Last()=="https://example.org/guide?x=1&lang=zh#intro","custom destination keeps its query and fragment");
            Click(RowButton(sites,0,"Remove"));
            Click(Control<Button>(sites,"Delete"));
            Check(list.Items.Count==1,"delete only the requested personal site");
            Check(desk.Handle(Key.N,ModifierKeys.Control) && Control<FrameworkElement>(sites,"Editor").IsVisible,
                "Ctrl+N adds a record in the active library");
            Control<TextBox>(sites,"NameField").Text="很长的网址";
            Control<TextBox>(sites,"Address").Text="https://example.org/"+new string('a',3500);
            Click(Control<Button>(sites,"Save"));
            Click(RowButton(sites,0,"Remove"));
            Capture(desk,"favorites-confirm-compact",870,548);
            var confirm=Control<Button>(sites,"Delete");
            Check(confirm.IsVisible && confirm.TranslatePoint(new Point(0,confirm.ActualHeight),sites).Y<=sites.ActualHeight+1,
                "even the longest web addresses leave the confirmation controls in view");
            Click(confirm);
            Click(Control<Button>(sites,"Builtin"));
            int last=list.Items.Count-1;
            Click(RowButton(sites,last,"Bookmark"));
            Dispatch();list.UpdateLayout();
            var saved=list.ItemContainerGenerator.ContainerFromIndex(last) as FrameworkElement;
            Check(saved!=null && saved.TranslatePoint(new Point(0,saved.ActualHeight),list).Y<=list.ActualHeight+1 &&
                saved.TranslatePoint(new Point(0,0),list).Y>=-1 && ((FavoriteRow)list.Items[last]).Saved,
                "saving the last website keeps the current row in view");
            opened.Clear();
            var maps=Workspace(desk,"地图");
            Check(maps!=sites && !Control<FrameworkElement>(maps,"Regions").IsVisible &&
                Control<TextBox>(maps,"From").Text=="" && Control<TextBox>(maps,"To").Text=="",
                "geographic map opens with no implicit origin or destination");
            Check(!opened.Any(),"navigation and local edits never call the browser");
            CheckMapViews(desk,maps,opened);
        }
        static void CheckPopupEscape(Desk desk,ComboBox box,ListBox list,string name)
        {
            box.IsDropDownOpen=true;
            Dispatch();
            Check(box.IsDropDownOpen && desk.Handle(Key.Escape,ModifierKeys.None) && !box.IsDropDownOpen &&
                list.IsVisible,name+" popup closes before Esc returns to the catalog");
        }
        static void CheckMapViews(Desk desk,Grid maps,List<string> opened)
        {
            var list=Control<ListBox>(maps,"Entries");
            var provider=Control<ComboBox>(maps,"Provider");
            var query=Control<TextBox>(maps,"Query");
            var from=Control<TextBox>(maps,"From");
            var to=Control<TextBox>(maps,"To");
            var route=Control<Button>(maps,"Route");
            Check(!route.IsEnabled && !Control<Button>(maps,"Lookup").IsEnabled,"blank map never starts a search");
            CheckPopupEscape(desk,provider,list,"map provider");
            Capture(desk,"favorites-map-empty",870,548);
            NewPlace(maps,"地铁出口","测试站 A+B & #2?/100% 西门","示例 · 备注不会发送","");
            NewPlace(maps,"南站接人","北京南站","在北广场会合","");
            NewPlace(maps,"出发站","北京站","乘车前拿好行李","");
            NewPlace(maps,"公园散步","北京市天坛公园","东门集合","");
            Check(list.Items.Count==4,"four local place records visible");
            query.Text="行李";
            Check(list.Items.Count==1,"private note finds a place");
            var status=Control<TextBlock>(maps,"Status");
            Check(!opened.Any() && status.Text.Contains("本机") && status.Text.Contains("框内文字") &&
                status.Text.Contains("百度地图") && !status.Text.Contains("行李"),
                "while filtering, the interface identifies which input an explicit map search would share");
            provider.SelectedIndex=1;
            Check(status.Text.Contains("高德地图") && opened.Count==0,"the disclosure tracks the provider without visiting it");
            Capture(desk,"favorites-search-local",960,600);
            provider.SelectedIndex=0;
            Click(RowButton(maps,0,"Start"));
            Check(from.Text=="北京站" && !route.IsEnabled,"start action fills the address only");
            query.Text="南站";
            Click(RowButton(maps,0,"End"));
            Click(Control<Button>(maps,"Clear"));
            Click(Control<Button>(maps,"Bus"));
            Check(route.IsEnabled && to.Text=="北京南站" && !opened.Any(),"selecting endpoints and transit stays offline");
            Snap(desk,"favorites-map");
            Capture(desk,"favorites-map-compact",870,548);
            desk.Appearance(true,true);
            Capture(desk,"favorites-map-compact-night",870,548);
            desk.Appearance(false,false);
            Check(RowButton(maps,0,"Open").TranslatePoint(new Point(RowButton(maps,0,"Open").ActualWidth,0),maps).X<=maps.ActualWidth+1 &&
                route.ActualWidth>=85 && from.ActualWidth>190 && to.ActualWidth>190,"compact route fields and action buttons fit");
            Click(route);
            Check(opened.Count==1 && Uri.UnescapeDataString(opened[0]).Contains("origin=北京站&destination=北京南站&mode=transit&") &&
                !Uri.UnescapeDataString(opened[0]).Contains("拿好行李"),"route sends only the two addresses and travel options");
            Check(status.Text.Contains("同名") && status.Text.Contains("起终点"),
                "the route handoff reminds users that ambiguous names can require a choice on the map");
            Click(Control<Button>(maps,"Swap"));
            Check(from.Text=="北京南站" && to.Text=="北京站" && opened.Count==1,"swap endpoints locally");
            provider.SelectedIndex=1;
            Check(!route.IsEnabled && opened.Count==1,"text-only Amap route never falls through to a blank web page");
            var picker=Control<Button>(maps,"RoutePicker");
            Check(picker.IsVisible && picker.IsEnabled,"Amap offers an explicit coordinate picker");
            query.Text="示例";
            Click(RowButton(maps,0,"Open"));
            Check(opened.Count==2 && Uri.UnescapeDataString(opened.Last()).Contains("测试站 A+B & #2?/100% 西门") &&
                !Uri.UnescapeDataString(opened.Last()).Contains("备注"),"open only the place address on the selected map");
            query.Text="北京站";
            Click(Control<Button>(maps,"Lookup"));
            Check(opened.Count==3 && opened.Last().StartsWith("https://uri.amap.com/search?"),"explicit ad-hoc lookup is independent from a favorite row");
            Click(Control<Button>(maps,"New"));
            Control<TextBox>(maps,"NameField").Text="示例起点";
            Control<TextBox>(maps,"Address").Text="方恒国际中心";
            Control<TextBox>(maps,"Memo").Text="公开坐标示例";
            Control<TextBox>(maps,"Coordinates").Text="116.478346,39.997361";
            Capture(desk,"favorites-edit-place",870,548);
            Click(Control<Button>(maps,"EditPicker"));
            Check(opened.Last()=="https://www.amap.com/ssr/coordinate-picker" &&
                Control<TextBox>(maps,"Address").Text=="方恒国际中心","picker gets no saved data, editor draft stays local");
            opened.RemoveAt(opened.Count-1);
            Click(Control<Button>(maps,"Save"));
            Click(RowButton(maps,0,"Start"));
            NewPlace(maps,"示例终点","公开地标","测试记录","116.3246,39.966577");
            Click(RowButton(maps,0,"End"));
            Check(route.IsEnabled && from.Text=="116.478346,39.997361" && to.Text=="116.3246,39.966577",
                "saved Amap coordinates populate both endpoints");
            Click(Control<Button>(maps,"Walk"));
            Capture(desk,"favorites-map-amap-compact",870,548);
            var pinpoint=RowButton(maps,1,"Open");
            Check((string)pinpoint.ToolTip==from.Text,"Amap shows the actual position it will open");
            Click(pinpoint);
            Check(opened.Count==4 && Uri.UnescapeDataString(opened.Last())==
                "https://uri.amap.com/marker?position=116.478346,39.997361&name=选定位置&src=ZeroTools&callnative=0",
                "Amap marks a saved point without sending its alias, address or private note");
            opened.RemoveAt(opened.Count-1);
            Click(route);
            Check(opened.Count==4 && opened.Last().Contains("from=116.478346,39.997361&to=116.3246,39.966577&mode=walk"),
                "Amap walks between the selected coordinate pairs");
            provider.SelectedIndex=0;
            Check(!picker.IsVisible,"Baidu does not offer an unrelated map picker");
            Check(from.Text=="方恒国际中心" && to.Text=="公开地标","switch back to addresses without reselecting the saved points");
            Check((string)RowButton(maps,1,"Open").ToolTip=="方恒国际中心",
                "switching to Baidu restores the listed address as the search target");
            Click(RowButton(maps,0,"Edit"));
            Control<TextBox>(maps,"Address").Text="北京西站";
            Click(Control<Button>(maps,"Save"));
            Check(to.Text=="北京西站","editing a referenced address refreshes the current endpoint");
            Click(RowButton(maps,0,"Remove"));
            Click(Control<Button>(maps,"Delete"));
            Check(to.Text=="" && !route.IsEnabled && opened.Count==4,"deleting an endpoint cannot leave it armed for egress");
            Check(desk.Handle(Key.D2,ModifierKeys.Control) && desk.Current.ToolKey=="Space","Ctrl+2 still opens the disk map");
            Workspace(desk,"地图");
            Check(list.Items.Count==5 && opened.Count==4,"navigation does not re-open a previous map request");
            from.Text="116.478346,39.997361";to.Text="116.3246,39.966577";
            provider.SelectedIndex=1;provider.SelectedIndex=0;
            Check(route.IsEnabled && Control<TextBlock>(maps,"RouteHint").Text.Contains("经度"),
                "switching manual coordinates to Baidu keeps the visible input order");
            Click(route);
            Check(opened.Count==5 && opened.Last().Contains("origin=39.997361,116.478346&") &&
                opened.Last().Contains("coord_type=gcj02"),"manual coordinates are correctly handed off after a provider switch");
            from.Text="39.8,116.4";
            Check(!route.IsEnabled && Control<TextBlock>(maps,"RouteHint").Text.Contains("纬度"),
                "invalid manual coordinate pairs have a visible hint");
            Click(RowButton(maps,0,"Start"));
            Click(RowButton(maps,1,"End"));
            var other=new FavoriteStore(((EfficiencyPage)desk.Current).Favorites.Root,true);
            other.Load();
            other.Remove(other.Items.First());
            string previousEnd=to.Text;
            Workspace(desk,"地图");
            Check(from.Text=="" && to.Text==previousEnd && !route.IsEnabled && opened.Count==5,
                "a place deleted in a second window is cleared on re-entry without losing other stops");
            desk.Handle(Key.D9,ModifierKeys.Control);
        }
    }
}
