using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.Presentation;
using ZXing.QrCode;
using ZXing.QrCode.Internal;

namespace Zero
{
    internal static class QrCodec
    {
        internal static BitmapSource Encode(string value)
        {
            if(String.IsNullOrEmpty(value))throw new ArgumentException("请先填写要生成二维码的内容。");
            if(Encoding.UTF8.GetByteCount(value)>2300)
                throw new ArgumentException("内容过长，请缩短到 2300 个 UTF-8 字节以内。");
            var writer=new ZXing.Presentation.BarcodeWriter {
                Format=BarcodeFormat.QR_CODE,
                Options=new QrCodeEncodingOptions {
                    CharacterSet="UTF-8",ErrorCorrection=ErrorCorrectionLevel.M,
                    Width=768,Height=768,Margin=4,PureBarcode=true
                }
            };
            return ScreenImages.Freeze(writer.Write(value));
        }
        internal static string Decode(BitmapSource image)
        {
            var reader=new ZXing.Presentation.BarcodeReader { AutoRotate=true };
            reader.Options.PossibleFormats=new[]{BarcodeFormat.QR_CODE};
            reader.Options.TryHarder=true;
            reader.Options.TryInverted=true;
            var result=reader.Decode(image);
            if(result==null || String.IsNullOrEmpty(result.Text))
                throw new ArgumentException("没有识别到二维码，请选取完整、清晰的单个二维码。");
            return result.Text;
        }
        // Unlike manually entered bookmarks, plain host names from an image are
        // never upgraded to links. Reject invisible separators and bidi controls.
        internal static string Link(string text)
        {
            if(String.IsNullOrEmpty(text) ||
                !(text.StartsWith("https://",StringComparison.OrdinalIgnoreCase) ||
                  text.StartsWith("http://",StringComparison.OrdinalIgnoreCase)) ||
                text.Any(c=>Char.IsWhiteSpace(c) || Char.IsControl(c) || Char.GetUnicodeCategory(c)==UnicodeCategory.Format))
                return null;
            try { return Favorite.WebAddress(text); }
            catch(ArgumentException){return null;}
        }
    }
}
