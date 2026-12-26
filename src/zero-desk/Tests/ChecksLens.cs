using System;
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
        static void RunLens(Desk desk)
        {
            RunLensCore();
            var page=desk.Pages.Single(p=>p.ToolKey=="Lens");
            desk.ShowPage(desk.Pages.IndexOf(page));
            Dispatch();
            Check(ReferenceEquals(page.View,desk.Part<ContentControl>("Host").Content),"translator is an embedded suite page");
            Check(page.Help.Contains("Ctrl + Alt + Z") && page.Help.Contains("F8") && page.Help.Contains("Ctrl + Alt + X"),"translation has contextual hotkey help");
            foreach(string name in new[]{"Demo","Aim","Select","Terms","Redetect","StyleMode","OcrMode","Action"})
                Check(page.Get<Button>(name).IsVisible,"available inline translation control "+name);
            Check(page.Get<CheckBox>("Follow").IsChecked==false,"never follow extra windows by default");
            Check(page.Get<TextBlock>("Counts").Text.Contains("733"),"built-in dictionary available without a model");
            Check(page.Get<TextBlock>("LiveState").Text=="待选择","opening the page starts no capture");
            var lens=(LensPage)page;
            lens.SetWaiting(true,false);
            Check(!page.Get<Button>("Terms").IsEnabled && !page.Get<Button>("StyleMode").IsEnabled &&
                  !page.Get<CheckBox>("ModelToggle").IsEnabled && !page.Get<CheckBox>("Follow").IsEnabled,
                  "a waiting copy cannot overwrite shared settings or terms");
            Check(!page.Get<Button>("Demo").IsEnabled && (string)page.Get<Button>("Action").Content=="重新检查",
                  "a waiting copy cannot start a second example or overlay");
            lens.SetWaiting(true,true);
            Check((string)page.Get<Button>("Action").Content=="切到独立版","recognize the preserved original translator");
            lens.SetWaiting(false,false);
            Check(page.Get<Button>("Terms").IsEnabled && page.Get<Button>("Larger").IsEnabled &&
                  page.Get<CheckBox>("ModelToggle").IsEnabled && page.Get<Button>("Demo").IsEnabled,
                  "local settings can be edited after handing off translation");
            Check(desk.Handle(Key.F,ModifierKeys.Control),"Ctrl+F targets the bilingual filter");
            var lines=page.Get<StackPanel>("Lines");
            Check(lines.Children.Count>=4,"first-run examples are readable without a target");
            page.Get<TextBox>("Filter").Text="save changes";
            Check(lines.Children.Count==1,"English example filter");
            page.Get<TextBox>("Filter").Text="保存更改";
            Check(lines.Children.Count==1,"Chinese example filter");
            Click(page.Get<Button>("ClearSearch"));
            Check(lines.Children.Count>=4,"reset bilingual search");
            Snap(desk,"lens");
            Capture(desk,"lens-compact",870,548);
            Check(page.Get<Button>("Action").ActualHeight>=35 && page.Get<TextBox>("Filter").ActualWidth>=80,"compact translator controls fit the panel");
            var holder=(FrameworkElement)desk.Content;
            var nav=desk.Menu.Last().TranslatePoint(new Point(0,desk.Menu.Last().ActualHeight),holder);
            var foot=desk.Part<TextBlock>("SideTip").TranslatePoint(new Point(0,0),holder);
            Check(nav.Y<foot.Y-4,"translation navigation remains visible at minimum size");
            var railScroll=VisualTreeHelper.GetParent(desk.Part<StackPanel>("Nav"));
            while(railScroll!=null && !(railScroll is ScrollViewer))railScroll=VisualTreeHelper.GetParent(railScroll);
            Check(railScroll!=null && ((ScrollViewer)railScroll).ScrollableHeight<1,"all eight tools fit without scrolling at minimum size");
            desk.Appearance(true,true);
            Capture(desk,"lens-compact-night",910,570);
            desk.Appearance(false,false);
            Capture(desk,"lens",1220,800);
            CheckTermsDialog(desk);
            Click(page.Get<Button>("Larger"));
            Check(page.Get<TextBlock>("Zoom").Text=="110%","overlay font scale adjusted inline");
            Click(page.Get<Button>("Smaller"));
            Click(page.Get<Button>("OcrMode"));
            Check((string)page.Get<Button>("OcrMode").Content=="增强识别","OCR choices wired");
            Click(page.Get<Button>("OcrMode"));
            Check((string)page.Get<Button>("OcrMode").Content=="仅控件","screen-free control mode available");
            Click(page.Get<Button>("OcrMode"));
            Click(page.Get<Button>("StyleMode"));
            Check((string)page.Get<Button>("StyleMode").Content=="浅紫底","overlay appearance can be changed");
            Click(page.Get<Button>("StyleMode"));Click(page.Get<Button>("StyleMode"));
            Check(!page.Get<Button>("Original").IsVisible,"no unbound pause button");
            Check(desk.Handle(Key.D1,ModifierKeys.Control),"translator navigation works");
            Dispatch();
            Check(!page.View.IsVisible && !((LensPage)page).Translating,"translator releases the page on navigation");
        }
        static void CheckTermsDialog(Desk desk)
        {
            string file=Path.Combine(output,"lens-test-"+Guid.NewGuid().ToString("N")+".tsv");
            try
            {
                var data=new ZeroLens.Glossary(file);
                var item=new ZeroLens.Mark {From=ZeroLens.Box.Make("Project folder","text",new System.Drawing.Rectangle(9,18,140,20),100),To="项目文件夹"};
                foreach(bool dark in new[]{false,true})
                {
                    desk.Appearance(dark,false);
                    var editor=new ZeroLens.TermEditor(desk,data,"viewer",item);
                    var view=editor.View;
                    try{
                        var color=(SolidColorBrush)view.Background;
                        Check(color!=null && color.Color==((SolidColorBrush)Glass.Brush("Canvas")).Color,"glossary follows the suite theme "+dark);
                        var en=(TextBox)view.FindName("English");
                        var zh=(TextBox)view.FindName("Chinese");
                        Check(en.Text=="Project folder" && zh.Text.Length!=0,"live term editing pre-fills matched text");
                        var keep=(CheckBox)view.FindName("Keep");
                        keep.IsChecked=dark;
                        if(!dark)zh.Text="工作目录";
                        Click((Button)view.FindName("ApplyTerm"));
                        Check(editor.Changed && data.Find("Project folder","viewer")==(dark?"Project folder":"工作目录")&&data.Find("Project folder","other")==null,"preserve program-scoped term and keep-original setting");
                    }finally{view.Close();}
                }
            }finally{desk.Appearance(false,false);if(File.Exists(file))File.Delete(file);}
        }
    }
}
