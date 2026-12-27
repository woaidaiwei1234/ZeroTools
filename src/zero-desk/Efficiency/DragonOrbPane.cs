using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Zero
{
    internal sealed class DragonOrbPane : EfficiencyPane
    {
        readonly Action<DragonOrbWindow> present;
        DragonOrbWindow window;
        internal DragonOrbPane(Desk owner) : this(owner,orb=>orb.Show()) {}
        internal DragonOrbPane(Desk owner,Action<DragonOrbWindow> present) : base(owner,"DragonOrb")
        {
            this.present=present;
            Part<Image>("Portrait").Source=Art.Dragon();
            DragonOrbWindow.AddTools(Part<Panel>("Actions"),Navigate);
            Click("Toggle",Toggle);
            Click("Reset",delegate {if(window!=null)window.Reset();});
            Update();
        }
        void Navigate(string id)
        {
            if(id=="home")
            {
                if(Owner.WindowState==WindowState.Minimized)Owner.WindowState=WindowState.Normal;
                if(!Owner.IsVisible)Owner.Show();
                if(!Owner.Testing)Owner.Activate();
            }
            else Owner.Pages.OfType<EfficiencyPage>().Single().OpenById(id);
        }
        void Toggle()
        {
            if(window!=null){window.Close();return;}
            window=new DragonOrbWindow(Navigate);
            window.Closed+=delegate {window=null;Update();};
            try {present(window);Update();}
            catch(InvalidOperationException error)
            {
                if(window!=null)window.Close();
                Status("无法显示悬浮球。"+Ui.Line(error.Message),true);
            }
        }
        void Update()
        {
            bool active=window!=null;
            Text("Title").Text=active?"悬浮球已开启":"悬浮球已关闭";
            Btn("Toggle").Content=active?"关闭悬浮球":"开启悬浮球";
            Show("Reset",active);
            Status(active?"在头像菜单里选择「返回主窗口」或「关闭悬浮球」。":"只在本次运行中开启。");
        }
        public override void Dispose()
        {
            if(window!=null)window.Close();
            base.Dispose();
        }
    }

    // Deliberately unowned so minimizing the main window does not hide the orb.
    // The pane closes it explicitly on shutdown. There is no tray or startup hook.
    internal sealed class DragonOrbWindow : Window
    {
        internal readonly Button Face;
        internal readonly Popup Menu;
        Point origin;
        internal DragonOrbWindow(Action<string> navigate)
        {
            Style=(Style)Application.Current.FindResource(typeof(Window));
            Title="零 · 悬浮球";
            Topmost=true;
            ShowInTaskbar=ShowActivated=false;
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;
            Background=Brushes.Transparent;
            Width=Height=72;
            WindowStartupLocation=WindowStartupLocation.Manual;
            Reset();

            var portrait=new Image{Source=Art.Dragon(),Margin=new Thickness(4)};
            RenderOptions.SetBitmapScalingMode(portrait,BitmapScalingMode.HighQuality);
            var rim=new Ellipse {StrokeThickness=1.5};
            rim.SetResourceReference(Shape.FillProperty,"Lilac");
            rim.SetResourceReference(Shape.StrokeProperty,"Violet");
            var face=new Grid();
            face.Children.Add(rim);face.Children.Add(portrait);
            Face=new Button {Content=face,Cursor=Cursors.Hand,Padding=new Thickness(0),Background=Brushes.Transparent,
                BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,
                VerticalContentAlignment=VerticalAlignment.Stretch,ToolTip="轻点展开菜单，按住拖动"};
            AutomationProperties.SetName(Face,"零的悬浮球菜单");
            Content=Face;
            var choices=new StackPanel();
            var card=new Border {CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),Padding=new Thickness(6),
                Child=choices,Width=185};
            card.SetResourceReference(Border.BackgroundProperty,"Panel");
            card.SetResourceReference(Border.BorderBrushProperty,"Anchor");
            Menu=new Popup {Child=card,PlacementTarget=Face,Placement=PlacementMode.Left,AllowsTransparency=true,StaysOpen=false};
            Action<string> select=id=>{
                Menu.IsOpen=false;
                if(id=="close")Close();
                else navigate(id);
            };
            AddTools(choices,select);
            var separator=new Border {Height=1,Margin=new Thickness(8,4,8,4)};
            separator.SetResourceReference(Border.BackgroundProperty,"Divider");
            choices.Children.Add(separator);
            choices.Children.Add(Shortcut("home","返回主窗口","M2,4 H20 V18 H2 Z M2,9 H20 M8,9 V18",select));
            choices.Children.Add(Shortcut("close","关闭悬浮球","M5,5 L17,17 M5,17 L17,5",select));
            Face.Click+=delegate {Menu.IsOpen=!Menu.IsOpen;};
            Face.PreviewMouseLeftButtonDown+=(s,e)=>{origin=e.GetPosition(Face);};
            Face.PreviewMouseMove+=MoveFace;
            PreviewKeyDown+=Escape;
            card.PreviewKeyDown+=Escape;
            Closed+=delegate {Menu.IsOpen=false;};
        }
        internal void Reset()
        {
            var work=SystemParameters.WorkArea;
            Left=work.Right-Width-25;Top=work.Bottom-Height-36;
        }
        void Escape(object sender,KeyEventArgs e)
        {
            if(e.Key!=Key.Escape)return;
            e.Handled=true;
            if(Menu.IsOpen)Menu.IsOpen=false;
            else Close();
        }
        void MoveFace(object sender,MouseEventArgs e)
        {
            if(!Face.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed)return;
            var delta=e.GetPosition(Face)-origin;
            if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            e.Handled=true;
            Menu.IsOpen=false;
            Face.ReleaseMouseCapture();
            if(Mouse.LeftButton==MouseButtonState.Pressed)DragMove();
        }
        internal static void AddTools(Panel panel,Action<string> open)
        {
            foreach(string id in new[]{"launch","work","notes","capture","sites","maps"})
            {
                var tool=EfficiencyPage.Tools.Single(t=>t.Id==id);
                panel.Children.Add(Shortcut(id,tool.Name,tool.Icon,open));
            }
        }
        static Button Shortcut(string id,string title,string glyph,Action<string> open)
        {
            var icon=new Path {Data=Geometry.Parse(glyph),Stretch=Stretch.Uniform,StrokeThickness=1.5,Width=17,Height=17,
                StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,11,0)};
            icon.SetResourceReference(Shape.StrokeProperty,"Violet");
            var line=new StackPanel {Orientation=Orientation.Horizontal};
            line.Children.Add(icon);
            line.Children.Add(new TextBlock {Text=title,VerticalAlignment=VerticalAlignment.Center});
            var button=new Button {Style=(Style)Application.Current.FindResource("Plain"),Tag=id,Content=line,
                Padding=new Thickness(13,8,8,8),MinHeight=39,HorizontalContentAlignment=HorizontalAlignment.Left,FontWeight=FontWeights.Normal};
            button.SetResourceReference(Control.ForegroundProperty,"Ink");
            AutomationProperties.SetName(button,title);
            button.Click+=delegate {open(id);};
            return button;
        }
    }
}
