using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zero
{
    // One vector drawing for the navigation badge, timer mascot and executable icon.
    internal static class Art
    {
        static SolidColorBrush ColorOf(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        public static BitmapSource Dragon(int size, bool sleeping)
        {
            DrawingVisual visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(size/120.0, size/120.0));
                Brush ink = ColorOf("#423464");
                Brush milk = ColorOf("#FFFDFF");
                Brush lilac = ColorOf("#CFB8FA");
                Pen line = new Pen(ink, 3.9);
                line.LineJoin = PenLineJoin.Round;
                line.StartLineCap = line.EndLineCap = PenLineCap.Round;
                Action<Brush, string> shape = (b, p) => dc.DrawGeometry(b, line, Geometry.Parse(p));
                shape(milk, "M 20,47 Q 18,13 57,25 Q 97,12 99,49 Q 119,101 61,109 Q 4,105 20,47 Z");
                shape(lilac, "M 23,54 Q 2,43 8,14 Q 18,34 38,35 Z M 97,54 Q 119,43 112,14 Q 103,34 82,35 Z");
                shape(ColorOf("#F1EEFF"), "M 16,61 Q 20,23 51,27 Q 44,16 59,9 Q 53,17 64,25 Q 97,25 102,62 Q 89,59 77,48 L 82,59 Q 70,57 58,43 Q 48,59 25,59 L 32,49 Q 23,59 16,61Z");
                shape(ColorOf("#F9F1DE"), "M 30,33 Q 8,7 27,5 Q 25,14 40,27 Z M 89,33 Q 110,7 92,5 Q 93,14 79,27 Z");
                if (sleeping)
                    shape(null, "M 32,72 Q 41,81 48,72 M 72,72 Q 80,81 88,72");
                else
                {
                    foreach (int x in new int[]{40,80})
                    {
                        dc.DrawEllipse(ink,null,new Point(x,71),5,8);
                        dc.DrawEllipse(milk,null,new Point(x-1,68),1.8,2);
                    }
                }
                dc.DrawEllipse(ColorOf("#FFCFE2"),null,new Point(31,83),8,4);
                dc.DrawEllipse(ColorOf("#FFCFE2"),null,new Point(89,83),8,4);
                shape(null, "M 53,84 Q 60,91 67,84");
                shape(lilac, "M 15,58 Q 5,58 5,72 Q 5,93 21,89 L 22,64 Q 22,57 15,58 Z M 105,58 Q 116,58 115,72 Q 115,93 99,89 L 98,64 Q 98,57 105,58 Z");
                shape(milk, "M 88,47 Q 84,37 94,39 Q 100,29 104,40 Q 117,42 107,51 Q 109,62 98,57 Q 87,64 88,53 Q 81,50 88,47Z");
                dc.DrawEllipse(lilac,null,new Point(98,49),4,4);
                dc.Pop();
            }
            var bitmap = new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
