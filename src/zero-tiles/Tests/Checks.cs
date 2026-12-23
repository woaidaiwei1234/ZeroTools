using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Zero.Tiles
{
    internal static partial class Verify
    {
        static void Click(UIElement b)
        {
            if(!b.IsEnabled) throw new Exception("disabled control");
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static void Dispatch()
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate {}));
        }
        static void Snap(Board board,int width,int height,string name)
        {
            var panel=(Grid)board.Owner.Content;
            var size=new Size(width,height);
            board.Owner.Width=width; board.Owner.Height=height;
            Dispatch();
            board.Owner.UpdateLayout();
            panel.Measure(size);
            panel.Arrange(new Rect(size));
            Dispatch();
            panel.UpdateLayout();
            Dispatch();
            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(panel);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using(var file=File.Create(Path.Combine("test-output",name+".png"))) png.Save(file);
            var canvas=board.Part<Canvas>("Canvas");
            foreach(FrameworkElement tile in canvas.Children)
                Require(Canvas.GetTop(tile)>=-.1 && Canvas.GetLeft(tile)>=-.1 &&
                    Canvas.GetTop(tile)+tile.Height<canvas.ActualHeight+.1 &&
                    Canvas.GetLeft(tile)+tile.Width<canvas.ActualWidth+.1,"preview fits canvas");
        }
        static void UiChecks()
        {
            Directory.CreateDirectory("test-output");
            var app=Program.Start();
            var desk=new Desk(true) { WindowStartupLocation=WindowStartupLocation.Manual,Left=-26000,Top=-26000,
                ShowInTaskbar=false,ShowActivated=false,WindowStyle=WindowStyle.None,Opacity=0,MinWidth=0,MinHeight=0 };
            var board=desk.Pages.OfType<Board>().Single();
            desk.ShowPage(desk.Pages.IndexOf(board));
            desk.Show();
            Dispatch();
            Snap(board,1220,800,"tiles");
            desk.Appearance(true,false);
            Snap(board,1220,800,"tiles-night");
            desk.Appearance(false,false);
            Snap(board,830,540,"tiles-small");
            var tiles=board.Part<Canvas>("Canvas").Children;
            var rows=board.Part<StackPanel>("Items").Children;
            var menu=board.Part<UniformGrid>("Choices").Children;
            var box=board.Part<TextBox>("Filter");
            Require(tiles.Count==3 && rows.Count==6 && menu.Count==4,"startup in demo");
            Require(!board.Part<Button>("Undo").IsEnabled,"demo cannot restore");
            Click(tiles[1]);
            Require(((Button)tiles[0]).ToolTip.ToString().Contains("地图"),"swap pane with primary");
            Click(menu[3]);
            Require(!board.Part<Slider>("Share").IsEnabled,"fixed layout disables ratio");
            Click(rows[3]);
            Require(tiles.Count==4 && menu.Count==2,"four pane options");
            Click(rows[4]);
            Require(tiles.Count==4 && board.Part<TextBlock>("Status").Text.Contains("最多"),"capacity");
            Click(menu[1]);
            board.Part<Slider>("Gap").Value=20;
            board.Part<Slider>("Share").Value=56;
            Snap(board,980,665,"side");
            box.Text="音乐";
            Require(rows.Count==1 && tiles.Count==4,"filter does not clear selections");
            Click(rows[0]);
            Require(tiles.Count==3,"deselect filtered item");
            box.Clear();
            Require(!board.Part<Slider>("Share").IsEnabled,"restore preferred three pane layout");
            Click(rows[3]);
            Require(board.Part<Slider>("Share").Value==56 && (string)((Button)menu[1]).Tag=="selected","restore four pane layout and ratio");
            Click(board.Part<Button>("Clear"));
            Require(tiles.Count==0 && menu.Count==0,"empty state");
            Click(rows[0]);
            Require(tiles.Count==1 && menu.Count==4,"single pane options");
            Click(rows[1]);
            Click(menu[1]);
            Require(tiles.Count==2 && Canvas.GetTop(tiles[1])>Canvas.GetTop(tiles[0]),"horizontal split");
            var f=new Fake();
            var initial=new Inventory { Screens=f.Screens(),Windows=f.Ids.Select((k,i)=>new Item {
                Key=k,Frame=f.Read(k).Outer,Title="Synthetic "+i+new string('长',100) }).ToList() };
            board.SetInventory(initial,false);
            Require(tiles.Count==0 && !board.Part<Button>("Apply").IsEnabled,"demo keys never selected on real list");
            Click(rows[0]); Click(rows[1]);
            Require(board.Part<Button>("Apply").IsEnabled,"live selection enables arrangement");
            initial.Windows.RemoveAt(0);
            board.SetInventory(initial,false);
            Require(tiles.Count==1 && rows.Count==3,"refresh preserves only still available choices");
            Snap(board,850,552,"long-titles");
            initial.Windows.Clear();
            board.SetInventory(initial,false);
            Require(tiles.Count==0 && !board.Part<Button>("Apply").IsEnabled,"no readable windows");
            desk.Close();
            app.Shutdown();
        }
        [STAThread]
        static int Main()
        {
            try
            {
                ShapeChecks();
                HistoryChecks();
                RealChecks();
                UiChecks();
                Console.WriteLine("PASS "+checks+" checks");
                return 0;
            }
            catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
