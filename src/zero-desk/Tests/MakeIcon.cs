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
            int[] sizes = {16, 20, 24, 28, 32, 36, 40, 48, 56, 64, 72, 80, 96, 128, 256};
            var frames = new byte[sizes.Length][];
            using (BinaryWriter w = new BinaryWriter(File.Create(Path.Combine("bin", "zero.ico"))))
            {
                w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; ++i)
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(Art.Dragon(sizes[i])));
                    using (var ms = new MemoryStream()) { encoder.Save(ms); frames[i] = ms.ToArray(); }
                    // Use the largest icon frame for WPF without shipping the full-size original.
                    if (sizes[i] == 256) File.WriteAllBytes(Path.Combine("bin", "zero-avatar.png"), frames[i]);
                    w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((ushort)0);
                    w.Write((ushort)1); w.Write((ushort)32); w.Write(frames[i].Length); w.Write(offset);
                    offset += frames[i].Length;
                }
                foreach (var frame in frames) w.Write(frame);
            }
        }
    }
}
