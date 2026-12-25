using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Zero
{
    internal enum ConvertKind { Image, Text, Media }

    internal sealed class ConvertTarget
    {
        public string Key, Label, Extension;
        public ConvertKind Kind;
        public override string ToString() { return Label; }
    }

    internal sealed class ConvertItem
    {
        public string Full { get; set; }
        public string Name { get { return Path.GetFileName(Full); } }
        public string Ext { get { return Path.GetExtension(Full).ToUpperInvariant().TrimStart('.'); } }
        public Stamp Stamp;
        public ConvertKind Kind;
        public int Width, Height, Orientation = 1;
        public string Detail { get; set; }
        public string Error = "";
        public string State { get; set; }
        public string OriginalSize { get { return Stamp.Size > 0 ? Ui.Bytes(Stamp.Size) : "—"; } }
        public string Tone { get { return Error.Length > 0 ? "#AB394E" : State != null && State.StartsWith("已转换") ? "#117762" : "#326B62"; } }
    }

    internal sealed class ConvertReport
    {
        public string Directory;
        public int Converted, Skipped;
        public long Before, After;
        public bool Cancelled;
    }

    internal static class ConvertEngine
    {
        public const int MaxFiles = 80;
        const long MaxImageBytes = 40L * 1024 * 1024;
        const long MaxTextBytes = 20L * 1024 * 1024;
        const long MaxMediaBytes = 2L * 1024 * 1024 * 1024;
        const string OrientationPath = "/app1/ifd/{ushort=274}";

        static readonly HashSet<string> ImageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".ico"
        };
        static readonly HashSet<string> TextExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".txt", ".md", ".csv", ".tsv", ".json", ".xml", ".log", ".ini", ".cfg", ".conf", ".srt", ".vtt", ".html", ".htm", ".css", ".js", ".yaml", ".yml"
        };
        static readonly HashSet<string> MediaExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".mp4", ".mkv", ".mov", ".avi", ".webm", ".flv", ".m4v", ".ts", ".mp3", ".wav", ".flac", ".m4a", ".aac", ".ogg", ".opus", ".wma"
        };

        public static readonly ConvertTarget[] ImageTargets = new[] {
            new ConvertTarget { Key = "png", Label = "PNG 无损图片 (.png)", Extension = ".png", Kind = ConvertKind.Image },
            new ConvertTarget { Key = "jpg", Label = "JPEG 白底压缩 (.jpg)", Extension = ".jpg", Kind = ConvertKind.Image },
            new ConvertTarget { Key = "bmp", Label = "BMP 位图 (.bmp)", Extension = ".bmp", Kind = ConvertKind.Image },
            new ConvertTarget { Key = "gif", Label = "GIF 静态图 (.gif)", Extension = ".gif", Kind = ConvertKind.Image },
            new ConvertTarget { Key = "tiff", Label = "TIFF 无损图 (.tif)", Extension = ".tif", Kind = ConvertKind.Image },
            new ConvertTarget { Key = "ico", Label = "ICO 应用图标 (.ico)", Extension = ".ico", Kind = ConvertKind.Image }
        };

        public static readonly ConvertTarget[] TextTargets = new[] {
            new ConvertTarget { Key = "utf8", Label = "UTF-8 无 BOM（保留扩展名）", Extension = "", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "utf8bom", Label = "UTF-8 含 BOM（Excel 友好）", Extension = "", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "gbk", Label = "GB18030 / GBK 简体中文", Extension = "", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "utf16", Label = "UTF-16 LE 编码", Extension = "", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "lf", Label = "统一换行 LF (Unix)", Extension = "", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "crlf", Label = "统一换行 CRLF (Windows)", Extension = "", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "json-pretty", Label = "JSON 格式化缩进 (.json)", Extension = ".json", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "json-min", Label = "JSON 压缩单行 (.json)", Extension = ".json", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "csv-to-tsv", Label = "CSV 转为 TSV (.tsv)", Extension = ".tsv", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "tsv-to-csv", Label = "TSV 转为 CSV (.csv)", Extension = ".csv", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "base64-enc", Label = "Base64 编码 (.txt)", Extension = ".txt", Kind = ConvertKind.Text },
            new ConvertTarget { Key = "base64-dec", Label = "Base64 解码 (.txt)", Extension = ".txt", Kind = ConvertKind.Text }
        };

        public static readonly ConvertTarget[] MediaTargets = new[] {
            new ConvertTarget { Key = "mp4", Label = "MP4 视频 H.264/AAC (.mp4)", Extension = ".mp4", Kind = ConvertKind.Media },
            new ConvertTarget { Key = "mkv", Label = "MKV 封装视频 (.mkv)", Extension = ".mkv", Kind = ConvertKind.Media },
            new ConvertTarget { Key = "webm", Label = "WebM 视频 (.webm)", Extension = ".webm", Kind = ConvertKind.Media },
            new ConvertTarget { Key = "gif-anim", Label = "GIF 动图 12fps (.gif)", Extension = ".gif", Kind = ConvertKind.Media },
            new ConvertTarget { Key = "mp3", Label = "MP3 音频 192k (.mp3)", Extension = ".mp3", Kind = ConvertKind.Media },
            new ConvertTarget { Key = "wav", Label = "WAV 无损音频 (.wav)", Extension = ".wav", Kind = ConvertKind.Media },
            new ConvertTarget { Key = "flac", Label = "FLAC 无损音频 (.flac)", Extension = ".flac", Kind = ConvertKind.Media },
            new ConvertTarget { Key = "m4a", Label = "M4A 音频 AAC (.m4a)", Extension = ".m4a", Kind = ConvertKind.Media }
        };

        public static ConvertTarget[] TargetsFor(ConvertKind kind)
        {
            if (kind == ConvertKind.Image) return ImageTargets;
            if (kind == ConvertKind.Text) return TextTargets;
            return MediaTargets;
        }

        public static string DetectFfmpeg()
        {
            var candidates = new List<string>();
            try
            {
                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                candidates.Add(Path.Combine(appDir, "ffmpeg.exe"));
                candidates.Add(Path.Combine(appDir, "tools", "ffmpeg.exe"));
            }
            catch { }
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string part in pathEnv.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = part.Trim().Trim('"');
                if (trimmed.Length == 0) continue;
                try { candidates.Add(Path.Combine(trimmed, "ffmpeg.exe")); }
                catch { }
            }
            foreach (string probe in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (File.Exists(probe) && !LocalFiles.Skip(File.GetAttributes(probe))) return Path.GetFullPath(probe);
                }
                catch { }
            }
            return "";
        }

        static string SourcePath(string raw)
        {
            string full = LocalFiles.LocalPath(raw);
            string folder = LocalFiles.DirectoryPath(Path.GetDirectoryName(full));
            return Path.Combine(folder, Path.GetFileName(full));
        }

        static FileStream OpenChecked(ConvertItem item, long maxBytes, bool probing)
        {
            if (!String.Equals(SourcePath(item.Full), item.Full, StringComparison.Ordinal))
                throw new IOException("源目录发生变化");
            var handle = LocalFiles.OpenFile(item.Full, LocalFiles.ReadData, FileShare.Read);
            try
            {
                var current = LocalFiles.Info(handle);
                if (current.Size == 0 || current.Size > maxBytes)
                    throw new IOException("空文件或超过体积上限 " + Ui.Bytes(maxBytes));
                if (probing) item.Stamp = current;
                else if (!item.Stamp.SameFile(current)) throw new IOException("源文件发生变化，请重新选择");
                return new FileStream(handle, FileAccess.Read, 65536, false);
            }
            catch { handle.Dispose(); throw; }
        }

        static void InspectOne(ConvertItem item, ConvertKind kind)
        {
            item.Full = SourcePath(item.Full);
            item.Kind = kind;
            string ext = Path.GetExtension(item.Full).ToLowerInvariant();
            if (kind == ConvertKind.Image)
            {
                if (!ImageExts.Contains(ext)) throw new IOException("仅支持 JPG/PNG/BMP/GIF/TIFF/ICO");
                using (var stream = OpenChecked(item, MaxImageBytes, true))
                {
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
                    if (decoder.Frames.Count == 0) throw new IOException("无法解码图像帧");
                    var frame = decoder.Frames[0];
                    int w = frame.PixelWidth, h = frame.PixelHeight;
                    if (w <= 0 || h <= 0 || w > 32000 || h > 32000 || (long)w * h > 48000000L)
                        throw new IOException("图片尺寸过大或无效");
                    if (ext == ".jpg" || ext == ".jpeg")
                    {
                        var meta = frame.Metadata as BitmapMetadata;
                        if (meta != null && meta.ContainsQuery(OrientationPath))
                        {
                            int o = Convert.ToInt32(meta.GetQuery(OrientationPath), CultureInfo.InvariantCulture);
                            if (o >= 1 && o <= 8) item.Orientation = o;
                        }
                    }
                    item.Width = w;
                    item.Height = h;
                    item.Detail = (item.Orientation >= 5 ? h + " × " + w : w + " × " + h) + "  " + ext.TrimStart('.').ToUpperInvariant();
                }
            }
            else if (kind == ConvertKind.Text)
            {
                if (!TextExts.Contains(ext)) throw new IOException("不支持的文本/数据扩展名");
                using (var stream = OpenChecked(item, MaxTextBytes, true))
                {
                    byte[] sample = new byte[(int)Math.Min(stream.Length, 16384)];
                    int got = stream.Read(sample, 0, sample.Length);
                    if (got < sample.Length) Array.Resize(ref sample, got);
                    string encName;
                    DetectEncoding(sample, out encName);
                    item.Detail = encName + "  " + ext.TrimStart('.').ToUpperInvariant();
                }
            }
            else
            {
                if (!MediaExts.Contains(ext)) throw new IOException("不支持的音视频格式");
                using (OpenChecked(item, MaxMediaBytes, true))
                {
                    item.Detail = ext.TrimStart('.').ToUpperInvariant() + " 媒体文件";
                }
            }
        }

        static HashSet<string> AllowedExtensions(ConvertKind kind)
        {
            if (kind == ConvertKind.Image) return ImageExts;
            if (kind == ConvertKind.Text) return TextExts;
            return MediaExts;
        }

        // Expand dropped folders (top level only, skipping symlinks/cloud placeholders) into matching files.
        internal static List<string> ExpandInputs(IEnumerable<string> paths, ConvertKind kind)
        {
            var exts = AllowedExtensions(kind);
            var expanded = new List<string>();
            foreach (string raw in paths)
            {
                if (expanded.Count > MaxFiles) break;
                try
                {
                    if (Directory.Exists(raw) && !LocalFiles.Skip(File.GetAttributes(raw)))
                    {
                        foreach (string file in Directory.EnumerateFiles(raw))
                        {
                            if (expanded.Count > MaxFiles) break;
                            string ext = Path.GetExtension(file);
                            if (exts.Contains(ext) && !LocalFiles.Skip(File.GetAttributes(file)))
                                expanded.Add(file);
                        }
                    }
                    else
                    {
                        expanded.Add(raw);
                    }
                }
                catch { expanded.Add(raw); }
            }
            return expanded.Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxFiles + 1).ToList();
        }

        public static List<ConvertItem> InspectAll(IEnumerable<string> paths, ConvertKind kind, CancellationToken token)
        {
            var names = ExpandInputs(paths, kind);
            if (names.Count == 0 || names.Count > MaxFiles)
                throw new ArgumentException("每次请选择 1 到 " + MaxFiles + " 个匹配文件（拖入文件夹会自动展开一级目录）。");
            var list = new List<ConvertItem>();
            foreach (string path in names)
            {
                token.ThrowIfCancellationRequested();
                var item = new ConvertItem { Full = path, Kind = kind };
                try { InspectOne(item, kind); }
                catch (Exception ex)
                {
                    if (ex is OutOfMemoryException) throw;
                    item.Error = ex is IOException ? Ui.Line(ex.Message) : "无法读取此文件";
                    item.Detail = "—";
                    item.State = item.Error;
                }
                list.Add(item);
            }
            return list;
        }

        internal static Encoding DetectEncoding(byte[] data, out string label)
        {
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            {
                label = "UTF-8 BOM";
                return new UTF8Encoding(true, true);
            }
            if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
            {
                label = "UTF-16 LE";
                return new UnicodeEncoding(false, true, true);
            }
            if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
            {
                label = "UTF-16 BE";
                return new UnicodeEncoding(true, true, true);
            }
            try
            {
                var strictUtf8 = new UTF8Encoding(false, true);
                strictUtf8.GetString(data);
                label = "UTF-8";
                return strictUtf8;
            }
            catch (DecoderFallbackException)
            {
                label = "GB18030";
                return Encoding.GetEncoding(54936);
            }
        }

        internal static string DecodeText(byte[] raw)
        {
            string label;
            Encoding enc = DetectEncoding(raw, out label);
            int offset = 0;
            if (label == "UTF-8 BOM" && raw.Length >= 3) offset = 3;
            else if ((label == "UTF-16 LE" || label == "UTF-16 BE") && raw.Length >= 2) offset = 2;
            return enc.GetString(raw, offset, raw.Length - offset);
        }

        internal static string FormatJson(string input, bool pretty)
        {
            var sb = new StringBuilder(input.Length + (pretty ? input.Length / 4 : 0));
            bool inString = false, escaped = false;
            int depth = 0;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (inString)
                {
                    sb.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (Char.IsWhiteSpace(c)) continue;
                if (c == '"') { inString = true; sb.Append(c); continue; }
                if (c == '{' || c == '[')
                {
                    sb.Append(c);
                    depth++;
                    if (pretty)
                    {
                        int next = NextNonSpace(input, i + 1);
                        if (next >= 0 && ((c == '{' && input[next] == '}') || (c == '[' && input[next] == ']'))) continue;
                        sb.Append("\r\n");
                        sb.Append(' ', depth * 2);
                    }
                    continue;
                }
                if (c == '}' || c == ']')
                {
                    depth = Math.Max(0, depth - 1);
                    if (pretty && sb.Length > 0 && sb[sb.Length - 1] != '{' && sb[sb.Length - 1] != '[')
                    {
                        sb.Append("\r\n");
                        sb.Append(' ', depth * 2);
                    }
                    sb.Append(c);
                    continue;
                }
                if (c == ',')
                {
                    sb.Append(c);
                    if (pretty) { sb.Append("\r\n"); sb.Append(' ', depth * 2); }
                    continue;
                }
                if (c == ':')
                {
                    sb.Append(pretty ? ": " : ":");
                    continue;
                }
                sb.Append(c);
            }
            if (inString || depth != 0) throw new IOException("JSON 括号或引号未闭合");
            string result = sb.ToString();
            if (result.Length == 0 || (result[0] != '{' && result[0] != '['))
                throw new IOException("文件不是有效的 JSON 对象或数组");
            return result;
        }

        static int NextNonSpace(string text, int start)
        {
            for (int i = start; i < text.Length; i++)
                if (!Char.IsWhiteSpace(text[i])) return i;
            return -1;
        }

        internal static string DelimitedConvert(string text, char fromSep, char toSep)
        {
            var output = new StringBuilder(text.Length);
            var row = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;
            string norm = text.Replace("\r\n", "\n").Replace('\r', '\n');
            for (int i = 0; i < norm.Length; i++)
            {
                char c = norm[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < norm.Length && norm[i + 1] == '"') { field.Append('"'); i++; }
                        else inQuotes = false;
                    }
                    else field.Append(c);
                }
                else if (c == '"' && field.Length == 0) inQuotes = true;
                else if (c == fromSep) { row.Add(field.ToString()); field.Clear(); }
                else if (c == '\n')
                {
                    row.Add(field.ToString()); field.Clear();
                    AppendDelimitedRow(output, row, toSep);
                    output.Append("\r\n");
                    row.Clear();
                }
                else field.Append(c);
            }
            if (field.Length > 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                AppendDelimitedRow(output, row, toSep);
            }
            return output.ToString();
        }

        static void AppendDelimitedRow(StringBuilder sb, List<string> row, char sep)
        {
            for (int i = 0; i < row.Count; i++)
            {
                if (i > 0) sb.Append(sep);
                string cell = row[i];
                bool quote = cell.IndexOf(sep) >= 0 || cell.IndexOf('"') >= 0 || cell.IndexOf('\n') >= 0 || cell.IndexOf('\r') >= 0;
                if (!quote) sb.Append(cell);
                else sb.Append('"').Append(cell.Replace("\"", "\"\"")).Append('"');
            }
        }

        internal static byte[] ConvertTextBytes(byte[] raw, ConvertTarget target)
        {
            string text = DecodeText(raw);
            Encoding outEnc = new UTF8Encoding(false);
            switch (target.Key)
            {
                case "utf8":
                    outEnc = new UTF8Encoding(false);
                    break;
                case "utf8bom":
                    outEnc = new UTF8Encoding(true);
                    break;
                case "gbk":
                    outEnc = Encoding.GetEncoding(54936);
                    break;
                case "utf16":
                    outEnc = new UnicodeEncoding(false, true);
                    break;
                case "lf":
                    text = text.Replace("\r\n", "\n").Replace('\r', '\n');
                    break;
                case "crlf":
                    text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
                    break;
                case "json-pretty":
                    text = FormatJson(text, true);
                    break;
                case "json-min":
                    text = FormatJson(text, false);
                    break;
                case "csv-to-tsv":
                    text = DelimitedConvert(text, ',', '\t');
                    break;
                case "tsv-to-csv":
                    text = DelimitedConvert(text, '\t', ',');
                    break;
                case "base64-enc":
                    text = Convert.ToBase64String(new UTF8Encoding(false).GetBytes(text));
                    break;
                case "base64-dec":
                    try
                    {
                        byte[] decoded = Convert.FromBase64String(text.Trim());
                        text = DecodeText(decoded);
                    }
                    catch (FormatException) { throw new IOException("文件内容不是有效的 Base64 编码"); }
                    break;
                default:
                    throw new ArgumentException("未知的文本转换目标");
            }
            byte[] preamble = outEnc.GetPreamble();
            byte[] body = outEnc.GetBytes(text);
            if (preamble.Length == 0) return body;
            byte[] merged = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, merged, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, merged, preamble.Length, body.Length);
            return merged;
        }

        static BitmapSource OrientPixels(BitmapSource input, int orientation, bool preserveAlpha, CancellationToken cancel)
        {
            int w = input.PixelWidth, h = input.PixelHeight;
            bool opaqueSource = input.Format == PixelFormats.Bgr24 || input.Format == PixelFormats.Bgr32 ||
                input.Format == PixelFormats.Rgb24 || input.Format == PixelFormats.Gray8;
            if (orientation == 1 && (preserveAlpha || opaqueSource))
            {
                cancel.ThrowIfCancellationRequested();
                PixelFormat fmt = preserveAlpha ? PixelFormats.Bgra32 : PixelFormats.Bgr24;
                int bpp = preserveAlpha ? 4 : 3;
                BitmapSource converted = input.Format == fmt ? input : new FormatConvertedBitmap(input, fmt, null, 0);
                int stride = checked(w * bpp);
                byte[] fresh = new byte[checked(h * stride)];
                converted.CopyPixels(fresh, stride, 0);
                var fast = BitmapSource.Create(w, h, 96, 96, fmt, null, fresh, stride);
                fast.Freeze();
                return fast;
            }
            int width = orientation >= 5 ? h : w, height = orientation >= 5 ? w : h;
            int channels = preserveAlpha ? 4 : 3;
            var image = input.Format == PixelFormats.Bgra32 ? input : new FormatConvertedBitmap(input, PixelFormats.Bgra32, null, 0);
            byte[] source = new byte[checked(w * h * 4)];
            image.CopyPixels(source, w * 4, 0);
            byte[] output = new byte[checked(width * height * channels)];
            for (int y = 0; y < h; y++)
            {
                if ((y & 31) == 0) cancel.ThrowIfCancellationRequested();
                for (int x = 0; x < w; x++)
                {
                    int dx = x, dy = y;
                    switch (orientation)
                    {
                        case 2: dx = w - 1 - x; break;
                        case 3: dx = w - 1 - x; dy = h - 1 - y; break;
                        case 4: dy = h - 1 - y; break;
                        case 5: dx = y; dy = x; break;
                        case 6: dx = h - 1 - y; dy = x; break;
                        case 7: dx = h - 1 - y; dy = w - 1 - x; break;
                        case 8: dx = y; dy = w - 1 - x; break;
                    }
                    int pos = (y * w + x) * 4, dest = (dy * width + dx) * channels, alpha = source[pos + 3];
                    if (preserveAlpha || alpha == 255)
                    {
                        output[dest] = source[pos];
                        output[dest + 1] = source[pos + 1];
                        output[dest + 2] = source[pos + 2];
                        if (preserveAlpha) output[dest + 3] = (byte)alpha;
                    }
                    else
                    {
                        for (int c = 0; c < 3; c++)
                            output[dest + c] = (byte)((source[pos + c] * alpha + 255 * (255 - alpha) + 127) / 255);
                    }
                }
            }
            var result = BitmapSource.Create(width, height, 96, 96, preserveAlpha ? PixelFormats.Bgra32 : PixelFormats.Bgr24, null, output, width * channels);
            result.Freeze();
            return result;
        }

        // Standard PNG-embedded Vista+ ICO (up to 256x256, preserves transparency).
        internal static byte[] BuildIco(BitmapSource source, CancellationToken cancel)
        {
            double scale = Math.Min(1.0, 256.0 / Math.Max(source.PixelWidth, source.PixelHeight));
            BitmapSource sized = source;
            if (scale < 1.0)
            {
                sized = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                sized.Freeze();
            }
            int w = Math.Max(1, Math.Min(256, sized.PixelWidth));
            int h = Math.Max(1, Math.Min(256, sized.PixelHeight));
            var pngEnc = new PngBitmapEncoder();
            pngEnc.Frames.Add(BitmapFrame.Create(sized));
            byte[] pngBytes;
            using (var ms = new MemoryStream())
            {
                pngEnc.Save(ms);
                cancel.ThrowIfCancellationRequested();
                pngBytes = ms.ToArray();
            }
            using (var ico = new MemoryStream(22 + pngBytes.Length))
            using (var bw = new BinaryWriter(ico))
            {
                bw.Write((ushort)0);      // Reserved
                bw.Write((ushort)1);      // Type: ICO
                bw.Write((ushort)1);      // Image count
                bw.Write((byte)(w >= 256 ? 0 : w));
                bw.Write((byte)(h >= 256 ? 0 : h));
                bw.Write((byte)0);        // Palette
                bw.Write((byte)0);        // Reserved
                bw.Write((ushort)1);      // Color planes
                bw.Write((ushort)32);     // Bits per pixel
                bw.Write((uint)pngBytes.Length);
                bw.Write((uint)22);       // Offset to PNG data
                bw.Write(pngBytes);
                return ico.ToArray();
            }
        }

        public static byte[] ConvertImage(ConvertItem item, ConvertTarget target, int quality, CancellationToken token, int maxLongEdge = 0)
        {
            token.ThrowIfCancellationRequested();
            if (quality < 50 || quality > 96) quality = 85;
            if (maxLongEdge != 0 && (maxLongEdge < 160 || maxLongEdge > 4096))
                throw new ArgumentException("长边上限请填 0（保持原尺寸）或 160 到 4096 像素。");
            BitmapSource frame;
            using (var stream = OpenChecked(item, MaxImageBytes, false))
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count == 0) throw new IOException("无法解码图片");
                frame = decoder.Frames[0];
                if (maxLongEdge > 0 && Math.Max(frame.PixelWidth, frame.PixelHeight) > maxLongEdge)
                {
                    double ratio = (double)maxLongEdge / Math.Max(frame.PixelWidth, frame.PixelHeight);
                    frame = new TransformedBitmap(frame, new ScaleTransform(ratio, ratio));
                }
                frame.Freeze();
            }
            bool alpha = target.Key == "png" || target.Key == "tiff" || target.Key == "ico";
            var oriented = OrientPixels(frame, item.Orientation, alpha, token);
            if (target.Key == "ico") return BuildIco(oriented, token);
            BitmapEncoder encoder;
            switch (target.Key)
            {
                case "png": encoder = new PngBitmapEncoder(); break;
                case "jpg": encoder = new JpegBitmapEncoder { QualityLevel = quality }; break;
                case "bmp": encoder = new BmpBitmapEncoder(); break;
                case "gif": encoder = new GifBitmapEncoder(); break;
                case "tiff": encoder = new TiffBitmapEncoder { Compression = TiffCompressOption.Zip }; break;
                default: throw new ArgumentException("未知的图片格式");
            }
            encoder.Frames.Add(BitmapFrame.Create(oriented));
            using (var ms = new MemoryStream())
            {
                encoder.Save(ms);
                token.ThrowIfCancellationRequested();
                return ms.ToArray();
            }
        }

        static string FfmpegArguments(string input, string output, ConvertTarget target)
        {
            string args;
            switch (target.Key)
            {
                case "mp4": args = "-c:v libx264 -preset medium -crf 23 -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart"; break;
                case "mkv": args = "-c:v libx264 -preset medium -crf 23 -c:a aac -b:a 192k"; break;
                case "webm": args = "-c:v libvpx-vp9 -crf 32 -b:v 0 -c:a libopus"; break;
                case "gif-anim": args = "-vf \"fps=12,scale=min(640\\,iw):-1:flags=lanczos\""; break;
                case "mp3": args = "-vn -c:a libmp3lame -b:a 192k"; break;
                case "wav": args = "-vn -c:a pcm_s16le"; break;
                case "flac": args = "-vn -c:a flac"; break;
                case "m4a": args = "-vn -c:a aac -b:a 192k"; break;
                default: throw new ArgumentException("未知的媒体目标格式");
            }
            return "-hide_banner -loglevel error -nostdin -y -i \"" + input + "\" " + args + " \"" + output + "\"";
        }

        static long ConvertMediaFile(ConvertItem item, ConvertTarget target, string ffmpegPath, string finalTarget, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(ffmpegPath) || !File.Exists(ffmpegPath))
                throw new IOException("未找到本机 ffmpeg.exe");
            using (OpenChecked(item, MaxMediaBytes, false)) { }
            string folder = Path.GetDirectoryName(finalTarget);
            string pending = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".part" + target.Extension);
            var psi = new ProcessStartInfo(ffmpegPath, FfmpegArguments(item.Full, pending, target)) {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            using (var proc = Process.Start(psi))
            {
                if (proc == null) throw new IOException("无法启动 ffmpeg 进程");
                var errTask = proc.StandardError.ReadToEndAsync();
                while (!proc.WaitForExit(120))
                {
                    if (token.IsCancellationRequested)
                    {
                        try { proc.Kill(); } catch { }
                        try { if (File.Exists(pending)) File.Delete(pending); } catch { }
                        token.ThrowIfCancellationRequested();
                    }
                }
                string stderr = errTask.Result;
                if (proc.ExitCode != 0 || !File.Exists(pending))
                {
                    try { if (File.Exists(pending)) File.Delete(pending); } catch { }
                    string detail = String.IsNullOrWhiteSpace(stderr) ? ("退出码 " + proc.ExitCode) : Ui.Line(stderr.Trim());
                    if (detail.Length > 140) detail = detail.Substring(0, 140);
                    throw new IOException("ffmpeg 转换失败：" + detail);
                }
            }
            long length = new FileInfo(pending).Length;
            File.Move(pending, finalTarget);
            return length;
        }

        public static string Destination(string parent)
        {
            string prefix = "ZeroConvert-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string path = Path.Combine(LocalFiles.DirectoryPath(parent), prefix + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            if (path.Length > 212) throw new PathTooLongException("请使用较短的输出路径。");
            if (Directory.Exists(path) || File.Exists(path)) throw new IOException("目标目录已存在，请重新选择。");
            return path;
        }

        internal static string OutputName(ConvertItem item, int index, ConvertTarget target, int available)
        {
            string stem = Path.GetFileNameWithoutExtension(item.Full);
            string ext = String.IsNullOrEmpty(target.Extension) ? Path.GetExtension(item.Full) : target.Extension;
            int n = Math.Min(stem.Length, Math.Min(96, available - ext.Length - 6));
            if (n > 0 && Char.IsHighSurrogate(stem[n - 1])) --n;
            if (n <= 0) throw new PathTooLongException();
            return (index + 1).ToString("D3", CultureInfo.InvariantCulture) + "_" + stem.Substring(0, n) + ext;
        }

        public static ConvertReport Export(IList<ConvertItem> items, ConvertTarget target, int quality, string ffmpegPath, string folder, CancellationToken token, IProgress<string> progress, int maxLongEdge = 0)
        {
            if (items.Count == 0 || items.Count > MaxFiles) throw new ArgumentException("请选择 1 到 " + MaxFiles + " 个文件。");
            if (Directory.Exists(folder) || File.Exists(folder)) throw new IOException("目标已存在，请重新选择。");
            var report = new ConvertReport { Directory = folder };
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (token.IsCancellationRequested) { report.Cancelled = true; break; }
                if (item.Error.Length > 0) { report.Skipped++; continue; }
                if (progress != null) progress.Report("正在转换 " + (i + 1) + " / " + items.Count + "   ·   " + item.Name);
                try
                {
                    if (report.Converted == 0) Directory.CreateDirectory(folder);
                    if (!String.Equals(LocalFiles.DirectoryPath(folder), folder, StringComparison.Ordinal))
                        throw new IOException("输出目录发生变化");
                    string targetPath = Path.Combine(folder, OutputName(item, i, target, 258 - folder.Length));
                    long outSize;
                    if (target.Kind == ConvertKind.Media)
                    {
                        outSize = ConvertMediaFile(item, target, ffmpegPath, targetPath, token);
                    }
                    else
                    {
                        byte[] bytes;
                        if (target.Kind == ConvertKind.Image)
                            bytes = ConvertImage(item, target, quality, token, maxLongEdge);
                        else
                        {
                            byte[] src;
                            using (var fs = OpenChecked(item, MaxTextBytes, false))
                            using (var ms = new MemoryStream())
                            {
                                fs.CopyTo(ms);
                                src = ms.ToArray();
                            }
                            bytes = ConvertTextBytes(src, target);
                        }
                        token.ThrowIfCancellationRequested();
                        string pending = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".part");
                        using (var fs = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            fs.Write(bytes, 0, bytes.Length);
                            fs.Flush(true);
                        }
                        File.Move(pending, targetPath);
                        outSize = bytes.Length;
                    }
                    item.State = "已转换   " + Ui.Bytes(outSize);
                    report.Before += item.Stamp.Size;
                    report.After += outSize;
                    report.Converted++;
                }
                catch (OperationCanceledException) { report.Cancelled = true; break; }
                catch (Exception ex)
                {
                    if (ex is OutOfMemoryException) throw;
                    report.Skipped++;
                    item.State = "失败   " + Ui.Line(ex.Message);
                }
            }
            return report;
        }
    }
}
