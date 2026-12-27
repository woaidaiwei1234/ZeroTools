using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Zero
{
    internal static partial class Tests
    {
        static void CheckBookmarkExchange(Desk desk,string folder)
        {
            const string demo="<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<DL><p>"+
                "<DT><H3>书签栏</H3><DL><p>"+
                "<DT><H3>绘画 &amp; 摄影</H3><DL><p>"+
                "<DT><A HREF=\"https://Example.org:443/page?a=2&amp;b=3#top\">画册 &amp; 🐉</A>\n"+
                "<DT><A HREF=\"https://example.org/page?a=2&amp;b=3#top\">重复</A>"+
                "<DT><A HREF=\"https://example.org/page?a=2&amp;b=3#end\">页尾</A>"+
                "</DL><p><DT><A HREF=\"https://example.org/note\">参考资料</A>"+
                "<DT><A HREF=\"https://example.com/\">之前已收藏</A>"+
                "<DT><A HREF=\"javascript:alert(1)\">跳过</A>"+
                "<DT><A HREF=\"file:///C:/Windows/\">离线文件</A>"+
                "<DT><A HREF=\"mailto:me@example.org\">邮箱</A>"+
                "<DT><A HREF=\"https://someone:password@example.com/\">私有</A>"+
                "<DT><A HREF=\"example.org\">不完整的地址</A></DL><p></DL>";
            string root=Path.Combine(folder,"网页书签");
            Directory.CreateDirectory(root);
            string input=Path.Combine(root,"浏览器书签.html"),outputFile=Path.Combine(root,"我的收藏.html");
            File.WriteAllText(input,demo);
            var store=new FavoriteStore(root,false);
            store.Load();
            store.Save(null,Favorite.Site("旧条目 <abc>","https://example.com","示例","甲&乙 \"<script>\""));
            var plan=BookmarkExchange.Read(input,store.Items);
            Check(plan.Additions.Count==3 && plan.Repeated==2 && plan.Skipped==5 && store.Items.Count()==1,
                "bookmark preview counts exact and unsafe URLs without writing");
            Check(plan.Additions[0].Name=="画册 & 🐉" && plan.Additions[0].Address=="https://example.org/page?a=2&b=3#top" &&
                plan.Additions[0].Category=="绘画 & 摄影" && plan.Additions[2].Category=="书签栏",
                "Netscape nested folders, entity references, Unicode and queries survive");
            store.Merge(plan.Additions);
            var saved=new FavoriteStore(root,false);
            saved.Load();
            Check(saved.Items.Count()==4 && saved.Items.Last().Note.Contains("<script>"),"one batch merge persists new and previous records");
            RequireFailure(()=>store.Merge(plan.Additions),"batch never replaces a duplicate");
            Check(BookmarkExchange.Similar(saved.Items).Count==2 && saved.Items.Count()==4,
                "related URL review leaves fragment variants intact");
            var extra=new[]{Favorite.Site("追踪","https://example.org/page?utm_source=blog&a=2&b=3","阅读",""),
                Favorite.Site("参数不同","https://example.org/page?a=2&b=4","阅读","")};
            Check(BookmarkExchange.Similar(saved.Items.Concat(extra)).Count==3,
                "only common tracking and fragment variants are presented together");
            saved.RenameGroup("绘画 & 摄影","示例");
            RequireFailure(()=>store.CheckFresh(),"an out-of-date window cannot export deleted personal details");
            Check(saved.Items.Count(x=>x.Category=="示例")==3,"category rename can deliberately combine groups");
            RequireFailure(()=>store.Merge(extra),"stale bookmark previews cannot undo another window's edit");
            RequireFailure(()=>new FavoriteStore(root,true).Merge(plan.Additions),"bookmarks cannot enter the places file");
            BookmarkExchange.Export(outputFile,saved.Items);
            string html=File.ReadAllText(outputFile);
            Check(!html.Contains("<script>") && html.Contains("&amp;") && html.Contains("NETSCAPE-Bookmark-file-1"),
                "export escapes all personal names and notes as HTML");
            RequireFailure(()=>BookmarkExchange.Export(outputFile,saved.Items),"export refuses an existing file");
            var imported=BookmarkExchange.Read(outputFile,new Favorite[0]);
            Check(!html.Contains("</H3><DL>") && !html.Contains("</H1><DL>") && html.Contains(Environment.NewLine+"<DL><p>"),
                "browser folder and list markers are on separate lines");
            Check(imported.Additions.Count==4 && imported.Additions.Single(f=>f.Address=="https://example.com/").Note=="甲&乙 \"<script>\"" &&
                imported.Additions.Count(f=>f.Category=="示例")==3,"export/import roundtrip preserves groups and private notes");
            string odd=Path.Combine(root,"不完整.html");
            File.WriteAllBytes(odd,new byte[]{0xff,0x80});
            RequireFailure(()=>BookmarkExchange.Read(odd,saved.Items),"corrupt HTML does not become a replacement library");
            File.WriteAllText(odd,String.Concat(Enumerable.Repeat("<dl>",500))+"<a href='https://example.org/'>x</a>");
            RequireFailure(()=>BookmarkExchange.Read(odd,saved.Items),"excessively deep markup is rejected");
            File.WriteAllText(odd,"<dl>"+String.Join("",Enumerable.Range(0,720).Select(n=>"<dt><a href='https://example.org/"+n+"'>项目"+n+"</a>"))+"</dl>");
            Check(BookmarkExchange.Read(odd,saved.Items).Additions.Count==720,"many unclosed Netscape DT entries are not treated as nesting");
            using(var file=new FileStream(odd,FileMode.Create,FileAccess.Write))file.SetLength(BookmarkExchange.MaxHtml+1);
            RequireFailure(()=>BookmarkExchange.Read(odd,saved.Items),"oversize bookmark file is not parsed");
            string lots=Path.Combine(root,"长备注.html");
            var lengthy=Enumerable.Range(0,4000).Select(n=>Favorite.Site("示例 "+n,"https://example.org/list/"+n,n%2==0?"Dev":"dev",new string('&',220)));
            BookmarkExchange.Export(lots,lengthy);
            var library=BookmarkExchange.Read(lots,new Favorite[0]);
            Check(new FileInfo(lots).Length>4*1024*1024 && library.Additions.Count==4000 &&
                library.Additions.Select(n=>n.Category).Distinct().Count()==1,"escaped HTML can be reimported with a single case-insensitive group");
            Check(OfficialSites.All.Length==640 && !File.Exists(Path.Combine(root,"places.tsv")),"bookmark management never rewrites the built-in catalogue or map");
            var hub=(EfficiencyPage)desk.Current;
            hub.OpenById("sites");
            var workbench=hub.Get<ContentControl>("Workbench");
            var prior=workbench.Content;
            int opened=0;
            string home=Path.Combine(root,"试用");
            using(var pane=new FavoritesPane(desk,new FavoriteContext(home,s=>opened++),false))
            {
                workbench.Content=pane.View;
                pane.Enter("sites");Dispatch();
                Check(!Control<Button>(pane.View,"ImportBookmarks").IsVisible,"import is kept out of the official catalogue");
                Click(Control<Button>(pane.View,"Personal"));
                Check(Control<Button>(pane.View,"ImportBookmarks").IsVisible,"my bookmarks have their own toolbar");
                pane.PreviewBookmarks(plan);
                Capture(desk,"desktop-bookmark-preview",870,548);
                Check(pane.Dismiss() && !Directory.Exists(home),"cancelling the bookmark preview never writes");
                pane.PreviewBookmarks(plan);
                Click(Control<Button>(pane.View,"AcceptBooks"));
                var file=new FavoriteStore(home,false);
                file.Load();
                Check(file.Items.Count()==3 && !pane.Dismiss(),"confirming import applies one selected batch");
                Click(Control<Button>(pane.View,"ReviewSimilar"));
                Check(Control<ListBox>(pane.View,"Entries").Items.Count==2 && opened==0,"review shows only related URLs without opening any pages");
                Click(Control<Button>(pane.View,"ReviewSimilar"));
                Click(Control<Button>(pane.View,"ManageGroups"));
                Control<TextBox>(pane.View,"NewGroup").Text="灵感收集";
                Click(Control<Button>(pane.View,"AcceptBooks"));
                file.Load();
                Check(file.Items.Count(x=>x.Category=="灵感收集")==2 && opened==0,"renaming a group updates all its entries after confirmation");
                Snap(desk,"desktop-bookmarks");
                workbench.Content=prior;
            }
            hub.Home();
        }
    }
}
