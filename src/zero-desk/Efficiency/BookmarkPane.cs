using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Zero
{
    internal sealed partial class FavoritesPane
    {
        sealed class BookRow
        {
            public Favorite Item { get; set; }
            public bool Include { get; set; }
            public Visibility Selectable { get; set; }
        }
        const string HtmlFilter="浏览器书签 (*.html;*.htm)|*.html;*.htm";
        bool loadingBooks,reviewing,renaming;
        bool BooksVisible { get { return Part<Grid>("Books").Visibility==Visibility.Visible; } }
        internal override bool Busy { get { return loadingBooks; } }
        ListBox BookRows { get { return Part<ListBox>("BookRows"); } }
        ComboBox OldGroup { get { return Part<ComboBox>("OldGroup"); } }

        void WireBookmarks()
        {
            Click("ImportBookmarks",ChooseImport);
            Click("ExportBookmarks",()=>ChooseExport(false));
            Click("ExportVisible",()=>ChooseExport(true));
            Click("ReviewSimilar",delegate {
                bool next=!reviewing;
                Refresh(true);
                reviewing=next;
                Refresh(false);
            });
            Click("ManageGroups",delegate {
                BeginBooks(true);
                OldGroup.ItemsSource=store.Items.Select(f=>f.Category).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                OldGroup.SelectedIndex=Math.Max(0,groups.SelectedIndex-1);
                Field("NewGroup").Focus();Field("NewGroup").SelectAll();
            });
            OldGroup.SelectionChanged+=delegate {
                string group=OldGroup.SelectedItem as string;
                if(group==null)return;
                Field("NewGroup").Text=group;
                SetBooks(store.Items.Where(f=>String.Equals(group,f.Category,StringComparison.OrdinalIgnoreCase)));
                UpdateRename();
            };
            Field("NewGroup").TextChanged+=delegate { if(renaming)UpdateRename(); };
            Click("CancelBooks",CloseBooks);
            Click("ChooseBooks",()=>MarkBooks(true));
            Click("UncheckBooks",()=>MarkBooks(false));
            Click("AcceptBooks",AcceptBooks);
        }
        async void ChooseImport()
        {
            var dialog=new OpenFileDialog{Title="选择浏览器导出的书签 HTML",Filter=HtmlFilter,Multiselect=false,RestoreDirectory=true};
            if(dialog.ShowDialog(Owner)!=true)return;
            var saved=store.Items.ToArray();
            string path=dialog.FileName;
            loadingBooks=true;
            Part<Grid>("Browse").IsEnabled=false;
            Status("正在本机读取书签…");
            try
            {
                var result=await Task.Run(()=>BookmarkExchange.Read(path,saved));
                PreviewBookmarks(result);
            }
            catch(Exception ex)
            {
                if(!Ui.FileError(ex))throw;
                Status("未导入。"+Ui.Line(ex.Message),true);
            }
            finally { loadingBooks=false;Part<Grid>("Browse").IsEnabled=true; }
        }
        void ChooseExport(bool visible)
        {
            var records=visible?entries.Items.Cast<FavoriteRow>().Select(r=>r.Entry).ToArray():store.Items.ToArray();
            var dialog=new SaveFileDialog{Title="导出"+(visible?"筛选结果":"全部收藏")+"（"+records.Length+" 条，含分类和备注），请选择新文件名",Filter=HtmlFilter,
                DefaultExt=".html",FileName="我的收藏_"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".html",
                AddExtension=true,RestoreDirectory=true,OverwritePrompt=false};
            if(dialog.ShowDialog(Owner)!=true)return;
            try
            {
                store.CheckFresh();
                BookmarkExchange.Export(dialog.FileName,records);
                Status("已导出 "+records.Length+" 条网址，含分类和备注。请妥善保管。");
            }
            catch(Exception ex){if(!Ui.FileError(ex))throw;Status("未导出。"+Ui.Line(ex.Message),true);}
        }
        void BeginBooks(bool rename)
        {
            renaming=rename;
            Show("Browse",false);Show("Books",true);
            Show("RenameArea",rename);Show("MarkBooks",!rename);
            Text("BooksHeading").Text=rename?"管理分组":"预览导入的书签";
            Text("BooksWarning").Text="";
            Btn("AcceptBooks").Content=rename?"确认修改":"导入已选";
        }
        internal void PreviewBookmarks(BookmarkExchange data)
        {
            BeginBooks(false);
            Text("BooksHint").Text="可导入 "+data.Additions.Count+" 条，跳过 "+data.Repeated+" 条重复、"+data.Skipped+
                " 条无效或非网页地址。"+(data.Shortened>0?data.Shortened+" 条的名称、分类或备注已缩短。":"")+
                "使用最内层文件夹作为分类。";
            SetBooks(data.Additions);
            Btn("AcceptBooks").IsEnabled=data.Additions.Count>0;
            if(data.Additions.Count==0)Text("BooksWarning").Text="没有新的网页书签，个人收藏未改动。";
            Btn("CancelBooks").Focus();
        }
        void SetBooks(IEnumerable<Favorite> items)
        {
            BookRows.ItemsSource=items.Select(f=>new BookRow{Item=f,Include=true,
                Selectable=renaming?Visibility.Collapsed:Visibility.Visible}).ToList();
            if(BookRows.Items.Count>0)BookRows.ScrollIntoView(BookRows.Items[0]);
        }
        void UpdateRename()
        {
            string before=OldGroup.SelectedItem as string,after=Field("NewGroup").Text.Trim();
            bool combine=before!=null && !String.Equals(before,after,StringComparison.OrdinalIgnoreCase) &&
                store.Items.Any(i=>String.Equals(i.Category,after,StringComparison.OrdinalIgnoreCase));
            Btn("AcceptBooks").IsEnabled=before!=null && before!=after && after!="";
            Btn("AcceptBooks").Content=combine?"确认合并":"确认改名";
            Text("BooksHint").Text="分类内共有 "+BookRows.Items.Count+" 条网址。输入已有的分类名可合并两组。";
            Text("BooksWarning").Text=combine?"目标分类已存在。确认后，下面的网址将并入“"+after+"”。":"";
        }
        void MarkBooks(bool value)
        {
            foreach(BookRow row in BookRows.Items)row.Include=value;
            BookRows.Items.Refresh();
        }
        void AcceptBooks()
        {
            try
            {
                string message;
                if(renaming)
                {
                    store.RenameGroup((string)OldGroup.SelectedItem,Field("NewGroup").Text);
                    message="已更新 "+BookRows.Items.Count+" 条网址的分类。";
                }
                else
                {
                    var chosen=BookRows.Items.Cast<BookRow>().Where(row=>row.Include).Select(row=>row.Item).ToList();
                    if(chosen.Count==0){Text("BooksWarning").Text="请至少选择一条书签。";return;}
                    store.Merge(chosen);
                    message="已向我的收藏导入 "+chosen.Count+" 条书签。";
                }
                CloseBooks();Refresh(true);Status(message);
            }
            catch(Exception ex){if(!Ui.FileError(ex))throw;Text("BooksWarning").Text=Ui.Line(ex.Message);}
        }
        void CloseBooks()
        {
            BookRows.ItemsSource=null;OldGroup.ItemsSource=null;
            Show("Books",false);Show("Browse",true);
            query.Focus();
            Status(Privacy);
        }
    }
}
