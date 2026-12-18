// 处理规范化直通道 BGRA 像素。界面预览、归档和外部导出分开。
static partial class Px
{
    // 输入桌面矩形，填充调用方的缓冲，非零表示成功。
    [DllImport("pxcore")]
    static extern int px_freeze(int x, int y, int w, int h, [Out] byte[] pixels, UIntPtr length);
    // 输入相同尺寸的两帧，返回新增行数，负数表示需要手动对齐。
    [DllImport("pxcore")]
    static extern int px_shift(byte[] a, byte[] b, int w, int h);
    // 按特效、中心和强度写入结果缓冲，不修改原图。
    [DllImport("pxcore")]
    static extern int px_fx(byte[] from, [Out] byte[] to, int w, int h, int kind, int x, int y, int strength);
    // 返回无损 JPEG XL 编码长度，写出位于 Rust 堆的字节地址；完成后释放一次。
    [DllImport("pxcore")]
    static extern UIntPtr px_jxl(byte[] source, int w, int h, out IntPtr output);
    [DllImport("pxcore")]
    static extern void px_release(IntPtr data, UIntPtr count);
    // 传入 BGRA 数据、尺寸及行距，返回字节数及由 WebPFree 释放的编码内存。
    [DllImport("libwebp-7")]
    static extern UIntPtr WebPEncodeLosslessBGRA(byte[] bgra, int w, int h, int stride, out IntPtr output);
    [DllImport("libwebp-7")]
    static extern UIntPtr WebPEncodeBGRA(byte[] bgra, int w, int h, int stride, float quality, out IntPtr output);
    // 读取 WebP 头返回尺寸，解码函数分配 BGRA 内存，失败返回空。
    [DllImport("libwebp-7")]
    static extern int WebPGetInfo(byte[] data, UIntPtr length, out int w, out int h);
    [DllImport("libwebp-7")]
    static extern IntPtr WebPDecodeBGRA(byte[] data, UIntPtr length, out int w, out int h);
    // 归还 WebP 库分配的地址，无返回值。
    [DllImport("libwebp-7")]
    static extern void WebPFree(IntPtr p);
    // 使用指定级别压缩字节，实际大小由 length 回写，0 表示成功。
    [DllImport("zlib1")]
    static extern int compress2([Out] byte[] target, ref uint length, byte[] bytes, uint size, int level);
    // 累加 PNG 数据块的 CRC，返回无符号校验值。
    [DllImport("zlib1")]
    static extern uint crc32(uint crc, byte[] bytes, uint size);
    // 检查宽高与乘积，返回所需字节数；拒绝过大的源图。
    static int Capacity(int w, int h)
    {
        if (w < 1 || h < 1 || w > 65535 || h > 65535 || (long)w * h > 64000000)
            throw new InvalidDataException("画面太大或尺寸无效，请缩小到 6400 万像素以内。");
        return w * h * 4;
    }
    // 从紧密排列的缓冲创建独立图，冻结后允许后台读取。
    static Bmp Bitmap(int w, int h, byte[] bytes)
    {
        if (bytes.Length != Capacity(w, h))
            throw new InvalidDataException("像素不完整");
        var b = Bmp.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bytes, w * 4);
        b.Freeze();
        return b;
    }
    // 按原尺寸读取图像，必要时转换颜色布局，返回新数组。
    static byte[] Raw(Bmp b)
    {
        var buf = new byte[Capacity(b.PixelWidth, b.PixelHeight)];
        if (b.Format != PixelFormats.Bgra32)
            b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
        b.CopyPixels(buf, b.PixelWidth * 4, 0);
        return buf;
    }
    // 输入虚拟屏幕物理矩形，返回不含控件的冻结图，捕获失败抛错。
    static Bmp Freeze(D.Rectangle r)
    {
        var a = new byte[Capacity(r.Width, r.Height)];
        if (px_freeze(r.X, r.Y, r.Width, r.Height, a, (UIntPtr)a.Length) == 0)
            throw new IOException("屏幕暂时无法捕获。");
        return Bitmap(r.Width, r.Height, a);
    }
    // 在新缓冲渲染特效，参数为模式、中心与强度，源图保持原状。
    static Bmp Fx(Bmp b, int kind, int x, int y, int strength)
    {
        var a = Raw(b);
        var dst = new byte[a.Length];
        if (px_fx(a, dst, b.PixelWidth, b.PixelHeight, kind, x, y, strength) == 0)
            throw new IOException("无法处理该图片。");
        return Bitmap(b.PixelWidth, b.PixelHeight, dst);
    }
    // 在离屏绘图上下文执行传入的绘制，返回不包含选择手柄的图。
    static Bmp Draw(int w, int h, Action<DrawingContext> draw)
    {
        Capacity(w, h);
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var c = v.RenderOpen()) draw(c);
        var rt = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rt.Render(v);
        rt.Freeze();
        return rt;
    }
    // 裁剪后复制选区，释放整幅屏幕引用。
    static Bmp Crop(Bmp b, int x, int y, int w, int h) => Bitmap(w, h, Raw(new CroppedBitmap(b, new Int32Rect(x, y, w, h))));
    // 根据比例生成独立缩放图，原尺寸时返回源对象，无写入。
    static Bmp Resize(Bmp b, double scale)
    {
        if (Math.Abs(scale - 1) < 0.00001)
            return b;
        int w = Math.Max(1, (int)Math.Round(b.PixelWidth * scale)), h = Math.Max(1, (int)Math.Round(b.PixelHeight * scale));
        return Draw(w, h,
                    c =>
                    { c.DrawImage(b, new Rect(0, 0, w, h)); });
    }
    // 以旋转角和水平/垂直镜像参数变换像素，返回独立副本。
    static Bmp Turn(Bmp b, int angle, bool flip = false, bool vertical = false)
    {
        var m = Matrix.Identity;
        m.Scale(flip ? -1 : 1, vertical ? -1 : 1);
        m.Rotate(angle);
        var r = new TransformedBitmap(b, new MatrixTransform(m));
        return Bitmap(r.PixelWidth, r.PixelHeight, Raw(r));
    }
    // 读取编码字节，根据签名选择解码器，避免文件锁和无界分配。
    static Bmp Decode(byte[] bytes)
    {
        if (Jxl.Matches(bytes))
            return Jxl.Expand(bytes);
        if (bytes.Length > 12 && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP")
        {
            UIntPtr n = (UIntPtr)bytes.Length;
            if (WebPGetInfo(bytes, n, out int w, out int h) == 0)
                throw new InvalidDataException("WebP 已损坏");
            var a = new byte[Capacity(w, h)];
            IntPtr p = WebPDecodeBGRA(bytes, n, out w, out h);
            if (p == IntPtr.Zero)
                throw new InvalidDataException("无法解码 WebP");
            try
            {
                Marshal.Copy(p, a, 0, a.Length);
                return Bitmap(w, h, a);
            }
            finally
            {
                WebPFree(p);
            }
        }
        using var stream = new MemoryStream(bytes, false);
        var f = BitmapDecoder
                    .Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
                            BitmapCacheOption.OnDemand)
                    .Frames[0];
        return Bitmap(f.PixelWidth, f.PixelHeight, Raw(f));
    }
    // 以自适应行差分和指定压缩等级编码无损 PNG，返回完整文件，不写临时目录。
    static byte[] Png(Bmp b, int level = 6)
    {
        int w = b.PixelWidth, h = b.PixelHeight, stride = w * 4;
        var a = Raw(b);
        var rows = new byte[a.Length + h];
        for (int y = 0; y < h; y++)
        {
            int s = y * stride, t = s + y;
            rows[t++] = (byte)(y == 0 ? 1 : 2);
            for (int x = 0; x < stride; x++)
            {
                int p = s + (x % 2 == 0 ? x ^ 2 : x);
                rows[t + x] = unchecked((byte)(a[p] - (y > 0 ? a[p - stride] : x >= 4 ? a[p - 4] : 0)));
            }
        }
        uint length = (uint)(rows.Length * 1.01 + 128);
        byte[] z = new byte[length];
        if (compress2(z, ref length, rows, (uint)rows.Length, level) != 0)
            throw new IOException("PNG 压缩失败");
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        // 将整数转为 PNG 规定的网络字节序，不修改输入。
        byte[] Big(uint n) => BitConverter.GetBytes(n).Reverse().ToArray();
        // 追加一个带长度、类型与 CRC 的数据块到内存流。
        void Part(string key, byte[] content, uint n)
        {
            byte[] name = Encoding.ASCII.GetBytes(key);
            bw.Write(Big(n));
            bw.Write(name);
            bw.Write(content, 0, (int)n);
            bw.Write(Big(crc32(crc32(0, name, 4), content, n)));
        }
        bw.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        Part("IHDR", Big((uint)w).Concat(Big((uint)h)).Concat(new byte[] { 8, 6, 0, 0, 0 }).ToArray(), 13);
        Part("IDAT", z, length);
        Part("IEND", Array.Empty<byte>(), 0);
        return ms.ToArray();
    }
    // 将图片副本按格式、质量和无损选项编码。JPEG/BMP 使用白底。
    static byte[] Encode(Bmp b, string fmt, int quality = 95, bool lossless = true, int png = 6)
    {
        int w = b.PixelWidth, h = b.PixelHeight;
        switch (fmt.ToLowerInvariant().TrimStart('.'))
        {
        case "png":
            return Png(b, png);
        case "jxl": {
            if (!lossless)
                return Jxl.Compress(b, quality);
            var length = px_jxl(Raw(b), w, h, out var encoded);
            if (length == UIntPtr.Zero)
                throw new IOException("无法编码此 JPEG XL 图片，请尝试 PNG。");
            try
            {
                var bytes = new byte[checked((int)length.ToUInt64())];
                Marshal.Copy(encoded, bytes, 0, bytes.Length);
                return bytes;
            }
            finally
            {
                px_release(encoded, length);
            }
        }
        case "webp":
            IntPtr p;
            int size = checked((int)(lossless ? WebPEncodeLosslessBGRA(Raw(b), w, h, w * 4, out p)
                                              : WebPEncodeBGRA(Raw(b), w, h, w * 4, quality, out p))
                                   .ToUInt64());
            if (p == IntPtr.Zero)
                throw new IOException("WebP 编码失败");
            try
            {
                var arr = new byte[size];
                Marshal.Copy(p, arr, 0, size);
                return arr;
            }
            finally
            {
                WebPFree(p);
            }
        case "jpg":
        case "jpeg":
        case "bmp":
            Bmp flat = Draw(w, h,
                            c =>
                            {
                                var r = new Rect(0, 0, w, h);
                                c.DrawRectangle(Brushes.White, null, r);
                                c.DrawImage(b, r);
                            });
            BitmapEncoder enc = fmt.TrimStart('.').ToLower() == "bmp" ? new BmpBitmapEncoder()
                                                                      : new JpegBitmapEncoder { QualityLevel = quality };
            enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(flat, PixelFormats.Bgr24, null, 0)));
            using (var stream = new MemoryStream())
            {
                enc.Save(stream);
                return stream.ToArray();
            }
        default:
            throw new NotSupportedException("当前未提供这个格式的编码器。");
        }
    }
    // 文件同目录写完并刷盘后才发布，默认追加序号，配置文件可显式替换。返回实际路径。
    static string Atomic(string path, byte[] data, bool replace = false)
    {
        path = Path.GetFullPath(path);
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".part", dst = path;
        try
        {
            using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                f.Write(data, 0, data.Length);
                f.Flush(true);
            }
            if (replace && File.Exists(path))
                File.Replace(tmp, path, null);
            else
            {
                for (int i = 2; File.Exists(dst); i++)
                    dst = Path.Combine(Path.GetDirectoryName(path),
                                       Path.GetFileNameWithoutExtension(path) + " (" + i + ")" + Path.GetExtension(path));
                File.Move(tmp, dst);
            }
            return dst;
        }
        finally
        {
            if (File.Exists(tmp))
                File.Delete(tmp);
        }
    }
    // 从底图坐标采样边长 n 的正方形，边缘仅统计有效像素，返回桌面合成色。
    static Color Sample(Bmp b, int x, int y, int n = 1)
    {
        if (b.Format != PixelFormats.Bgra32)
            b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
        x = (int)Clamp(x, 0, b.PixelWidth - 1);
        y = (int)Clamp(y, 0, b.PixelHeight - 1);
        int left = Math.Max(0, x - n / 2), top = Math.Max(0, y - n / 2), w = Math.Min(b.PixelWidth, x + n / 2 + 1) - left,
            h = Math.Min(b.PixelHeight, y + n / 2 + 1) - top;
        var a = new byte[w * h * 4];
        b.CopyPixels(new Int32Rect(left, top, w, h), a, w * 4, 0);
        int red = 0, green = 0, blue = 0, alpha = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            alpha += a[i + 3];
            blue += a[i];
            green += a[i + 1];
            red += a[i + 2];
        }
        return Color.FromArgb((byte)(alpha / (w * h)), (byte)(red / (w * h)), (byte)(green / (w * h)),
                              (byte)(blue / (w * h)));
    }
    // 从缩略图直方图提取彼此有区分的主色，按频率排序，返回最多六种颜色。
    static Color[] Palette(Bmp b)
    {
        var a = Raw(Resize(b, Math.Min(1, 125.0 / Math.Max(b.PixelWidth, b.PixelHeight))));
        var groups = Enumerable.Range(0, a.Length / 4)
                         .Where(i => a[i * 4 + 3] > 100)
                         .GroupBy(i => (a[4 * i] >> 5) + ((a[4 * i + 1] >> 5) << 3) + ((a[4 * i + 2] >> 5) << 6))
                         .OrderByDescending(g => g.Count());
        var list = new List<Color>();
        foreach (var g in groups)
        {
            var c = Color.FromRgb((byte)g.Average(i => a[i * 4 + 2]), (byte)g.Average(i => a[i * 4 + 1]),
                                  (byte)g.Average(i => a[i * 4]));
            if (list.All(k => Math.Abs(c.R - k.R) + Math.Abs(c.G - k.G) + Math.Abs(c.B - k.B) > 70))
                list.Add(c);
            if (list.Count == 6)
                break;
        }
        if (list.Count == 0)
            list.Add(Colors.SlateBlue);
        return list.ToArray();
    }
}
