using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Zero
{
    internal sealed partial class ToolExamples
    {
        void SmallIcon(string id,double x,double y,double size=21)
        {
            var tool=EfficiencyPage.Tools.Single(t=>t.Id==id);
            var mark=Draw(tool.Icon,"Violet",1.7);
            mark.Width=mark.Height=size;
            mark.Stretch=Stretch.Uniform;
            Canvas.SetLeft(mark,x);
            Canvas.SetTop(mark,y);
        }
        void ListSample(string title,string[] labels,string[] icons,bool checkedFirst=false)
        {
            Box(24,19,292,182,"Panel","SampleLine",10);
            Say(43,33,title,17,"SampleInk",true);
            Draw("M24,67 H316","SampleLine",1);
            for(int i=0;i<labels.Length;i++)
            {
                int y=78+40*i;
                if(icons!=null)SmallIcon(icons[i],44,y);
                else Box(45,y+1,18,18,i==0 && checkedFirst?"Violet":"Paper","Violet",4);
                Say(79,y-1,labels[i],16,i==0 && checkedFirst?"Quiet":"SampleInk");
            }
            if(checkedFirst)
            {
                Draw("M49,88 L53,92 60,84","Panel",2);
                Draw("M79,89 H178","Quiet",1.5);
            }
        }
        void QrSample(double x,double y,double scale)
        {
            // Illustrative pattern only. No address or session data.
            var art=new Canvas{Width=90,Height=90,RenderTransform=new ScaleTransform(scale,scale)};
            string[] rows={"111110100011111","100010111010001","101010001010101","100010101010001","111110101011111",
                "000000001000000","110110111011011","001001101100100","011110010001111","000000101110100",
                "111110100010001","100010011011110","101010111010100","100010010111101","111110101100010"};
            for(int row=0;row<rows.Length;row++)
                for(int col=0;col<rows[row].Length;col++)
                {
                    if(rows[row][col]!='1')continue;
                    var cell=new Rectangle{Width=6,Height=6};
                    cell.SetResourceReference(Shape.FillProperty,"SampleInk");
                    Canvas.SetLeft(cell,col*6);Canvas.SetTop(cell,row*6);
                    art.Children.Add(cell);
                }
            Put(art,x,y);
        }
        void Desktop(string id)
        {
            switch(id)
            {
                case "launch":
                    Box(18,25,304,171,"Panel","SampleLine",12);
                    Box(32,39,276,44,"Paper","Violet",7);
                    SmallIcon("launch",46,51);
                    Say(82,48,"截图",17,"SampleInk",true);
                    Draw("M120,49 V73","Violet",1);
                    Box(32,94,276,42,"Lilac",null,5);
                    SmallIcon("capture",48,105);
                    Say(84,103,"选区截图",16,"Violet",true);
                    Draw("M284,107 V118 H266 M272,112 L266,118 272,124","Violet",1.6);
                    SmallIcon("studio",48,152);
                    Say(84,151,"截图增强",16);
                    break;
                case "work":
                    ListSample("开始写作",new[]{"写作资料","选题清单","参考网站"},new[]{"folders","notes","sites"});
                    Draw("M270,35 L286,44 270,53 Z","Violet",2,"Violet");
                    break;
                case "windows":
                    Box(12,25,316,165,"Paper","SampleLine",10);
                    Box(23,37,142,141,"Lilac","Violet");
                    Box(175,37,142,141,"Panel","SampleLine");
                    Draw("M24,66 H164 M176,66 H316","SampleLine",1);
                    Draw("M37,52 H59 M190,52 H212 M198,90 H295 M198,110 H279 M198,130 H262","SampleLine",4);
                    Draw("M112,121 H71 M86,106 L71,121 86,136","Violet",3);
                    break;
                case "game":
                    Box(23,23,294,174,"Panel","SampleLine",10);
                    SmallIcon("game",46,47,55);
                    Say(127,48,"游戏存档",19,"SampleInk",true);
                    Say(127,77,"手动备份",14,"Quiet");
                    Draw("M24,119 H316","SampleLine",1);
                    Box(40,136,258,41,"MintFill",null,5);
                    Draw("M54,155 L61,163 74,149","Success",2.5);
                    Say(89,145,"存档_2026-12-27.zip",16,"Success",true);
                    break;
                case "orb":
                    Box(30,58,181,126,"Paper","SampleLine");
                    Draw("M30,84 H212 M52,109 H153 M52,129 H137 M52,149 H180","SampleLine",3);
                    Box(91,20,169,116,"Panel","SampleLine",10);
                    SmallIcon("launch",110,42); Say(145,40,"快速启动",16);
                    SmallIcon("notes",110,87); Say(145,85,"桌面便签",16);
                    Box(222,106,92,92,"Panel","Violet",46);
                    if(avatar==null)avatar=Art.Dragon();
                    Put(new Image{Source=avatar,Width=76,Height=76},230,114);
                    Pointer();
                    break;
                case "notes":
                    ListSample("今天的安排",new[]{"整理照片素材","发出邀请函","19:30   取快递"},null,true);
                    SmallIcon("pin",272,34);
                    break;
                case "clip":
                    ListSample("最近复制",new[]{"会议议程","旅行照片.png","设计稿.pdf"},new[]{"stats","pin","pdf"});
                    SmallIcon("pin",272,78,18);
                    break;
                case "qr":
                    Box(19,38,130,130,"Panel","SampleLine",10);
                    QrSample(39,58,1);
                    Draw("M158,102 H190 M181,93 L190,102 181,111","Violet",2);
                    Box(200,66,125,72,"Paper","SampleLine");
                    Say(217,88,"零的工具箱",18,"Violet",true);
                    break;
                case "studio":
                    Box(30,21,105,101,"Paper","SampleLine");
                    Box(54,99,105,101,"Panel","SampleLine");
                    Box(218,18,102,184,"Panel","SampleLine");
                    Box(54,99,81,23,"Lilac","Violet",2);
                    Draw("M50,47 H110 M50,66 H90 M72,142 H132 M72,161 H117 M238,44 H297 M238,63 H278 M238,151 H295 M238,170 H282","SampleLine",5);
                    Draw("M173,111 H203 M194,102 L203,111 194,120","Violet",2);
                    Box(229,99,80,23,"Lilac",null,2);
                    Draw("M268,80 L295,103 M294,92 L295,103 284,103","Violet",3);
                    break;
                case "pdf":
                    for(int i=0;i<3;i++)
                    {
                        Box(35+19*i,31+15*i,83,126,"Panel","SampleLine");
                        Say(40+19*i,36+15*i,(i+1).ToString(),14,"Quiet",true);
                    }
                    Draw("M168,111 H198 M189,102 L198,111 189,120","Violet",2);
                    Box(211,38,98,142,"Paper","Violet");
                    Say(239,83,"PDF",23,"Violet",true);
                    Say(244,121,"3 页",15,"Quiet");
                    break;
                case "parcel":
                    Box(19,31,157,158,"Panel","SampleLine");
                    Say(41,51,"照片.png",16); Say(41,97,"文档.pdf",16); Say(41,143,"清单.txt",16);
                    Draw("M36,83 H157 M36,129 H157","SampleLine",1);
                    Draw("M188,111 H213 M204,102 L213,111 204,120","Violet",2);
                    SmallIcon("parcel",241,67,64);
                    Say(255,147,"ZIP",18,"Violet",true);break;
                case "organize":
                    ListSample("整理预览",new[]{"日出.jpg","游记.pdf","海浪.wav"},new[]{"pin","pdf","stats"});
                    for(int i=0;i<3;i++)
                    {
                        Say(193,75+40*i,"→",17,"Quiet");
                        Say(234,77+40*i,new[]{"图片","文档","音频"}[i],16,"Violet",true);
                    }
                    break;
                case "transfer":
                    Box(9,39,191,126,"Panel","SampleLine",6);
                    QrSample(69,65,.8);
                    Draw("M104,166 V183 M65,183 H143","SampleLine",4);
                    Box(244,31,82,157,"Panel","SampleLine",12);
                    Draw("M273,44 H296 M275,175 H294","SampleLine",3);
                    Draw("M181,90 H262 M250,78 L262,90 250,102 M262,129 H181 M193,117 L181,129 193,141","Violet",2.5);
                    break;
                default:throw new ArgumentException("未知工具");
            }
        }
    }
}
