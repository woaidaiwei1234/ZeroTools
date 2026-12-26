using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace Zero
{
    internal static partial class Tests
    {
        static Grid Workspace(Desk desk,string keyword)
        {
            FindTool(desk,keyword);
            var view=desk.Current.Get<ContentControl>("Workbench").Content as Grid;
            Check(view!=null && view.IsVisible && view.ActualHeight>250,"workspace opens "+keyword);
            return view;
        }
        static T Control<T>(FrameworkElement root,string id) where T:FrameworkElement
        {
            var result=root.FindName(id) as T;
            if(result==null)throw new InvalidOperationException("Missing control "+id);
            return result;
        }
        static void CheckWords(Desk desk)
        {
            var words=Workspace(desk,"去重");
            var input=Control<TextBox>(words,"Input");
            var output=Control<TextBox>(words,"Output");
            var order=Control<ComboBox>(words,"Order");
            Check(input.Text=="" && output.Text=="" && !Control<Button>(words,"Copy").IsEnabled,"no implicit clipboard input");
            var example=Control<Button>(words,"Example");
            var source=String.Join("\r\n",Enumerable.Repeat("Local-only sample text 2026",240));
            input.Text=source;
            Check(input.Text==source && !example.IsEnabled && !Control<TextBlock>(words,"Placeholder").IsVisible &&
                Control<Button>(words,"Clear").IsEnabled,"long text immediately disables sample insertion and hides the empty-input hint");
            Check(!Control<Button>(words,"UseOutput").IsEnabled && !Control<Button>(words,"Copy").IsEnabled,
                "pending preview cannot apply or copy an earlier result");
            PumpUntil(()=>Control<Button>(words,"Copy").IsEnabled,"long text preview");
            Check(input.Text==source && output.Text=="Local-only sample text 2026",
                "long paste deduplicates only after the original is protected");
            input.Text=source+"\r\nmore";
            Click(Control<Button>(words,"Clear"));
            Check(input.Text=="" && output.Text=="" && example.IsEnabled && !Control<Button>(words,"Copy").IsEnabled,
                "clearing while preview is pending resets editing controls immediately");
            input.Text=source;
            input.Text="after";
            Check(output.Text=="after" && !example.IsEnabled,"a short edit takes precedence over a queued long preview");
            input.Clear();
            input.Text="beta\r\nAlpha\r\nalpha\r\nbeta\r\nGamma";
            Check(output.Text=="beta\r\nAlpha\r\nalpha\r\nGamma","deduplicate whole lines in first-occurrence order");
            Control<CheckBox>(words,"IgnoreCase").IsChecked=true;
            order.SelectedIndex=1;
            Check(output.Text=="Alpha\r\nbeta\r\nGamma","case-insensitive stable first value, ascending");
            order.SelectedIndex=2;
            Check(output.Text=="Gamma\r\nbeta\r\nAlpha" && input.Text.EndsWith("beta\r\nGamma"),"descending preview preserves source");
            Control<CheckBox>(words,"Unique").IsChecked=false;
            Check(output.Text.Split('\n').Length==5,"sorting without deduplication");
            Workspace(desk,"清理空白");
            Check(input.Text.StartsWith("beta"),"changing mode keeps original text");
            input.Text="  零\t\u3000 的   工具箱 \r\n \t\r\n hello   world   ";
            Check(output.Text=="零 的 工具箱\r\nhello world","trim, compact tabs and full-width spaces, remove blank lines");
            Control<CheckBox>(words,"RemoveEmpty").IsChecked=false;
            Check(output.Text=="零 的 工具箱\r\n\r\nhello world","optional paragraph spacing");
            Click(Control<Button>(words,"UseOutput"));
            Check(input.Text=="零 的 工具箱\r\n\r\nhello world" && input.CanUndo,"explicitly chain the result with undo");
            input.Undo();
            Check(input.Text.StartsWith("  零"),"undo restores the unmodified text");
            Workspace(desk,"链接");
            input.Text="请参见（https://example.org/a_(b)），以及 https://example.org/a_(b)。\r\n<http://test.example/q?x=1&y=2> www.example.org. file:///private ftp://none";
            Check(output.Text=="https://example.org/a_(b)\r\nhttp://test.example/q?x=1&y=2\r\nwww.example.org","extract web links with punctuation, balanced parens, query and stable uniqueness");
            input.Text="[主页](https://example.org/zero)和[文档](https://docs.example.org/v2)";
            Check(output.Text=="https://example.org/zero\r\nhttps://docs.example.org/v2",
                "adjacent Markdown destinations end at unmatched punctuation");
            input.Text="https://example.org/a,https://example.net/b;www.example.org;www.example.org";
            Check(output.Text=="https://example.org/a\r\nhttps://example.net/b\r\nwww.example.org",
                "comma and semicolon separate adjacent URLs before stable deduplication");
            input.Text="(https://example.org/a_(b_(c))) [http://[::1]:8123/a] {https://example.org/{id}}";
            Check(output.Text=="https://example.org/a_(b_(c))\r\nhttp://[::1]:8123/a\r\nhttps://example.org/{id}",
                "nested parentheses, IPv6 literals and balanced braces stay in a URL");
            input.Text="https://example.org/a,b;c?redirect=https://test.example/a&next=www.other.example";
            Check(output.Text==input.Text,"embedded URL parameters and internal punctuation remain unchanged");
            input.Text="[]() (https://) www. https://a.example/k_1)后面是中文";
            Check(output.Text=="https://a.example/k_1","bare prefixes and unmatched delimiters do not consume the next link");
            input.Text="请参见（https://example.org/a_(b)），以及 https://example.org/a_(b)。\r\n<http://test.example/q?x=1&y=2> www.example.org. file:///private ftp://none";
            Control<CheckBox>(words,"UniqueLinks").IsChecked=false;
            Check(output.Text.Split('\n').Length==4,"link duplicates are optional");
            input.Text="https:// \r\nmailto:test@example.org internal-idwww.example.org";
            Check(output.Text=="" && !Control<Button>(words,"Copy").IsEnabled,"invalid or absent links cannot leave a stale result");
            input.Clear();
            Click(Control<Button>(words,"Example"));
            Check(input.Text.Length>10 && output.Text.Contains("https://"),"link example works offline");
            Capture(desk,"efficiency-links",1220,800);
            Workspace(desk,"字数");
            input.Text="零A 🐉\r\n𠀀 don't";
            Check(Control<TextBlock>(words,"Han").Text=="2" && Control<TextBlock>(words,"English").Text=="2" &&
                Control<TextBlock>(words,"Characters").Text=="11" && Control<TextBlock>(words,"NonSpace").Text=="9" &&
                Control<TextBlock>(words,"Lines").Text=="2" && Control<TextBlock>(words,"Bytes").Text=="21",
                "Unicode scalars, extended Han, apostrophes, CRLF and UTF-8 byte count");
            var stats=new[]{"Characters","NonSpace","Han","English","Lines","Bytes"}.Select(n=>Control<TextBlock>(words,n)).ToArray();
            Check(stats.All(v=>AutomationProperties.GetName(v).EndsWith(" "+v.Text)),
                "each statistic reports its current number to assistive technology");
            input.Clear();
            Check(stats.All(v=>AutomationProperties.GetName(v).EndsWith(" 0")),"accessible statistics reset with the editor");
            Check(Control<TextBlock>(words,"Lines").Text=="0","empty text has no lines");
            Click(Control<Button>(words,"Example"));
            Snap(desk,"efficiency-words");
            Capture(desk,"efficiency-words-compact",870,548);
            Check(Control<TextBlock>(words,"Bytes").IsVisible && input.ActualHeight>190 && input.ActualWidth>300,
                "statistics and editor fit compact view");
            Workspace(desk,"去重");
            Capture(desk,"efficiency-sort-compact",870,548);
            Click(Control<Button>(words,"Clear"));
            Check(input.Text=="" && output.Text=="","clear resets both panes");
        }
    }
}
