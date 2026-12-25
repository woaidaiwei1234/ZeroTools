using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zero
{
    internal static partial class Tests
    {
        static void RunConvert(Desk desk)
        {
            var page = desk.Pages.OfType<ConvertPage>().Single();
            desk.ShowPage(desk.Pages.IndexOf(page));
            string dir = Fixture();
            string outParent = Fixture();

            // 1. Image format conversions (PNG -> ICO, BMP, JPG)
            string pngPath = Path.Combine(dir, "badge.png");
            var wb = new WriteableBitmap(32, 24, 96, 96, PixelFormats.Bgra32, null);
            byte[] px = new byte[32 * 24 * 4];
            for (int i = 0; i < px.Length; i += 4) { px[i] = 220; px[i + 1] = 140; px[i + 2] = 60; px[i + 3] = 128; }
            wb.WritePixels(new System.Windows.Int32Rect(0, 0, 32, 24), px, 32 * 4, 0);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(wb));
            using (var fs = File.Create(pngPath)) enc.Save(fs);

            var imgItems = ConvertEngine.InspectAll(new[] { pngPath }, ConvertKind.Image, CancellationToken.None);
            Check(imgItems.Count == 1 && imgItems[0].Error == "" && imgItems[0].Width == 32, "inspect png for converter");

            var icoTarget = ConvertEngine.ImageTargets.Single(t => t.Key == "ico");
            byte[] icoBytes = ConvertEngine.ConvertImage(imgItems[0], icoTarget, 85, CancellationToken.None);
            Check(icoBytes.Length > 30 && icoBytes[0] == 0 && icoBytes[2] == 1 && icoBytes[4] == 1, "valid PNG-in-ICO header");

            var jpgTarget = ConvertEngine.ImageTargets.Single(t => t.Key == "jpg");
            byte[] jpgBytes = ConvertEngine.ConvertImage(imgItems[0], jpgTarget, 85, CancellationToken.None);
            Check(jpgBytes.Length > 20 && jpgBytes[0] == 0xFF && jpgBytes[1] == 0xD8, "convert png to jpeg");

            var bmpTarget = ConvertEngine.ImageTargets.Single(t => t.Key == "bmp");
            string imgOut = ConvertEngine.Destination(outParent);
            var imgReport = ConvertEngine.Export(imgItems, bmpTarget, 85, "", imgOut, CancellationToken.None, null);
            Check(imgReport.Converted == 1 && imgReport.Skipped == 0 && Directory.GetFiles(imgOut, "*.bmp").Length == 1, "export bmp into new folder");

            // Folder drop expansion + maxLongEdge resize
            var expanded = ConvertEngine.ExpandInputs(new[] { dir }, ConvertKind.Image);
            Check(expanded.Count == 1 && expanded[0] == pngPath, "folder drop expands matching files");
            string bigPath = Path.Combine(dir, "big.png");
            var bigWb = new WriteableBitmap(640, 320, 96, 96, PixelFormats.Bgra32, null);
            var bigEnc = new PngBitmapEncoder();
            bigEnc.Frames.Add(BitmapFrame.Create(bigWb));
            using (var fs = File.Create(bigPath)) bigEnc.Save(fs);
            var bigItems = ConvertEngine.InspectAll(new[] { bigPath }, ConvertKind.Image, CancellationToken.None);
            byte[] resizedPng = ConvertEngine.ConvertImage(bigItems[0], ConvertEngine.ImageTargets.Single(t => t.Key == "png"), 85, CancellationToken.None, 320);
            using (var ms = new MemoryStream(resizedPng))
            {
                var dec = new PngBitmapDecoder(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Check(dec.Frames[0].PixelWidth == 320 && dec.Frames[0].PixelHeight == 160, "resize image long edge to 320px");
            }

            // 2. Text encoding, JSON formatting, CSV <-> TSV, and Base64
            byte[] gbkBytes = Encoding.GetEncoding(54936).GetBytes("中文编码测试,a\r\n\"含,逗号\",b");
            string csvPath = Path.Combine(dir, "table.csv");
            File.WriteAllBytes(csvPath, gbkBytes);
            var textItems = ConvertEngine.InspectAll(new[] { csvPath }, ConvertKind.Text, CancellationToken.None);
            Check(textItems.Count == 1 && textItems[0].Detail.StartsWith("GB18030"), "auto-detect GB18030 encoding");

            byte[] utf8Out = ConvertEngine.ConvertTextBytes(gbkBytes, ConvertEngine.TextTargets.Single(t => t.Key == "utf8"));
            Check(Encoding.UTF8.GetString(utf8Out).StartsWith("中文编码测试"), "GB18030 to UTF-8");

            byte[] tsvOut = ConvertEngine.ConvertTextBytes(gbkBytes, ConvertEngine.TextTargets.Single(t => t.Key == "csv-to-tsv"));
            string tsvText = Encoding.UTF8.GetString(tsvOut);
            Check(tsvText.Contains("中文编码测试\ta") && tsvText.Contains("含,逗号\tb"), "CSV to TSV preserves quoted commas");

            byte[] backCsv = ConvertEngine.ConvertTextBytes(tsvOut, ConvertEngine.TextTargets.Single(t => t.Key == "tsv-to-csv"));
            Check(Encoding.UTF8.GetString(backCsv).Contains("\"含,逗号\",b"), "TSV to CSV re-quotes commas");

            string uglyJson = "{\"b\":1,\"a\":[true,\"x:y\"]}";
            string pretty = ConvertEngine.FormatJson(uglyJson, true);
            Check(pretty.Contains("\r\n  \"b\": 1") && ConvertEngine.FormatJson(pretty, false) == uglyJson, "JSON pretty and minify roundtrip");
            RequireFailure(() => ConvertEngine.FormatJson("{\"broken\":1", true), "reject unclosed JSON");

            byte[] b64 = ConvertEngine.ConvertTextBytes(Encoding.UTF8.GetBytes("零的工具箱 ZeroTools"), ConvertEngine.TextTargets.Single(t => t.Key == "base64-enc"));
            byte[] b64Back = ConvertEngine.ConvertTextBytes(b64, ConvertEngine.TextTargets.Single(t => t.Key == "base64-dec"));
            Check(Encoding.UTF8.GetString(b64Back) == "零的工具箱 ZeroTools", "Base64 encode and decode roundtrip");

            // 3. UI presentation & screenshot
            page.SwitchMode(ConvertKind.Image);
            page.ShowFiles(imgItems);
            Dispatch();
            Check(page.Get<DataGrid>("Table").Items.Count == 1 && page.Get<Button>("Save").IsEnabled, "convert page binds files");
            Snap(desk, "convert");
            page.ShowFiles(new List<ConvertItem>());
            Directory.Delete(dir, true);
            Directory.Delete(outParent, true);
        }
    }
}
