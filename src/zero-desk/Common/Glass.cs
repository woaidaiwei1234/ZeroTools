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
            Pair("Quiet",     "#465672", "#B7C5DF");
            Pair("Secondary", "#334260", "#DEE7F9");
            Pair("Accent",    "#5151D5", "#5454D8");
            Pair("Violet",    "#493AC4", "#B3B1FF");
            Pair("Lilac",     "#E9E9FF", "#3A3A66");
            Pair("Hairline",  "#DFE6F1", "#364565");
            Pair("Anchor",    "#B7C4DC", "#556789");
            Pair("Line",      "#1B425884", "#32C1D5FF");
            Pair("Canvas",    "#EDF2FB", "#0F1625");
            Pair("Panel",     "#FFFFFF", "#1B263C");
            Pair("PanelAlt",  "#F7F9FD", "#1E2A42");
            Pair("Control",   "#EDF1FA", "#2A3753");
            Pair("Hovered",   "#EFF3FF", "#2D3C5E");
            Pair("FocusLine", "#7372F2", "#AEABFF");
            Pair("Field",     "#F7F9FE", "#131D32");
            Pair("Select",    "#E1E6FF", "#393E70");
            Pair("Danger",    "#AE293F", "#FF98A5");
            Pair("WarnBg",    "#FCEAEF", "#582B43");
            Pair("Success",   "#077658", "#55D9B8");
            Pair("Mint",      "#008977", "#49D6BD");
            Pair("Plot",      "#6454ED", "#9B95FF");
            Pair("Track",     "#E7ECF7", "#34415D");
            Pair("Clock",     "#F8F9FF", "#202942");
            Pair("Ring",      "#D7D9F6", "#3E4769");
            var face=new LinearGradientBrush(
                (Color)ColorConverter.ConvertFromString(dark?"#26304E":"#F8F9FF"),
                (Color)ColorConverter.ConvertFromString(dark?"#383460":"#E1DDFE"),58);
            face.Freeze();
            Application.Current.Resources["FocusGradient"]=face;
            Pair("Divider",   "#32405680", "#4CC4D5FF");
            Pair("NavText",   "#243655", "#E2ECFF");
            Pair("NavOver",   solid ? "#E8EDFA" : "#71FFFFFF", solid ? "#354565" : "#24E7F2FF");
            Pair("NavActive", solid ? "#FFFFFF" : "#E8FFFFFF", solid ? "#404E77" : "#745570A8");
            Pair("RailFill",  solid ? "#F2F5FC" : "#86FFFFFF", solid ? "#1A2337" : "#A516203D");
            Pair("BarFill",   solid ? "#FFFFFF" : "#ACFFFFFF", solid ? "#212D46" : "#AA23304D");
            Pair("Sheen",     solid ? "#DCE4F4" : "#EAFFFFFF", solid ? "#425271" : "#8BBECEFF");
            Pair("Rim",       solid ? "#DCE4F4" : "#55FFFFFF", solid ? "#425271" : "#276F95D7");
            Pair("Shade",     solid ? "#E2E8F5" : "#62172A52", solid ? "#172132" : "#8C020917");
            Pair("Scrim",     "#4B18244A", "#8500020D");
            // Set Ink last. The grid foreground triggers the status-cell converter,
            // which must see the new accent, warning and success brushes.
            Pair("Ink",       "#172035", "#F1F5FF");
        }
        static void Pair(string key,string light,string night)
        {
            Application.Current.Resources[key] = Ui.Paint(Dark ? night : light);
        }
        public static Brush Brush(string key) { return (Brush)Application.Current.FindResource(key); }

        // The image is computed only on a change of size or appearance. Bend its
        // coordinates near the rounded bevels of the navigation rail and toolbar.
        static double Edge(double dx,double dy,double rx,double ry,double radius)
        {
            double a=Math.Abs(dx)-rx+radius, b=Math.Abs(dy)-ry+radius;
            if (a>0 && b>0) return radius-Math.Sqrt(a*a+b*b);
            return radius-Math.Max(a,b);
        }
        static double Ramp(double x)
        {
            return x<=0 ? 0 : x>=1 ? 1 : x*x*(3-2*x);
        }
        static double Band(double x) { return 1.0/(1+x*x); }
        static int Clamp(double value) { return value<0 ? 0 : value>255 ? 255 : (int)value; }

        internal static ImageBrush Wallpaper(double width,double height,bool rail,bool dark)
        {
            double scale=Math.Min(.9,Math.Min(1120/width,800/height));
            int w=Math.Max(1,(int)Math.Round(width*scale)), h=Math.Max(1,(int)Math.Round(height*scale));
            var pixels=new int[w*h];
            double left=rail?238:18;
            double cx=(width-18+left)/2, hx=(width-18-left)/2;
            for(int j=0;j<h;j++)
            {
                double py=(j+.5)*height/h, y=py/height;
                for(int i=0;i<w;i++)
                {
                    double px=(i+.5)*width/w, x=px/width;
                    double edge=-20, delta=0;
                    if(rail && px<231) edge=Edge(px-120,py-height/2,104,height/2-16,26);
                    else if(py<115) edge=Edge(px-cx,py-52,hx,36,24);
                    if(edge>0 && edge<21) delta=Ramp(1-edge/21);
                    double u=x+.021*delta*(x-.54), v=y-.028*delta;
                    double mist=Band((u-.07)*4.4)*Band((v-.16)*3.0);
                    double glint=Band((u-.83)*4.4)*Band((v+.05)*5.5);
                    double t=v-.75+1.23*u-1.65*u*u+.62*u*u*u;
                    double a=Band(4.7*u)*Band((t+.15)*4.5);
                    double b=Band(4.5*u)*Ramp(t*35+.18)*Band((t-.06)*5);
                    double c=Band(4.0*u)*Ramp((v-.97+1.63*u)*29)*Band((v-.94+1.6*u)*5.3);
                    double d=Band((u-.78)*3.6)*Band((v+.21-.46*u+.35*u*u)*7.3);
                    double ribbon=Band(3.7*u)*Band(95*t)+Band(5*u)*Band(42*(v-.97+1.63*u));
                    double line=Band(34*(v+.32-.42*u))*Band((u-.87)*6);
                    double rim=edge>=0 && edge<4 ? (4-edge)*.23 : 0;
                    double shine=ribbon+line+rim*.4;
                    double r,g,bl;
                    if(!dark)
                    {
                        r=238-65*mist-50*glint-54*a-63*b-16*c-24*d+42*shine;
                        g=243-15*mist-21*glint-51*a-29*b-42*c-38*d+34*shine;
                        bl=251+8*mist+12*glint+3*a+18*b+9*c-2*d+15*shine;
                    }
                    else
                    {
                        r=14+23*mist+11*glint+52*a-10*b+62*c+16*d+32*shine;
                        g=21+59*mist+25*glint+26*a+41*b+5*c+8*d+46*shine;
                        bl=37+77*mist+53*glint+82*a+63*b+52*c+42*d+63*shine;
                    }
                    pixels[j*w+i]=unchecked((int)0xff000000) | Clamp(r)<<16 | Clamp(g)<<8 | Clamp(bl);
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
