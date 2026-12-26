using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zero
{
    // The only source for the glass is the small, generated in-app background.
    // No screen capture, desktop wallpaper access, blur on text or idle animation.
    internal static class Glass
    {
        public static bool Dark { get; private set; }
        public static bool Solid { get; private set; }

        public static void Apply(bool dark, bool solid)
        {
            Dark = dark;
            Solid = solid;
            Pair("Quiet",     "#606064", "#BDBDBF");
            Pair("Secondary", "#454548", "#DDDDDF");
            Pair("Accent",    "#6751AE", "#7056BF");
            Pair("Violet",    "#6446AC", "#C8B5FF");
            Pair("Lilac",     "#EDE8FA", "#403554");
            Pair("Hairline",  "#E2E2E3", "#3B3B3C");
            Pair("Anchor",    "#C5C5C8", "#616164");
            Pair("Line",      "#1A000000", "#2DFFFFFF");
            Pair("Canvas",    "#F3F3F4", "#202020");
            Pair("Panel",     "#FFFFFF", "#2B2B2B");
            Pair("PanelAlt",  "#FAFAFA", "#303030");
            Pair("Control",   "#EAEAEC", "#383839");
            Pair("Hovered",   "#F4F4F5", "#343435");
            Pair("FocusLine", "#8065C8", "#B9A4F9");
            Pair("Field",     "#FEFEFE", "#272727");
            Pair("Select",    "#EAE5F7", "#443854");
            Pair("Danger",    "#AE293F", "#FF98A5");
            Pair("WarnBg",    "#FCEAEF", "#582B43");
            Pair("Success",   "#077658", "#55D9B8");
            Pair("Sky",       "#1263B5", "#8ACEFF");
            Pair("SkyFill",   "#E1F1FF", "#203E62");
            Pair("MintFill",  "#DDF7EF", "#173F42");
            Pair("Mint",      "#008977", "#49D6BD");
            Pair("Plot",      "#6454ED", "#9B95FF");
            Pair("Track",     "#E7E7EE", "#393944");
            Pair("Clock",     "#F8F9FF", "#202942");
            Pair("Ring",      "#D7D9F6", "#3E4769");
            var face=new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(dark?"#26304E":"#F8F9FF"),
                (Color)ColorConverter.ConvertFromString(dark?"#383460":"#E1DDFE"),58);
            face.Freeze();
            Application.Current.Resources["FocusGradient"]=face;
            Pair("Divider",   "#20000000", "#26FFFFFF");
            Pair("NavText",   "#242424", "#F0F0F0");
            Pair("NavOver",    solid ? "#EBEBEC" : "#0A000000", solid ? "#2B2B2B" : "#0DFFFFFF");
            Pair("NavActive",  solid ? "#E5E5E6" : "#10000000", solid ? "#333333" : "#16FFFFFF");
            Pair("NavSearch",  solid ? "#FFFFFF" : "#C8FFFFFF", solid ? "#303030" : "#11FFFFFF");
            Pair("RailFill",   solid ? "#F3F3F4" : "#60F3F3F4", solid ? "#202020" : "#77202020");
            Pair("Workspace",  solid ? "#F3F3F4" : "#B3F3F3F4", solid ? "#202020" : "#BD202020");
            Pair("SettingsSurface",solid ? "#FFFFFF" : "#D3FFFFFF", solid ? "#2B2B2B" : "#ED2B2B2B");
            Pair("SettingsBorder", "#10000000", "#70000000");
            Pair("RowRule",   "#18000000", "#19FFFFFF");
            Pair("RowOver",   "#09000000", "#0DFFFFFF");
            Pair("RowActive", "#0D6648A4", "#1AC6B1FF");
            Pair("InputEdge", "#8E8E91", "#929293");
            Pair("Paper",      "#F0EEF7", "#2C2939");
            Pair("SampleInk",  "#554970", "#DCD3F8");
            Pair("SampleLine", "#C4B8DE", "#645885");
            Pair("Scrim",     "#54000000", "#86000000");
            // Set Ink last. The grid foreground triggers the status-cell converter,
            // which must see the new accent, warning and success brushes.
            Pair("Ink",       "#1C1C1D", "#F5F5F5");
        }
        static void Pair(string key,string light,string night)
        {
            Application.Current.Resources[key] = Ui.Paint(Dark ? night : light);
        }
        public static Brush Brush(string key) { return (Brush)Application.Current.FindResource(key); }

        // Slightly cool the neutral base near the navigation rail. The color
        // comes from this process alone, even when transparency is enabled.
        internal static ImageBrush Wallpaper(double width,double height,bool rail,bool dark)
        {
            double scale=Math.Min(1,Math.Min(480/width,360/height));
            int w=Math.Max(1,(int)Math.Round(width*scale)),h=Math.Max(1,(int)Math.Round(height*scale));
            var pixels=new int[w*h];
            for(int j=0;j<h;j++)
            {
                double y=(j+.5)/h;
                for(int i=0;i<w;i++)
                {
                    double x=(i+.5)/w;
                    double edge=rail?x*width/222:x;
                    double tone=Math.Exp(-edge*edge*.85)*(1-.45*y);
                    int r=dark ? 32+(int)(3*tone) : 243-(int)(9*tone);
                    int g=dark ? 32+(int)(4*tone) : 243-(int)(6*tone);
                    int b=dark ? 32+(int)(8*tone) : 244+(int)(3*tone);
                    pixels[j*w+i]=unchecked((int)0xff000000) | r<<16 | g<<8 | b;
                }
            }
            var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
            bitmap.Freeze();
            var brush=new ImageBrush(bitmap) { Stretch=Stretch.Fill };
            brush.Freeze();
            return brush;
        }
    }

    // The grid's foreground is an additional binding so a theme change also
    // refreshes cells that have already been virtualized and recycled.
    internal sealed class ToneConverter : IMultiValueConverter
    {
        public object Convert(object[] values,Type type,object parameter,CultureInfo culture)
        {
            string tone=values[0] as string;
            if(tone==null) return Glass.Brush("Ink");
            if(Glass.Dark)
            {
                switch(tone)
                {
                    case "#AB394E": case "#AE3749": return Glass.Brush("Danger");
                    case "#326B62": case "#117762": case "#117663": return Glass.Brush("Success");
                    case "#272B45": return Glass.Brush("Ink");
                    case "#6A718D": case "#525A90": return Glass.Brush("Quiet");
                    case "#6441BA": return Glass.Brush("Violet");
                    case "#3F62BB": return Ui.Paint("#85B9FF");
                    case "#975416": return Ui.Paint("#FFC681");
                    case "#8F4DA5": return Ui.Paint("#EDB4FF");
                }
            }
            return Ui.Paint(tone);
        }
        public object[] ConvertBack(object value,Type[] types,object parameter,CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
