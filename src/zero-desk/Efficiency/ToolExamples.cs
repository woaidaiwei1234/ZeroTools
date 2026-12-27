using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Zero
{
    // Only static examples and the embedded avatar. The catalog never touches
    // a workspace, the desktop, the clipboard, a file path or an OCR process.
    internal sealed partial class ToolExamples
    {
        static BitmapSource avatar;
        readonly Canvas drawing=new Canvas {Width=340,Height=220,ClipToBounds=true};
        internal static string Tip(string id)
        {
            switch(id)
            {
                case "capture":return "拖动鼠标选定范围。截图可以直接置顶、取色或提取英文，无需先保存文件。";
                case "pin":return "把需要参照的图片放在其他窗口上方。滚轮缩放，双击还原，按 Esc 关闭。";
                case "color":return "用放大镜选中屏幕上的一个像素，方向键可以微调。也可以从已打开的图片中取色。";
                case "ocr":return "框选屏幕上的英文，或打开一张图片再识别。文字可以直接校对和复制，全程离线。";
                case "folders":return "按相对路径检查两个文件夹。同样大小的文件也会核对内容，可以接着查看文本差异。";
                case "hash":return "拖入文件，再填入发布方提供的校验值。支持 SHA-256、SHA-512、SHA-1 和 MD5。";
                case "diff":return "把两个版本放在一起，逐处定位改动。可忽略行首尾空白和大小写。";
                case "sort":return "按整行去重，默认保留第一次出现的位置。也可以按升序或降序整理。";
                case "space":return "分别控制行首尾空白、连续空格和空行。保留段落时，取消勾选“删除空行”。";
                case "links":return "从一段文字里提取网页地址，每行一个。可合并重复链接，不会访问这些网址。";
                case "stats":return "同时查看汉字、英文单词、字符、非空白字符、行数和 UTF-8 字节数。";
                case "sites":return "按地区和用途查找国内外官网。在「我的收藏」里可以导入或导出书签、整理分组和查重。";
                case "maps":return "把常用地点设为起点或终点，在浏览器里用百度或高德查路线。地址保存在本机，不自动定位。";
                case "launch":return "查找工具、官网和自己添加的应用或文件夹。可以临时开启 Ctrl + Alt + 空格，随时呼出启动器。";
                case "work":return "把常用文件夹、应用和网页编成一组。开始工作时一次打开，关闭工具箱后这些项目仍可使用。";
                case "windows":return "刷新列表，选中一个窗口。把它贴到屏幕左侧或右侧，调节透明度，或恢复之前的位置。";
                case "game":return "登记游戏和存档目录。退出游戏后点击备份，生成带时间的 ZIP。也可开启系统负载浮窗。";
                case "orb":return "把零的小头像放在桌面上，拖到顺手的位置。点击展开常用工具，退出工具箱后自动关闭。";
                case "notes":return "记下待办，钉在桌面，或设置倒计时和指定时间。便签保存在本机，提醒只在运行时显示。";
                case "clip":return "开启后再复制文字、图片或文件。可查找、置顶和再次复制。记录可能含敏感信息，退出即清空。";
                case "qr":return "用文字或网址生成二维码，或从图片、选区识别。结果会先显示出来，链接由你决定是否打开。";
                case "studio":return "逐段滚动并截取同一区域，按重叠内容拼成长图。支持手工校正、拼图、箭头和马赛克。";
                case "pdf":return "合并多个 PDF，按页拆分或提取指定页，也可以把图片排成一份 PDF。只在本机处理。";
                case "parcel":return "分几次把文件拖进来，再一起复制、移动或打成 ZIP。从列表移除不会删除原件。";
                case "organize":return "选择一个下载目录，先检查分类和新路径，再确认移动。本次运行内可以撤销已完成的整理。";
                case "transfer":return "在可信的同一网络下开启临时会话，用手机扫码收发文件。使用明文 HTTP，接收时先确认再保存。";
                default:throw new ArgumentException("未知工具");
            }
        }
        internal static FrameworkElement Picture(string id)
        {
            var p=new ToolExamples();
            switch(id)
            {
                case "capture":case "pin":p.Avatar(id=="pin");break;
                case "color":p.Colors();break;
                case "ocr":p.Read();break;
                case "folders":p.Folders();break;
                case "hash":p.Verify();break;
                case "diff":p.Diff();break;
                case "sites":p.Sites();break;
                case "maps":p.Maps();break;
                case "sort":case "space":case "links":case "stats":p.Words(id);break;
                default:p.Desktop(id);break;
            }
            return p.drawing;
        }
        T Put<T>(T element,double x,double y) where T:FrameworkElement
        {
            Canvas.SetLeft(element,x);Canvas.SetTop(element,y);
            drawing.Children.Add(element);
            return element;
        }
        Border Box(double x,double y,double w,double h,string fill,string stroke=null,double corner=7)
        {
            var box=new Border {Width=w,Height=h,CornerRadius=new CornerRadius(corner)};
            if(fill!=null)box.SetResourceReference(Border.BackgroundProperty,fill);
            if(stroke!=null)
            {
                box.BorderThickness=new Thickness(1);
                box.SetResourceReference(Border.BorderBrushProperty,stroke);
            }
            return Put(box,x,y);
        }
        TextBlock Say(double x,double y,string message,double size,string color="Ink",bool strong=false)
        {
            var text=new TextBlock{Text=message,FontSize=size,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal};
            text.SetResourceReference(TextBlock.ForegroundProperty,color);
            return Put(text,x,y);
        }
        Path Draw(string data,string tone,double thickness=1.5,string fill=null)
        {
            var shape=new Path{Data=Geometry.Parse(data),StrokeThickness=thickness,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
            shape.SetResourceReference(Path.StrokeProperty,tone);
            if(fill!=null)shape.SetResourceReference(Path.FillProperty,fill);
            return Put(shape,0,0);
        }
        void Pointer()
        {
            Draw("M250,176 L257,210 265,200 275,215 282,210 272,195 285,193 Z","Panel",2,"SampleInk");
        }
        void Avatar(bool pin)
        {
            if(avatar==null)avatar=Art.Dragon();
            Box(27,19,286,181,"Paper","SampleLine",9);
            Draw("M27,44 H313","SampleLine",1);
            Draw("M42,32 H74 M283,31 H298","SampleLine",3);
            if(pin)
            {
                Draw("M50,74 H144 M50,94 H224 M50,114 H205 M50,134 H159 M50,154 H185","SampleLine",6);
                Box(141,43,164,153,"Panel","SampleLine",7);
                Put(new Image{Source=avatar,Width=124,Height=124},161,61);
                Draw("M270,35 L284,49 M272,37 L263,46 257,47 272,62 273,56 282,47 M264,55 L255,64","Violet",3,"Lilac");
                return;
            }
            Box(88,52,164,134,"Panel",null,0);
            Put(new Image{Source=avatar,Width=131,Height=131},104,53);
            Draw("M88,52 H252 V186 H88 Z","Violet",1.3).StrokeDashArray=new DoubleCollection{4,3};
            Draw("M88,65 V52 H101 M239,52 H252 V65 M88,173 V186 H101 M239,186 H252 V173","Violet",3);
            Pointer();
        }
        void Colors()
        {
            string[] swatches={"#CDBFEF","#AB95DA","#8264D6","#6454ED","#B7CCFA","#ABC7EE"};
            Box(22,29,296,160,"Panel","SampleLine");
            for(int i=0;i<swatches.Length;i++)Box(39+44*i,48,42,62,null,null,2).Background=Ui.Paint(swatches[i]);
            Box(168,45,48,68,null,"Ink",4);
            Box(40,130,35,35,null,null,17.5).Background=Ui.Paint(swatches[3]);
            Say(91,131,"#6454ED",20,"Ink",true);
            Say(196,136,"100, 84, 237",14,"Quiet");
        }
        void Read()
        {
            Box(22,34,296,76,"Paper","SampleLine");
            Draw("M40,68 V51 H57 M283,51 H300 V68 M40,78 V94 H57 M283,94 H300 V78","Violet",2);
            Say(71,55,"Hello ZeroTools",26,"SampleInk",true);
            Draw("M169,117 V141 M162,134 L169,141 176,134","SampleLine",2);
            Box(35,150,270,42,"Panel","SampleLine",5);
            Say(52,158,"Hello ZeroTools",17);
            Draw("M182,159 V182","Violet",1.5);
        }
        void Folders()
        {
            Draw("M31,57 V34 H80 L93,47 H146 V60 M193,57 V34 H242 L255,47 H308 V60","SampleLine",1.5,"Paper");
            Box(29,54,120,127,"Panel","SampleLine");
            Box(191,54,120,127,"Panel","SampleLine");
            Say(45,71,"item.txt",15,"Violet",true);Say(207,71,"item.txt",15,"Violet",true);
            Say(45,107,"same.txt",15);Say(207,107,"same.txt",15);
            Say(45,143,"before.txt",15,"Quiet");Say(207,143,"after.txt",15,"Quiet");
            Draw("M162,78 H178 M162,85 H178 M165,90 L175,73","Violet",2);
            Draw("M162,114 H178 M162,121 H178","Success",2);
        }
        void Verify()
        {
            Box(25,25,290,170,"Panel","SampleLine");
            Say(45,42,"item.txt",16,"Ink",true);
            Say(233,43,"SHA-256",14,"Quiet");
            Draw("M43,78 H297","Hairline",1);
            foreach(int y in new[]{93,133})
            {
                Say(46,y,"ba7816bf…f20015ad",18,"SampleInk").FontFamily=new FontFamily("Consolas");
            }
            Draw("M264,120 L272,129 288,108","Success",3);
        }
        void Diff()
        {
            Box(26,19,288,182,"Panel","SampleLine");
            Say(50,35,"Monday",16);
            Box(40,67,260,35,"WarnBg",null,3);
            Say(51,73,"−     10:00 review",16,"Danger",true);
            Box(40,104,260,35,"MintFill",null,3);
            Say(51,110,"+     11:00 review",16,"Success",true);
            Say(50,152,"Thursday",16);
        }
        void Sites()
        {
            Box(23,22,294,176,"Panel","SampleLine");
            Say(44,38,"内置官网",15,"Violet",true);
            Say(135,38,"我的收藏",15,"Quiet");
            Draw("M23,71 H317 M44,129 H297","Hairline",1);
            Draw("M43,70 H105","Violet",3);
            Say(46,87,"Google",17,"SampleInk",true);
            Say(132,90,"google.com",14,"Quiet");
            Say(46,149,"百度",17,"SampleInk",true);
            Say(132,151,"baidu.com",14,"Quiet");
            Draw("M275,91 H288 V104 M273,106 L288,91 M275,151 H288 V164 M273,166 L288,151","Violet",2);
        }
        void Maps()
        {
            Box(20,20,300,180,"Paper","SampleLine",11);
            Draw("M20,65 H320 M20,136 H320 M106,20 V200 M204,20 V200 M157,20 V136 M263,65 V200 M20,99 H157 M106,170 H320","SampleLine",1);
            Box(213,74,42,53,"MintFill",null,4);
            Box(29,107,68,20,"MintFill",null,4);
            Draw("M58,145 V166 Q58,170 64,170 H148 Q157,170 157,161 V74 Q157,65 166,65 H262","Violet",4);
            Box(50,137,16,16,"Panel","Violet",8);
            Draw("M262,66 Q246,50 246,43 A16,16 0 1 1 278,43 Q278,50 262,66 Z","Violet",1,"Violet");
            Box(256,37,12,12,"Panel",null,6);
            Box(31,32,99,45,"Panel","SampleLine");
            Say(46,43,"北京南站",16,"SampleInk",true);
            Box(197,140,102,45,"Panel","SampleLine");
            Say(215,151,"天坛公园",16,"SampleInk",true);
        }
        void Words(string id)
        {
            if(id=="stats")
            {
                Box(28,21,284,178,"Panel","SampleLine");
                const string sample="零的工具箱";
                var count=TextTools.Count(sample);
                Say(49,43,sample,22,"SampleInk",true);
                Draw("M49,91 H292","Hairline",1);
                Say(49,109,"汉字",15,"Quiet");
                Say(260,107,count.Han.ToString(),18,"Violet",true);
                Say(49,149,"UTF-8 字节",15,"Quiet");
                Say(250,147,count.Bytes.ToString(),18,"Violet",true);
                return;
            }
            if(id=="links")
            {
                Box(22,30,296,72,"Paper","SampleLine");
                Say(40,55,"主页   https://example.org",17,"SampleInk");
                Draw("M170,115 V142 M163,135 L170,142 177,135","SampleLine",1.8);
                Say(82,157,"https://example.org",18,"Violet",true);
                return;
            }
            bool sort=id=="sort";
            var before=sort?new[]{"青提","草莓","青提","蓝莓"}:new[]{"  Zero    Tools","    ","  框选  截图","  离线  识别 "};
            string text=String.Join("\r\n",before);
            var after=TextTools.Lines(sort?TextTools.Sort(text,true,false,true,0):TextTools.Clean(text,true,true,true));
            Box(11,31,134,158,"Paper","SampleLine");
            Box(195,31,134,158,"Panel","SampleLine");
            for(int i=0;i<before.Length;i++)Say(27,48+34*i,before[i],16,sort && i==2?"Violet":"Quiet");
            for(int i=0;i<after.Length;i++)Say(211,48+34*i,after[i],16,"SampleInk",true);
            Draw("M156,109 H183 M174,100 L183,109 174,118","Violet",1.8);
            if(sort)Draw("M25,128 H63","Violet",1.4);
        }
    }
}
