using System;
using System.Linq;
using System.Windows.Controls;

namespace Zero
{
    internal static partial class Tests
    {
        static void RunClean(Desk desk)
        {
            var page=desk.Pages.OfType<CleanPage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));
            Check(!page.Get<Button>("Copy").IsEnabled && page.Get<TextBox>("Input").Text=="","initially empty, no clipboard read");
            Click(page.Get<Button>("Example"));
            Snap(desk,"clean");
            Check(page.Get<TextBox>("Output").Text.Contains("清晨的列车穿过刚刚醒来的城市。") &&
                page.Get<TextBox>("Output").Text.Contains("A quiet desk helps me think."),"Chinese and English paragraph example");
            var raw="  小林 \r\nLee\r小林\nlee\n  \n小张 ";
            page.Get<TextBox>("Input").Text=raw;
            Click(page.Get<Button>("List"));
            Check(page.Get<TextBox>("Output").Text=="小林\r\nLee\r\nlee\r\n小张","stable unique names, case-sensitive default");
            Check(page.Get<TextBox>("Input").Text.Contains("Lee") && page.Get<TextBox>("Input").Text.Contains("lee"),"preserve input during edits");
            var unique=TextTools.Clean(raw,new TextRules { Trim=true,RemoveEmpty=true,Unique=true,IgnoreCase=true });
            Check(unique.Value=="小林\r\nLee\r\n小张" && unique.DuplicateCount==2 && unique.EmptyRemoved==1,"optional case folding and exact counts");
            var merged=TextTools.Clean("一段文\n字\n\n1. first\nline\n2. next\nitem\n\nhigh-\nquality",
                new TextRules { Join=true });
            Check(merged.Value=="一段文字\r\n\r\n1. first line\r\n2. next item\r\n\r\nhigh-quality","paragraph, heading and hyphen boundaries");
            var compact=TextTools.Clean("  6\t   分钟　休息  \u2028明天见",new TextRules { Compact=true, Trim=true });
            Check(compact.Value=="6 分钟 休息\r\n明天见","normalize tabs, full-width spaces and Unicode line breaks");
            Check(TextTools.Stats("a\U0001F432\n月").Contains("3 字符"),"count surrogate pair as one code point");
            RequireFailure(()=>TextTools.Clean(new string('x',TextTools.MaxLength+1), new TextRules()),"reject oversized input without truncation");
            Click(page.Get<Button>("Clear"));
            page.Apply();
            Check(!page.Get<Button>("Copy").IsEnabled && page.ExitNotice=="","clear original and stale results");
        }
    }
}
