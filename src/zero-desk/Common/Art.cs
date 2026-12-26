using System.IO;
using System.Windows.Media.Imaging;

namespace Zero
{
    internal static class Art
    {
        // MakeIcon embeds the master PNG. The apps embed its 256 px frame under the same name.
        public static BitmapSource Dragon(int size = 0)
        {
            using (var source = typeof(Art).Assembly.GetManifestResourceStream("Zero.png"))
            {
                if (source == null) throw new InvalidDataException("缺少零的头像资源 Zero.png");
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = source;
                image.DecodePixelWidth = size;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
    }
}
