// 离线识别进程。启动入口早于托盘、数据库和全局快捷键。匿名管道仅由当前父子进程持有。
static partial class Px
{
    static readonly System.Threading.SemaphoreSlim readerGate = new(1, 1);
    static Process reader;
    static int request;
    const int protocol = 0x50584F33;
    // 子进程接收一张目标图片并写回行文字及坐标。60 秒无新请求时释放整个工作进程。
    static int ReaderMain()
    {
        try
        {
            using var input = new BinaryReader(Console.OpenStandardInput());
            using var output = new BinaryWriter(Console.OpenStandardOutput());
            for (;;)
            {
                var pending = Task.Run(() => input.ReadInt32());
                if (!pending.Wait(TimeSpan.FromSeconds(60)))
                    return 0;
                if (pending.Result != protocol)
                    return 3;
                int id = input.ReadInt32(), w = input.ReadInt32(), h = input.ReadInt32();
                string lang = input.ReadString();
                double factor = input.ReadDouble();
                if (!(factor >= 1 && factor <= 2.5))
                    return 4;
                if (lang.Length > 96)
                    return 4;
                byte[] raw = input.ReadBytes(Capacity(w, h));
                if (raw.Length != Capacity(w, h))
                    return 5;
                output.Write(id);
                try
                {
                    var b = Bitmap(w, h, raw);
                    var lines = lang.StartsWith("Local/")
                                    ? LocalText(b, lang.Substring(6), factor)
                                    : Task.Run(() => SystemText(b, lang, factor)).GetAwaiter().GetResult();
                    output.Write(lines.Count);
                    foreach (var row in lines)
                    {
                        output.Write(row.text);
                        output.Write(row.box.X);
                        output.Write(row.box.Y);
                        output.Write(row.box.Width);
                        output.Write(row.box.Height);
                        output.Write(row.confidence);
                    }
                }
                catch (Exception error) when (LinkError(error))
                {
                    // 跨进程只返回错误码，绝不泄露模型路径或识别内容。
                    output.Write(-2);
                }
                catch (Exception)
                {
                    output.Write(-1);
                }
                finally
                {
                    Array.Clear(raw, 0, raw.Length);
                }
                output.Flush();
            }
        }
        catch (Exception)
        {
            return 0;
        }
    }
    // 仅结束本次会话创建的子进程，超时或无痕请求完成后立即回收。
    static void EndReader()
    {
        var child = reader;
        reader = null;
        if (child == null)
            return;
        try
        {
            if (!child.HasExited)
            {
                child.StandardInput.Close();
                if (!child.WaitForExit(200))
                    child.Kill();
            }
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            child.Dispose();
        }
    }
    // 在工作进程存活时重用它；语言目录变化后重新启动。返回的进程不接触用户图库。
    static Process Reader()
    {
        string root = Directory.Exists(ModelRoot) ? ModelRoot : Dir;
        if (reader != null && !reader.HasExited && reader.StartInfo.WorkingDirectory == root)
            return reader;
        EndReader();
        string binary = F.Application.ExecutablePath;
#if CHECKS
        // 发布验证只允许调用同目录内实际打包的应用，防止测试入口掩盖 GUI 子系统管道差异。
        if (Environment.GetEnvironmentVariable("PX_RELEASE_READER") == "1")
            binary = Path.Combine(Dir, "px-snip.exe");
#endif
        var info = new ProcessStartInfo(binary, "--ocr-worker") { WorkingDirectory = root, UseShellExecute = false,
                                                                  CreateNoWindow = true, RedirectStandardInput = true,
                                                                  RedirectStandardOutput = true };
        info.EnvironmentVariables.Remove("TESSDATA_PREFIX");
        return reader = Process.Start(info);
    }
    // 传入指定进程和选区，返回逐行结果。序列号防止重试时旧响应串入下一次请求。
    static List<(string text, Rect box, double confidence)> Exchange(Process child, Bmp b, string language, double factor)
    {
        int id = ++request;
        var output = new BinaryWriter(child.StandardInput.BaseStream, Encoding.UTF8, true);
        var input = new BinaryReader(child.StandardOutput.BaseStream, Encoding.UTF8, true);
        output.Write(protocol);
        output.Write(id);
        output.Write(b.PixelWidth);
        output.Write(b.PixelHeight);
        output.Write(language ?? "");
        output.Write(factor);
        var bytes = Raw(b);
        try
        {
            output.Write(bytes);
            output.Flush();
        }
        finally
        {
            Array.Clear(bytes, 0, bytes.Length);
        }
        if (input.ReadInt32() != id)
            throw new IOException("OCR");
        int n = input.ReadInt32();
        if (n == -2)
            throw new InvalidDataException(ComponentError("OCR"));
        if (n < 0 || n > 100000)
            throw new InvalidDataException(L("语言资源不可用，请更换语言或导入模型。",
                                             "Language unavailable. Choose another language or import a model."));
        var rows = new List<(string text, Rect box, double confidence)>();
        for (int i = 0; i < n; i++)
            rows.Add((input.ReadString(),
                      new Rect(input.ReadDouble(), input.ReadDouble(), input.ReadDouble(), input.ReadDouble()),
                      input.ReadDouble()));
        return rows;
    }
    // 调度单次识别。请求超时则只重置私有子进程，旧管道断开时允许重试一次。无痕进程单独启停。
    static async Task<List<(string text, Rect box, double confidence)>> ReadLines(
        Bmp b, string language = null, bool priv = false, System.Threading.CancellationToken cancel = default,
        double factor = 0)
    {
        await readerGate.WaitAsync(cancel);
        try
        {
            if (priv)
                EndReader();
            for (int attempt = 0;; attempt++)
            {
                cancel.ThrowIfCancellationRequested();
                var child = Reader();
                double requested = factor > 0 ? factor
                                              : (language?.StartsWith("Local/") == true ? 1
                                                 : b.PixelWidth < 650                   ? 2
                                                                                        : 1.25);
                var io = Task.Run(() => Exchange(child, b, language, requested));
                using var timeout = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(cancel);
                if (await Task.WhenAny(io, Task.Delay(30000, timeout.Token)) != io)
                {
                    EndReader();
                    try
                    {
                        await io;
                    }
                    catch (Exception)
                    {
                    }
                    cancel.ThrowIfCancellationRequested();
                    throw new TimeoutException(
                        L("取字超时，请缩小选区后重试。", "Recognition timed out. Try a smaller region."));
                }
                timeout.Cancel();
                try
                {
                    var result = await io;
                    cancel.ThrowIfCancellationRequested();
                    return result;
                }
                catch (IOException) when (attempt == 0)
                {
                    EndReader();
                }
            }
        }
        finally
        {
            if (priv)
                EndReader();
            readerGate.Release();
        }
    }
}
