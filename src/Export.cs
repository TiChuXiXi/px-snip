// 图片输入和输出。导出只对副本编码，系统剪贴板和本地历史独立反馈。
static partial class Px
{
    static readonly string[] Formats = { "PNG", "JPEG", "WebP", "BMP", "JXL" };
    static string ImageTypes => T("图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tiff;*.tif;*.jxl");
    // 按用户模板构建安全文件名，剔除不合法字符和目录穿越符号。
    static string FileTitle()
    {
        var now = DateTime.Now;
        string s = System.Text.RegularExpressions.Regex.Replace(
            cfg.Pattern, @"\{([yMdHhmsf_-]+)\}", m => now.ToString(m.Groups[1].Value, CultureInfo.InvariantCulture));
        foreach (char c in Path.GetInvalidFileNameChars())
            s = s.Replace(c, '_');
        s = s.Trim(' ', '.');
        return string.IsNullOrEmpty(s) ? "Screenshot_" + now.ToString("yyyyMMdd_HHmmss")
                                       : s.Substring(0, Math.Min(s.Length, 150));
    }
    // 用户显式选图，取消返回空，不记录最近文件。
    static string PickImage()
    {
        var dlg = new OpenFileDialog { Filter = ImageTypes, RestoreDirectory = true };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }
    // 从本地路径解码图片，预先检查文件大小。
    static Bmp LoadPic(string path)
    {
        if (new FileInfo(path).Length > 300000000)
            throw new IOException("文件过大。");
        return Decode(File.ReadAllBytes(path));
    }
    // 打开普通图或独立工程，返回内存对象且不改写原文件。
    static Doc LoadFile(string path) => Path.GetExtension(path).ToLowerInvariant() == ".pxsnip"
                                            ? Doc.Unpack(File.ReadAllBytes(path))
                                            : new Doc(LoadPic(path));
    // 从文件选择器进入编辑器，不写入历史。
    static void OpenFile()
    {
        var dlg = new OpenFileDialog { Filter = ImageTypes + T(";*.pxsnip|可编辑工程|*.pxsnip"), RestoreDirectory = true,
                                       Multiselect = true };
        if (dlg.ShowDialog() == true)
            foreach (var path in dlg.FileNames)
                new Editor(LoadFile(path)).Show();
    }
    // 从剪贴板读取 PNG 或位图。允许文字时将文字排成便签，失败时显示说明。
    static Bmp FromClipboard(bool text = false)
    {
        if (Clipboard.GetData("PNG") is MemoryStream ms)
            try
            {
                return Decode(ms.ToArray());
            }
            catch (InvalidDataException)
            {
            }
        if (Clipboard.ContainsImage())
        {
            Bmp b = Clipboard.GetImage();
            if (b != null)
            {
                var p = Raw(b);
                if (!Enumerable.Range(0, p.Length / 4).Any(i => p[i * 4 + 3] > 0))
                    for (int i = 3; i < p.Length; i += 4)
                        p[i] = 255;
                return Bitmap(b.PixelWidth, b.PixelHeight, p);
            }
        }
        if (text && Clipboard.ContainsText())
        {
            var t = TextRun(Clipboard.GetText(), 18, Paint("#312445"));
            t.MaxTextWidth = 560;
            t.MaxLineCount = 80;
            int w = (int)t.Width + 48, h = (int)t.Height + 48;
            return Draw(w, h,
                        c =>
                        {
                            c.DrawRectangle(Gradient("#FFFAE7", "#FFEAB1"), null, new Rect(0, 0, w, h));
                            c.DrawText(t, new P(24, 24));
                        });
        }
        Dialog(text ? "请先复制一张图片或一段文字。" : "请先复制一张图片。");
        return null;
    }
    // 无痕明确提示系统级留存风险，拒绝时保持内容不变。
    static bool Consent(bool priv) => !priv ||
                                      Ask("无痕模式不会写入 px-snip 历史。系统剪贴板或另存的文件可能保留内容，仍要继续吗？");
    // 以兼容位图和无损 PNG 同步发布到剪贴板；短暂占用时重试。
    static void CopyImage(Bmp b)
    {
        var data = ClipboardPayload(b);
        Retry(() => Clipboard.SetDataObject(data, true));
    }
    // 在本地准备位图和透明 PNG，返回可单独校验的剪贴板对象，不改动系统剪贴板。
    static DataObject ClipboardPayload(Bmp b)
    {
        var data = new DataObject();
        data.SetImage(b);
        data.SetData("PNG", new MemoryStream(Png(b, 2)));
        return data;
    }
    // 对系统剪贴板繁忙异常执行有限重试，其余异常保留给界面。
    static void Retry(Action action)
    {
        for (int i = 0;; i++)
            try
            {
                action();
                return;
            }
            catch (System.Runtime.InteropServices.ExternalException) when (i < 4)
            {
                System.Threading.Thread.Sleep(24);
            }
    }
    // 将用户指定文字复制到系统剪贴板并反馈，不做持久化。
    static void CopyText(string s, bool priv = false)
    {
        if (!string.IsNullOrEmpty(s) && Consent(priv))
        {
            Retry(() => Clipboard.SetText(s));
            Notify("文字已复制", !priv);
        }
    }
    // 选择导出路径，取消返回空。固定格式，写入时再次核对扩展名。
    static string ChoosePath(string title, string ext, string name = null)
    {
        var dlg = new SaveFileDialog { Title = T(title),
                                       Filter = T(title) + "|*." + ext,
                                       FileName = (name ?? FileTitle()) + "." + ext,
                                       DefaultExt = "." + ext,
                                       AddExtension = true,
                                       OverwritePrompt = false,
                                       RestoreDirectory = true };
        if (Directory.Exists(cfg.Folder))
            dlg.InitialDirectory = cfg.Folder;
        if (dlg.ShowDialog() != true)
            return null;
        return Path.GetExtension(dlg.FileName).ToLowerInvariant() == "." + ext ? dlg.FileName : dlg.FileName + "." + ext;
    }
    // 返回所选格式的独立质量默认值，不改变配置。
    static int FormatQuality(string format) => format == "WebP"  ? cfg.WebQuality
                                               : format == "JXL" ? cfg.JxlQuality
                                                                 : cfg.Quality;
    // 返回指定格式的有效无损模式，JPEG 固定有损，PNG 和 BMP 不使用有损编码选项。
    static bool FormatExact(string format) => format == "WebP"  ? cfg.Lossless
                                              : format == "JXL" ? cfg.JxlExact
                                                                : format != "JPEG";
    // 创建导出对话框，独立保存本次预览的参数，取消时不写偏好。
    static string Export(Bmp source)
    {
        var owner = Active();
        var win = new Shell("导出图片", 856, 598, true) { Owner = owner, Topmost = owner?.Topmost ?? false };
        string format = cfg.Format, path = null;
        var qualityByFormat = Formats.ToDictionary(s => s, FormatQuality);
        var exactByFormat = Formats.ToDictionary(s => s, FormatExact);
        int q = qualityByFormat[format], z = cfg.Compression, scale = cfg.Scale;
        bool lossless = exactByFormat[format];
        var image = new Image { Stretch = Stretch.Uniform };
        var caption = Txt("", 12, Muted);
        var panel = Stack(false);
        panel.Width = 178;
        var btn = Btn("另存为",
                      () =>
                      {},
                      "保存", true, 174, 40);
        byte[] data = null;
        int generation = 0;
        // 大图只允许一个活跃编码任务；等待队列中的旧请求在获得锁时再次校验。
        var gate = new System.Threading.SemaphoreSlim(1, 1);
        Bmp previewImage = null;
        var compare = Btn(L("按住看原图", "Hold for original"),
                          () =>
                          {},
                          "对比");
        compare.PreviewMouseLeftButtonDown += (o, e) => image.Source = source;
        compare.LostMouseCapture += (o, e) => image.Source = previewImage;
        compare.PreviewMouseLeftButtonUp += (o, e) => image.Source = previewImage;
        compare.PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Space)
                image.Source = source;
        };
        compare.PreviewKeyUp += (o, e) =>
        {
            if (e.Key == Key.Space)
                image.Source = previewImage;
        };
        compare.LostKeyboardFocus += (o, e) => image.Source = previewImage;
        compare.IsEnabled = false;
        bool zoom = false;
        var view = Scroll(image);
        image.Cursor = Cursors.Hand;
        image.ToolTip = T("点击切换实际尺寸与适应窗口");
        image.MouseLeftButtonDown += (o, e) =>
        {
            zoom = !zoom;
            view.HorizontalScrollBarVisibility = zoom ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            image.Stretch = zoom ? Stretch.None : Stretch.Uniform;
            image.MaxHeight = zoom ? double.PositiveInfinity : Math.Max(80, view.ViewportHeight - 2);
        };
        image.MaxHeight = 410;
        view.SizeChanged += (o, e) =>
        {
            if (!zoom)
                image.MaxHeight = Math.Max(80, view.ActualHeight - 2);
        };
        // 为当前参数生成预览。过期编码结果不能覆盖最新选择。
        async void Update()
        {
            int gen = ++generation;
            data = null;
            btn.IsEnabled = compare.IsEnabled = false;
            image.Opacity = .48;
            caption.Text = T("正在生成预览…");
            try
            {
                await Task.Delay(85);
                if (gen != generation)
                    return;
                await gate.WaitAsync();
                try
                {
                    if (gen != generation)
                        return;
                    int size = format == "BMP" ? 100 : scale, quality = q, compression = z;
                    bool exact = lossless;
                    string selected = format;
                    var result = await Task.Run(() =>
                                                {
                                                    var b = Resize(source, size / 100.0);
                                                    var bytes = Encode(b, selected, quality, exact, compression);
                                                    return (bytes, display: Decode(bytes));
                                                });
                    if (gen != generation)
                        return;
                    image.Source = previewImage = result.display;
                    image.Opacity = 1;
                    data = result.bytes;
                    btn.IsEnabled = compare.IsEnabled = true;
                    caption.Text =
                        $"{format}   ·   {previewImage.PixelWidth} × {previewImage.PixelHeight}   ·   {SizeOf(data.Length)}";
                }
                finally
                {
                    gate.Release();
                }
            }
            catch (Exception ex)
            {
                if (gen == generation)
                    caption.Text = T(ex.Message);
            }
        }
        // 根据格式重建实际生效的参数控件，不修改全局默认值。
        void Controls()
        {
            panel.Children.Clear();
            panel.Children.Add(Txt("输出格式", 14, Ink, true));
            panel.Children.Add(Pad(Choices(Formats, format,
                                           s =>
                                           {
                                               qualityByFormat[format] = q;
                                               exactByFormat[format] = lossless;
                                               format = s;
                                               q = qualityByFormat[format];
                                               lossless = exactByFormat[format];
                                               Controls();
                                           },
                                           174),
                                   0, 10, 0, 20));
            if (format != "BMP")
            {
                panel.Children.Add(Txt("图片缩放", 13, Muted));
                panel.Children.Add(Pad(
                    Choices(new[] { 25, 50, 75, 100, 125, 150, 200, scale }.Distinct().OrderBy(n => n).Select(n => n + "%"),
                            scale + "%",
                            s =>
                            {
                                scale = int.Parse(s.TrimEnd('%'));
                                Update();
                            },
                            174),
                    0, 8, 0, 18));
            }
            if (format == "JPEG")
                panel.Children.Add(Pad(Txt(L("透明区域已合成白底", "Transparency → white"), 12, Muted), 0, 0, 0, 6));
            if (format == "WebP" || format == "JXL")
                panel.Children.Add(Choices(new[] { "无损", "有损" }, lossless ? "无损" : "有损",
                                           s =>
                                           {
                                               lossless = s == "无损";
                                               Controls();
                                           },
                                           174));
            if (format == "JPEG" || (format == "WebP" || format == "JXL") && !lossless || format == "PNG")
            {
                bool png = format == "PNG";
                var label = Txt(T(png ? "压缩等级   " : "质量   ") + (png ? z : q), 13, Muted);
                panel.Children.Add(Pad(label, 0, 9, 0, 8));
                panel.Children.Add(Range(png ? 0 : 1, png ? 9 : 100, png ? z : q,
                                         v =>
                                         {
                                             if (png)
                                                 z = v;
                                             else
                                                 q = v;
                                             label.Text = T(png ? "压缩等级   " : "质量   ") + v;
                                             Update();
                                         }));
            }
            else if (format == "JXL")
                panel.Children.Add(Txt(L("无损  ·  解码预览", "Lossless · decoded"), 13, Muted));
            else if (format == "BMP")
                panel.Children.Add(Txt("24 位 RGB  ·  白底", 13, Muted));
            Update();
        }
        btn.Click += (o, e) =>
        {
            if (data == null)
                return;
            var bytes = data;
            string file = ChoosePath(T("导出 ") + format, format == "JPEG" ? "jpg" : format.ToLowerInvariant());
            if (file == null)
                return;
            path = Atomic(file, bytes);
            win.DialogResult = true;
        };
        var side = new DockPanel { Width = 190 };
        Docked(side, btn, Dock.Bottom);
        Docked(side, Pad(compare, 0, 8, 0, 12), Dock.Bottom);
        side.Children.Add(Scroll(panel));
        var body = new DockPanel();
        Docked(body, Pad(side, 20, 8), Dock.Right);
        var preview = new DockPanel();
        Docked(preview, Pad(caption, 3, 12), Dock.Bottom);
        preview.Children.Add(Box(view, Paper, 14, 8));
        body.Children.Add(preview);
        win.Host.Children.Add(Pad(body, 22, 10, 22, 22));
        Controls();
        win.ShowDialog();
        generation++;
        return path;
    }
    // 成功和跳过的通道在单次确认中独立记录。每步只重试自己的操作，不重放之前成功的文件和贴图。
    sealed class Delivery
    {
        readonly HashSet<string> succeeded = new();
        public readonly List<string> Messages = new();
        public int Completed => succeeded.Count;
        // 通知覆盖层释放输入。只在首个通道成功后触发，失败和单独重试不得二次关闭界面。
        public Action FirstCommit;
        // 提交单项副作用，捕获失败并单独询问是否重试。回调为空字符串表示取消，返回此通道是否完成。
        public bool Submit(string channel, Func<string> operation, Func<string, Exception, bool> retry)
        {
            if (succeeded.Contains(channel))
                return true;
            for (;;)
            {
                try
                {
                    string feedback = operation();
                    if (string.IsNullOrEmpty(feedback))
                        return false;
                    Messages.Add(T(feedback));
                    succeeded.Add(channel);
                    break;
                }
                catch (Exception ex)
                {
                    if (retry(channel, ex))
                        continue;
                    Messages.Add(T(channel) + L("未完成", " skipped"));
                    return false;
                }
            }
            if (succeeded.Count == 1)
                FirstCommit?.Invoke();
            return true;
        }
    }
    // 将确认工程分别投递到显式选中的通道。取消或所有主要目标都失败时，保持原编辑或捕获现场。
    static bool Dispatch(Doc d, string action, bool priv, bool history = true, Action delivered = null)
    {
        if (action == "编辑")
        {
            new Editor(d, priv).Show();
            return true;
        }
        var image = d.Render();
        if (action == "识别")
        {
            Recognize(image, priv);
            return true;
        }
        if (action != "贴图" && !Consent(priv))
            return false;
        var job = new Delivery { FirstCommit = delivered };
        // 列出已完成目标，允许只重试当前失败通道。外部文件不回滚、不隐式删除。
        bool RetryOne(string name, Exception error)
        {
            string prefix = job.Messages.Count > 0 ? string.Join("  ·  ", job.Messages) + "\n\n" : "";
            return Ask(prefix + T(name) + L("未完成。只重试这一项？", " failed. Retry this item only?") + "\n" +
                       T(error.Message));
        }
        if (action == "贴图")
            job.Submit("贴图",
                       () =>
                       {
                           new Pin(image, priv).Show();
                           return "已贴到桌面";
                       },
                       RetryOne);
        else if (action == "保存" || action == "完成" && !cfg.Copy && (!cfg.AutoSave || priv))
            job.Submit("保存",
                       () =>
                       {
                           var path = Export(image);
                           return path == null ? null : T("已保存 ") + Path.GetFileName(path);
                       },
                       RetryOne);
        else
        {
            if (action == "复制" || cfg.Copy)
                job.Submit("复制",
                           () =>
                           {
                               CopyImage(image);
                               return "已复制，可直接粘贴";
                           },
                           RetryOne);
            if (action == "完成" && cfg.AutoSave && !priv)
            {
                bool manual = false;
                job.Submit(L("自动保存", "Auto-save"),
                           () =>
                           {
                               if (manual)
                               {
                                   string other = Export(image);
                                   return other == null ? null : T("已保存 ") + Path.GetFileName(other);
                               }
                               if (!Directory.Exists(cfg.Folder))
                                   throw new DirectoryNotFoundException(T("请先在设置中选择保存文件夹。"));
                               var ext = cfg.Format == "JPEG" ? "jpg" : cfg.Format.ToLowerInvariant();
                               string path =
                                   Atomic(Path.Combine(cfg.Folder, FileTitle() + "." + ext),
                                          Encode(cfg.Format == "BMP" ? image : Resize(image, cfg.Scale * .01), ext,
                                                 FormatQuality(cfg.Format), FormatExact(cfg.Format), cfg.Compression));
                               return Path.GetFileName(path);
                           },
                           (name, ex) =>
                           {
                               manual = true;
                               return Ask(string.Join("  ·  ", job.Messages) + "\n" +
                                          L("自动保存失败，改为手动另存？", "Auto-save failed. Choose a different file?") +
                                          "\n" + T(ex.Message));
                           });
            }
        }
        if (job.Completed == 0)
            return false;
        if (!priv)
        {
            if (history && cfg.History)
                job.Submit("历史记录",
                           () =>
                           {
                               Archive(d, image, false);
                               return L("已归档", "Archived");
                           },
                           RetryOne);
            // 统计失败不影响文件与原图是否已提交。重发历史图片不重复计算截图数量。
            if (history || action == "贴图")
                try
                {
                    var earned = Record(history ? image : null, action == "贴图");
                    if (earned.Length > 0)
                        job.Messages.Add(earned);
                }
                catch (IOException)
                {
                    job.Messages.Add(L("统计未更新", "Stats unchanged"));
                }
        }
        Notify(string.Join("  ·  ", job.Messages), !priv);
        if (!priv)
        {
            Celebrate();
            app.Dispatcher.BeginInvoke(new Action(() => petReact?.Invoke(action == "贴图"   ? "贴图"
                                                                         : action == "保存" ? "保存"
                                                                                            : "完成")));
        }
        return true;
    }
}