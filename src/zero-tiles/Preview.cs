using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Zero.Tiles
{
    internal sealed partial class Board
    {
        static readonly string[] Dark={"#6042C1","#167462","#4266B8","#A6512D"};
        static readonly string[] NightInk={"#D6C7FF","#7CE8C9","#ACCCFF","#FFC29E"};
        static readonly string[] NightFill={"#403A66","#1F4848","#283F63","#573C36"};
        static readonly string[] NightRim={"#7468AA","#387D76","#5377A9","#A26B51"};
        static readonly string[] Light={"#ECE7FF","#DEF6EF","#E5EEFF","#FFEADC"};
        static readonly string[] Mid={"#BAB0ED","#86CBBB","#A6BEEB","#EEBC9B"};
        static Brush Paint(string value)
        {
            if(Glass.Dark)
            {
                if(value=="#252840") return Glass.Brush("Ink");
                if(value=="#656A84" || value=="#676B89" || value=="#666B86") return Glass.Brush("Quiet");
                if(value=="#FAFAFD") return Glass.Brush("Field");
                if(value=="#ECEEF7") return Glass.Brush("Control");
                int i=Array.IndexOf(Light,value);
                if(i>=0) return Ui.Paint(NightFill[i]);
                i=Array.IndexOf(Mid,value);
                if(i>=0) return Ui.Paint(NightRim[i]);
            }
            return Ui.Paint(value);
        }
        public override void ThemeChanged()
        {
            ListRows();
            Preview(false);
        }
        void Note(string value,bool issue)
        {
            Text("Status").Text=value;
            Text("Status").SetResourceReference(TextBlock.ForegroundProperty,issue?"Danger":"Quiet");
            Text("Status").ToolTip=value;
        }
        void Rebuild(bool reset)
        {
            int n=picked.Count;
            if(reset)
            {
                loading=true;
                mode=layouts[n];
                Part<Slider>("Share").Value=ratios[n];
                loading=false;
            }
            ListRows();
            var bar=Part<System.Windows.Controls.Primitives.UniformGrid>("Choices");
            bar.Children.Clear();
            foreach(var pattern in Layout.Options(n))
            {
                var button=new Button { Style=(Style)View.FindResource("Tab"),Content=Layout.Label(pattern),
                    Padding=new Thickness(5,6,5,6),Margin=new Thickness(3,0,3,0),
                    Tag=pattern==mode ? "selected" : null };
                button.Click+=delegate { layouts[n]=mode=pattern; Rebuild(false); };
                bar.Children.Add(button);
            }
            Preview(true);
        }
        static TextBlock Label(string value,string color,double size,bool bold)
        {
            return new TextBlock { Text=value,Foreground=Paint(color),FontSize=size,
                FontWeight=bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center };
        }
        static Border Badge(int index,int size)
        {
            var number=Label(index<0 ? "+" : (index+1).ToString(),index<0 ? "#676B89" : "#FFFFFF",size>30?16:14,true);
            number.HorizontalAlignment=HorizontalAlignment.Center;
            return new Border { Width=size,Height=size,CornerRadius=new CornerRadius(size*.33),
                Background=Paint(index<0 ? "#ECEEF7" : Dark[index]),Child=number,VerticalAlignment=VerticalAlignment.Center };
        }
        void ListRows()
        {
            int n=picked.Count;
            Text("Count").Text="已选窗口   "+n+" / 4";
            Btn("Clear").IsEnabled=n>0;
            var rows=Part<StackPanel>("Items");
            rows.Children.Clear();
            string term=Part<TextBox>("Filter").Text.Trim();
            Text("Hint").Visibility=Part<TextBox>("Filter").Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;
            foreach(var item in choices)
            {
                int index=picked.IndexOf(item);
                if(item.Title.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)<0) continue;
                string title=item.Title;
                var info=new DockPanel();
                var badge=Badge(index,28);
                badge.Margin=new Thickness(0,0,12,0);
                DockPanel.SetDock(badge,Dock.Left);
                info.Children.Add(badge);
                var name=Label(title,"#252840",14,true);
                var meta=Label(item.Zoomed ? "已最大化" : item.Frame.ToString(),"#656A84",12,false);
                meta.Margin=new Thickness(0,4,0,0);
                var lines=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
                lines.Children.Add(name);
                lines.Children.Add(meta);
                info.Children.Add(lines);
                var button=new Button { Height=66,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    Background=Paint(index<0 ? "#FAFAFD" : Light[index]),Content=info,
                    Margin=new Thickness(0,0,4,7),Padding=new Thickness(13,9,12,9),ToolTip=title };
                AutomationProperties.SetName(button,(index<0?"选中 ":"取消 "+(index+1)+" 号 ")+title);
                button.Click+=delegate {
                    if(picked.Contains(item)) picked.Remove(item);
                    else if(picked.Count<4) picked.Add(item);
                    else { Note("最多选择 4 个窗口，请先取消一项。",true); return; }
                    Rebuild(true);
                };
                rows.Children.Add(button);
            }
            if(rows.Children.Count==0)
            {
                var empty=Label(choices.Count==0 ? "未找到可用窗口。还原最小化的窗口后刷新。" : "没有找到匹配的标题。","#666B86",13,false);
                empty.TextWrapping=TextWrapping.Wrap;
                empty.Margin=new Thickness(5,16,5,0);
                rows.Children.Add(empty);
            }
        }
        void Preview(bool clearStatus)
        {
            if(loading || busy) return;
            var canvas=Part<Canvas>("Canvas");
            canvas.Children.Clear();
            var screen=SelectedScreen;
            int n=picked.Count;
            bool adjust=n>0 && Layout.Adjustable(mode);
            Part<Slider>("Share").IsEnabled=adjust;
            Text("ShareLabel").Text=mode==Pattern.Center ? "居中比例" : mode==Pattern.Quad ? "左列比例" : "主窗比例";
            Text("ShareValue").Text=adjust ? Share+"%" : "固定";
            Text("GapValue").Text=Gap+" px";
            Btn("Undo").IsEnabled=!demo && history.Count>0;
            Btn("Undo").Content=history.Count==0?"恢复上一组":"恢复上一组 ("+history.Count+")";
            Btn("Apply").Content=demo ? "读取我的窗口" : n==0 ? "排布窗口" : "排好 "+n+" 个窗口";
            Btn("Apply").IsEnabled=demo;
            Text("Tip").Text=n>1 ? "点击预览里的任一区域，与 1 号窗口互换位置。" :
                "按可用工作区排布，为系统任务栏留出位置。";
            Text("Blank").Text="从左侧选择 1 到 4 个窗口";
            if(n==0 || screen==null)
            {
                if(clearStatus) Note(demo ? "示例模式，可先尝试不同布局。" : "可用窗口 "+choices.Count+" 个，按顺序点击添加。",false);
                return;
            }
            var work=screen.Work;
            Box[] target;
            try { target=Layout.Make(work,n,mode,Gap,Share); }
            catch(ArgumentException ex)
            {
                Text("Blank").Text=ex.Message;
                Note(ex.Message,true);
                return;
            }
            Text("Blank").Text="";
            Btn("Apply").IsEnabled=true;
            if(clearStatus) Note(demo ? "示例模式，调整预览不会移动真实窗口。" :
                "只调整选中的窗口。定位或恢复可能受程序自身限制。",false);
            if(canvas.ActualWidth<=1 || canvas.ActualHeight<=1) return;
            double scale=Math.Min(canvas.ActualWidth/work.Width,canvas.ActualHeight/work.Height);
            double x=(canvas.ActualWidth-work.Width*scale)/2, y=(canvas.ActualHeight-work.Height*scale)/2;
            for(int i=0;i<n;i++)
                Draw(canvas,i,x+(target[i].Left-work.Left)*scale,y+(target[i].Top-work.Top)*scale,
                    target[i].Width*scale,target[i].Height*scale,target[i]);
        }
        void Draw(Canvas canvas,int index,double x,double y,double width,double height,Box rect)
        {
            string title=picked[index].Title;
            string ink=Glass.Dark ? NightInk[index] : Dark[index];
            var label=Label(title,ink,width>160 ? 15:13,true);
            var note=Label(rect.ToString(),ink,12,false);
            var panel=new StackPanel { VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4) };
            var badge=Badge(index,height>112 ? 34 : 25);
            badge.HorizontalAlignment=HorizontalAlignment.Center;
            panel.Children.Add(badge);
            label.TextAlignment=note.TextAlignment=TextAlignment.Center;
            label.Margin=new Thickness(0,8,0,0);
            note.Margin=new Thickness(0,4,0,0);
            if(height>=78 && width>=48) panel.Children.Add(label);
            if(height>=107 && width>=108) panel.Children.Add(note);
            if(height<78 && height>=39 && width>=104)
            {
                // In narrow rows retain the title next to the index.
                panel.Children.Clear();
                var line=new DockPanel { Margin=new Thickness(7,0,7,0) };
                badge.Margin=new Thickness(0,0,8,0);
                DockPanel.SetDock(badge,Dock.Left);
                line.Children.Add(badge);
                label.Margin=new Thickness(0);
                label.TextAlignment=TextAlignment.Left;
                line.Children.Add(label);
                panel.Children.Add(line);
            }
            var block=new Button {
                Content=panel,Width=Math.Max(0,width),Height=Math.Max(0,height),MinHeight=0,
                Padding=new Thickness(0),BorderThickness=new Thickness(1),
                Background=Paint(Light[index]),BorderBrush=Paint(Mid[index]),
                HorizontalContentAlignment=HorizontalAlignment.Stretch,
                ToolTip=(index+1)+" 号  ·  "+title+"\n"+rect+(index==0?"":"\n点击与 1 号窗口换位")
            };
            AutomationProperties.SetName(block,(index+1)+" 号 "+title+" "+rect);
            Canvas.SetLeft(block,x); Canvas.SetTop(block,y);
            block.Click+=delegate {
                if (index==0) return;
                Item original=picked[0];
                picked[0]=picked[index]; picked[index]=original;
                Rebuild(false);
            };
            canvas.Children.Add(block);
        }
    }
}
