using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace Zero
{
    internal sealed class PinnedPicture : Window
    {
        readonly BitmapSource source;
        readonly TextBlock size;
        readonly Image image;
        double paddedScale;
        internal PinnedPicture(BitmapSource picture)
        {
            source=picture;
            Style=(Style)Application.Current.FindResource(typeof(Window));
            Title="贴图 · ZeroTools";Icon=Art.Dragon();
            Topmost=true;ShowInTaskbar=false;
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.CanResize;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            MinWidth=218;MinHeight=95;
            WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(5),
                GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
            var panel=new DockPanel{LastChildFill=true};
            var bar=new DockPanel{Height=35,Margin=new Thickness(7,2,5,0)};
            var close=ActionButton("×","关闭贴图   Esc",Close);
            var copy=ActionButton("复制","复制原图   Ctrl + C",Copy);
            var reset=ActionButton("1:1","恢复原始像素大小",()=>Zoom(1));
            close.Width=31;close.FontSize=17;
            foreach(var b in new[]{close,copy,reset})
            {
                DockPanel.SetDock(b,Dock.Right);bar.Children.Add(b);
            }
            size=new TextBlock{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(4,0,0,0),FontSize=12,
                TextTrimming=TextTrimming.CharacterEllipsis,ToolTip="拖动贴图，滚轮缩放，双击还原"};
            size.SetResourceReference(TextBlock.ForegroundProperty,"Quiet");bar.Children.Add(size);
            DockPanel.SetDock(bar,Dock.Top);panel.Children.Add(bar);
            image=new Image{Source=source,Stretch=Stretch.Uniform,Margin=new Thickness(3)};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            panel.Children.Add(image);
            var border=new Border{Child=panel,BorderThickness=new Thickness(1)};
            border.SetResourceReference(Border.BorderBrushProperty,"FocusLine");
            border.SetResourceReference(Border.BackgroundProperty,"Panel");
            Content=border;
            MouseLeftButtonDown+=(s,e)=>{
                if(e.ClickCount==2)Zoom(1);
                else if(e.LeftButton==MouseButtonState.Pressed)DragMove();
            };
            MouseWheel+=(s,e)=>{
                // A two-pixel image can round back to two pixels after a
                // single notch. Accumulate the scale before layout rounding.
                double from=paddedScale>0?paddedScale:Ratio();
                // Windows can coalesce wheel notches or send partial deltas.
                Zoom(from*Math.Pow(1.18,e.Delta/120.0));e.Handled=true;
            };
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape){e.Handled=true;Close();}
                else if(e.Key==Key.C && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;Copy();}
            };
            image.SizeChanged+=delegate {size.Text=Math.Round(Ratio()*100)+"%";};
            SizeChanged+=delegate {
                // A manual resize should let the photo follow the window again.
                if(paddedScale>0 && (ActualWidth>MinWidth+.5 || ActualHeight>MinHeight+.5))
                {
                    paddedScale=0;
                    image.MaxWidth=image.MaxHeight=double.PositiveInfinity;
                }
            };
            Zoom(1);
        }
        static Button ActionButton(string caption,string hint,Action handler)
        {
            var button=new Button{Content=caption,Style=(Style)Application.Current.FindResource("Plain"),MinHeight=27,
                Padding=new Thickness(7,3,7,3),ToolTip=hint,Margin=new Thickness(2,0,0,0)};
            button.Click+=delegate {handler();};
            System.Windows.Automation.AutomationProperties.SetName(button,hint);
            return button;
        }
        double Ratio()
        {
            var dpi=VisualTreeHelper.GetDpi(this);
            return Math.Min(image.ActualWidth*dpi.DpiScaleX/source.PixelWidth,image.ActualHeight*dpi.DpiScaleY/source.PixelHeight);
        }
        internal void Zoom(double amount)
        {
            var work=SystemParameters.WorkArea;
            var dpi=VisualTreeHelper.GetDpi(this);
            var w=source.PixelWidth/dpi.DpiScaleX;var h=source.PixelHeight/dpi.DpiScaleY;
            double minimum=Math.Max(.05,1.0/Math.Max(source.PixelWidth,source.PixelHeight));
            double scale=Math.Min(Math.Max(minimum,amount),Math.Min((work.Width-22)/w,(work.Height-64)/h));
            Width=Math.Max(MinWidth,w*scale+8);Height=Math.Max(MinHeight,h*scale+45);
            // The toolbar has a minimum size. Keep any extra room around a
            // small capture instead of silently scaling it up to fill the gap.
            bool padded=Width==MinWidth && Height==MinHeight;
            paddedScale=padded?scale:0;
            image.MaxWidth=padded?Math.Max(1/dpi.DpiScaleX,w*scale):double.PositiveInfinity;
            image.MaxHeight=padded?Math.Max(1/dpi.DpiScaleY,h*scale):double.PositiveInfinity;
        }
        void Copy()
        {
            try {Clipboard.SetImage(source);size.Text="已复制";}
            catch(ExternalException){size.Text="剪贴板正忙";}
        }
    }
}
