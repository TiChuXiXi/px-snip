// JPEG XL 读取与有损输出。无损输出沿用原有 Rust 路径，导出预览与重新打开共用同一实际解码器。
static partial class Px
{
    static class Jxl
    {
        const string dll = "jxl.dll";
        [StructLayout(LayoutKind.Sequential, Size = 512)]
        struct Header
        {
            public uint container, w, h, bits, exp;
            public float peak, minimum;
            public uint relative;
            public float linear;
            public uint original, preview, animated, orientation, colors, extra, alpha;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Layout
        {
            public uint channels, type, endian;
            public UIntPtr alignment;
        }
        [StructLayout(LayoutKind.Sequential, Size = 512)]
        struct EncodingInfo
        {
            public int space;
        }
        // 传入空内存管理器，返回独立解码器。Destroy 释放该实例所有资源。
        [DllImport(dll)]
        static extern IntPtr JxlDecoderCreate(IntPtr memory);
        [DllImport(dll)]
        static extern void JxlDecoderDestroy(IntPtr decoder);
        // 设定目标事件和输入内存，返回解码状态。CloseInput 表示所有字节均已提交。
        [DllImport(dll)]
        static extern int JxlDecoderSubscribeEvents(IntPtr d, int events);
        [DllImport(dll)]
        static extern int JxlDecoderSetInput(IntPtr d, IntPtr input, UIntPtr bytes);
        [DllImport(dll)]
        static extern void JxlDecoderCloseInput(IntPtr d);
        // 推进到下一个事件，读取经过方向校正的尺寸信息并绑定输出内存。返回值是解码状态。
        [DllImport(dll)]
        static extern int JxlDecoderProcessInput(IntPtr d);
        [DllImport(dll)]
        static extern int JxlDecoderGetBasicInfo(IntPtr d, out Header info);
        [DllImport(dll)]
        static extern int JxlDecoderSetImageOutBuffer(IntPtr d, ref Layout layout, IntPtr buffer, UIntPtr size);
        // 传入可选内存管理器并取得独立编码器。释放时使所有帧设置失效。
        [DllImport(dll)]
        static extern IntPtr JxlEncoderCreate(IntPtr memory);
        [DllImport(dll)]
        static extern void JxlEncoderDestroy(IntPtr e);
        // 写入默认图像参数或色域；Set 接口把给定参数复制到编码器并返回执行状态。
        [DllImport(dll)]
        static extern void JxlEncoderInitBasicInfo(out Header info);
        [DllImport(dll)]
        static extern int JxlEncoderSetBasicInfo(IntPtr e, ref Header info);
        [DllImport(dll)]
        static extern void JxlColorEncodingSetToSRGB(out EncodingInfo info, int gray);
        [DllImport(dll)]
        static extern int JxlEncoderSetColorEncoding(IntPtr e, ref EncodingInfo info);
        // 生成帧级选项，将用户质量映射为感知距离。传入选项指针和对应值，设置成功返回零。
        [DllImport(dll)]
        static extern IntPtr JxlEncoderFrameSettingsCreate(IntPtr e, IntPtr other);
        [DllImport(dll)]
        static extern float JxlEncoderDistanceFromQuality(float quality);
        [DllImport(dll)]
        static extern int JxlEncoderSetFrameDistance(IntPtr settings, float distance);
        [DllImport(dll)]
        static extern int JxlEncoderFrameSettingsSetOption(IntPtr settings, int option, long value);
        // 输入完整 RGBA 像素和长度，返回状态。封闭输入后分段写出并更新剩余空间。
        [DllImport(dll)]
        static extern int JxlEncoderAddImageFrame(IntPtr settings, ref Layout format, byte[] rgba, UIntPtr bytes);
        [DllImport(dll)]
        static extern void JxlEncoderCloseInput(IntPtr e);
        [DllImport(dll)]
        static extern int JxlEncoderProcessOutput(IntPtr e, ref IntPtr output, ref UIntPtr space);
        // 匹配裸码流与容器头部，不依赖用户选择的文件扩展名。
        public static bool Matches(byte[] bytes) => bytes.Length >= 2 && bytes[0] == 255 && bytes[1] == 10 ||
                                                    bytes.Length >= 12 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0 &&
                                                        bytes[3] == 12 && Encoding.ASCII.GetString(bytes, 4, 4) == "JXL ";
        // 原位交换独立缓冲的蓝红通道，不修改源位图。
        static void Swap(byte[] buffer)
        {
            for (int i = 0; i < buffer.Length; i += 4)
                (buffer[i], buffer[i + 2]) = (buffer[i + 2], buffer[i]);
        }
        // 读取单幅图像，先校验面积再分配缓冲。返回冻结位图，码流错误时明确报错。
        public static Bmp Expand(byte[] file)
        {
            IntPtr d;
            try
            {
                d = JxlDecoderCreate(IntPtr.Zero);
            }
            catch (Exception e) when (LinkError(e))
            {
                throw new InvalidOperationException(ComponentError("JPEG XL"), e);
            }
            if (d == IntPtr.Zero)
                throw new OutOfMemoryException();
            var input = GCHandle.Alloc(file, GCHandleType.Pinned);
            GCHandle output = default;
            try
            {
                if (JxlDecoderSubscribeEvents(d, 0x1040) != 0 ||
                    JxlDecoderSetInput(d, input.AddrOfPinnedObject(), (UIntPtr)file.Length) != 0)
                    throw new InvalidDataException("JPEG XL");
                JxlDecoderCloseInput(d);
                int w = 0, h = 0;
                byte[] pixels = null;
                var fmt = new Layout { channels = 4, type = 2 };
                while (true)
                {
                    int code = JxlDecoderProcessInput(d);
                    if (code == 0x40 && JxlDecoderGetBasicInfo(d, out var header) == 0)
                    {
                        w = checked((int)header.w);
                        h = checked((int)header.h);
                        Capacity(w, h);
                    }
                    else if (code == 5 && !output.IsAllocated)
                    {
                        pixels = new byte[Capacity(w, h)];
                        output = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                        if (JxlDecoderSetImageOutBuffer(d, ref fmt, output.AddrOfPinnedObject(), (UIntPtr)pixels.Length) != 0)
                            throw new InvalidDataException("JPEG XL RGBA");
                    }
                    else if (code == 0x1000 && pixels != null)
                    {
                        Swap(pixels);
                        return Bitmap(w, h, pixels);
                    }
                    else
                        throw new InvalidDataException(
                            L("JPEG XL 格式不完整或不受支持。", "Incomplete or unsupported JPEG XL file."));
                }
            }
            finally
            {
                JxlDecoderDestroy(d);
                input.Free();
                if (output.IsAllocated)
                    output.Free();
            }
        }
        // 输入冻结底图与质量 1 到 100，返回真实的有损 JXL 文件内容，不改变原始分辨率。
        public static byte[] Compress(Bmp b, int quality)
        {
            IntPtr e;
            try
            {
                e = JxlEncoderCreate(IntPtr.Zero);
            }
            catch (Exception problem) when (LinkError(problem))
            {
                throw new InvalidOperationException(ComponentError("JPEG XL"), problem);
            }
            if (e == IntPtr.Zero)
                throw new OutOfMemoryException();
            // 将编码器错误转换为用户可理解的可恢复错误。
            void Ensure(int status)
            {
                if (status != 0)
                    throw new InvalidDataException(L("JPEG XL 编码失败。", "JPEG XL encoding failed."));
            }
            try
            {
                JxlEncoderInitBasicInfo(out var info);
                info.w = (uint)b.PixelWidth;
                info.h = (uint)b.PixelHeight;
                info.bits = 8;
                info.colors = 3;
                info.extra = 1;
                info.alpha = 8;
                Ensure(JxlEncoderSetBasicInfo(e, ref info));
                JxlColorEncodingSetToSRGB(out var srgb, 0);
                Ensure(JxlEncoderSetColorEncoding(e, ref srgb));
                var frame = JxlEncoderFrameSettingsCreate(e, IntPtr.Zero);
                if (frame == IntPtr.Zero)
                    throw new OutOfMemoryException();
                Ensure(JxlEncoderFrameSettingsSetOption(frame, 0, 5));
                Ensure(JxlEncoderSetFrameDistance(
                    frame, Math.Max(.01f, JxlEncoderDistanceFromQuality((float)Clamp(quality, 1, 100)))));
                var fmt = new Layout { channels = 4, type = 2 };
                var pixels = Raw(b);
                Swap(pixels);
                Ensure(JxlEncoderAddImageFrame(frame, ref fmt, pixels, (UIntPtr)pixels.Length));
                JxlEncoderCloseInput(e);
                using var result = new MemoryStream();
                byte[] chunk = new byte[65536];
                var storage = GCHandle.Alloc(chunk, GCHandleType.Pinned);
                try
                {
                    while (true)
                    {
                        var address = storage.AddrOfPinnedObject();
                        var left = (UIntPtr)chunk.Length;
                        int state = JxlEncoderProcessOutput(e, ref address, ref left);
                        int n = chunk.Length - checked((int)left.ToUInt64());
                        result.Write(chunk, 0, n);
                        if (state == 0)
                            break;
                        if (state != 2 || n == 0 || result.Length > 300000000)
                            Ensure(1);
                    }
                    return result.ToArray();
                }
                finally
                {
                    storage.Free();
                }
            }
            finally
            {
                JxlEncoderDestroy(e);
            }
        }
    }
}
