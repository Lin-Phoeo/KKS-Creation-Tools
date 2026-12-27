using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using System.Reflection;

[assembly: AssemblyTitle("KK / KKS 角色卡预览替换")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace CardPreview
{
    internal static class Png
    {
        private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        private static readonly uint[] CrcTable = MakeTable();
        private const int MaxBytes = 64 * 1024 * 1024;

        private static uint[] MakeTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < table.Length; i++)
            {
                uint value = i;
                for (int bit = 0; bit < 8; bit++)
                    value = (value >> 1) ^ ((value & 1) == 0 ? 0u : 0xedb88320u);
                table[i] = value;
            }
            return table;
        }

        private static uint BigEndian(byte[] data, int p)
        {
            return ((uint)data[p] << 24) | ((uint)data[p + 1] << 16) |
                   ((uint)data[p + 2] << 8) | data[p + 3];
        }

        private static byte[] Append(Stream source, MemoryStream png, int length)
        {
            int start = (int)png.Length;
            if (length > source.Length - source.Position || length > MaxBytes - start)
                throw new InvalidDataException("PNG 被截断或预览超过 64 MiB。");
            png.SetLength(start + length);
            byte[] bytes = png.GetBuffer();
            while (length > 0)
            {
                int read = source.Read(bytes, start, length);
                if (read == 0) throw new EndOfStreamException("PNG 数据不完整。");
                start += read;
                length -= read;
            }
            return bytes;
        }

        private static bool ValidDepth(int color, int bits)
        {
            switch (color)
            {
                case 0: return bits == 1 || bits == 2 || bits == 4 || bits == 8 || bits == 16;
                case 2: case 4: case 6: return bits == 8 || bits == 16;
                case 3: return bits == 1 || bits == 2 || bits == 4 || bits == 8;
                default: return false;
            }
        }

        // 把最后一个字节单独交给解压器，以便发现压缩流结束后的多余数据。
        private sealed class DeflateInput : MemoryStream
        {
            public DeflateInput(byte[] buffer, int length) : base(buffer, 2, length - 6, false) { }
            public override int Read(byte[] buffer, int offset, int count)
            {
                long left = Length - Position;
                if (left == 0 && count != 0) throw new InvalidDataException("压缩流提前结束。");
                return base.Read(buffer, offset, left > 1 ? (int)Math.Min(count, left - 1) : count);
            }
        }

        private static readonly int[,] Passes = {
            {0,0,1,1}, {0,0,8,8}, {4,0,8,8}, {0,4,4,8}, {2,0,4,4}, {0,2,2,4}, {1,0,2,2}, {0,1,1,2}
        };

        private static void CheckPixels(MemoryStream idat, Size size, int depth, int color, bool interlaced)
        {
            byte[] z = idat.GetBuffer();
            int n = (int)idat.Length;
            if (n < 8 || (z[0] & 15) != 8 || z[0] > 0x78 || (z[1] & 32) != 0 || (z[0] * 256 + z[1]) % 31 != 0)
                throw new InvalidDataException("zlib 头无效。");
            int bits = depth * (color == 6 ? 4 : color == 2 ? 3 : color == 4 ? 2 : 1);
            byte[] row = new byte[1 + (size.Width * bits + 7) / 8];
            uint a = 1, b = 0;
            using (var raw = new DeflateInput(z, n))
            using (var inflater = new DeflateStream(raw, CompressionMode.Decompress, true))
            {
                for (int pass = interlaced ? 1 : 0; pass <= (interlaced ? 7 : 0); pass++)
                {
                    int dx = Passes[pass, 2];
                    int width = (size.Width - Passes[pass, 0] + dx - 1) / dx;
                    if (width <= 0) continue;
                    int length = 1 + (width * bits + 7) / 8;
                    for (int y = Passes[pass, 1]; y < size.Height; y += Passes[pass, 3])
                    {
                        int offset = 0;
                        while (offset < length)
                        {
                            int read = inflater.Read(row, offset, length - offset);
                            if (read == 0) throw new InvalidDataException("像素行不完整。");
                            offset += read;
                        }
                        if (row[0] > 4) throw new InvalidDataException("行滤波类型无效。");
                        for (int i = 0; i < length; i++)
                        {
                            a = (a + row[i]) % 65521;
                            b = (b + a) % 65521;
                        }
                    }
                }
                if (inflater.ReadByte() != -1 || raw.Position != raw.Length)
                    throw new InvalidDataException("像素流有多余数据。");
            }
            if (((b << 16) | a) != BigEndian(z, n - 4)) throw new InvalidDataException("Adler-32 校验失败。");
        }

        public static byte[] Read(Stream source, out Size size)
        {
            size = Size.Empty;
            using (var png = new MemoryStream())
            using (var idat = new MemoryStream())
            {
                byte[] bytes = Append(source, png, Signature.Length);
                for (int i = 0; i < Signature.Length; i++)
                    if (bytes[i] != Signature[i]) throw new InvalidDataException("PNG 文件头错误。");

                bool palette = false, seenIdat = false, afterIdat = false;
                int color = -1, depth = 0;
                for (int count = 0; count < 100000; count++)
                {
                    int start = (int)png.Length;
                    bytes = Append(source, png, 8);
                    uint n = BigEndian(bytes, start);
                    if (n > MaxBytes) throw new InvalidDataException("PNG 块长度超限。");
                    int length = (int)n, data = start + 8;
                    for (int i = start + 4; i < data; i++)
                    {
                        byte c = bytes[i];
                        if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z') || i == start + 6 && c > 'Z')
                            throw new InvalidDataException("PNG 块类型无效。");
                    }
                    string kind = Encoding.ASCII.GetString(bytes, start + 4, 4);
                    bytes = Append(source, png, length + 4);
                    uint crc = 0xffffffff;
                    for (int i = start + 4; i < data + length; i++)
                        crc = (crc >> 8) ^ CrcTable[(crc ^ bytes[i]) & 255];
                    if (~crc != BigEndian(bytes, data + length))
                        throw new InvalidDataException(kind + " 块的 CRC 校验失败。");
                    if (count == 0 && kind != "IHDR") throw new InvalidDataException("首块必须是 IHDR。");
                    if (seenIdat && kind != "IDAT") afterIdat = true;
                    switch (kind)
                    {
                        case "IHDR":
                            if (count != 0 || length != 13) throw new InvalidDataException("IHDR 重复或长度错误。");
                            uint w = BigEndian(bytes, data), h = BigEndian(bytes, data + 4);
                            if (w == 0 || h == 0 || w > 8192 || h > 8192 || w * h > 16777216)
                                throw new InvalidDataException("尺寸无效或超限，每边最多 8192 像素，合计最多 16777216 像素。");
                            size = new Size((int)w, (int)h);
                            depth = bytes[data + 8];
                            color = bytes[data + 9];
                            if (!ValidDepth(color, depth) || bytes[data + 10] != 0 || bytes[data + 11] != 0 || bytes[data + 12] > 1)
                                throw new InvalidDataException("IHDR 图像参数无效。");
                            break;
                        case "PLTE":
                            if (palette || seenIdat || color == 0 || color == 4 || length == 0 || length > 768 ||
                                length % 3 != 0 || color == 3 && length / 3 > (1 << depth))
                                throw new InvalidDataException("PNG 调色板无效。");
                            palette = true;
                            break;
                        case "IDAT":
                            if (afterIdat || color == 3 && !palette) throw new InvalidDataException("IDAT 不连续或缺少调色板。");
                            seenIdat = true;
                            idat.Write(bytes, data, length);
                            break;
                        case "IEND":
                            if (length != 0 || idat.Length == 0) throw new InvalidDataException("IEND 长度错误或缺少图像数据。");
                            try { CheckPixels(idat, size, depth, color, bytes[28] != 0); }
                            catch (InvalidDataException ex) { throw new InvalidDataException("PNG 解码失败。" + ex.Message, ex); }
                            return png.ToArray();
                        default:
                            if (kind[0] <= 'Z') throw new InvalidDataException("不支持的 PNG 关键块 " + kind + "。");
                            break;
                    }
                }
                throw new InvalidDataException("PNG 块数量超限。");
            }
        }

        public static Bitmap Decode(byte[] bytes, Size size)
        {
            try
            {
                using (var input = new MemoryStream(bytes, false))
                {
                    var decoder = new PngBitmapDecoder(input, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                    var frame = decoder.Frames[0];
                    if (frame.PixelWidth != size.Width || frame.PixelHeight != size.Height)
                        throw new InvalidDataException("像素尺寸与 IHDR 不符。");
                    var pixels = new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0);
                    var result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
                    try
                    {
                        var bits = result.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.WriteOnly, result.PixelFormat);
                        try
                        {
                            // 强制解码所有像素。写出时始终沿用输入的 PNG 原字节。
                            pixels.CopyPixels(System.Windows.Int32Rect.Empty, bits.Scan0, bits.Stride * size.Height, bits.Stride);
                        }
                        finally { result.UnlockBits(bits); }
                        return result;
                    }
                    catch { result.Dispose(); throw; }
                }
            }
            catch (Exception ex) { throw new InvalidDataException("PNG 像素解码失败，请重新导出图片。", ex); }
        }
    }

    internal sealed class Input : IDisposable
    {
        public readonly byte[] PngBytes;
        public readonly Bitmap Image;
        public readonly string Kind;
        public readonly FileStream File;
        public string Dimensions { get { return Image.Width + " × " + Image.Height; } }

        private static string ReadCardHeader(Stream stream)
        {
            using (var reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                int product = reader.ReadInt32();
                int count = reader.ReadByte();
                if (product < 0 || product > 10000 || (count != 18 && count != 21))
                    throw new InvalidDataException("没有有效的 KK / KKS 角色卡标志。");
                string marker = Encoding.UTF8.GetString(reader.ReadBytes(count));
                string type;
                if (marker == "【KoiKatuCharaSun】") type = "KKS";
                else if (marker == "【KoiKatuChara】") type = "KK";
                else throw new InvalidDataException("仅支持 KK / KKS 角色卡，请勿选择服装卡或场景卡。");
                if (reader.ReadByte() != 5 || Encoding.ASCII.GetString(reader.ReadBytes(5)) != "0.0.0")
                    throw new InvalidDataException("角色卡版本不受支持，仅支持 0.0.0。");
                int face = reader.ReadInt32();
                if (face < 0 || face > stream.Length - stream.Position)
                    throw new InvalidDataException("卡内头像长度异常。");
                stream.Position += face;
                int directory = reader.ReadInt32();
                if (directory <= 0 || directory > stream.Length - stream.Position)
                    throw new InvalidDataException("角色数据目录长度异常。");
                stream.Position += directory;
                long payload = reader.ReadInt64();
                if (payload <= 0 || payload > stream.Length - stream.Position)
                    throw new InvalidDataException("角色数据区为空或被截断。");
                return type;
            }
        }

        public Input(string path, bool card)
        {
            try
            {
                File = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                Size size;
                PngBytes = Png.Read(File, out size);
                if (card)
                {
                    if (File.Position == File.Length) throw new InvalidDataException("只有图片，缺少角色数据。");
                    Kind = ReadCardHeader(File);
                }
                else
                {
                    if (File.Position != File.Length) throw new InvalidDataException("IEND 后还有数据，请使用纯 PNG 图片。");
                    Kind = "PNG";
                }
                Image = Png.Decode(PngBytes, size);
            }
            catch (Exception ex)
            {
                Dispose();
                string error = ex is EndOfStreamException ? "文件被截断。" : ex.Message;
                throw new InvalidDataException((card ? "原卡读取失败。" : "新预览读取失败。") + error, ex);
            }
        }

        public void Dispose()
        {
            if (Image != null) Image.Dispose();
            if (File != null) File.Dispose();
        }
    }

    internal static class Writer
    {
        private static string Destination(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请指定以 .png 结尾的新文件名。");
            string full = Path.GetFullPath(path);
            if (full.StartsWith(@"\\?\") || full.StartsWith(@"\\.\") || full.IndexOf(':', 2) >= 0 ||
                Path.GetFileName(full).Length <= 4)
                throw new InvalidDataException("输出必须是普通 PNG 文件。");
            if (File.Exists(full) || Directory.Exists(full))
                throw new InvalidDataException("目标已存在。请另取新文件名，原卡、预览图和已有文件均不能覆盖。");
            return full;
        }

        private static void Compare(Stream expected, Stream actual)
        {
            byte[] a = new byte[65536], b = new byte[a.Length];
            int length;
            while ((length = expected.Read(a, 0, a.Length)) != 0)
            {
                int offset = 0;
                while (offset < length)
                {
                    int read = actual.Read(b, offset, length - offset);
                    if (read == 0) throw new IOException("回读文件被截断。");
                    offset += read;
                }
                for (int i = 0; i < length; i++)
                    if (a[i] != b[i]) throw new IOException("回读内容不一致，已取消保存。");
            }
        }

        public static long Save(Input card, Input replacement, string destination)
        {
            if (card.Image.Size != replacement.Image.Size)
                throw new InvalidDataException("尺寸不符。原卡为 " + card.Dimensions + "，新预览为 " + replacement.Dimensions + "。");
            string target = Destination(destination);
            string temp = Path.Combine(Path.GetDirectoryName(target), "." + Guid.NewGuid().ToString("N") + ".tmp");
            bool created = false;
            long tail = card.File.Length - card.PngBytes.Length;
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    created = true;
                    output.Write(replacement.PngBytes, 0, replacement.PngBytes.Length);
                    card.File.Position = card.PngBytes.Length;
                    card.File.CopyTo(output);
                    output.Flush(true);
                    output.Position = 0;
                    using (var preview = new MemoryStream(replacement.PngBytes, false)) Compare(preview, output);
                    card.File.Position = card.PngBytes.Length;
                    Compare(card.File, output);
                    if (output.ReadByte() != -1) throw new IOException("回读发现多余数据，已取消保存。");
                }
                // 同目录改名不覆盖已有文件，包括校验期间新出现的目标。
                System.IO.File.Move(temp, target);
                created = false;
                return tail;
            }
            finally { if (created) System.IO.File.Delete(temp); }
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly Input[] inputs = new Input[2];
        private readonly PictureBox[] views = new PictureBox[2];
        private readonly Label[] descriptions = new Label[2];
        private readonly Label status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        private readonly Button save = new Button { Text = "另存为新卡…", Dock = DockStyle.Fill, Enabled = false };
        private const string Filter = "PNG 文件 (*.png)|*.png";

        public MainForm()
        {
            Text = "KK / KKS 角色卡预览替换";
            Font = new Font("Microsoft YaHei UI", 10F);
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(664, 584);
            MinimumSize = new Size(580, 480);
            BackColor = Color.White;
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 2, RowCount = 5 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            Controls.Add(grid);
            AddPicker(grid, 0, "选择原角色卡…", "将 KK / KKS 角色卡拖到左侧");
            AddPicker(grid, 1, "选择新预览图…", "将同尺寸的纯 PNG 拖到右侧");
            grid.Controls.Add(status, 0, 3);
            grid.SetColumnSpan(status, 2);
            grid.Controls.Add(new Label { Text = "只换预览，保留原卡和角色数据。", Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.DimGray }, 0, 4);
            grid.Controls.Add(save, 1, 4);
            save.Click += SaveAs;
            UpdateStatus();
        }

        private void AddPicker(TableLayoutPanel grid, int index, string title, string hint)
        {
            var pick = new Button { Dock = DockStyle.Fill, Text = title };
            var view = new PictureBox { Dock = DockStyle.Fill, BackColor = Color.FromArgb(239, 243, 247),
                SizeMode = PictureBoxSizeMode.Zoom, AllowDrop = true, AccessibleName = title };
            views[index] = view;
            descriptions[index] = new Label { Text = hint, AutoEllipsis = true, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false };
            grid.Controls.Add(pick, index, 0);
            grid.Controls.Add(view, index, 1);
            grid.Controls.Add(descriptions[index], index, 2);
            pick.Click += delegate
            {
                using (var dialog = new OpenFileDialog { Title = title, Filter = Filter, RestoreDirectory = true })
                    if (dialog.ShowDialog(this) == DialogResult.OK) SelectImage(index, dialog.FileName);
            };
            view.DragEnter += delegate(object sender, DragEventArgs e)
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                e.Effect = files != null && files.Length == 1 ? DragDropEffects.Copy : DragDropEffects.None;
            };
            view.DragDrop += delegate(object sender, DragEventArgs e)
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length == 1) SelectImage(index, files[0]);
            };
        }

        private void SelectImage(int index, string path)
        {
            views[index].Image = null;
            if (inputs[index] != null) inputs[index].Dispose();
            inputs[index] = null;
            descriptions[index].Text = "请重新选择文件";
            try
            {
                var input = new Input(path, index == 0);
                inputs[index] = input;
                views[index].Image = input.Image;
                descriptions[index].Text = input.Kind + "    " + input.Dimensions + "\r\n" + Path.GetFileName(path);
                UpdateStatus();
            }
            catch (Exception ex) { save.Enabled = false; Report(ex.Message, true); }
        }

        private void UpdateStatus()
        {
            bool both = inputs[0] != null && inputs[1] != null;
            save.Enabled = both && inputs[0].Image.Size == inputs[1].Image.Size;
            if (!both) Report(inputs[0] == null ? "请选择原角色卡。" : "请选择 " + inputs[0].Dimensions + " 像素的预览图。", false);
            else if (!save.Enabled) Report("尺寸不符。请换成 " + inputs[0].Dimensions + " 像素的图片。", true);
            else Report("尺寸一致。请选择一个尚不存在的 PNG 文件名。", false);
        }

        private void Report(string message, bool error)
        {
            status.UseMnemonic = false;
            status.ForeColor = error ? Color.Firebrick : Color.FromArgb(15, 91, 91);
            status.Text = message;
        }

        private void SaveAs(object sender, EventArgs args)
        {
            using (var dialog = new SaveFileDialog { Title = "另存为新角色卡", Filter = Filter, DefaultExt = "png",
                RestoreDirectory = true, OverwritePrompt = false, FileName = Path.GetFileNameWithoutExtension(inputs[0].File.Name) + "_新预览.png" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    long bytes = Writer.Save(inputs[0], inputs[1], dialog.FileName);
                    Report("已保存，卡尾 " + bytes + " 字节逐一核对一致。\r\n" + dialog.FileName, false);
                }
                catch (Exception ex) { Report("保存失败。" + ex.Message, true); }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                foreach (Input input in inputs) if (input != null) input.Dispose();
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        private static int Result(int code, string message)
        {
            try
            {
                var stream = code == 0 ? Console.OpenStandardOutput() : Console.OpenStandardError();
                byte[] bytes = Encoding.UTF8.GetBytes(message + Environment.NewLine);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
            catch (IOException) { }
            return code;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
                return 0;
            }
            if (args.Length != 3 || Array.Exists(args, string.IsNullOrWhiteSpace))
                return Result(2, "用法  CardPreview.exe 原角色卡.png 新预览.png 新角色卡.png");
            try
            {
                using (var card = new Input(args[0], true))
                using (var image = new Input(args[1], false))
                {
                    long length = Writer.Save(card, image, args[2]);
                    return Result(0, "已保存 " + card.Kind + " 新卡，预览 " + image.Dimensions + "，卡尾 " + length + " 字节逐一核对一致。");
                }
            }
            catch (Exception ex) { return Result(1, "失败。" + ex.Message); }
        }
    }
}
