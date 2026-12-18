// 用户选择的离线语言模型。只接受公开发行的已知模型文件，不安装系统语言包、不执行外部命令。
static partial class Px
{
    const string tess = "tesseract50.dll";
    static string ModelRoot => Path.Combine(Root, "models");
    static readonly Dictionary<string, string> Models =
        new() { ["eng"] = "7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2",
                ["chi_sim"] = "A5FCB6F0DB1E1D6D8522F39DB4E848F05984669172E584E8D76B6B3141E1F730",
                ["chi_tra"] = "529C5B5797D64B126065CD55F2BB4C7FD7B15790798091B1FF259941A829330B" };
    // 仅创建和释放本进程内的 OCR 句柄；初始化时传入模型目录及语言组合，返回零表示成功。
    [DllImport(tess)]
    static extern IntPtr TessBaseAPICreate();
    [DllImport(tess)]
    static extern void TessBaseAPIDelete(IntPtr handle);
    [DllImport(tess)]
    static extern int TessBaseAPIInit3(IntPtr handle, string folder, string language);
    // 输入连续灰度像素、尺寸、像素大小和步长。识别返回状态，结果保存在给定句柄中。
    [DllImport(tess)]
    static extern void TessBaseAPISetImage(IntPtr engine, byte[] data, int w, int h, int bpp, int stride);
    [DllImport(tess)]
    static extern int TessBaseAPIRecognize(IntPtr engine, IntPtr monitor);
    // 从给定识别器取得行迭代器；每次 Next 前进一个层级，Delete 仅回收迭代器。
    [DllImport(tess)]
    static extern IntPtr TessBaseAPIGetIterator(IntPtr engine);
    [DllImport(tess)]
    static extern IntPtr TessResultIteratorGetPageIterator(IntPtr rows);
    [DllImport(tess)]
    static extern int TessResultIteratorNext(IntPtr rows, int level);
    [DllImport(tess)]
    static extern void TessResultIteratorDelete(IntPtr rows);
    // 从当前行读取引擎给出的置信度，范围为 0 到 100，调用不移动迭代器。
    [DllImport(tess)]
    static extern float TessResultIteratorConfidence(IntPtr rows, int level);
    // 对给定行取得四边和 UTF-8 文本，文本使用原库函数释放。
    [DllImport(tess)]
    static extern int TessPageIteratorBoundingBox(IntPtr page, int level, out int l, out int t, out int r, out int b);
    [DllImport(tess)]
    static extern IntPtr TessResultIteratorGetUTF8Text(IntPtr rows, int level);
    [DllImport(tess)]
    static extern void TessDeleteText(IntPtr p);
    // 输入模型代号和数据，返回固定版本校验是否一致，未知来源不传递给识别器。
    static bool ModelValid(string code, byte[] data)
    {
        if (!Models.TryGetValue(code, out var hash) || data.Length > 6000000)
            return false;
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "") == hash;
    }
    // 根据内置文件名写入独立目录。已有相同文件保持不变，内存模式不落盘。
    static void ImportModel(string code, byte[] data)
    {
        if (memory || !ModelValid(code, data))
            throw new InvalidDataException(L("仅接受 tessdata_fast 4.1.0 原版文件，或当前目录只读。",
                                             "Use the original tessdata_fast 4.1.0 file in a writable data folder."));
        Directory.CreateDirectory(ModelRoot);
        if ((File.GetAttributes(ModelRoot) & FileAttributes.ReparsePoint) != 0)
            throw new IOException(L("请使用本地模型目录。", "Use a local model directory."));
        Atomic(Path.Combine(ModelRoot, code + ".traineddata"), data, true);
    }
    // 返回已安装的语言和中英组合；不扫描任意外部目录。
    static string[] AvailableLanguages()
    {
        var all = Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList();
        if (all.Any(s => s.StartsWith("zh")) && all.Any(s => s.StartsWith("en")))
            all.Insert(0, "中文 + English");
        var found = Models.Keys.Where(s => File.Exists(Path.Combine(ModelRoot, s + ".traineddata"))).ToList();
        foreach (var code in found)
        {
            all.Add("Local/" + code);
            if (code != "eng" && found.Contains("eng"))
                all.Add("Local/" + code + "+eng");
        }
        return all.ToArray();
    }
    // 仅在识别工作进程内调用。模型目录作为进程工作目录，可兼容 Unicode 安装路径。
    static List<(string text, Rect box, double confidence)> LocalText(Bmp image, string code, double factor)
    {
        int initialWidth = image.PixelWidth, initialHeight = image.PixelHeight;
        if (factor != 1)
            image = Resize(image, factor);
        foreach (string name in code.Split('+'))
        {
            if (!Models.ContainsKey(name))
                throw new InvalidDataException();
            string file = name + ".traineddata";
            if (new FileInfo(file).Length > 6000000 || !ModelValid(name, File.ReadAllBytes(file)))
                throw new InvalidDataException();
        }
        var result = new List<(string text, Rect box, double confidence)>();
        var h = TessBaseAPICreate();
        if (h == IntPtr.Zero)
            throw new OutOfMemoryException();
        try
        {
            if (TessBaseAPIInit3(h, ".", code) != 0)
                throw new InvalidDataException();
            int w = image.PixelWidth, height = image.PixelHeight;
            var bytes = Raw(image);
            var gray = new byte[w * height];
            for (int i = 0; i < gray.Length; i++)
            {
                int j = i * 4;
                int y = (bytes[j] * 29 + bytes[j + 1] * 150 + bytes[j + 2] * 77) >> 8;
                gray[i] = (byte)(255 - (255 - y) * bytes[j + 3] / 255);
            }
            TessBaseAPISetImage(h, gray, w, height, 1, w);
            if (TessBaseAPIRecognize(h, IntPtr.Zero) != 0)
                throw new InvalidOperationException();
            var it = TessBaseAPIGetIterator(h);
            if (it == IntPtr.Zero)
                return result;
            try
            {
                var page = TessResultIteratorGetPageIterator(it);
                do
                {
                    if (TessPageIteratorBoundingBox(page, 2, out int x, out int y, out int r, out int bottom) == 0)
                        continue;
                    var p = TessResultIteratorGetUTF8Text(it, 2);
                    if (p == IntPtr.Zero)
                        continue;
                    try
                    {
                        int n = 0;
                        while (n < 1048576 && Marshal.ReadByte(p, n) != 0)
                            n++;
                        var buf = new byte[n];
                        Marshal.Copy(p, buf, 0, n);
                        var line = Encoding.UTF8.GetString(buf).Trim();
                        if (line != "")
                            result.Add(
                                (line,
                                 new Rect(x * (double)initialWidth / w, y * (double)initialHeight / height,
                                          (r - x) * (double)initialWidth / w, (bottom - y) * (double)initialHeight / height),
                                 TessResultIteratorConfidence(it, 2)));
                    }
                    finally
                    {
                        TessDeleteText(p);
                    }
                } while (TessResultIteratorNext(it, 2) != 0);
            }
            finally
            {
                TessResultIteratorDelete(it);
            }
        }
        finally
        {
            TessBaseAPIDelete(h);
        }
        return result;
    }
    // 创建语言资源管理页；网络仅在用户选择下载且明确确认以后访问指定的公开项目。
    static void ManageModels(Action updated = null)
    {
        var w = new Shell(L("离线模型", "Offline models"), 695, 487);
        var rows = Stack(false);
        var note = Txt(L("支持 tessdata_fast 4.1.0。导入同名 .traineddata 文件即可断网使用。",
                         "Import matching .traineddata files from tessdata_fast 4.1.0 for offline use."),
                       13, Muted);
        note.TextWrapping = TextWrapping.Wrap;
        bool busy = false;
        // 在本地解析或经确认下载一个已知模型；下载失败或校验不符不修改旧模型。
        async void Add(string code, bool download)
        {
            if (busy)
                return;
            var file = code + ".traineddata";
            try
            {
                byte[] bytes;
                busy = true;
                rows.IsEnabled = false;
                if (download)
                {
                    if (!Ask(L($"从 GitHub 获取 {file}？只下载模型，不发送截图。",
                               $"Download {file} from GitHub? Screenshots stay on your PC.")))
                        return;
                    note.Text = L("正在下载…", "Downloading…");
                    using var client = new System.Net.Http.HttpClient { MaxResponseContentBufferSize = 6000000,
                                                                        Timeout = TimeSpan.FromSeconds(50) };
                    bytes = await client.GetByteArrayAsync(
                        "https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/4.1.0/" + file);
                }
                else
                {
                    var dialog = new OpenFileDialog { FileName = file, Filter = file + "|" + file, RestoreDirectory = true };
                    if (dialog.ShowDialog(w) != true)
                        return;
                    if (new FileInfo(dialog.FileName).Length > 6000000)
                        throw new InvalidDataException(file);
                    bytes = File.ReadAllBytes(dialog.FileName);
                }
                if (!w.IsVisible)
                    return;
                ImportModel(code, bytes);
                note.Text = L("已验证并安装 ", "Verified and installed ") + file;
                RenderList();
            }
            catch (Exception ex)
            {
                note.Text = T(ex.Message);
            }
            finally
            {
                busy = false;
                rows.IsEnabled = !memory;
            }
        }
        // 只修改已知模型并按文件大小显示状态；删除前需要独立确认。
        void RenderList()
        {
            rows.Children.Clear();
            foreach (var key in Models.Keys)
            {
                string title = key == "eng" ? "English" : key == "chi_sim" ? "简体中文" : "繁體中文";
                var file = new FileInfo(Path.Combine(ModelRoot, key + ".traineddata"));
                var buttons = Stack(true, Btn(L("导入", "Import"), () => Add(key, false)),
                                    Btn(L("下载", "Download"), () => Add(key, true), "保存", !file.Exists));
                if (file.Exists)
                    buttons.Children.Add(Tool("删除", L("移除模型", "Remove model"),
                                              () =>
                                              {
                                                  if (!Ask(L("移除本机模型 ", "Remove local model ") + file.Name + "?"))
                                                      return;
                                                  if ((File.GetAttributes(ModelRoot) & FileAttributes.ReparsePoint) != 0 ||
                                                      !ModelValid(key, File.ReadAllBytes(file.FullName)))
                                                      throw new IOException(file.Name);
                                                  file.Delete();
                                                  RenderList();
                                                  updated?.Invoke();
                                              }));
                var line = Stack(false, Txt(title, 15, Ink, true),
                                 Pad(Txt(file.Name + (file.Exists ? "   ·   " + SizeOf(file.Length) : ""), 12, Muted), 0, 4));
                rows.Children.Add(Pad(Box(Pair(line, buttons), Paper, 11, 12), 0, 0, 0, 9));
            }
        }
        w.Host.Children.Add(
            Scroll(Pad(Stack(false, Txt(L("语言资源", "Language packs"), 19, Ink, true), Pad(note, 0, 10, 0, 18), rows), 23,
                       12, 23, 16)));
        rows.IsEnabled = !memory;
        if (memory)
            note.Text = L("仅内存模式无法安装资源。", "Model installation needs writable storage.");
        RenderList();
        w.Closed += (o, e) => updated?.Invoke();
        w.Show();
    }
}