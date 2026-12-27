using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Zero
{
    // No WPF owner: a pinned note and an alert must survive main-window minimization.
    // The pane explicitly disposes all of its windows when the desk closes.
    internal sealed class NoteFloat : Window
    {
        readonly TextBlock text=new TextBlock {TextWrapping=TextWrapping.Wrap,FontSize=15,LineHeight=24};
        readonly TextBlock title=new TextBlock {FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(6,0,0,0)};
        internal NoteFloat(bool testing,int index,bool alarm,Action open)
        {
            Title=alarm?"ZeroTools · 提醒":"ZeroTools · 桌面便签";
            Style=(Style)Application.Current.FindResource(typeof(Window));
            WindowStyle=WindowStyle.None;
            AllowsTransparency=true;
            Background=Brushes.Transparent;
            ResizeMode=ResizeMode.NoResize;
            ShowActivated=false;ShowInTaskbar=false;Topmost=true;
            Width=318;Height=alarm?202:242;
            WindowStartupLocation=WindowStartupLocation.Manual;
            var area=SystemParameters.WorkArea;
            Left=area.Right-Width-20-(index%5)*30;
            Top=alarm?area.Bottom-Height-20:area.Top+34+(index%6)*40;
            if(testing){Left=Top=-26000;Opacity=0;}
            var shell=new Border {BorderThickness=new Thickness(1.4),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,7,10,9)};
            shell.SetResourceReference(Border.BorderBrushProperty,"FocusLine");
            shell.SetResourceReference(Border.BackgroundProperty,"Panel");
            var content=new DockPanel();
            var header=new DockPanel{Background=Brushes.Transparent,Cursor=Cursors.SizeAll};
            DockPanel.SetDock(header,Dock.Top);
            var close=new Button{Style=(Style)FindResource("Plain"),Content="×",FontSize=18,Padding=new Thickness(9,1,9,1),ToolTip="关闭浮窗"};
            AutomationProperties.SetName(close,"关闭浮窗");
            DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
            close.Click+=delegate { Close(); };
            header.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(e.LeftButton==MouseButtonState.Pressed && !close.IsMouseOver)DragMove();
            };
            title.SetResourceReference(TextBlock.ForegroundProperty,"Violet");
            header.Children.Add(title);content.Children.Add(header);
            var action=new Button{Content=alarm?"查看待办":"编辑便签",Style=(Style)FindResource("Plain"),HorizontalAlignment=HorizontalAlignment.Right};
            DockPanel.SetDock(action,Dock.Bottom);
            action.Click+=delegate {open();};
            content.Children.Add(action);
            content.Children.Add(new ScrollViewer{Content=text,Margin=new Thickness(6,5,3,2),
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            shell.Child=content;Content=shell;
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape)Close();};
        }
        internal void Display(string label,string body){title.Text=label;text.Text=body;}
    }
}
