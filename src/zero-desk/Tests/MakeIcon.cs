using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace Zero
{
    static class MakeIcon
    {
        [STAThread]
        static void Main()
        {
            int[] sizes = {16, 24, 32, 48, 64, 128, 256};
            var frames = new byte[sizes.Length][];
            using (BinaryWriter w = new BinaryWriter(File.Create(Path.Combine("bin", "zero.ico"))))
            {
                w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; ++i)
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(Art.Dragon(sizes[i], false)));
                    using (var ms = new MemoryStream()) { encoder.Save(ms); frames[i] = ms.ToArray(); }
                    w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((ushort)0);
                    w.Write((ushort)1); w.Write((ushort)32); w.Write(frames[i].Length); w.Write(offset);
                    offset += frames[i].Length;
                }
                foreach (var frame in frames) w.Write(frame);
            }
        }
    }
}
