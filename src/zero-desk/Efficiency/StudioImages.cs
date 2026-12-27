using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D=System.Drawing;

namespace Zero
{
    internal static class StudioImages
    {
        const int Samples=48;
        static BitmapSource Bgra(BitmapSource image)
        {
            return image.Format==PixelFormats.Bgra32?image:new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
        }
        // Read short strips instead of making an unbounded second copy of a long
        // capture. Ignore narrow side gutters where scroll bars tend to move.
        static byte[] Stripes(BitmapSource image,int top,int rows)
        {
            int w=image.PixelWidth;
            var source=Bgra(image);
            var stripes=new byte[rows*Samples];
            var strip=new byte[w*4*32];
            for(int start=0;start<rows;start+=32)
            {
                int count=Math.Min(32,rows-start);
                source.CopyPixels(new Int32Rect(0,top+start,w,count),strip,w*4,0);
                for(int y=0;y<count;y++)
                    for(int i=0;i<Samples;i++)
                    {
                        int x=(i+2)*w/(Samples+4);
                        int p=(y*w+x)*4;
                        stripes[(start+y)*Samples+i]=(byte)((strip[p]+2*strip[p+1]+strip[p+2])/4);
                    }
            }
            return stripes;
        }
        // Return zero on low detail, repeated patterns or a tie. Do not auto-crop
        // a duplicate frame. Users can always inspect and adjust the proposed cut.
        internal static int Match(BitmapSource prior,BitmapSource next)
        {
            int rows=Math.Min(prior.PixelHeight,next.PixelHeight);
            if(prior.PixelWidth!=next.PixelWidth || prior.PixelWidth<12 || rows<20)return 0;
            var a=Stripes(prior,prior.PixelHeight-rows,rows);
            var b=Stripes(next,0,rows);
            const int probes=19,points=probes*Samples;
            int winner=0,best=Int32.MaxValue,runner=Int32.MaxValue;
            for(int overlap=16;overlap<=rows;overlap++)
            {
                int delta=(rows-overlap)*Samples,error=0,variation=0;
                for(int i=1;i<=probes;i++)
                {
                    int row=Math.Max(1,i*overlap/(probes+1))*Samples;
                    for(int p=row;p<row+Samples;p++)
                    {
                        error+=Math.Abs(a[p+delta]-b[p]);
                        variation+=Math.Abs(b[p]-b[p-Samples]);
                    }
                    if(error>points*6)break;
                }
                if(error>points*6 || variation<points)continue;
                if(error<best){runner=best;best=error;winner=overlap;}
                else if(error<runner)runner=error;
            }
            return best<=points*3 && runner-best>points && winner<rows?winner:0;
        }

        internal static Size Dimensions(BitmapSource before,BitmapSource after,bool horizontal,int overlap)
        {
            if(overlap<0 || overlap>before.PixelHeight || overlap>=after.PixelHeight ||
                (overlap!=0 && (horizontal || before.PixelWidth!=after.PixelWidth)))
                throw new ArgumentException("长截图需要等宽图片，重叠高度必须保留新图片的一部分。");
            int width=horizontal?before.PixelWidth+after.PixelWidth:Math.Max(before.PixelWidth,after.PixelWidth);
            int height=horizontal?Math.Max(before.PixelHeight,after.PixelHeight):before.PixelHeight+after.PixelHeight-overlap;
            if(width>16384 || height>16384 || (long)width*height>32000000)
                throw new ArgumentException("拼接后超出单边 16384 像素或 3200 万像素的限制，请分段保存。");
            return new Size(width,height);
        }
        static void Place(WriteableBitmap output,BitmapSource input,int x,int y,int skip)
        {
            int stride=output.BackBufferStride;
            int offset=y*stride+x*4;
            var rect=new Int32Rect(0,skip,input.PixelWidth,input.PixelHeight-skip);
            Bgra(input).CopyPixels(rect,IntPtr.Add(output.BackBuffer,offset),output.PixelHeight*stride-offset,stride);
        }
        internal static BitmapSource Join(BitmapSource before,BitmapSource after,bool horizontal,int overlap)
        {
            Size size=Dimensions(before,after,horizontal,overlap);
            var output=new WriteableBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Bgra32,null);
            output.Lock();
            try
            {
                Place(output,before,0,0,0);
                Place(output,after,horizontal?before.PixelWidth:0,horizontal?0:before.PixelHeight,overlap);
                output.AddDirtyRect(new Int32Rect(0,0,output.PixelWidth,output.PixelHeight));
            }
            finally { output.Unlock(); }
            return ScreenImages.Freeze(output);
        }
        static void Mosaic(WriteableBitmap picture,Int32Rect rect)
        {
            int side=Math.Max(10,Math.Min(32,picture.PixelWidth/80));
            int stride=rect.Width*4;
            var strip=new byte[stride*side];
            for(int top=rect.Y;top<rect.Y+rect.Height;top+=side)
            {
                int h=Math.Min(side,rect.Y+rect.Height-top);
                var area=new Int32Rect(rect.X,top,rect.Width,h);
                picture.CopyPixels(area,strip,stride,0);
                for(int left=0;left<rect.Width;left+=side)
                {
                    int w=Math.Min(side,rect.Width-left);
                    int b=0,g=0,r=0;
                    for(int y=0;y<h;y++)
                        for(int p=y*stride+4*left;p<y*stride+4*(left+w);p+=4)
                        {
                            // Composite transparency over white before averaging.
                            int a=strip[p+3];
                            b+=255-(255-strip[p])*a/255;
                            g+=255-(255-strip[p+1])*a/255;
                            r+=255-(255-strip[p+2])*a/255;
                        }
                    for(int y=0;y<h;y++)
                        for(int p=y*stride+4*left;p<y*stride+4*(left+w);p+=4)
                        {
                            strip[p]=(byte)(b/(w*h));strip[p+1]=(byte)(g/(w*h));
                            strip[p+2]=(byte)(r/(w*h));strip[p+3]=255;
                        }
                }
                picture.WritePixels(area,strip,stride,0);
            }
        }
        static void Arrow(WriteableBitmap picture,int x,int y,int tx,int ty)
        {
            float dx=tx-x,dy=ty-y,length=(float)Math.Sqrt(dx*dx+dy*dy);
            if(length<3)throw new ArgumentException("请在图片上拖长一点画出箭头。");
            float width=Math.Max(3,Math.Min(12,Math.Min(picture.PixelWidth,picture.PixelHeight)/160f));
            float tip=Math.Min(width*4,length*.55f);
            dx/=length;dy/=length;
            var basePoint=new D.PointF(tx-tip*dx,ty-tip*dy);
            var triangle=new[]{new D.PointF(tx,ty),
                new D.PointF(basePoint.X-tip*.5f*dy,basePoint.Y+tip*.5f*dx),
                new D.PointF(basePoint.X+tip*.5f*dy,basePoint.Y-tip*.5f*dx)};
            var red=D.Color.FromArgb(224,48,69);
            picture.Lock();
            try
            {
                using(var frame=new D.Bitmap(picture.PixelWidth,picture.PixelHeight,picture.BackBufferStride,
                    D.Imaging.PixelFormat.Format32bppArgb,picture.BackBuffer))
                using(var graphics=D.Graphics.FromImage(frame))
                using(var edge=new D.Pen(D.Color.White,width+2))
                using(var line=new D.Pen(red,width))
                using(var head=new D.SolidBrush(red))
                using(var outline=new D.Pen(D.Color.White,2))
                {
                    graphics.SmoothingMode=D.Drawing2D.SmoothingMode.AntiAlias;
                    line.StartCap=edge.StartCap=D.Drawing2D.LineCap.Round;
                    graphics.DrawLine(edge,x,y,basePoint.X,basePoint.Y);
                    graphics.DrawPolygon(outline,triangle);
                    graphics.DrawLine(line,x,y,basePoint.X+dx,basePoint.Y+dy);
                    graphics.FillPolygon(head,triangle);
                }
                picture.AddDirtyRect(new Int32Rect(0,0,picture.PixelWidth,picture.PixelHeight));
            }
            finally { picture.Unlock(); }
        }
        internal static BitmapSource Mark(BitmapSource source,bool mosaic,Point start,Point end)
        {
            int w=source.PixelWidth,h=source.PixelHeight;
            int x=Math.Max(0,Math.Min(w-1,(int)start.X)),y=Math.Max(0,Math.Min(h-1,(int)start.Y));
            int tx=Math.Max(0,Math.Min(w-1,(int)end.X)),ty=Math.Max(0,Math.Min(h-1,(int)end.Y));
            // A WriteableBitmap constructed from another live preview can wait
            // on the UI renderer. Copy only its frozen pixels into a fresh buffer.
            var output=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
            output.Lock();
            try
            {
                Place(output,source,0,0,0);
                output.AddDirtyRect(new Int32Rect(0,0,w,h));
            }
            finally { output.Unlock(); }
            if(mosaic)
            {
                var area=new Int32Rect(Math.Min(x,tx),Math.Min(y,ty),Math.Abs(x-tx)+1,Math.Abs(y-ty)+1);
                if(area.Width<2 || area.Height<2)throw new ArgumentException("请拖出要打马赛克的矩形。");
                Mosaic(output,area);
            }
            else Arrow(output,x,y,tx,ty);
            return ScreenImages.Freeze(output);
        }
    }
}
